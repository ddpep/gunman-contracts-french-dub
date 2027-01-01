"""Build packages/<version> from an untouched copy of the game.

Copies the game to a work folder, applies the French chain there (patch_copy), then diffs
every changed file into an installer package. The original folder is only read.
"""
import argparse
import json
import os
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)

import make_package  # noqa: E402
import patch_copy  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--orig", required=True, help="untouched copy of the game folder (read only)")
    p.add_argument("--work", required=True, help="scratch folder, recreated")
    p.add_argument("--version", required=True, help="X.Y.Z or X.Y.Z-suffix, without the leading v")
    a = p.parse_args()

    out = os.path.join(ROOT, "packages", a.version)
    if os.path.exists(out):
        sys.exit(f"REFUSED: {out} already exists, pick a new version")
    patched = os.path.join(a.work, "patched")
    if os.path.exists(a.work):
        shutil.rmtree(a.work)
    shutil.copytree(a.orig, patched)

    patch_copy.patch(patched)
    files = make_package.changed_files(a.orig, patched)
    print("changed:", ", ".join(files))
    make_package.build([(f, os.path.join(a.orig, f), os.path.join(patched, f)) for f in files],
                       out, "GunmanContracts-FR", a.version)
    with open(os.path.join(out, "package.json"), encoding="utf-8") as fh:
        print(f"{out}: {len(json.load(fh)['files'])} file(s)")


if __name__ == "__main__":
    main()
