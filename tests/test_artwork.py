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
