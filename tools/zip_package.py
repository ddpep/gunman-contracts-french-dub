"""Zip packages/<version> for a release after checking it is complete and consistent."""
import argparse
import hashlib
import json
import os
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def check(pkg_dir, version):
    with open(os.path.join(pkg_dir, "package.json"), encoding="utf-8") as fh:
        pkg = json.load(fh)
    errors = []
    if pkg.get("version") != version:
        errors.append(f"package.json says {pkg.get('version')}, release is {version}")
    used = set()
    for f in pkg["files"]:
        if not f["blob"]:
            continue
        used.add(f["blob"])
        path = os.path.join(pkg_dir, f["blob"])
        if not os.path.isfile(path):
            errors.append(f"missing blob {f['blob']}")
            continue
        with open(path, "rb") as fh:
            data = fh.read()
        if len(data) != f["blob_size"] or hashlib.sha256(data).hexdigest() != f["blob_sha256"]:
            errors.append(f"blob {f['blob']} does not match package.json")
    on_disk = {os.path.relpath(os.path.join(d, n), pkg_dir).replace(os.sep, "/")
               for d, _, names in os.walk(pkg_dir) for n in names} - {"package.json"}
    errors += [f"unreferenced file {x}" for x in sorted(on_disk - used)]
    return errors


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("version", help="X.Y.Z or X.Y.Z-suffix, without the leading v")
    p.add_argument("--out", required=True)
    a = p.parse_args()
    pkg_dir = os.path.join(ROOT, "packages", a.version)
    if not os.path.isfile(os.path.join(pkg_dir, "package.json")):
        sys.exit(f"REFUSED: no package at packages/{a.version}: push it from the PC first")
    errors = check(pkg_dir, a.version)
    if errors:
        sys.exit("REFUSED:\n  " + "\n  ".join(errors))
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    with zipfile.ZipFile(a.out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for d, _, names in os.walk(pkg_dir):
            for n in sorted(names):
                full = os.path.join(d, n)
                z.write(full, "packages/" + os.path.relpath(full, os.path.join(ROOT, "packages")).replace(os.sep, "/"))
    with zipfile.ZipFile(a.out) as z:
        if z.testzip() is not None:
            sys.exit("REFUSED: zip does not read back")
        print(f"{a.out}: {len(z.namelist())} entries, {os.path.getsize(a.out) / 1048576:.1f} MB")


if __name__ == "__main__":
    main()
