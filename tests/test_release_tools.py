import os
import shutil
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "tools"))
import make_package  # noqa: E402
import zip_package  # noqa: E402


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as fh:
        fh.write(data)


class ChangedFiles(unittest.TestCase):
    def setUp(self):
        self.w = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.w)
        for tree in ("orig", "patched"):
            write(os.path.join(self.w, tree, "Data", "same.assets"), b"x" * 100)
            write(os.path.join(self.w, tree, "GameAssembly.dll"), b"\x75" * 50)
        write(os.path.join(self.w, "orig", "Data", "edited.assets"), b"a" * 100)
        write(os.path.join(self.w, "patched", "Data", "edited.assets"), b"a" * 99 + b"b")
        write(os.path.join(self.w, "patched", "Data", "edited.assets.orig"), b"a" * 100)

    def test_same_size_edit_found_backups_ignored(self):
        got = make_package.changed_files(os.path.join(self.w, "orig"), os.path.join(self.w, "patched"))
        self.assertEqual(got, ["Data/edited.assets"])

    def test_vanished_file_refused(self):
        os.remove(os.path.join(self.w, "patched", "GameAssembly.dll"))
        with self.assertRaises(SystemExit):
            make_package.changed_files(os.path.join(self.w, "orig"), os.path.join(self.w, "patched"))


class ZipCheck(unittest.TestCase):
    def setUp(self):
        self.w = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.w)
        write(os.path.join(self.w, "orig", "f.bin"), bytes(range(256)) * 40)
        write(os.path.join(self.w, "patched", "f.bin"), bytes(range(256)) * 20 + b"FR" + bytes(range(256)) * 20)
        self.pkg = os.path.join(self.w, "pkg")
        make_package.build([("f.bin", os.path.join(self.w, "orig", "f.bin"),
                             os.path.join(self.w, "patched", "f.bin"))], self.pkg, "T", "0.3.0-dev")
        self.blob = os.path.join(self.pkg, "blobs", os.listdir(os.path.join(self.pkg, "blobs"))[0])

    def test_built_package_passes(self):
        self.assertEqual(zip_package.check(self.pkg, "0.3.0-dev"), [])

    def test_version_mismatch(self):
        self.assertTrue(any("0.3.0" in e for e in zip_package.check(self.pkg, "0.3.0")))

    def test_corrupt_blob(self):
        write(self.blob, b"tampered")
        self.assertTrue(any("does not match" in e for e in zip_package.check(self.pkg, "0.3.0-dev")))

    def test_missing_blob(self):
        os.remove(self.blob)
        self.assertTrue(any("missing" in e for e in zip_package.check(self.pkg, "0.3.0-dev")))

    def test_stray_file(self):
        write(os.path.join(self.pkg, "blobs", "stray.bin"), b"x")
        self.assertTrue(any("unreferenced" in e for e in zip_package.check(self.pkg, "0.3.0-dev")))


if __name__ == "__main__":
    unittest.main()
