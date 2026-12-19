"""Export the two CWSP models, three LODs and the original packed textures.

From the source root, using Blender 4.3:
  blender -b --factory-startup --python-exit-code 1 --python tools/buk_export.py
Or append -- --buk other.blend --radar other2.blend --output new-shapes.bin.gz

Object names and pivots are part of the asset format. Model in metres, Blender
Z up, front towards -Y. Leave the assemblies at rest in world space. Keep the
image textures packed into the .blend files. Flat Principled base colours are
batched into one palette, so accent detail never adds a draw per colour.
"""
import argparse
import gzip
import io
import struct
import sys
import zlib
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[1]
PARENTS = {'Chassis': None, 'Turret': 'Chassis', 'Rack': 'Turret',
           'Round': None, 'RadarBase': 'Chassis', 'Antenna': 'RadarBase'}
ZERO = Vector((0, 0, 0))


def unity(v):
    return v.x, v.z, -v.y


def centre(ob):
    return sum((ob.matrix_world @ Vector(corner) for corner in ob.bound_box), ZERO.copy()) / 8


def load(path, names):
    with bpy.data.libraries.load(str(path), link=False) as (available, assets):
        if set(names) - set(available.objects):
            raise ValueError(f'{path} is missing {set(names) - set(available.objects)}')
        assets.objects = list(names)
    for ob in assets.objects:
        bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    return dict(zip(names, assets.objects))


def srgb(rgb):
    def channel(x):
        return round(255 * min(1, max(0, 12.92*x if x <= .0031308 else 1.055*x**(1/2.4)-.055)))
    return tuple(map(channel, rgb[:3]))


