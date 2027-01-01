# MixMic

MixMic mélange la musique d’une application et votre voix dans le micro utilisé par VRChat. Il fonctionne sur Windows et dans SteamVR.

![Lecteur MixMic sur Windows](docs/screenshots/fr/ecran0.png)

Le bureau et le panneau SteamVR partagent une interface inspirée de [Material 3 Expressive](https://m3.material.io/), avec une navigation basse, des commandes qui changent de forme et une typographie Roboto Flex. **Réglages › Apparence** permet de choisir une palette ou de réduire les animations.

## Nouveautés de la 1.18

- **Paroles › Sources › Synchro** règle le décalage entre −5 et +5 secondes. Une valeur positive avance le texte sur PC et sur la montre. Le fond suit les couleurs de la pochette si les couleurs dynamiques sont activées. Les indications de voix TTML distinguent le deuxième chanteur. Trois points accompagnent les pauses connues de trois secondes ou plus.
- La recherche en ligne réutilise jusqu’à 32 documents de paroles synchronisées dans `%APPDATA%\MixMic\lyrics-cache`. Le cache ignore les fichiers de plus de sept jours et les retire à la prochaine écriture. Les imports locaux restent séparés et prioritaires.
- **Smart Island 4.0** anime les changements de pochette et les débuts de charge. Le point micro suit le niveau sonore. L’autonomie apparaît quand suffisamment de mesures sont disponibles.
- **Micro › Studio micro** propose le gain vocal, l’atténuation des bruits entre les phrases et les profils pour chaque entrée. Le son doit traverser MixMic pour être traité. Avec un micro Steam Link direct, choisissez un routage par VB-Cable pour utiliser ces filtres.
- **Performances** indique les cycles de MixMic de 33 ms ou plus sur les 30 dernières secondes. Cette mesure concerne le travail de MixMic, indépendamment de la fréquence du casque.

## Cadrans et widgets

La montre SteamVR est intégrée à [MixMic](https://github.com/meozlepetitdev/MixMic/releases/latest). Wrist Lab est réservé au développement local.

Dans **Montre › Placement**, choisissez **Libre** pour régler le poignet sans avatar équipé. Pour utiliser un profil Auto compatible (4 ou 10 bits), activez OSC dans VRChat et **Connexion OSC** dans MixMic. Le téléchargement contient uniquement l’application Windows et ses fichiers de fonctionnement.

**Avatar stéréo** nécessite une montre équipée de repères OSC compatibles. Après calibration, le suivi automatique ajuste le retard et le lissage. MixMic analyse en mémoire des zones des deux vues SteamVR pour retrouver le contour du boîtier. Vous pouvez revenir au réglage manuel dans **Diagnostic OSC**.

Avec un profil Auto v3, le boîtier et le cadran partagent une seule image SteamVR. L’avatar conserve sa montre 3D pour les autres joueurs et les miroirs. Les profils v2 conservent le boîtier séparé. Pour ajuster la montre en mode Auto, visez-la et maintenez le grip de l’autre main. Déplacez ou tournez la main, ajoutez la gâchette pour la taille, puis relâchez et enregistrez. La correction reste locale au profil et au modèle de manette.

Les autres joueurs peuvent voir le réveil, le micro coupé, un indicateur de message et la charge. La variante 10 bits partage aussi la teinte et le niveau du visualiseur. Le texte des messages, les images et le son ne transitent pas par ces paramètres. L’option est désactivée par défaut.

Visez le cadran avec l’autre main. Maintenez le grip pour le déplacer et ajoutez la gâchette pour le redimensionner. Enregistrez pour retrouver ce placement avec ce modèle de manette sur ce poignet.

**Signal VR** est facultatif. Dans **Montre › Filtres › Signal VR**, testez la bannière du casque et le son Céleste. La comparaison des arrivées se fait localement avec une liste signée. Le masquage ciblé prend effet à la session suivante si MixMic reste ouvert à la fermeture de VRChat.

Dans **Montre › Filtres**, collez votre export VRCX (CSV ou JSON) pour recevoir les alertes d’arrivée et de départ des amis. Cette page permet aussi de regrouper les messages Discord et de configurer le mode silencieux automatique. [Guide des notifications](docs/SMART-ISLAND.md) · [Filtrage des serveurs muets côté Discord](dev/equicord/README.md)

![Les quatre cadrans en mode AMOLED, avec des données de démonstration](docs/screenshots/fr/cadrans.png)

Dans **Réglages › Cadrans et widgets**, choisissez **Musical** (par défaut), **Analogique**, **Numérique** ou **Minimaliste**. Chaque cadran mémorise sa configuration. Sous les commandes, affichez les paroles ou deux widgets parmi Session VR, Trackers, Manettes et Morceau. Choisir un widget déjà utilisé échange les deux positions.

Le widget **Trackers** affiche le tracker actif le moins chargé. Touchez-le pour voir la durée et l’heure de fin estimées de chaque batterie. La mention **+1 j** indique le lendemain. Lors du premier apprentissage, MixMic attend au moins dix minutes de mesures, deux baisses et trois points de perte. Une recharge suspend la prédiction. Lors des sessions suivantes, MixMic combine la moyenne mémorisée et les nouvelles mesures. Les estimations restent indicatives et nécessitent un pourcentage et un identifiant exploitables.

MixMic mémorise localement les rythmes moyens de charge et de décharge par identifiant d’appareil dans `%APPDATA%\MixMic\tracker-rates.txt`. Supprimez ce fichier après fermeture de MixMic pour réinitialiser l’apprentissage. Une alerte peut se déclencher à environ 20 minutes d’autonomie si les alertes batterie sont activées. En charge, l’heure estimée de fin de recharge remplace l’autonomie dès que les données le permettent.

L’indicateur **! Suivi** ouvre la liste sur le premier tracker en difficulté. **Suivi perdu** correspond à une pose invalide ou dégradée pendant deux secondes. Un tracker déconnecté reste brièvement dans la liste. Activez les vibrations dans **Outils › Alertes › Perte de suivi**. Le retour haptique nécessite un suivi stable avant la perte.

Le **réveil et la veille intelligents** utilisent la position du poignet et l’orientation du casque. Levez la main et tournez le cadran vers vous. Abaissez la main ou détournez la tête pour le masquer. Vous pouvez revenir aux seuils classiques dans les réglages du cadran. [Recaler la montre](docs/WRIST-PLACEMENT.md)

## Démarrage de la montre

Au premier affichage dans VRChat, le logo se transforme en cadran puis laisse place aux commandes en **10 secondes**. Aux réveils suivants, **Smart Glance** affiche une capsule centrée. Touchez le titre ou laissez la capsule au repos face à vous pendant **0,7 s** pour ouvrir le cadran. Sur le cadran musical, touchez l’heure pour ouvrir les outils.

Dans **Smart Island › Préférences › Smart Island 3.0**, ajustez la taille de la capsule de 100 à 145 %, choisissez si le chrono ou la musique s’affichent au réveil et activez le mode sommeil si vous le souhaitez.

![Smart Glance et les trois visualiseurs](docs/screenshots/fr/smart-glance.png)

Dans **Réglages › Cadrans et widgets › Affichage et visualiseur**, sélectionnez le poignet et ajustez la montre.

- **Auto** utilise une palette ambrée de 22 h à 7 h, heure locale du PC. Le fond personnalisé revient le matin. **Jour** et **Nuit** forcent la palette.
- **Onde**, **Spectre** et **Orbite** réagissent au son du cadran musical. **Aucun** garde la progression simple. L’aperçu des réglages utilise un signal illustratif.
- Sous Windows 11, la montre analyse localement l’application choisie dans Mixage, même si l’envoi au micro est coupé. Avec VB-Cable, activez l’envoi. En veille, l’analyse s’arrête.
- **Réduire les animations** fige le visualiseur et supprime les transitions. Désactivez aussi Smart Glance pour accéder immédiatement au lecteur.

Dans **Réglages › Apparence › Montre AMOLED**, choisissez un fond noir pur au poignet. La palette reste active et l’image de fond revient quand vous désactivez le mode.

[Voir le cadran de démarrage](docs/screenshots/fr/montre-demarrage.png) · [Voir le lecteur AMOLED](docs/screenshots/fr/amoled.png)

## Image de fond

Dans **Réglages › Apparence › Image de fond**, choisissez une image sur le PC. MixMic en extrait une couleur dominante pour le bureau, le panneau SteamVR et la montre. Désactivez **Couleurs de l’image** pour retrouver votre palette. Réglez l’assombrissement et l’opacité des cartes, ou désactivez **Fond sur la montre** pour garder un cadran uni. La montre conserve un voile sombre pour que l’heure reste lisible.

![Réglages du fond avec un paysage de démonstration](docs/screenshots/fr/fond.png)

Les images JPG, PNG, BMP et GIF sont limitées à 32 Mo et 36 mégapixels, avec 16 384 pixels maximum par côté. Seule la première image d’un GIF est utilisée. MixMic garde une copie JPEG locale dans %APPDATA%\MixMic\background.jpg. **Retirer** supprime cette copie et conserve le fichier d’origine.

[Voir le lecteur](docs/screenshots/fr/lecteur-fond.png) · [Voir la montre](docs/screenshots/fr/poignet-fond.png)

Dans **Apparence**, chaque disque montre les trois tons de sa palette. La coche indique la sélection. Le disque **Image** réapparaît dès qu’un fond est chargé. Vous pouvez revenir à cette palette après avoir essayé une couleur personnalisée.

## Notifications et performances

Lorsqu’une nouvelle version est détectée, MixMic affiche un bouton dans le bandeau supérieur, un badge sous l’heure de la montre et une notification Windows si le système l’autorise. Cliquez sur l’alerte pour ouvrir **Réglages › À propos**. L’installation nécessite de sélectionner **Installer**. La croix masque le rappel de cette version. Vous pouvez désactiver les vérifications automatiques dans cette même page.

Pendant une session SteamVR, MixMic passe de la priorité normale à la priorité supérieure à la normale. Il conserve les priorités déjà personnalisées. La fenêtre PC en arrière-plan limite les rafraîchissements lorsque le tableau de bord est fermé. Le rendu de la montre et le traitement audio restent indépendants de cette limite.

## Le cadran VR

![Montre MixMic](docs/screenshots/fr/poignet.png)

Le cadran vertical affiche l’heure locale, le morceau, l’artiste, la progression et les paroles. Il donne accès aux commandes du lecteur, au micro et à l’envoi de musique. Dans **Montre › Placement**, choisissez **Gauche** ou **Droite**, puis tournez le poignet vers vous. Menu SteamVR fermé, visez le cadran avec la manette opposée. Quand le point apparaît sur la commande, appuyez sur la gâchette puis relâchez-la avant le clic suivant. MixMic ne bloque pas la gâchette dans VRChat. Pour éviter une action simultanée en jeu ou si la gâchette est indisponible, touchez le bouton directement avec la manette.

Pour affiner la visée, ouvrez le tableau de bord SteamVR, visez la montre avec la manette opposée et stabilisez les deux mains un instant. MixMic compare les positions reçues du laser à la [pose de visée de la manette](https://github.com/ValveSoftware/openvr/wiki/Input-Profiles) et conserve la correction pour la session. Si le pilote ne fournit pas cette pose, MixMic part de l’axe de la manette. La précision dépend du suivi et du pilote.

Sélectionnez la ligne de paroles synchronisées pour l’agrandir. Les mots se colorent progressivement si la source donne leurs horaires. La flèche en haut à droite ramène au lecteur.

Sur le PC, ouvrez **Lecteur › Mixage**. Lancez un morceau dans l’application Spotify pour faire apparaître le curseur **Spotify · Windows**. Il fonctionne même lorsque l’envoi au micro est coupé. Aucun compte Spotify à relier dans MixMic. Le volume général, les autres applications, le lecteur web et les appareils Spotify Connect distants ne sont pas pilotés par ce curseur.

Depuis la 1.9.3, **Spotify** et **Envoi micro** utilisent une échelle logarithmique sur le PC et la montre. De 1 à 100 %, cinq points correspondent à 2 dB. À 0 %, le son est coupé. Les niveaux existants sont conservés à la mise à jour. Le pourcentage affiché peut donc changer et différer de celui du mélangeur Windows.

Touchez les quatre points à côté de la date pour ouvrir **Outils**.

- [**Volume**](docs/screenshots/fr/poignet-volume.png) propose **Envoi micro** et **Spotify**. Faites glisser le curseur ou utilisez les touches ±5 %. Le premier règle la musique transmise au micro. Le second contrôle Spotify dans le mélangeur Windows et respecte le mode muet.
- [**Alertes**](docs/screenshots/fr/poignet-alerts.png) fait vibrer deux fois la manette du poignet quand un casque, une manette ou un tracker signale un niveau faible hors charge. Le seuil par défaut de 15 % peut être remplacé par 10, 20 ou 25 %. Le bouton de test fonctionne même si les alertes sont désactivées.
- [**Chrono**](docs/screenshots/fr/poignet-chrono.png) indique le temps écoulé depuis la connexion de MixMic à SteamVR. Le chronomètre indépendant continue de tourner quand vous changez d’onglet. Mettez-le en pause pour le remettre à zéro. Il repart de zéro à chaque lancement de MixMic.
- **Batteries VR** affiche le niveau du casque, des manettes et des trackers quand SteamVR le fournit. La montre signale aussi la charge et la batterie faible.
- **Corps** place les niveaux sur le squelette en suivant les rôles SteamVR. Le côté gauche du dessin correspond à votre gauche. Pour corriger une position, ouvrez **Liste**, touchez le tracker puis choisissez son emplacement. **Suivre SteamVR** efface cette correction locale. Les appareils sans rôle restent dans la liste. Si plusieurs trackers occupent la même position, le cadran affiche le niveau connu le plus bas. Le tiret indique un niveau inconnu. [Voir le squelette](docs/screenshots/fr/poignet-corps.png)
- **Recalage** s’ouvre depuis l’icône en haut à droite du cadran ou dans **Réglages › Placement de la montre**. Sélectionnez **Caler au poignet** et levez la main comme pour lire l’heure. Fermez le tableau de bord SteamVR, visez le cadran avec l’autre manette et maintenez le grip pour le déplacer. Ajoutez la gâchette pour régler la taille. Relâchez puis enregistrez. [Guide du placement SteamVR](docs/WRIST-PLACEMENT.md)
- **Apparence** propose quatre palettes et une couleur personnalisée qui s’applique au bureau et à la montre. L’option **Réduire les animations** supprime les déplacements et les rebonds. MixMic suit aussi la préférence Windows. [Voir les réglages de mouvement](docs/MOTION.md)

[Voir les batteries](docs/screenshots/fr/poignet-batteries.png) · [Voir le recalage](docs/screenshots/fr/poignet-recalage.png) · [Voir les couleurs](docs/screenshots/fr/apparence.png)

Dans **Paroles › Sources**, importez un fichier TTML ou LRC pour le morceau en cours. Cet import, enregistré dans `%APPDATA%\MixMic\lyrics`, reste prioritaire jusqu’à son retrait. Les mots ou syllabes se colorent selon le minutage disponible. Sans minutage, le texte fourni par LRCLIB se parcourt sur PC. Réduire les animations désactive le balayage.

MixMic suit la lecture avec les commandes multimédias de Windows. Pour une piste minutée uniquement par ligne, le balayage mot par mot reste une estimation. Désactivez **Paroles › Sources › Rythme estimé** pour ne conserver que les minutages fournis. En ligne, MixMic privilégie les minutages par mot de LRCLIB. À défaut, MixMic peut rechercher le titre et le nom de l'artiste sur [lrc.red](https://lrc.red/api) pour obtenir les paroles TTML. MixMic transmet le titre, l’artiste, l’album et la durée à [LRCLIB](https://lrclib.net/docs). Le bouton **Coller un lien** lit un lien Spotify dans le presse-papiers et recherche ce morceau dans [AMLL](https://github.com/amll-dev/amll-ttml-db) sur GitHub en utilisant seulement son identifiant. Désactivez la recherche pour utiliser uniquement vos fichiers.

Dans **Mixage › Dynamique**, Smart Ducking 2.0 baisse la musique envoyée quand vous parlez. Réglez la sensibilité, l’atténuation et le temps de retour après une courte pause. Le micro Steam Link direct ne fournit que ses crêtes. Smart Gain est facultatif et ajuste la musique avant le réglage de volume, de −12 à +6 dB au maximum. Le limiteur reste actif sur le mix final.

**Montre › Filtres › Signal VR** permet de revoir les 32 dernières arrivées de l’instance, les 24 dernières alertes de la session et les profils de confiance enregistrés sur le PC. Désactiver Signal VR efface les arrivées et les alertes en mémoire. Sur la montre, ouvrez **Outils › Alertes** puis choisissez un profil et confirmez pour préparer le formulaire sur PC. L’envoi reste manuel. Les actions nominatives sont limitées en mode streamer.

## Installation

1. Décompressez l’[archive Windows](https://github.com/meozlepetitdev/MixMic/releases) dans un dossier permanent et lancez `MixMic.exe`.
2. Dans **Microphone › Entrée**, choisissez votre micro. Pour un Quest avec Steam Link, gardez **Micro Steam Link (Quest)**.
3. Dans VRChat, choisissez **Steam Streaming Microphone**, ou **CABLE Output** si vous utilisez la sortie par câble virtuel.
4. Dans **Mixage › Source**, choisissez l’application à capturer. Revenez dans **Lecteur** pour activer l’envoi.
5. Pour que VRChat préserve la musique envoyée, désactivez sa propre suppression du bruit.

## Changeur de voix

Dans **Micro › Voix**, choisissez un profil et activez le changeur. Pour une voix un peu plus grave, commencez par **Velours**. Pour une voix légèrement plus aiguë, essayez **Claire**. Pour conserver les intonations et la hauteur d’origine, sélectionnez **Timbre seul**, puis ajustez le curseur vers **Chaud** ou **Brillant**. Si votre voix paraît métallique, essayez un seul filtre anti-bruit à la fois dans MixMic et VRChat. **Réinitialiser** remet les deux réglages à zéro. Le bouton marche/arrêt conserve le profil choisi.

Avec un microphone USB ou un casque, sélectionnez son entrée dans **Micro**. Si vous utilisez le micro Steam Link, activez **Sortie VB-Cable** dans MixMic et choisissez **CABLE Output** dans VRChat. La voix en mode Steam Link direct ne traverse pas MixMic.

Le traitement est local et désactivé par défaut. Il ajoute 16 ms quand la hauteur est modifiée. Le mode **Timbre seul** fonctionne sans délai de mise en mémoire supplémentaire. La musique est mélangée ensuite. Retrouvez le délai total estimé dans **Micro › Latence**. [Fonctionnement et limites](docs/VOICE.md)

![Réglages du changeur de voix avec le profil Velours](docs/screenshots/fr/voix.png)

## Anti-bruit du micro

MixMic utilise [FastEnhancer Base 48 kHz](https://github.com/aask1357/fastenhancer) sur CPU avant de mélanger la voix à la musique. Le filtre ajoute environ 21 ms au traitement interne de MixMic. La latence totale dépend aussi de Windows, du micro et de la sortie. Le filtre nécessite Windows 11 24H2 ou une version ultérieure. Pour filtrer directement le micro Steam Link, activez la sortie par câble virtuel et choisissez **CABLE Output** dans VRChat.

MixMic comporte aussi un égaliseur pour la musique envoyée, un réglage d’atténuation pendant la parole et une vue des performances système.

## Mise à jour

Dans **Réglages › À propos**, **Installer** télécharge l’archive de la release, vérifie son SHA-256 et ferme MixMic pour remplacer ses fichiers. Les réglages sont conservés. Depuis une ancienne version dont la mise à jour intégrée échoue, décompressez une fois la nouvelle archive dans le dossier d’installation après avoir quitté MixMic.

## Compiler

Sous Windows 11, `build.cmd` compile l’application dans `out\MixMic`. `build.cmd release` ajoute une archive ZIP et son SHA-256 dans `dist`.

Le projet et le modèle FastEnhancer sont sous [licence MIT](LICENSE). Voir les [dépendances tierces](THIRD-PARTY-NOTICES.md).
