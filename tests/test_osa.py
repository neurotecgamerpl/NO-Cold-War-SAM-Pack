import gzip
from pathlib import Path
import struct
import unittest

import numpy as np
from PIL import Image, ImageDraw


class OsaMeshes(unittest.TestCase):
    def test_articulation_and_geometry(self):
        path = Path(__file__).resolve().parents[1] / 'assets' / 'osa-shapes.bin.gz'
        with gzip.open(path, 'rb') as resource:
            def read(format_string):
                schema = struct.Struct('<' + format_string)
                return schema.unpack(resource.read(schema.size))

            magic, version, count = read('III')
            self.assertEqual((magic, version, count), (0x4D353753, 3, 12))
            palette_count, = read('B')
            self.assertEqual(len(resource.read(3 * palette_count)), 3 * palette_count)
            pivots, geometry = {}, {}
            screen = Image.new("1", (360, 140))
            raster = ImageDraw.Draw(screen)
            for _ in range(count):
                name = resource.read(read('B')[0]).decode('ascii')
                self.assertNotIn(name, geometry)
                pivots[name] = np.array(read('3f'))
                sections = []
                for _ in range(read('i')[0]):
                    material, vertices, indices = read('3i')
                    self.assertIn(material, range(1, palette_count + 1) if name == 'Osa_Round' else [0])
                    self.assertGreater(vertices, 0)
                    self.assertGreater(indices, 0)
                    self.assertEqual(indices % 3, 0)
                    points = np.frombuffer(resource.read(32 * vertices), '<f4').reshape(vertices, 8)
                    triangles = np.frombuffer(resource.read(4 * indices), '<i4')
                    self.assertTrue(np.all(np.isfinite(points)))
                    self.assertGreaterEqual(triangles.min(), 0)
                    self.assertLess(triangles.max(), len(points))
                    if name == 'Osa_Dish':
                        # Rasterise the reflector face on its own. A solid slab would fill
                        # the central aperture regardless of the painted colour.
                        absolute = points[:, :3] + pivots[name] + pivots['Osa_Turret']
                        xy = np.column_stack((180 + 200 * absolute[:, 0], 70 - 200 * (absolute[:, 1] - 4.42)))
                        for tri in triangles.reshape(-1, 3):
                            raster.polygon([tuple(vertex) for vertex in xy[tri]], fill=1)
                    sections.append(points[:, :3])
                geometry[name] = np.vstack(sections)
            self.assertEqual(resource.read(1), b'')

        grid_coverage = np.asarray(screen)[15:-15, 15:-15].mean()
        self.assertGreater(grid_coverage, .12)
        self.assertLess(grid_coverage, .70)
        carriers = geometry['Osa_Banks'] + pivots['Osa_Banks'] + pivots['Osa_Turret']
        angle = np.deg2rad(25)
        forward = np.array([0, np.sin(angle), np.cos(angle)])
        for center_x in (.5075, .8225, 1.1375):
            for side in (-1, 1):
                offset = carriers - [center_x * side, 4.01, .35]
                depth = offset @ forward
                cap = offset[np.abs(depth - .054) < .001]
                close_to_center = cap[np.abs(cap[:, 0]) < .08]
                self.assertGreaterEqual(len(close_to_center), 14)

        # Front faces of the central and side radomes belong to the same tilting
        # part. Their positions in the neutral pose match the original exterior.
        head = geometry['Osa_Guidance'] + pivots['Osa_Guidance'] + pivots['Osa_Turret']
        for x, front in [(0, 1.146), (-.835, .966), (.835, .966)]:
            face = head[(np.abs(head[:, 0] - x) < .31) & (np.abs(head[:, 2] - front) < .001)]
            self.assertGreater(len(face), 8)
        self.assertLess((geometry['Osa_Turret'] + pivots['Osa_Turret'])[:, 2].max(), 1)
        wheels = ['Osa_Wheel' + str(i) for i in range(6)]
        self.assertEqual(set(geometry), {'Osa_Hull', 'Osa_Dish', 'Osa_Banks', 'Osa_Turret', 'Osa_Guidance', 'Osa_Round', *wheels})
        for left, right in zip(wheels[:3], wheels[3:]):
            self.assertLess(pivots[left][0], 0)
            self.assertGreater(pivots[right][0], 0)
            np.testing.assert_allclose(pivots[left][1:], pivots[right][1:], atol=.01)
        all_parts = []
        for name, points in geometry.items():
            if name == 'Osa_Round':
                self.assertAlmostEqual(np.ptp(points[:, 2]), 3.15, places=2)
                continue
            parent = pivots['Osa_Turret'] if name in ('Osa_Dish', 'Osa_Banks', 'Osa_Guidance') else 0
            all_parts.append(points + pivots[name] + parent)
        np.testing.assert_allclose(np.ptp(np.vstack(all_parts), axis=0), [2.875, 4.81, 9.14], atol=.01)
