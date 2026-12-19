"""Decode the packed visual assets without starting Unity."""
import gzip
import io
from pathlib import Path
import struct
import unittest

import numpy as np
from PIL import Image


class BukArtTests(unittest.TestCase):
    def test_artwork(self):
        path = Path(__file__).resolve().parents[1] / 'assets' / 'buk-shapes.bin.gz'
        with gzip.open(path, 'rb') as resource:
            def read(fmt):
                schema = struct.Struct('<' + fmt)
                return schema.unpack(resource.read(schema.size))

            def label():
                return resource.read(read('B')[0]).decode('ascii')

            self.assertEqual(read('III'), (0x4D353753, 4, 6))
            cells = np.array([read('3f') for _ in range(4)])
            self.assertTrue(np.all(np.diff(cells[:, 0]) > 0))
            np.testing.assert_allclose(cells[:, 0], -cells[::-1, 0], atol=.002)
            np.testing.assert_allclose(np.ptp(cells[:, 1:], axis=0), 0, atol=.002)
            paint_count, = read('B')
            self.assertTrue(1 <= paint_count <= 5)
            for _ in range(paint_count):
                self.assertTrue(label())
                gloss, size = read('fi')
                self.assertTrue(0 <= gloss <= 1)
                with Image.open(io.BytesIO(resource.read(size))) as texture:
                    self.assertIn(texture.format, ('JPEG', 'PNG'))
                    texture.load()
            pivots, totals = {}, []
            for level in range(3):
                counts, geometry = {}, {}
                for _ in range(6):
                    name = label()
                    self.assertNotIn(name, geometry)
                    pivot = read('3f')
                    if level == 0:
                        pivots[name] = pivot
                    self.assertEqual(pivots[name], pivot)
                    submeshes, = read('i')
                    self.assertTrue(1 <= submeshes <= paint_count)
                    points = []
                    counts[name] = 0
                    for _ in range(submeshes):
                        mat, nv, ni = read('iii')
                        self.assertIn(mat, range(paint_count))
                        self.assertGreater(nv, 0)
                        self.assertGreater(ni, 0)
                        self.assertEqual(ni % 3, 0)
                        counts[name] += ni // 3
                        verts = np.frombuffer(resource.read(nv*32), '<f4').reshape(nv, 8)
                        inds = np.frombuffer(resource.read(ni*4), '<i4').reshape(-1, 3)
                        self.assertTrue(np.isfinite(verts).all())
                        self.assertTrue(0 <= inds.min() and inds.max() < nv)
                        np.testing.assert_allclose(np.linalg.norm(verts[:,3:6], axis=1), 1, atol=.001)
                        # Match the established pack winding. The geometric
                        # cross product must align with the exported corner normals.
                        tri = verts[inds]
                        a, b, c = tri[:, :, :3].transpose(1, 0, 2)
                        area = np.cross(b-a, c-a)
                        self.assertTrue(np.all(np.linalg.norm(area, axis=1) > 1e-10))
                        dot = np.sum(area * tri[:,:,3:6].mean(axis=1), axis=1)
                        self.assertTrue(np.all(dot >= -1e-7) and np.mean(dot > 0) > .99, (level, name, dot.min()))
                        points.append(verts[:, :3])
                    geometry[name] = np.vstack(points) + pivot

                # Assemble both models from their relative pivots, as in Unity.
                hull = geometry['Buk_Chassis']
                self.assertAlmostEqual(hull[:, 1].min(), 0, delta=.01)
                np.testing.assert_allclose(np.ptp(hull, axis=0)[[0,2]], (3.25, 9.96), atol=.015)
                for key in ('Buk_Chassis', 'Buk_Round', 'Buk_RadarBase'):
                    self.assertEqual(pivots[key], (0, 0, 0))
                turret = np.array(pivots['Buk_Turret'])
                rack = turret + pivots['Buk_Rack']
                self.assertTrue(1.9 < turret[1] < 2.3)
                self.assertTrue(2.5 < rack[1] < 3.2 and -4.5 < rack[2] < -2.5)
                antenna = pivots['Buk_Antenna']
                self.assertTrue(3.1 < antenna[1] < 3.6 and 1 < antenna[2] < 1.7)
                shape = geometry['Buk_Round']
                np.testing.assert_allclose([shape[:,2].min(), shape[:,2].max()], [-2.775, 2.775], atol=.005)
                # Fins are diagonal, so the tip-to-tip span is measured radially.
                radius = np.linalg.norm(shape[:, :2], axis=1)
                self.assertAlmostEqual(2*radius.max(), .86, delta=.005)
                self.assertGreater(np.count_nonzero(np.abs(radius-.20) < .003), 16)
                self.assertGreater(np.diff(cells[:, 0]).min(), np.ptp(shape[:,0]))
                loaded = np.vstack([hull, geometry['Buk_Turret'], geometry['Buk_Rack']+turret,
                                    *(shape+rack+c for c in cells)])
                radar = np.vstack([hull, geometry['Buk_RadarBase'], geometry['Buk_Antenna']])
                np.testing.assert_allclose(np.ptp(loaded, axis=0), [3.25,3.8,9.96], atol=.03)
                np.testing.assert_allclose(np.ptp(radar, axis=0), [3.25,9.02,9.96], atol=.04)
                totals.append(sum(counts.values()))
            self.assertGreater(totals[0], totals[1])
            self.assertGreater(totals[1], totals[2])
            self.assertEqual(resource.read(1), b'')


if __name__ == '__main__':
    unittest.main()
