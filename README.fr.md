# Doublage français — Gunman Contracts : Stand Alone

Interface, sous-titres et voix en français pour **Gunman Contracts — Stand Alone**.

> English: see [README.md](README.md).

## Compatibilité

| Version | Jeu supporté | Build Steam |
|---|---|---|
| `v0.4.0` | Gunman Contracts — Stand Alone 0.4.0.5 (Contract 4, 30/12/2026) | 27776121 |
| `v0.1.0` – `v0.2.0` | Gunman Contracts — Stand Alone 0.3.1.1 (02/10/2026) | 25666351 |

Chaque version ne fonctionne qu'avec le build de jeu indiqué ci-dessus. Sur une mise à jour plus
récente, l'installateur signale le patch du menu en rouge / UNKNOWN et n'écrit pas au mauvais endroit.

## Installer

Deux installeurs sont publiés à chaque release :

**Recommandé — installeur .NET**
1. Télécharger `GunmanContracts-FR-Installer.exe` et `GunmanContracts-FR-pkg-<version>.zip`.
2. Dézipper le package à côté de l'installeur (un dossier `packages` apparaît).
3. Lancer `GunmanContracts-FR-Installer.exe`, puis cliquer sur **Installer / mettre à jour**.
4. Lancer le jeu, puis choisir **Français** dans les options.

Déjà patché par l'ancien installeur Python ? Vérifier d'abord l'intégrité des fichiers du jeu dans Steam, puis utiliser cet installeur.

**Ancien — archive Python (Nexus)**
1. Dézipper `GunmanContracts-FR.zip`.
2. Double-cliquer sur `INSTALLER.bat`.
3. Lancer le jeu, puis choisir **Français** dans les options.

Aucun mod manager, aucun MelonLoader. Le script prépare son propre environnement Python ; s'il est
absent, il propose de l'installer. Installation manuelle : [INSTALLATION.md](INSTALLATION.md).

## Désinstaller

Vérifier l'intégrité des fichiers du jeu dans Steam (Propriétés → Fichiers installés → Vérifier
l'intégrité). Cela restaure tout ce que l'installeur a modifié.

L'installeur conserve aussi une copie des originaux dans `GunmanContracts_Data/GC-FR-backups` et des
fichiers `*.orig`, utiles pour comparer deux états pendant le développement.

## Fonctionnement

Les textes et le menu sont écrits dans les fichiers d'assets du jeu : la colonne française de la
table de chaînes est remplie, et deux signatures d'octets sont patchées pour que le sélecteur de
langue propose une troisième position. Les voix sont injectées sous forme de payloads FSB5 ajoutés
aux ressources audio. Rien n'est remplacé avant que les originaux aient été copiés.

Une mise à jour du jeu écrase les fichiers patchés. Relancer l'installeur ensuite ; il refuse d'écrire
s'il ne reconnaît pas la version.

## Bon à savoir

- Les voix sont synthétiques (générées par IA), pas enregistrées par des comédiens.
- Le français s'ajoute comme troisième langue ; anglais et allemand continuent de fonctionner.
- Aucun fichier du jeu n'est distribué ici : seulement des données ajoutées et des scripts qui
  modifient des références internes, dans des fichiers que l'utilisateur possède déjà.
