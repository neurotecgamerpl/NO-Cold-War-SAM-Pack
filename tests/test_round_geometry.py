"""Measure the shipped Unity meshes at all three LODs, without launching Unity."""
import gzip
import math
from pathlib import Path
import struct
import unittest

ASSETS = Path(__file__).resolve().parents[1] / "assets"
GROUPS = {"RoundBody", "RoundBooster", "G_Body", "G_Pod", "PS_Round", "PT_Round", "HK_Round"}


def read_rounds(path):
    result = {}
    with gzip.open(path, "rb") as stream:
        assert stream.read(4) == b"S75M"
        version, count = struct.unpack("<ii", stream.read(8))
        assert version == 2
        for _ in range(count):
            name = stream.read(stream.read(1)[0]).decode()
            sections, = struct.unpack("<i", stream.read(4))
            for _ in range(sections):
                _, vertices, indices = struct.unpack("<iii", stream.read(12))
                records = stream.read(vertices * 32)
                if name in GROUPS:
                    result.setdefault(name, []).extend(struct.iter_unpack("<fff20x", records))
                stream.read(indices * 4)
    return result


class RoundGeometryTest(unittest.TestCase):
    def test_dimensions(self):
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            with self.subTest(asset=path.name):
                parts = read_rounds(path)
                self.assertEqual(set(parts), GROUPS)
                for groups, length in [
                    (("RoundBody", "RoundBooster"), 11.2),
                    (("G_Body", "G_Pod"), 10.8),
                    (("PS_Round",), 7.2),
                    (("HK_Round",), 5.05),
                    (("PT_Round",), 5.8),
                ]:
                    z = [v[2] for group in groups for v in parts[group]]
                    self.assertAlmostEqual(max(z) - min(z), length, places=4)
                for group, radius in [
                    ("RoundBooster", 1.25 * 11.2 / 10.52),
                    ("RoundBody", 1.01 * 11.2 / 10.52),
                    ("G_Body", .967 * .43 / .375),
                    ("HK_Round", 1.21 / 2),
                    ("PT_Round", .92 / 2),
                ]:
                    for fin in range(4):
                        angle = math.pi / 4 + fin * math.pi / 2
                        reach = max(x * math.cos(angle) + y * math.sin(angle)
                                    for x, y, _ in parts[group])
                        self.assertAlmostEqual(reach, radius, places=4)
                for group, center, back, cover in [
                    ("PS_Round", 2.414, -1.23, 6.19),
                    ("PT_Round", .704, -2.325, 3.6675),
                ]:
                    for x, y, z in parts[group]:
                        self.assertLess(back, center + z)
                        self.assertGreater(cover, center + z)
                        if group == "PS_Round":
                            self.assertLess(math.hypot(x, y), .49 * math.cos(math.pi / 12))
                        else:
                            self.assertLess(abs(x), .45)
                            self.assertLess(abs(y), .398)
        self.assertEqual(len(list(ASSETS.glob("shapes*.bin.gz"))), 3)


if __name__ == "__main__":
    unittest.main()