def swatches(colors):
    """Mip-safe centres for a palette of constant-colour samples."""
    cols = 1
    while cols*cols < len(colors):
        cols *= 2
    cell = 32
    side = cols * cell
    samples = np.zeros((cols*cols, 3), dtype=np.uint8)
    samples[:len(colors)] = colors
    samples[len(colors):] = colors[-1]
    atlas = np.repeat(np.repeat(samples.reshape(cols, cols, 3), cell, axis=1), cell, axis=0)
    # Unity uses a bottom-left UV origin, PNG starts at the top.
    raw = b''.join(b'\0'+row.tobytes() for row in atlas[::-1])
    def chunk(tag, data):
        return struct.pack('>I', len(data))+tag+data+struct.pack('>I', zlib.crc32(tag+data))
    png = (b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR', struct.pack('>IIBBBBB', side, side, 8, 2, 0, 0, 0))
           +chunk(b'IDAT', zlib.compress(raw, 9))+chunk(b'IEND', b''))
    return png, [((i % cols+.5)/cols, (i // cols+.5)/cols) for i in range(len(colors))]


def paint(objects):
    images, solids, lookups = [], [], {}
    for key, ob in objects.items():
        slots = []
        for mat in ob.data.materials:
            bsdf = next((node for node in mat.node_tree.nodes if node.type == 'BSDF_PRINCIPLED'), None) if mat and mat.use_nodes else None
            socket = bsdf.inputs['Base Color'] if bsdf else None
            if socket and socket.is_linked:
                node = socket.links[0].from_node
                if node.type != 'TEX_IMAGE':
                    raise ValueError('Expected an Image Texture on '+mat.name)
                img = node.image
                data = bytes(img.packed_file.data) if img.packed_file else Path(bpy.path.abspath(img.filepath)).read_bytes()
                if not data.startswith((b'\xff\xd8', b'\x89PNG')):
                    raise ValueError('Expected packed JPG or PNG for '+img.name)
                if data not in images:
                    images.append(data)
                slots.append((images.index(data), None))
            else:
                rgb = srgb(socket.default_value if socket else mat.diffuse_color if mat else (.2,.2,.2,1))
                if rgb not in solids:
                    solids.append(rgb)
                slots.append((None, solids.index(rgb)))
        lookups[key] = slots
    output = [(f'Buk paint {i}', .24, data) for i, data in enumerate(images)]
    if solids:
        png, uvs = swatches(solids)
        output.append(('Buk trim', .29, png))
        for key, slots in lookups.items():
            lookups[key] = [(len(images), uvs[index]) if mat is None else (mat, None)
                            for mat, index in slots]
    return output, lookups


def reduced(ob, level, key):
    """Cull whole details at a distance; never collapse a UV seam or a panel rim."""
    if not level:
        return ob.data
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    remaining = set(bm.verts)
    remove = []
    # Approximate pixel sizes at 18% and 4.5% screen height, respectively.
    threshold = (0, .125, .45)[level] if key != 'Round' else (0, .035, .14)[level]
    linear = ob.matrix_world.to_3x3()
    while remaining:
        component = [remaining.pop()]
        for v in component:
            for e in v.link_edges:
                w = e.other_vert(v)
                if w in remaining:
                    remaining.remove(w)
                    component.append(w)
        dims = sorted(np.ptp(np.array([linear @ v.co for v in component]), axis=0))
        # Long vertical whip sections are part of the silhouette.
        if key == 'RadarBase' and max((ob.matrix_world @ w.co).z for w in component) > 4.35:
            continue
        # From afar, fine turned rims over the textured wheels and narrow
        # paint bands can be skipped. The underlying surfaces are still drawn.
        relief = level == 2 and ((key == 'Chassis' and dims[0] < .035 and dims[2] < 1.08)
                                 or (key == 'Round' and dims[0] < .08 and dims[2] < .42))
        if relief or dims[2] < threshold or (dims[1] < threshold*.35 and dims[2] < threshold*7.5):
            remove.extend(component)
    if remove:
        bmesh.ops.delete(bm, geom=remove, context='VERTS')
    # Keep angular bodywork planar. Permit slight simplification on curved skins.
    tolerance = (0, .07, .27)[level] if key == 'Round' else .0001
    bmesh.ops.dissolve_limit(bm, angle_limit=tolerance, use_dissolve_boundaries=False,
                            verts=list(bm.verts), edges=list(bm.edges),
                            delimit={'NORMAL','MATERIAL','SEAM','SHARP','UV'})
    mesh = bpy.data.meshes.new(f'{key}_LOD{level}')
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def sections(ob, mesh, pivot, materials):
    mesh.calc_loop_triangles()
    m = ob.matrix_world.copy()
    m.translation -= pivot
    normal = m.to_3x3().inverted().transposed()
    pts = np.array([unity(m @ v.co) for v in mesh.vertices], dtype=float)
    loops = np.array([loop.vertex_index for loop in mesh.loops])
    normals = np.array([unity((normal @ n.vector).normalized()) for n in mesh.corner_normals])
    active = mesh.uv_layers.active
    uv = np.array([loop.uv for loop in active.data]) if active else None
    by_material = {}
    # (x,z,-y) is a rotation with determinant +1. Flip only mirrored objects.
    winding = (0, 2, 1) if m.to_3x3().determinant() < 0 else (0, 1, 2)
    for tri in mesh.loop_triangles:
        mat, patch = materials[tri.material_index]
        indices = tri.loops
        group = by_material.setdefault(mat, [])
        for i in winding:
            j = indices[i]
            group.append((*pts[loops[j]], *normals[j], *(uv[j] if patch is None else patch)))
    for mat, group in sorted(by_material.items()):
        tris = np.array(group, dtype='<f4').reshape(-1, 3, 8)
        xyz = tris[:, :, :3]
        face = np.cross(xyz[:,1]-xyz[:,0], xyz[:,2]-xyz[:,0])
        area = np.linalg.norm(face, axis=1)
        valid = area > 1e-10
        if not valid.any():
            continue
        tris = tris[valid]
        normals_in_use = tris[:, :, 3:6]
        zero = np.linalg.norm(normals_in_use, axis=2) < .001
        if zero.any():
            normals_in_use[zero] = (face[valid]/area[valid,None])[np.where(zero)[0]]
        if not np.isfinite(tris).all():
            raise ValueError('Invalid geometry in '+ob.name)
        vertices, ids = np.unique(tris.reshape(-1,8), axis=0, return_inverse=True)
        yield mat, vertices.astype('<f4'), ids.ravel().astype('<i4')


def encode(objects, pivots, cells):
    f = io.BytesIO()
    def write(fmt, *items):
        f.write(struct.pack('<'+fmt, *items))
    def label(s):
        data = s.encode('ascii')
        if len(data) >= 128:
            raise ValueError('Single-byte string length required')
        write('B', len(data))
        f.write(data)
    write('III', 0x4D353753, 4, len(objects))
    for offset in cells:
        write('3f', *unity(offset))
    textures, lookups = paint(objects)
    write('B', len(textures))
    for name, gloss, data in textures:
        label(name)
        write('fi', gloss, len(data))
        f.write(data)
    for level in range(3):
        for key, parent in PARENTS.items():
            ob = objects[key]
            mesh = reduced(ob, level, key)
            subs = list(sections(ob, mesh, pivots[key], lookups[key]))
            if mesh != ob.data:
                bpy.data.meshes.remove(mesh)
            if not subs:
                raise ValueError(f'No faces in {key}, LOD {level}')
            relative = pivots[key]-pivots[parent] if parent else ZERO
            label('Buk_'+key)
            write('3fi', *unity(relative), len(subs))
            print(f'LOD{level} {key:12s} {sum(len(s[2]) for s in subs)//3:6d} triangles, {len(subs)} materials, offset {unity(relative)}')
            for mat, verts, ids in subs:
                write('iii', mat, len(verts), len(ids))
                f.write(verts.tobytes())
                f.write(ids.tobytes())
    return f.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--buk', type=Path, default=ROOT/'tools/inputs/buk.blend')
    parser.add_argument('--radar', type=Path, default=ROOT/'tools/inputs/radar.blend')
    parser.add_argument('--output', type=Path, default=ROOT/'assets/buk-shapes.bin.gz')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    missiles = ['Missile_'+str(i) for i in range(1, 5)]
    objects = load(args.buk.resolve(), ['Chassis','Turret','Rack']+missiles)
    objects.update(load(args.radar.resolve(), ['RadarBase','Antenna']))
    copies = [objects.pop(name) for name in missiles]
    objects['Round'] = copies[0]
    pivots = {name: ob.matrix_world.translation.copy() for name, ob in objects.items()}
    pivots['Round'] = centre(copies[0])
    pivots['Chassis'] = pivots['RadarBase'] = ZERO
    cells = sorted([centre(ob)-pivots['Rack'] for ob in copies], key=lambda v: v.x)
    print('Local centres', [unity(c) for c in cells])
    payload = encode(objects, pivots, cells)
    args.output.parent.mkdir(exist_ok=True, parents=True)
    args.output.write_bytes(gzip.compress(payload, compresslevel=8, mtime=0))
    print(args.output, args.output.stat().st_size, 'bytes')


if __name__ == '__main__':
    main()
