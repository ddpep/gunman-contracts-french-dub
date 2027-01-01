import os
import random
import sys
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "tools"))
from make_package import apply_ops, diff_ops  # noqa: E402


def game_like(rng, size=200_000):
    return bytes(rng.getrandbits(8) for _ in range(size))


def patch_like(rng, a, grow):
    """Header and table edits, one resized text region, scattered field edits."""
    b = bytearray(a)
    b[8:12] = rng.randbytes(4)                      # file size field
    for off in range(64, 64 + 40 * 12, 12):          # object table offsets
        b[off:off + 4] = rng.randbytes(4)
    t = 50_000
    b[t:t + 3000] = rng.randbytes(3000 + grow)       # TextAsset rewritten
    for off in rng.sample(range(t + 5000, len(b) - 8), 30):
        b[off:off + 8] = rng.randbytes(8)            # AudioClip m_Offset/m_Size
    return bytes(b)


class DiffOps(unittest.TestCase):
    def check(self, a, b):
        ops = diff_ops(a, b)
        self.assertEqual(apply_ops(a, ops), b)
        offs = [o for o, _, _ in ops]
        self.assertEqual(offs, sorted(offs))
        return ops

    def test_grow_shrink_same_size(self):
        for seed, grow in ((1, 777), (2, -1234), (3, 0), (4, 1)):
            rng = random.Random(seed)
            a = game_like(rng)
            b = patch_like(rng, a, grow)
            ops = self.check(a, b)
            shipped = sum(len(d) for _, _, d in ops)
            self.assertLess(shipped, 3000 + max(grow, 0) + 1000, (seed, grow, shipped))

    def test_append_only(self):
        rng = random.Random(5)
        a = game_like(rng, 10_000)
        b = a + bytes(4096 - len(a) % 4096) + rng.randbytes(9000)
        ops = self.check(a, b)
        self.assertEqual([(o, l) for o, l, _ in ops], [(len(a), 0)])

    def test_identical(self):
        a = game_like(random.Random(6), 1000)
        self.assertEqual(diff_ops(a, a), [])


if __name__ == "__main__":
    unittest.main()
