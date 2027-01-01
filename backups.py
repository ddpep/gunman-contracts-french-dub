"""Version-keyed backups: a game update must never let the installer restore the previous build.

The original files kept by the installer live in GunmanContracts_Data/GC-FR-backups and in
*.orig files. After a game update those originals belong to the OLD build: restoring them
would put old assets on top of the new game. This module tags them with a fingerprint of
the game build (one file the installer never writes) and archives them aside as soon as the
fingerprint changes, so fresh backups are taken from the new game instead.
"""
import hashlib
import os
import shutil
import time

MARKER = "BUILD.txt"
FINGERPRINT_FILES = ("sharedassets0.assets", "resources.assets.resS")
BACKUP_DIRNAME = "GC-FR-backups"


def fingerprint(data_dir):
    """Short hash of a game file the installer never modifies."""
    for name in FINGERPRINT_FILES:
        path = os.path.join(data_dir, name)
        if not os.path.isfile(path):
            continue
        h = hashlib.sha256()
        with open(path, "rb") as fh:
            for chunk in iter(lambda: fh.read(1 << 20), b""):
                h.update(chunk)
        return h.hexdigest()[:16]
    return "unknown"


def prepare(data_dir, log=print):
    """Archive backups and .orig files that belong to another game build, then tag this one."""
    fp = fingerprint(data_dir)
    bk = os.path.join(data_dir, BACKUP_DIRNAME)
    marker = os.path.join(bk, MARKER)
    previous = ""
    if os.path.isfile(marker):
        previous = open(marker, encoding="utf-8").read().strip()
    rotated = previous != fp

    if rotated and os.path.isdir(bk) and os.listdir(bk):
        stamp = previous or time.strftime("%Y%m%d_%H%M%S")
        archive = os.path.join(data_dir, BACKUP_DIRNAME + "-old-" + stamp)
        if os.path.exists(archive):
            archive += "-" + time.strftime("%H%M%S")
        shutil.move(bk, archive)
        log("  sauvegardes d'une autre version du jeu archivees : %s" % os.path.basename(archive))

    if rotated:
        old = [n for n in os.listdir(data_dir) if ".orig" in n]
        if old:
            archive = os.path.join(data_dir, "GC-FR-orig-old-" + time.strftime("%Y%m%d_%H%M%S"))
            os.makedirs(archive, exist_ok=True)
            for name in old:
                shutil.move(os.path.join(data_dir, name), os.path.join(archive, name))
            log("  originaux d'une autre version archives : %s (%d fichiers)"
                % (os.path.basename(archive), len(old)))
        patch_backup = os.path.join(os.path.dirname(data_dir), "GC-FR-patch-backup.json")
        if os.path.isfile(patch_backup):
            os.remove(patch_backup)

    os.makedirs(bk, exist_ok=True)
    with open(marker, "w", encoding="utf-8") as fh:
        fh.write(fp)
    return fp
