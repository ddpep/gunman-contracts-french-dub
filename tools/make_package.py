"""Build an installer package from original and patched game files.

The patched files come from the Python/UnityPy chain; this tool turns each of them into
a list of ops the .NET installer applies blindly:

  {"from": "game", "offset", "length"}  copy bytes of the player's own file
  {"from": "blob", "offset", "length"}  write new bytes shipped in the package

Anything the original file already holds is expressed as a copy, so the package never ships
original game content: build() refuses when an inserted run of GUARANTEED (23) bytes or
more also occurs in the original file.
"""
import argparse
import hashlib
import json
import os
import sys

import numpy as np

FORMAT = 2
MIN_MATCH = 16
MAX_CANDIDATES = 4
SCAN_CHUNK = 1 << 23
HASH_P = np.uint64(0x100000001B3)
FILTER_BITS = 26
SAMPLE = 8
GUARANTEED = MIN_MATCH + SAMPLE - 1
SHIFT = np.uint64(64 - FILTER_BITS)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def runs(mask):
    """[start, end) runs of True."""
    idx = np.flatnonzero(np.diff(np.concatenate(([0], mask.view(np.int8), [0]))))
    return [(int(s), int(e)) for s, e in zip(idx[::2], idx[1::2])]


def _best_cut(a8, b8, cut, d, n):
    """k minimising mismatches of the coarse alignment, streamed in chunks.

    f(k) = sum_{i<k} [a[i]!=b[i]] + sum_{i>=k+cut} [a[i]!=b[i+d]] and
    f(k+1) - f(k) = [a[k]!=b[k]] - [a[k+cut]!=b[k+cut+d]]. The first version kept
    two full-length int64 arrays: 6 GiB each on the 810 MB resources.assets of the
    2026-12 update, MemoryError. Walking the deltas in int32 chunks is O(1) memory.
    """
    la, lb = len(a8), len(b8)
    f = int(np.count_nonzero(a8[cut:] != b8[cut + d:]))
    best_f, best_k = f, 0
    step = 1 << 22
    for start in range(0, n + 1, step):
        end = min(n + 1, start + step)          # f indices k in [start, end)
        k = np.arange(start, end, dtype=np.int64)
        delta = np.zeros(len(k), np.int32)
        sel = k < n
        if sel.any():
            ks = k[sel]
            diff1 = (a8[ks] != b8[ks]).astype(np.int32)
            valid = (ks + cut < la) & (ks + cut + d < lb)
            diff2 = np.zeros(len(ks), np.int32)
            if valid.any():
                kv = ks[valid]
                diff2[valid] = (a8[kv + cut] != b8[kv + cut + d]).astype(np.int32)
            delta[sel] = diff1 - diff2
        cs = np.cumsum(delta, dtype=np.int32)
        vals = np.empty(len(k), np.int32)
        vals[0] = f
        if len(k) > 1:
            vals[1:] = f + cs[:-1]
        j = int(np.argmin(vals))
        if int(vals[j]) < best_f:
            best_f, best_k = int(vals[j]), int(k[j])
        f = f + int(cs[-1])
    return best_k


def diff_ops(a, b):
    """Coarse (offset, length, new_bytes) in a's coordinates, with at most one size change.

    a[:k] is compared to b[:k] in place, a[k+cut:] to b[k+cut+d:] (d = size shift,
    cut = bytes removed); k minimises the number of differing bytes. The new bytes may
    still contain original content moved around; delta() turns those into copies.
    """
    a8, b8 = np.frombuffer(a, np.uint8), np.frombuffer(b, np.uint8)
    d, cut = len(b) - len(a), max(0, len(a) - len(b))
    if d == 0:
        return [(s, e - s, b[s:e]) for s, e in runs(a8 != b8)]
    n = min(len(a), len(b))
    k = _best_cut(a8, b8, cut, d, n)
    ops = [(s, e - s, b[s:e]) for s, e in runs(a8[:k] != b8[:k])]
    ops.append((k, cut, b[k:k + cut + d]))
    j = k + cut
    ops += [(x + j, y - x, b[x + j + d:y + j + d]) for x, y in runs(a8[j:] != b8[j + d:])]
    return ops


def apply_ops(a, ops):
    out, pos = bytearray(), 0
    for off, length, data in ops:
        out += a[pos:off] + data
        pos = off + length
    return bytes(out + a[pos:])


