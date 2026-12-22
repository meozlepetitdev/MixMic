# Wrist Lab

Wrist Lab est une application Windows x64 séparée de MixMic. Elle charge le moteur C# de la montre depuis un fichier local. Elle n’a besoin ni de SteamVR, ni de Spotify, ni d’un casque.

## Démarrer

Télécharge les deux ZIP sur la [page de publication](https://github.com/meozlepetitdev/MixMic/releases/latest) et extrais les dossiers MixMic et WristLab côte à côte. La luminosité, le regroupement des notifications et le mode streamer suivent les réglages enregistrés dans MixMic. Avec les deux applications ouvertes, MixMic gère le son des messages Discord reçus par le relais.

1. Lance `WristLab.exe`. Si la compilation locale associée est présente, elle s’ouvre automatiquement. Sinon, choisis `MixMic.exe` ou un ZIP de version contenant une seule copie de `MixMic.exe`.
2. Le mode **En direct** affiche les données disponibles sur le PC. Les boutons de lecture, pause, précédent et suivant agissent sur la session Windows choisie. Le volume Spotify reste en lecture seule. La diffusion dans le micro est désactivée.
3. En **Démo**, tu peux tester une autre pochette, le curseur du volume et les alertes avec des données simulées. Ce mode ferme les connexions du laboratoire.
4. Utilise **Autre version**, dépose un EXE, un dossier de MixMic ou un ZIP sur la fenêtre, ou lance `WristLab.exe "C:\chemin\MixMic.exe"`. Appuie sur **F5** après une compilation. Recharger remet les données de test à zéro.

**Choisis uniquement des fichiers de confiance.** L’émulateur exécute le code du moteur présent dans le fichier choisi avec les droits du compte Windows. Le domaine .NET sert à séparer les versions et à les décharger. Il ne protège pas contre un fichier malveillant. Respecte les alertes de sécurité de Windows.

Les versions compatibles reprennent le mode streamer, le volume, la sortie, l’atténuation de nuit et les catégories silencieuses de MixMic. Le laboratoire joue les sons intégrés. Les WAV personnels restent dans MixMic. Avec les deux applications reliées, MixMic se charge des alertes sonores partagées. Le bouton portant le nom de la police permet de comparer les horloges sans modifier les préférences enregistrées. La touche **C** simule un réveil en capsule uniquement dans le laboratoire.

## En direct

Lance `WristLab.exe --preview` pour ouvrir directement le lecteur avec son animation de réveil. Utilise **Démo** pour comparer les états de lecture et les variantes de cadran sans contrôler la session Windows.

- **Source** permet de choisir entre Spotify en priorité et le lecteur actif de Windows. La pochette, le titre, la position et les commandes disponibles dépendent des métadonnées fournies par le lecteur. Le visualiseur reçoit le son du processus Spotify quand il est actif et que la montre demande le signal. Il ne capture pas le micro.
- **LRCLIB** active les paroles sur demande. Le titre, l’artiste, l’album et la durée du morceau sont transmis à LRCLIB après confirmation. Le bouton **Paroles** devient disponible si la version prend en charge les paroles synchronisées et que celles-ci ont été trouvées.
- **SteamVR** fournit la batterie et l’état des périphériques avec les versions compatibles. Le laboratoire se connecte en arrière-plan uniquement quand le serveur VR fonctionne déjà. Il ne crée pas d’overlay supplémentaire. Une batterie indisponible reste inconnue.
- **Discord** indique l’état de la réception. Dans [XSOverlay pour Equicord](https://github.com/Equicord/Equicord/tree/main/src/plugins/xsOverlay), choisis **42071** et désactive **Prefer UDP**. Le bouton **Send test notification** envoie un exemple sans avatar. La connexion peut s’établir au premier envoi.
- **Via MixMic** indique que le laboratoire reçoit une copie locale des notifications Discord transmises à MixMic sous le même compte Windows, sans jouer le son une seconde fois. En l’absence du relais, le laboratoire écoute directement sur 127.0.0.1. La bascule peut prendre quelques secondes. Les messages ne sont pas enregistrés. Une capture PNG peut les inclure.
- **VRChat** active la lecture des nouveaux événements du journal local pour la session en cours. Les réglages de MixMic sont indépendants. Cette option est désactivée au lancement du laboratoire.
- Avec Smart Island, les notifications apparaissent sur la capsule ou sur le lecteur. Les versions sans Smart Island affichent le message dans le bas du panneau de test pendant cinq secondes.

## Essayer Smart Island en démo

Choisis la compilation dont l’en-tête indique **Smart Island**. La 1.11.0 publiée et la compilation de travail peuvent porter le même numéro. Leurs fonctions affichées diffèrent. Si nécessaire, sélectionne `MixMic-source\out\MixMic\MixMic.exe`.

- Appuie sur **C**, puis **N**. La capsule annonce le morceau. Clique dessus pour ouvrir le lecteur.
- Appuie sur **B** pour passer le tracker du pied gauche à 12 %. Clique sur l’alerte pour voir quel tracker est concerné. Utilise **R** ou **Brancher** pour passer successivement par le début de la charge, la batterie pleine et le débranchement.
- **T** alterne perte et retour du suivi à la taille. **M** simule un message Discord. Les boutons **Boop**, **Invitation** et **Demande d’invitation** utilisent le rendu de la montre chargée. Touche un message long pour passer à la page suivante, puis le fermer.
- Active **Nuit** puis change **AMOLED**. Dans la compilation de travail, la capsule et les notifications conservent leur fond noir. **Fond clair** modifie uniquement le décor de test.
- Les commandes grisées dépendent des fonctions trouvées dans le moteur. Les anciennes montres conservent leur rendu et leurs limites.

## Raccourcis

| Touche | Fonction |
| --- | --- |
| Ctrl + O | Choisir une autre version |
| F5 | Recharger le fichier courant |
| Échap | Revenir au lecteur |
| Espace | Figer ou reprendre l’image. Le temps continue de passer. |
| Ctrl + S | Sauvegarder la texture seule en PNG avec transparence, à sa résolution d’origine |
| Tab, Entrée | Parcourir et activer les commandes du laboratoire |

## Fonctionnement et limites

Le laboratoire charge seulement l’exécutable en mémoire. Il instancie `MixMic.WristView`, appelle `RenderFrame` ou `Render` et affiche son bitmap. Les interactions passent par `At`, `Click`, `Slide` et `EndSlide` selon les capacités du fichier. Les réglages de la montre sont redirigés vers un dossier temporaire de session. Le moteur de mixage et les mises à jour ne sont jamais démarrés.

Le compteur de rendus mesure les nouvelles images produites par la montre et le temps de rendu dans le laboratoire. Il ne mesure pas les performances du casque. L’orientation physique, la vibration, l’occlusion, les pertes de suivi réelles et le scintillement dans le compositeur restent à tester dans SteamVR.

Les versions Windows .NET Framework qui exposent les mêmes interfaces de montre sont détectées sans recompiler l’émulateur. Une version sans montre ou avec une nouvelle interface interne peut nécessiter un adaptateur. Le laboratoire ne lit pas la mémoire d’une instance ouverte de MixMic.

## Compiler

Depuis le dépôt, exécuter `powershell -NoProfile -File tools/build-wrist-lab.ps1`. Le compilateur Roslyn du projet doit être présent. Le script produit `out\WristLab\WristLab.exe` sans compiler MixMic. L’option `-Tests` produit `out\WristLabTests.exe`. Passer le chemin d’un EXE ou d’un ZIP au programme de test. L’option `--cycle` suivie de plusieurs chemins teste les changements de version dans le même processus.

Licence MIT, voir LICENSE.txt.
