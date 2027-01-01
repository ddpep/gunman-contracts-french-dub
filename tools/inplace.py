"""Apply the French patch by rewriting only the bytes the game has to read differently.

The installer package is built from (original file, patched file), so the patched file has
to be the original one plus a few new ranges: every byte that does not change must stay at
its own offset. Nothing here re-serializes a SerializedFile, for that reason.

Three edits, all byte-stable:

* audio banks are appended to the ``.resource`` (as before) and each AudioClip's
  ``m_Offset`` / ``m_Size`` / ``m_Length`` is rewritten where it already sits;
* the text table is written as a NEW object appended to the ``.assets``, and the object
  table entry of the old one is repointed at it (a table whose French column starts empty
  cannot grow in place);
* the menu and scene-hint patches stay plain in-place byte replacements.

UnityPy is only used to locate fields and to verify the result, never to write a file.
"""
import os
import struct

import UnityPy

ALIGN = 4096  # .resource banks start on a page, as the game expects
OBJECT_ALIGN = 16
LENGTH_GAP = 44  # measured: m_Length sits 44 bytes before the m_Source string, 678/678
HEADER_FILE_SIZE = 24  # version >= 22 header: file_size is a big-endian i64 here
ENTRY = struct.Struct("<qqIi")  # path_id, byte_start (from data_offset), byte_size, type_id
ENTRY_SIZE = ENTRY.size  # 24


class InPlaceError(Exception):
    pass


def _load(path):
    env = UnityPy.load(path)
    sf = next(iter(env.files.values()))
    return env, sf


def _close(env):
    """Release the readers so Windows lets us replace the file."""
    for f in env.files.values():
        stream = getattr(getattr(f, "reader", None), "stream", None)
        if stream is not None:
            stream.close()


def _write_replacing(path, data):
    tmp = path + ".gcfr-new"
    with open(tmp, "wb") as fh:
        fh.write(data)
    os.replace(tmp, path)


def _entry_bytes(sf, obj):
    return ENTRY.pack(obj.path_id, obj.byte_start - sf.header.data_offset,
                      obj.byte_size, obj.type_id)


def _object_table(data, sf):
    """Offset of the object table: the first four entries must be consecutive."""
    order = list(sf.objects.values())
    if len(order) < 4:
        raise InPlaceError("not enough objects to locate the table")
    first = _entry_bytes(sf, order[0])
    at = data.find(first)
    while at >= 0:
        if all(bytes(data[at + i * ENTRY_SIZE:at + (i + 1) * ENTRY_SIZE]) == _entry_bytes(sf, order[i])
               for i in range(1, 4)):
            return at
        at = data.find(first, at + 1)
    raise InPlaceError("object table not found - unexpected game build")


def _source_field(raw, source):
    """Byte offset of m_Offset inside the object: right after the m_Source string."""
    needle = source.encode()
    idx = raw.find(needle)
    if idx < 0 or raw.count(needle) != 1:
        raise InPlaceError(f"m_Source {source!r} found {raw.count(needle)} time(s) in the clip")
    if struct.unpack_from("<i", raw, idx - 4)[0] != len(needle):
        raise InPlaceError("m_Source string is not length-prefixed as expected")
    end = idx + len(needle)
    return end + (4 - end % 4) % 4


def _check_clip(raw, data, offsets):
    """Refuse to write if the bytes we are about to change are not the ones we expect."""
    off, size = struct.unpack_from("<QQ", raw, offsets)
    if (off, size) != (data.m_Resource.m_Offset, data.m_Resource.m_Size):
        raise InPlaceError(f"{data.m_Name}: m_Resource reads back as {off}/{size}")
    if struct.pack("<f", data.m_Length) != raw[offsets - LENGTH_GAP:offsets - LENGTH_GAP + 4]:
        raise InPlaceError(f"{data.m_Name}: m_Length is not {LENGTH_GAP} bytes before m_Source")


def apply_audio(assets_path, resource_path, payloads, lengths=None, log=print):
    """Append payloads to the .resource and repoint the clips in the .assets.

    Returns (clips repointed, bytes appended to the .resource).
    """
    before = os.path.getsize(resource_path)
    blob = bytearray(open(resource_path, "rb").read())
    env, sf = _load(assets_path)
    edits = []
    try:
        for obj in env.objects:
            if obj.type.name != "AudioClip":
                continue
            data = obj.read()
            payload = payloads.get(data.m_Name)
            if payload is None:
                continue
            source = data.m_Resource.m_Source or ""
            if not source:
                raise InPlaceError(f"{data.m_Name}: embedded clip, no .resource to point at")
            raw = obj.get_raw_data()
            offsets = _source_field(raw, source)
            _check_clip(raw, data, offsets)
            if len(blob) % ALIGN:
                blob += b"\x00" * (ALIGN - len(blob) % ALIGN)
            start = len(blob)
            blob += payload
            length = (lengths or {}).get(data.m_Name, data.m_Length)
            edits.append((obj.byte_start + offsets, struct.pack("<QQ", start, len(payload))))
            edits.append((obj.byte_start + offsets - LENGTH_GAP, struct.pack("<f", length)))
    finally:
        _close(env)

    data = bytearray(open(assets_path, "rb").read())
    for at, chunk in edits:
        data[at:at + len(chunk)] = chunk
    _write_replacing(assets_path, data)
    _write_replacing(resource_path, blob)
    log(f"voices: {os.path.basename(assets_path)[:-7]} ({len(edits) // 2})")
    return len(edits) // 2, len(blob) - before


def apply_text(assets_path, script, log=print):
    """Write the text table as a new object appended to the .assets, and repoint its entry.

    Returns (offset of the replaced object, offset of the new one, its size).
    """
    data = bytearray(open(assets_path, "rb").read())
    env, sf = _load(assets_path)
    try:
        if sf.header.version < 22:
            raise InPlaceError(f"SerializedFile version {sf.header.version} is not handled")
        order = list(sf.objects.values())
        target = None
        for obj in order:
            if obj.type.name == "TextAsset" and obj.read().m_Name == "languages":
                target = obj
                break
        if target is None:
            raise InPlaceError("TextAsset 'languages' not found - unexpected game build")

        raw = target.get_raw_data()
        name_len = struct.unpack_from("<i", raw, 0)[0]
        script_off = 4 + name_len + (4 - (4 + name_len) % 4) % 4
        declared = struct.unpack_from("<i", raw, script_off)[0]
        body = raw[script_off + 4:script_off + 4 + declared]
        if body.decode("utf-8") != target.read().m_Script:
            raise InPlaceError("the text table is not plain utf-8 - refusing to rewrite it")

        new = bytearray(raw[:script_off])
        new += struct.pack("<i", len(script)) + script
        while len(new) % 4:
            new += b"\x00"

        start = len(data) + (OBJECT_ALIGN - len(data) % OBJECT_ALIGN) % OBJECT_ALIGN
        data += b"\x00" * (start - len(data))
        data += new

        table = _object_table(data, sf)
        entry = table + order.index(target) * ENTRY_SIZE
        if bytes(data[entry:entry + ENTRY_SIZE]) != _entry_bytes(sf, target):
            raise InPlaceError("object table entry does not read back as expected")
        ENTRY.pack_into(data, entry, target.path_id, start - sf.header.data_offset, len(new),
                        target.type_id)
        struct.pack_into(">q", data, HEADER_FILE_SIZE, len(data))
        old = target.byte_start
    finally:
        _close(env)
    _write_replacing(assets_path, data)
    log(f"table: {len(script)} bytes of text, object at {start} ({len(new)} bytes)")
    return old, start, len(new)