def window_hashes(x):
    """Hash of every MIN_MATCH-byte window of x (uint64, wrapping)."""
    v = np.frombuffer(x, np.uint8).astype(np.uint64)
    n = len(v) - MIN_MATCH + 1
    if n <= 0:
        return np.zeros(0, np.uint64)
    h = np.zeros(n, np.uint64)
    with np.errstate(over="ignore"):
        for k in range(MIN_MATCH):
            h = h * HASH_P + v[k:k + n]
    return h


def find_in(a, wanted):
    """{hash: [positions in a]} for the window hashes of a that are in wanted."""
    found = {}
    wanted = np.unique(wanted)
    if not len(wanted):
        return found
    seen = np.zeros(1 << FILTER_BITS, bool)
    seen[(wanted >> SHIFT).astype(np.int64)] = True
    for start in range(0, max(len(a) - MIN_MATCH + 1, 0), SCAN_CHUNK):
        h = window_hashes(a[start:start + SCAN_CHUNK + MIN_MATCH - 1])
        cand = np.flatnonzero(seen[(h >> SHIFT).astype(np.int64)])
        at = np.minimum(np.searchsorted(wanted, h[cand]), len(wanted) - 1)
        for i in cand[wanted[at] == h[cand]]:
            lst = found.setdefault(int(h[i]), [])
            if len(lst) < MAX_CANDIDATES:
                lst.append(start + int(i))
    return found


def refine(a, data, index):
    """Split new bytes into copies of a and literal inserts, longest match first."""
    out, hs, lit, j, n = [], window_hashes(data), 0, 0, len(data)
    keys = np.fromiter(index.keys(), np.uint64, len(index))
    hits = np.flatnonzero(np.isin(hs, keys)) if len(keys) else np.zeros(0, np.int64)
    while True:
        k = np.searchsorted(hits, j)
        if k == len(hits):
            break
        j = int(hits[k])
        best_p, best_len = -1, 0
        for p in index.get(int(hs[j]), ()):
            if a[p:p + MIN_MATCH] != data[j:j + MIN_MATCH]:
                continue
            ln = MIN_MATCH
            while j + ln < n and p + ln < len(a) and a[p + ln] == data[j + ln]:
                ln += 1
            if ln > best_len:
                best_p, best_len = p, ln
        if best_len == 0:
            j += 1
            continue
        while j > lit and best_p > 0 and a[best_p - 1] == data[j - 1]:
            j, best_p, best_len = j - 1, best_p - 1, best_len + 1
        if j > lit:
            out.append(("insert", data[lit:j]))
        out.append(("copy", best_p, best_len))
        j += best_len
        lit = j
    if lit < n:
        out.append(("insert", data[lit:]))
    return out


def delta(a, b):
    """Ops rebuilding b: ("copy", offset_in_a, length) or ("insert", bytes)."""
    coarse, seq, pos = diff_ops(a, b), [], 0
    for off, length, data in coarse:
        if off > pos:
            seq.append(("copy", pos, off - pos))
        if data:
            seq.append(("insert", data))
        pos = off + length
    if pos < len(a):
        seq.append(("copy", pos, len(a) - pos))

    inserts = [op[1] for op in seq if op[0] == "insert" and len(op[1]) >= MIN_MATCH]
    index = find_in(a, np.concatenate([window_hashes(d)[::SAMPLE] for d in inserts])) if inserts else {}
    out = _merge(op for op in seq
                 for op in (refine(a, op[1], index) if op[0] == "insert" else [op]))
    return _strip_shared(a, out)


def _merge(ops):
    """Join adjacent ops of the same kind (a copy that continues the previous one)."""
    out = []
    for op in ops:
        prev = out[-1] if out else None
        if op[0] == "copy" and prev and prev[0] == "copy" and prev[1] + prev[2] == op[1]:
            out[-1] = ("copy", prev[1], prev[2] + op[2])
        elif op[0] == "insert" and prev and prev[0] == "insert":
            out[-1] = ("insert", prev[1] + op[1])
        else:
            out.append(op)
    return out


def _strip_shared(a, ops):
    """Second pass over what is left inserted.

    The first pass indexes `a` every SAMPLE bytes, so a short run that is identical in both
    files can survive as "new" bytes: a container header (FSB5, a table's first line) is
    the usual case. Those bytes are not new content, they are copies the index missed, so
    look them up at every offset before shipping them.
    """
    pending = [op[1] for op in ops if op[0] == "insert" and len(op[1]) >= MIN_MATCH]
    if not pending:
        return ops
    index = find_in(a, np.concatenate([window_hashes(d) for d in pending]))
    if not index:
        return ops
    out = []
    for op in ops:
        if op[0] != "insert" or len(op[1]) < MIN_MATCH:
            out.append(op)
            continue
        out.extend(refine(a, op[1], index))
    return _merge(out)


