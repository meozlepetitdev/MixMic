# MixMic

MixMic mélange la musique d’une application et votre voix dans le micro utilisé par VRChat. Il fonctionne sur Windows et dans SteamVR.

![Lecteur MixMic sur Windows](docs/screenshots/fr/ecran0.png)

## Le cadran VR

![Montre MixMic](docs/screenshots/fr/poignet.png)

Le cadran vertical affiche l’heure locale, le morceau, l’artiste, la progression et les paroles. Il donne accès aux commandes du lecteur, au micro et à l’envoi de musique. Dans **Paroles › Lecteur au poignet**, choisissez **Gauche** ou **Droite**, puis tournez le poignet vers vous. Touchez les commandes avec l’autre contrôleur.

- **Batteries VR** affiche le niveau du casque, des manettes et des trackers quand SteamVR le fournit. La montre signale aussi la charge et la batterie faible.
- **Recalage** s’ouvre avec l’icône en haut à droite du cadran. Choisissez un axe, réglez la position, les angles ou la taille, puis enregistrez pour ce poignet. Les mêmes réglages sont accessibles dans **Paramètres › Apparence › Placement au poignet**.
- **Apparence** propose quatre palettes et une couleur personnalisée qui s’applique au bureau et à la montre. L’option **Réduire les animations** coupe les transitions.

[Voir les batteries](docs/screenshots/fr/poignet-batteries.png) · [Voir le recalage](docs/screenshots/fr/poignet-recalage.png) · [Voir les couleurs](docs/screenshots/fr/apparence.png)

Les paroles viennent de [LRCLIB](https://lrclib.net/docs). MixMic met en évidence la ligne active ou le mot chanté lorsque le fichier contient les temps de chaque mot. Sans minutage, l’onglet **Paroles** affiche le texte à faire défiler manuellement. La recherche est facultative et transmet à LRCLIB le titre, l’artiste, l’album et la durée du morceau.

## Installation

1. Décompressez l’[archive Windows](https://github.com/meozlepetitdev/MixMic/releases) dans un dossier permanent et lancez `MixMic.exe`.
2. Dans **Microphone › Entrée**, choisissez votre micro. Pour un Quest avec Steam Link, gardez **Micro Steam Link (Quest)**.
3. Dans VRChat, choisissez **Steam Streaming Microphone**, ou **CABLE Output** si vous utilisez la sortie par câble virtuel.
4. Dans **Musique › Source**, choisissez l’application à capturer. Revenez dans **Lecteur** pour activer l’envoi.
5. Pour que VRChat préserve la musique envoyée, désactivez sa propre suppression du bruit.

## Anti-bruit du micro

MixMic utilise [FastEnhancer Base 48 kHz](https://github.com/aask1357/fastenhancer) sur CPU avant de mélanger la voix à la musique. Le filtre ajoute environ 21 ms au traitement interne de MixMic. La latence totale dépend aussi de Windows, du micro et de la sortie. Le filtre nécessite Windows 11 24H2 ou une version ultérieure. Pour filtrer directement le micro Steam Link, activez la sortie par câble virtuel et choisissez **CABLE Output** dans VRChat.

MixMic comporte aussi un égaliseur pour la musique envoyée, un réglage d’atténuation pendant la parole et une vue des performances système.

## Mise à jour

Dans **Paramètres › À propos**, **Installer** télécharge l’archive de la release, vérifie son SHA-256 et ferme MixMic pour remplacer ses fichiers. Les réglages sont conservés. Depuis une ancienne version dont la mise à jour intégrée échoue, décompressez une fois la nouvelle archive dans le dossier d’installation après avoir quitté MixMic.

## Compiler

Sous Windows 11, `build.cmd` compile l’application dans `out\MixMic`. `build.cmd release` ajoute une archive ZIP et son SHA-256 dans `dist`.

Le projet et le modèle FastEnhancer sont sous [licence MIT](LICENSE). Voir les [dépendances tierces](THIRD-PARTY-NOTICES.md).
