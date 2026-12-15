# MixMic

**Envoyez la musique d’une application dans votre micro VRChat, mélangée à votre voix.** MixMic capture uniquement l’application choisie et fonctionne comme fenêtre de bureau ou panneau SteamVR.

## Lecteur au poignet

Le lecteur VR a été redessiné comme une montre compacte :

- titre, artiste, pochette et progression du morceau ;
- paroles synchronisées, ligne actuelle et suivante ;
- état du micro, niveau d’entrée, volume musical et état de transmission ;
- commandes accessibles au toucher : précédent, lecture/pause, suivant, volume −/+ et transmission.

![Lecteur montre MixMic au poignet](docs/screenshots/fr/poignet.png)

Dans **Paroles**, activez le lecteur au poignet et choisissez **Gauche** ou **Droite**. Regardez le dos du poignet et touchez un bouton avec l’autre contrôleur. Le panneau se masque quand vous détournez le regard.

## Installation et configuration

1. Téléchargez `MixMic-<version>.zip` depuis les [releases GitHub](https://github.com/meozlepetitdev/MixMic/releases).
2. Décompressez l’archive dans un dossier permanent, puis lancez `MixMic.exe`.
3. Dans **Microphone › Voix**, choisissez votre micro. Avec Quest et Steam Link, gardez **Micro Steam Link (Quest)**.
4. Dans VRChat, choisissez **Steam Streaming Microphone** comme micro (ou **CABLE Output** si la sortie par câble virtuel est activée).
5. Dans **Musique › Source**, choisissez l’application, puis activez **Transmettre la musique**.
6. Dans VRChat, désactivez **Noise Suppression**, sinon la musique risque d’être filtrée.

MixMic comprend aussi la capture audio par application, le mixage voix/musique, l’atténuation de la musique quand vous parlez, deux égaliseurs, la suppression de bruit locale et les paroles synchronisées LRCLIB.

## Compiler

Sur Windows 11, lancez `build.cmd`. Le script récupère le compilateur C# Microsoft épinglé, vérifie son SHA-256 et écrit l’application dans `out\MixMic\`. `build.cmd release` crée l’archive et son empreinte SHA-256 dans `dist\`.

Le code est sous licence MIT. Le modèle FastEnhancer est également sous licence MIT ; les autres dépendances externes sont décrites dans [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
