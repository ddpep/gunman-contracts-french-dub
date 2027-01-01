"""Apply the French texts, menu and voices to a copy of the game, byte for byte in place.

The result is the reference the package is diffed against; it never runs on a player's
machine. Every edit here changes only the bytes the game has to read differently, so the
package stays a small delta of copied ranges plus the new voices and text.
"""
import argparse
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "data")
VO = os.path.join(DATA, "vo")
sys.path.insert(0, os.path.join(DATA, "tools"))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import add_out_of_table_lines  # noqa: E402
import apply_french_patch  # noqa: E402
import apply_scene_hints  # noqa: E402
import apply_text  # noqa: E402
import common  # noqa: E402
import inplace  # noqa: E402
from injector import load_payloads  # noqa: E402

AUDIO_ASSETS = [f"sharedassets{n}" for n in (1, 2, 3, 4, 5, 6)]


def load(name):
    with open(os.path.join(DATA, name), encoding="utf-8") as fh:
        return json.load(fh)


def read_table(path, want):
    """Read the 'languages' text table back, to prove what was written."""
    import UnityPy

    env = UnityPy.load(path)
    try:
        for obj in next(iter(env.files.values())).objects.values():
            if obj.type.name == "TextAsset":
                asset = obj.read()
                if asset.m_Name == "languages":
                    return asset.m_Script == want
    finally:
        common.release(env)
    return False


def texts(data_dir):
    path, env, asset = common.load_table(data_dir)
    lines = asset.m_Script.split(common.EOL)
    out, changed = apply_text.translate_lines(lines, load("fr_strings.json"), False)
    print(f"table: {changed} line(s)")
    out, to_add, updated = add_out_of_table_lines.sync_rows(
        out, load("fr_strings_out_of_table.json"), False)
    print(f"out of table: {len(to_add)} added, {len(updated)} updated")
    script = common.EOL.join(out).encode("utf-8")
    common.release(env)
    if to_add or updated or changed:
        inplace.apply_text(path, script)
        if not read_table(path, script.decode("utf-8")):
            sys.exit("REFUSED: the written table does not read back identical")

    pairs = {k: v for k, v in load("scene_hints.json").items() if not k.startswith("_")}
    for scene in apply_scene_hints.SCENES:
        p = os.path.join(data_dir, scene)
        if not os.path.exists(p):
            continue
        with open(p, "rb") as fh:
            raw = fh.read()
        new_raw, reps = apply_scene_hints.replace_in_bytes(raw, pairs)
        if reps:
            common.write_replacing(p, new_raw)
            print(f"hints: {scene} ({len(reps)})")


def menu(game_dir):
    if apply_french_patch.apply_patch(game_dir) != 0:
        sys.exit("REFUSED: menu signatures not found, unknown game build")


def voices(data_dir):
    manifest = load(os.path.join("vo", "voice_manifest.json"))["entries"]
    lengths = {}
    for e in manifest:
        if e.get("length_s"):
            lengths.setdefault(e["asset"], {})[e["key"]] = float(e["length_s"])
    for base in AUDIO_ASSETS:
        src_a = os.path.join(data_dir, base + ".assets")
        src_r = os.path.join(data_dir, base + ".resource")
        if not (os.path.exists(src_a) and os.path.exists(src_r)):
            continue
        asset = base + ".assets"
        payloads = load_payloads(VO, manifest, by_asset=asset)
        inplace.apply_audio(src_a, src_r, payloads, lengths.get(asset))


def patch(game_dir):
    data_dir = os.path.join(game_dir, "GunmanContracts_Data")
    texts(data_dir)
    menu(game_dir)
    voices(data_dir)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("game", help="copy of the game folder, modified in place")
    patch(p.parse_args().game)


if __name__ == "__main__":
    main()
