from pathlib import Path
import re
import unittest

SRC = Path(__file__).resolve().parents[1] / "src"


class CatalogTest(unittest.TestCase):
    def test_definitions_and_references(self):
        code = "\n".join(f.read_text() for f in SRC.glob("*.cs") if f.name != "CatalogKeys.cs")
        keys = (SRC / "CatalogKeys.cs").read_text()
        entries = re.findall(r'const string (\w+)=Prefix\+"(\w+)";', keys)
        calls = re.findall(r'\bCopy\(\w+,CatalogKeys\.(\w+),', code)
        self.assertEqual(len(entries), 33)
        self.assertEqual(len(set(calls)), 33)
        self.assertCountEqual([k for k, v in entries if k == v], calls)
        self.assertNotRegex(code, r'(?i)s75pack_|cwsp_')
        self.assertIn("d.name=d.jsonKey=key", code)
        self.assertIn("go.name=d.jsonKey", code)
        self.assertIn("Encyclopedia.Lookup=CatalogKeys.WithLegacyNames(Encyclopedia.Lookup)", code)
        self.assertIn('StableHash(seed+"/"', code)
