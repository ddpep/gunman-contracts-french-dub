#!/bin/sh
# End to end: Python builds a package from original/patched files, the .NET CLI applies it.
set -eu
cd "$(dirname "$0")/.."
W=$(mktemp -d)
trap 'rm -rf "$W"' EXIT
python3 - "$W" <<'PY'
import os, random, sys
sys.path.insert(0, "tests")
from test_make_package import game_like, patch_like
w = sys.argv[1]
rng = random.Random(42)
for d in ("orig", "patched"):
    os.makedirs(os.path.join(w, d))
a = game_like(rng, 2_000_000)
r = game_like(rng, 100_000)
for name, data in (("resources.assets", a), ("resources.resource", r)):
    open(os.path.join(w, "orig", name), "wb").write(data)
open(os.path.join(w, "patched", "resources.assets"), "wb").write(patch_like(rng, a, 4321))
open(os.path.join(w, "patched", "resources.resource"), "wb").write(
    r + bytes(4096 - len(r) % 4096) + rng.randbytes(300_000))
PY
python3 tools/make_package.py --orig "$W/orig" --patched "$W/patched" \
    --file resources.assets --file resources.resource --out "$W/pkg" --version 0.0.1
cp -R "$W/orig" "$W/game"
dotnet run --project installer/GcFr.Cli -- apply "$W/game" "$W/pkg"
for f in resources.assets resources.resource; do
    cmp "$W/game/$f" "$W/patched/$f" && echo "identical: $f"
done
dotnet run --project installer/GcFr.Cli -- restore "$W/game" "$W/pkg"
for f in resources.assets resources.resource; do
    cmp "$W/game/$f" "$W/orig/$f" && echo "restored: $f"
done