def apply_delta(a, ops):
    return b"".join(a[op[1]:op[1] + op[2]] if op[0] == "copy" else op[1] for op in ops)


def shipped_bytes(a, b):
    return b"".join(op[1] for op in delta(a, b) if op[0] == "insert")


def leaked(a, chunks):
    """Lower bound of the chunk bytes that also occur in a; non-zero for any shared run of
    GUARANTEED bytes or more (windows are sampled every SAMPLE bytes)."""
    chunks = [c for c in chunks if len(c) >= MIN_MATCH]
    if not chunks:
        return 0
    found = find_in(a, np.concatenate([window_hashes(c)[::SAMPLE] for c in chunks]))
    total = 0
    for c in chunks:
        covered = np.zeros(len(c), bool)
        hs = window_hashes(c)[::SAMPLE]
        keys = np.fromiter(found.keys(), np.uint64, len(found))
        for j in np.flatnonzero(np.isin(hs, keys)):
            h, j = int(hs[j]), int(j) * SAMPLE
            if any(a[p:p + MIN_MATCH] == c[j:j + MIN_MATCH] for p in found.get(h, ())):
                covered[j:j + MIN_MATCH] = True
        total += int(covered.sum())
    return total


def changed_files(orig, patched):
    """Files present in both trees whose content differs; files only in patched are backups."""
    out = []
    for dirpath, _, names in os.walk(orig):
        for n in names:
            rel = os.path.relpath(os.path.join(dirpath, n), orig).replace(os.sep, "/")
            a, b = os.path.join(orig, rel), os.path.join(patched, rel)
            if not os.path.exists(b):
                sys.exit(f"REFUSED: {rel} vanished from the patched tree")
            if os.path.getsize(a) != os.path.getsize(b) or file_sha(a) != file_sha(b):
                out.append(rel)
    return sorted(out)


def file_sha(path):
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def build(pairs, out_dir, name, version):
    os.makedirs(os.path.join(out_dir, "blobs"), exist_ok=True)
    files = []
    for rel, orig_path, patched_path in pairs:
        with open(orig_path, "rb") as fh:
            a = fh.read()
        with open(patched_path, "rb") as fh:
            b = fh.read()
        ops = delta(a, b)
        if apply_delta(a, ops) != b:
            sys.exit(f"REFUSED: ops for {rel} do not rebuild the patched file")
        inserts = [op[1] for op in ops if op[0] == "insert"]
        leak = leaked(a, inserts)
        if leak:
            sys.exit(f"REFUSED: {rel}: {leak} inserted bytes also occur in the original file")
        blob, entries = b"".join(inserts), []
        pos = 0
        for op in ops:
            if op[0] == "copy":
                entries.append({"from": "game", "offset": op[1], "length": op[2]})
            else:
                entries.append({"from": "blob", "offset": pos, "length": len(op[1])})
                pos += len(op[1])
        entry = {"path": rel, "size_in": len(a), "sha256_in": sha(a),
                 "size_out": len(b), "sha256_out": sha(b),
                 "blob": "", "blob_size": len(blob), "blob_sha256": sha(blob), "ops": entries}
        if blob:
            entry["blob"] = "blobs/" + sha(blob) + ".bin"
            with open(os.path.join(out_dir, entry["blob"]), "wb") as fh:
                fh.write(blob)
        files.append(entry)
        print(f"{rel}: {len(a)} -> {len(b)} bytes, {len(ops)} op(s), {len(blob)} new bytes shipped, "
              f"no run of {GUARANTEED}+ bytes taken from the original file")
    with open(os.path.join(out_dir, "package.json"), "w", encoding="utf-8") as fh:
        json.dump({"format": FORMAT, "name": name, "version": version, "files": files}, fh, indent=1)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--orig", required=True, help="original game folder")
    p.add_argument("--patched", required=True, help="game folder after the Python install")
    p.add_argument("--file", action="append", help="path relative to the game folder; default: every file that differs")
    p.add_argument("--out", required=True)
    p.add_argument("--name", default="GunmanContracts-FR")
    p.add_argument("--version", required=True)
    a = p.parse_args()
    files = a.file or changed_files(a.orig, a.patched)
    pairs = [(f, os.path.join(a.orig, f), os.path.join(a.patched, f)) for f in files]
    build(pairs, a.out, a.name, a.version)


if __name__ == "__main__":
    main()
