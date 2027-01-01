# Gunman Contracts — French dub

French interface, subtitles and voices for **Gunman Contracts — Stand Alone**.

> Joueurs francophones : voir [README.fr.md](README.fr.md).

## Compatibility

| Release | Supported game | Steam build |
|---|---|---|
| `v0.4.0` | Gunman Contracts — Stand Alone 0.4.0.5 (Contract 4, 2026-12-30) | 27776121 |
| `v0.1.0` – `v0.2.0` | Gunman Contracts — Stand Alone 0.3.1.1 (2026-10-02) | 25666351 |

Each release works only with the game build listed above. On a newer game update the installer
reports the menu patch as a red row / UNKNOWN and does not write in the wrong place.

## Install

Two installers are published in each release:

**Recommended — .NET installer**
1. Download `GunmanContracts-FR-Installer.exe` and `GunmanContracts-FR-pkg-<version>.zip`.
2. Unzip the package next to the installer (a `packages` folder appears).
3. Run `GunmanContracts-FR-Installer.exe`, click **Installer / mettre à jour**.
4. Launch the game and pick **Français** in the options.

Already patched by the legacy Python installer? Run "Verify integrity of game files" in Steam first, then use this installer.

**Legacy — Python archive (Nexus)**
1. Unzip `GunmanContracts-FR.zip`.
2. Double-click `INSTALLER.bat`.
3. Launch the game and pick **Français** in the options.

No mod manager, no MelonLoader. The script prepares its own Python environment; if Python is missing it
offers to install it. Manual instructions: [INSTALLATION.md](INSTALLATION.md).

## Undo

Verify the game's files in Steam (Properties → Installed files → Verify integrity). That restores
everything the installer modified.

The installer also keeps a copy of the originals in `GunmanContracts_Data/GC-FR-backups` and `*.orig`
files, which is useful when comparing states during development.

## How it works

Texts and menu are written into the game's asset files: the French column of the string table is
filled, and two byte signatures are patched so the language selector offers a third position. Voices
are injected as prebuilt FSB5 payloads appended to the audio resources. Nothing is replaced on disk
before the originals have been copied.

A game update overwrites the patched files. Run the installer again afterwards; it refuses to write
if it does not recognise the version.

## Notes

- The voices are synthetic (AI-generated), not recorded by actors.
- French adds a third language; English and German keep working.
- No game content is distributed here: only added data and scripts that repoint references inside
  files the user already owns.
