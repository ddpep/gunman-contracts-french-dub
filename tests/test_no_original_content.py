import os
import random
import struct
import sys
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "tools"))
import make_package  # noqa: E402

WORDS = ("the", "gun", "contract", "target", "money", "police", "night", "door", "boss", "run",
         "der", "die", "das", "Waffe", "Vertrag", "Ziel", "Geld", "Polizei", "Nacht", "Tür")


def sentence(rng, n):
    return " ".join(rng.choice(WORDS) for _ in range(n))


def table_asset(rng, rows=800):
    """Unity-like file: header, a length-prefixed key|EN|DE|FR table, trailing objects."""
    en_de, lines_a, lines_b = [], [], []
    for i in range(rows):
        en, de = f"{sentence(rng, 6)} {i}", f"{sentence(rng, 7)} {i}"
        en_de += [en, de]
        lines_a.append(f"KEY_{i:04d}|{en}|{de}|")
        lines_b.append(f"KEY_{i:04d}|{en}|{de}|{'fr ' + sentence(rng, 5) if i % 3 else ''}")
    head, tail = rng.randbytes(4096), rng.randbytes(60_000)

    def build(lines):
        text = "\r\n".join(lines).encode("utf-8")
        body = struct.pack("<I", len(text)) + text + bytes(-len(text) % 4)
        return struct.pack("<II", 8 + len(body) + len(tail), 0) + head + body + tail

    return build(lines_a), build(lines_b), en_de


class NoOriginalContent(unittest.TestCase):
    def test_package_ships_no_english_or_german_text(self):
        rng = random.Random(7)
        a, b, originals = table_asset(rng)
        shipped = make_package.shipped_bytes(a, b)
        leaked = [s for s in originals if s.encode() in shipped]
        self.assertEqual(leaked, [], f"{len(leaked)}/{len(originals)} original strings shipped")

    def test_leak_guard_counts_original_runs(self):
        a = bytes(range(256)) * 4
        self.assertEqual(make_package.leaked(a, [a[100:140]]), 40)
        self.assertEqual(make_package.leaked(a, [b"\xff\xfe" * 20]), 0)

    def test_build_refuses_a_package_that_would_ship_original_bytes(self):
        import tempfile
        from unittest import mock
        rng = random.Random(3)
        a, b, _ = table_asset(rng, rows=50)
        with tempfile.TemporaryDirectory() as d:
            pa, pb = os.path.join(d, "a"), os.path.join(d, "b")
            open(pa, "wb").write(a)
            open(pb, "wb").write(b)
            leaky = [("insert", b)]
            with mock.patch.object(make_package, "delta", return_value=leaky), \
                    self.assertRaises(SystemExit) as cm:
                make_package.build([("x.assets", pa, pb)], os.path.join(d, "pkg"), "n", "1")
            self.assertIn("occur in the original file", str(cm.exception))
            make_package.build([("x.assets", pa, pb)], os.path.join(d, "pkg"), "n", "1")


if __name__ == "__main__":
    unittest.main()
