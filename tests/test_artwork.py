"""Regression checks on the real mesh buffers and texture pages."""
from pathlib import Path
import gzip
import struct
import unittest
import numpy as np
from PIL import Image
from test_revision import ASSETS, load

ORDER = ['RoundBooster', 'RoundBody', 'G_Body', 'G_Pod',
         'PS_Round', 'HK_Round', 'PT_Round', 'ST_Round']


def sections(path):
    with gzip.open(path, 'rb') as f:
        header, version, count = struct.unpack('<4sii', f.read(12))
        assert header == b'S75M' and version == 2
        for _ in range(count):
            key = f.read(f.read(1)[0]).decode()
            for _ in range(struct.unpack('<i', f.read(4))[0]):
                mat, n, k = struct.unpack('<iii', f.read(12))
                vertices = np.frombuffer(f.read(n*32), '<f4').reshape(n, 8)
                f.read(k*4)
                yield key, mat, vertices


class ArtworkTests(unittest.TestCase):
    def test_5v55r_nose_points_along_unit_forward(self):
        levels = sorted(ASSETS.glob('shapes*.bin.gz'))
        self.assertEqual(len(levels), 3)
        for path in levels:
            with self.subTest(asset=path.name):
                hull = np.concatenate([v for key, mat, v in sections(path)
                                       if key == 'PS_Round' and mat == 12])
                z = hull[:, 2]
                radius = np.hypot(hull[:, 0], hull[:, 1])
                self.assertGreater(z.max(), 0)
                self.assertLess(z.min(), 0)
                self.assertLess(radius[z == z.max()].max(), .02)
                self.assertGreater(radius[z == z.min()].max(), .15)

    def test_p35_deployed_bounds(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            with self.subTest(level=path.name):
                parts = {'P35_Base': [], 'P35_Yaw': []}
                for key, material, vertices in sections(path):
                    if key in parts:
                        parts[key].append(vertices[:, :3])
                chassis = np.concatenate(parts['P35_Base'])
                cabin = np.concatenate(parts['P35_Yaw']) + [0, 1.26, 0]
                bounds = np.concatenate([chassis, cabin])
                np.testing.assert_allclose(np.ptp(bounds, axis=0), [10, 11, 10.293398], atol=.0001)
                self.assertAlmostEqual(float(bounds[:, 1].min()), 0., places=4)

    def test_snr75_deployed_dimensions_and_three_screens(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            with self.subTest(level=path.name):
                offsets = {'S_Base': [0, 0, 0], 'S_Yaw': [0, 1.22, 0],
                           'S_Head': [0, 4.59, -.20]}
                geometry = []
                for key, material, vertices in sections(path):
                    if key not in offsets:
                        continue
                    points = vertices[:, :3] + offsets[key]
                    geometry.append(points)
                    if key == 'S_Head' and material == 8:
                        screens = points
                whole = np.concatenate(geometry)
                np.testing.assert_allclose(np.ptp(whole, axis=0),
                                           [8.298363, 7.352465, 5.800780], atol=.00001)
                self.assertAlmostEqual(whole[:, 1].min(), 0, places=5)
                for xmin, xmax, ymin, ymax, diameter in (
                    (-1.20, 1.07, 5.2, 7.3, 1.986),
                    (1.07, 3.4, 5.2, 7.3, 1.986),
                    (3.4, 5.7, 2.8, 4.9, 1.788),
                ):
                    in_dish = ((screens[:, 0] > xmin) & (screens[:, 0] < xmax)
                               & (screens[:, 1] > ymin) & (screens[:, 1] < ymax))
                    xy = screens[in_dish, :2]
                    self.assertGreater(len(xy), 30)
                    np.testing.assert_allclose(np.ptp(xy, axis=0), diameter, atol=.045)

    def test_refitted_radar_models(self):
        offsets = {
            'PRV': {'G_Trailer': (0, 0, 0), 'PRV_Yaw': (0, 1.26, 0),
                    'PRV_Head': (0, 6.50, 1.24)},
            'SNR': {'Neva_Trailer': (0, 0, 0), 'Neva_Platform': (0, 2.61, 0),
                    'Neva_Antenna': (0, 4.67, 0)},
            '5N62': {'SQ_Base': (0, 0, 0), 'SQ_Yaw': (0, .79, 0),
                     'SQ_Head': (0, 6.28, -.35)}}
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            with self.subTest(level=path.name):
                parts = {k: [] for k in offsets}
                for key, mat, vertices in sections(path):
                    for radar, pieces in offsets.items():
                        if key not in pieces:
                            continue
                        points = vertices[:, :3] + pieces[key]
                        parts[radar].append(points)
                        if key == 'PRV_Head' and mat == 8:
                            open_ends = points
                        if key == 'PRV_Head' and mat == 0:
                            sheet = points
                lo, hi = open_ends[:, 1].min(), open_ends[:, 1].max()
                self.assertAlmostEqual(hi-lo, 10., places=4)
                center = (hi+lo)/2
                self.assertFalse(np.any(np.abs(open_ends[:, 1]-center) < 2.85))
                for x in (-2., 2.):
                    self.assertLess(np.linalg.norm(sheet-[x, center, 2.23], axis=1).min(), .0001)
                for radar, dims, tol in [('PRV', [7.10739, 11.54479, 7.83691], .022),
                                         ('SNR', [5.80969, 7.598309, 5.14730], .00002),
                                         ('5N62', [11.8, 9.47265, 9.0], .00008)]:
                    shell = np.concatenate(parts[radar])
                    self.assertAlmostEqual(shell[:, 1].min(), 0., places=5)
                    np.testing.assert_allclose(np.ptp(shell, axis=0), dims, atol=tol)
                # Just beyond the reflector all boom members sit to one side.
                head = np.concatenate([verts[:, :3] + offsets['PRV']['PRV_Head']
                                       for key, mat, verts in sections(path)
                                       if key == 'PRV_Head' and mat in (1, 2)])
                throat = head[(head[:, 2] > 2.81) & (head[:, 2] < 3.08) &
                              (np.abs(head[:, 1] - center) < 1.9)]
                self.assertGreater(len(throat), 10)
                self.assertGreater(throat[:, 0].min(), 1.55)
                # The two road axles are across the head frontage. The black
                # tyre clusters make this check independent of drawbar length.
                tyres = np.concatenate([v[:, :3] for key, mat, v in sections(path)
                                        if key == 'Neva_Trailer' and mat == 4])
                self.assertGreater(np.ptp(tyres[:, 0]), 2.0 * np.ptp(tyres[:, 2]))
                # The nose of the centre partition and the lower horn
                # extend in front of the short, clipped shelf at every LOD.
                sq_head = np.concatenate([v[:, :3] + offsets['5N62']['SQ_Head']
                                          for k, mat, v in sections(path) if k == 'SQ_Head'])
                blade = sq_head[(np.abs(sq_head[:, 0]) < .11) & (sq_head[:, 1] > 7.65)]
                tray = sq_head[(sq_head[:, 2] > 3.2) & (np.abs(sq_head[:, 0]) > .75)
                               & (sq_head[:, 1] < 6.14)]
                hood = sq_head[(sq_head[:, 0] < -.25) & (sq_head[:, 1] > 6.25)
                               & (sq_head[:, 1] < 6.95)]
                self.assertAlmostEqual(blade[:, 2].max(), 4.44, delta=.02)
                self.assertAlmostEqual(tray[:, 2].max(), 3.98, delta=.025)
                self.assertGreater(hood[:, 2].max(), blade[:, 2].max() + .022)
                # The end cap extends 0.115 m beyond its marked 3.5 m centre.
                cap = np.concatenate(parts['PRV'])
                self.assertAlmostEqual(cap[:, 2].max() - 2.00 - .115, 3.5, places=4)

    def test_artwork_slots(self):
        with Image.open(ASSETS/'rounds.png') as im:
            self.assertEqual(im.size, (2048, 4096))
            for i in range(8):
                x, y = 512*(i%4), 2048*(i//4)
                image = np.array(im.crop((x, y, x+512, y+2048)))
                self.assertGreater(float(image.std()), 5)
                np.testing.assert_array_equal(image[:, 0], image[:, -1])
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            seen = set()
            for key, mat, vertices in sections(path):
                if mat == 10:
                    self.assertIn(key, ('Neva_Body', 'Neva_Booster'))
                if mat != 12:
                    continue
                seen.add(key)
                index = ORDER.index(key)
                x = vertices[:, 6]*2048-(index%4)*512
                y = (1-vertices[:, 7])*4096-(index//4)*2048
                np.testing.assert_allclose([x.min(), y.min(), x.max(), y.max()],
                                           [14, 14, 498, 2034], atol=.005)
                # Same axial position must map to the same texture row.
                z = vertices[:, 2]
                expected = 14+(z.max()-z)/np.ptp(z)*2020
                np.testing.assert_allclose(y, expected, atol=.01)
            self.assertEqual(seen, set(ORDER))

    def test_rack_clearance(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            data = load(path)
            def vertices(key):
                return np.vstack([v for _, v in data[key]]).reshape(-1, 3)
            # Rotation around the vertical axis leaves Y unchanged.
            hull = vertices('ST_Hull')
            moving = np.vstack((vertices('ST_Rack'), vertices('ST_Lid') + [0, 0, 1.26]))
            roof = hull[np.hypot(hull[:, 0], hull[:, 2]+1.338) < 2.0]
            for angle in np.deg2rad(np.arange(-5, 80.01, .5)):
                y = 3.369 + np.cos(angle)*moving[:, 1] + np.sin(angle)*moving[:, 2]
                # The highest two roof details are forward of the swept circle.
                self.assertGreater(y.min(), roof[:, 1].max()+.01)
                self.assertGreater(y.min(), hull[:, 1].max())

    def test_display_orientation(self):
        for path in sorted(ASSETS.glob('shapes*.bin.gz')):
            data = load(path)
            st = np.vstack([v for _, v in data['ST_Round']]).reshape(-1, 3)
            r = np.hypot(st[:, 0], st[:, 1])
            # After the half-turn the four front tips sit aft of their roots.
            tips = st[(r > .12) & (st[:, 2] > 0)]
            self.assertGreater(len(tips), 0)
            self.assertLess(float(tips[:, 2].max()), .75)
            self.assertEqual({tuple(np.sign(pt[:2])) for pt in tips},
                             {(-1, -1), (-1, 1), (1, -1), (1, 1)})
            self.assertTrue(np.all(st[r > .16, 2] < 0))
            self.assertAlmostEqual(r[st[:, 2] < 0].max(), .20, places=3)
            self.assertAlmostEqual(r[st[:, 2] > 0].max(), .132, places=3)
            # Sample the free stretch between the lower panel and the drum.
            antenna = np.vstack([v for _, v in data['Neva_Antenna']])
            part = antenna[(antenna[:, :, 2].min(1) < 1.33) &
                           (antenna[:, :, 2].max(1) > 1.33)]
            self.assertGreater(len(part), 0)
            self.assertLess(float(np.max(abs(part[:, :, 0]))), .12)
            self.assertLess(float(np.min(part[:, :, 0])), -.10)
            self.assertGreater(float(np.max(part[:, :, 0])), .10)

    def test_neva_label_regions(self):
        # The former six black plates are now continuous paint.
        with Image.open(ASSETS/'neva.png') as im:
            self.assertEqual(im.size, (1024, 3072))
            for left in (556, 947):
                for top, bottom in ((1043,1271), (1771,1876), (2472,2603)):
                    area = np.array(im.crop((left, top, left+34, bottom)))
                    self.assertGreater(np.percentile(area, 10), 80)
                    self.assertLess(np.percentile(area, 99.9), 241)


if __name__ == '__main__':
    unittest.main()
