"""Measure the shipped Unity meshes at all three LODs, without launching Unity."""
import gzip
import math
from pathlib import Path
import struct
import unittest

ASSETS = Path(__file__).resolve().parents[1] / "assets"
GROUPS = {"RoundBody", "RoundBooster", "G_Body", "G_Pod", "PS_Round", "PT_Round", "HK_Round",
          "Neva_Booster", "Neva_Body", "ST_Round", "ST_Hull", "ST_Cabin", "ST_Rack", "ST_Lid"}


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
    def test_strela_rest_pose(self):
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            with self.subTest(asset=path.name):
                parts = read_rounds(path)
                pose = [("ST_Hull", 0, 0, 0), ("ST_Cabin", 0, 1.952, -1.338),
                        ("ST_Rack", 0, 3.369, -1.338)]
                pose.extend(("ST_Lid", x, 3.369, 1.26 - 1.338)
                            for x in (-1.059, -.617, .617, 1.059))
                world = [(x + dx, y + dy, z + dz) for key, dx, dy, dz in pose
                         for x, y, z in parts[key]]
                for axis, extent in zip(zip(*world), (2.85, 3.9, 6.9)):
                    self.assertAlmostEqual(max(axis) - min(axis), extent, places=4)
                self.assertAlmostEqual(min(y for x, y, z in world), 0, places=5)
                lids = [x for x, _, _ in parts["ST_Lid"]]
                self.assertLess(max(lids) - min(lids), 1.059 - .617)

    def test_dimensions(self):
        for path in sorted(ASSETS.glob("shapes*.bin.gz")):
            with self.subTest(asset=path.name):
                parts = read_rounds(path)
                self.assertEqual(set(parts), GROUPS)
                for groups, length in [
                    (("RoundBody", "RoundBooster"), 11.2),
                    (("G_Body", "G_Pod"), 10.8),
                    (("Neva_Body", "Neva_Booster"), 6.1),
                    (("PS_Round",), 7.2),
                    (("HK_Round",), 5.05),
                    (("PT_Round",), 5.8),
                    (("ST_Round",), 2.2),
                ]:
                    z = [v[2] for group in groups for v in parts[group]]
                    self.assertAlmostEqual(max(z) - min(z), length, places=4)
                for group, radius in [
                    ("RoundBooster", 1.25 * 11.2 / 10.52),
                    ("RoundBody", 1.01 * 11.2 / 10.52),
                    ("G_Body", .967 * .43 / .375),
                    ("HK_Round", 1.21 / 2),
                    ("PT_Round", .92 / 2),
                    ("ST_Round", .40 / 2),
                    ("Neva_Body", 1.25 / 2),
                    ("Neva_Booster", 1.68 / 2),
                ]:
                    for fin in range(4):
                        angle = math.pi / 4 + fin * math.pi / 2
                        reach = max(x * math.cos(angle) + y * math.sin(angle)
                                    for x, y, _ in parts[group])
                        self.assertAlmostEqual(reach, radius, places=4)
                for group, z0, diameter in [("Neva_Booster", -2.65, .55), ("Neva_Body", -.98, .38),
                                           ("ST_Round", -.922, .12)]:
                    ring = {(round(x, 5), round(y, 5)) for x, y, z in parts[group]
                            if abs(z - z0) < .0001 and abs(math.hypot(x, y) * 2 - diameter) < .0001}
                    expected = 12 if ".lod2" in path.name else 28 if ".lod1" in path.name else 72
                    self.assertEqual(len(ring), expected)
                # Compare the complete projected silhouettes of adjacent cells in the loaded artwork.
                xs = [x for group in ("Neva_Body", "Neva_Booster") for x, _, _ in parts[group]]
                self.assertGreater(1.38 - (max(xs) - min(xs)), .17)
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
