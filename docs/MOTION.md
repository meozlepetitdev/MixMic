# Les animations de MixMic

MixMic utilise les paramètres Material 3 Expressive d’AndroidX pour le bureau et le tableau de bord SteamVR. La montre reprend le profil Wear Compose, conçu pour une surface plus petite. [Principes de mouvement Material 3](https://m3.material.io/blog/m3-expressive-motion-theming) · [Guide de conception Wear OS](https://developer.android.com/design/ui/wear/guides/get-started/apply?hl=fr)

## Paramètres

Chaque ressort est décrit par sa rigidité et son taux d’amortissement, dans cet ordre. Les ressorts spatiaux règlent la position et la forme. Les ressorts visuels règlent l’opacité et la couleur. [Paramètres AndroidX](https://android.git.googlesource.com/platform/frameworks/support/%2B/66ea9cc404a424fed77dbc050d7e6d3143ec8a6f/compose/material3/material3/src/commonMain/kotlin/androidx/compose/material3/tokens/ExpressiveMotionTokens.kt) · [Paramètres Wear Compose](https://android.googlesource.com/platform/frameworks/support/%2B/e75468509878289ddf57f05fa600f9887d0fd226/wear/compose/compose-material3/src/main/java/androidx/wear/compose/material3/MotionScheme.kt)

| Ressort | Bureau | Montre |
|---|---:|---:|
| Spatial rapide | 800 / 0,60 | 800 / 0,70 |
| Spatial standard | 380 / 0,80 | 350 / 0,75 |
| Spatial lent | 200 / 0,80 | 200 / 0,80 |
| Effet rapide | 3 800 / 1,00 | 1 400 / 1,00 |
| Effet standard | 1 600 / 1,00 | 500 / 1,00 |
| Effet lent | 800 / 1,00 | 260 / 1,00 |

La navigation repose sur le ressort standard, avec un fondu sortant plus rapide sur le bureau. Le bloc de mixage entre avec un délai de 40 ms quand on revient au lecteur. Les commandes se compriment avec le ressort rapide et reprennent leur forme avec le ressort standard. Le déplacement de page du cadran est limité à 18 pixels. Les profils lents sont déclarés pour compléter les paramètres officiels.

## Rendu et interactions

- [MotionSpring.cs](../src/MixMic/MotionSpring.cs) calcule la position et la vitesse à partir d’une horloge monotone. Lorsqu’une commande change de cible, le ressort repart de son état courant. Une image sautée ne décale pas la trajectoire.
- [Panel.cs](../src/MixMic/Panel.cs) garde les zones interactives à leur emplacement final. Les contours des boutons lecture et pause évoluent indépendamment de l’icône. L’indicateur de navigation reste visible d’un onglet à l’autre. Un seul instantané sert au fondu sortant.
- Les curseurs suivent la position du pointeur. Échap ou la perte de capture annule le geste et restaure la valeur précédente. Une recherche de position dans le morceau s’applique au relâchement.
- Les curseurs utilisent une poignée verticale et deux segments espacés, avec un repère de fin. L’égaliseur remplit la piste depuis le point neutre de 0 dB. Les onglets secondaires et certaines commandes au poignet utilisent des boutons joints avec des coins intérieurs plus courts. [Matériel de référence Figma](https://www.figma.com/community/file/1035203688168086460/material-3-design-kit) · [Curseurs Material 3](https://developer.android.com/reference/kotlin/androidx/compose/material3/SliderDefaults)
- Les choix liés forment des groupes de boutons et les actions similaires partagent des listes à coins segmentés. Le lecteur donne la priorité à lecture et pause avec un groupe indépendant et réserve les couleurs tertiaires au mixage et à la montre. [Groupes Material 3](https://m3.material.io/components/button-groups/guidelines) · [Lecteur Material 3 de référence](https://developer.android.com/design/ui/gallery/media/jetcaster)
- Les paroles défilent autour de la ligne active avec un ressort dédié. Un saut dans le morceau affiche la ligne cible directement. Avec des paroles minutées par mot, le surlignage utilise la position du lecteur. Le texte déjà chanté conserve sa couleur jusqu’au passage à la ligne suivante. Chaque vue met en cache les mesures du mot courant et du début de la ligne. Sur la montre, la phrase qui arrive au centre grandit progressivement. Le mouvement réduit affiche directement la ligne et le mot courants.
- [WristView.cs](../src/MixMic/WristView.cs) dessine dans sa texture existante quand le cadran change. [Vr.cs](../src/MixMic/Vr.cs) conserve des seuils d’apparition et de disparition distincts, attend 120 ms pour confirmer l’apparition et 220 ms pour confirmer la sortie, et tolère 350 ms de perte brève du suivi. Le retour haptique est espacé d’au moins 120 ms.
- SteamVR reçoit la texture Direct3D 11 persistante préparée sur son adaptateur graphique. MixMic attend la première image valide pour montrer le cadran et garde la précédente si une mise à jour échoue. Le transfert brut sert de secours avec une fréquence réduite. [Guide des textures d’overlay OpenVR](https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayRaw)
- Le réglage **Réduire les animations** et la préférence Windows s’appliquent en direct. Les déplacements et rebonds sont supprimés dans ce mode. La montre conserve un fondu bref et un changement de teinte au contact. [Animations de la zone cliente dans Windows](https://learn.microsoft.com/en-us/windows/win32/winauto/client-area-animation)

## Aperçu de la montre

[WristEntrance.cs](../src/MixMic/WristEntrance.cs) déclenche le démarrage de 10 secondes au premier affichage confirmé du lecteur pour un nouveau processus VRChat. La séquence suit une horloge monotone même si le poignet sort du champ. Les commandes restent inactives pendant cette séquence.

Aux réveils suivants, les tuiles du lecteur remontent et apparaissent en fondu chacune à leur tour sur 900 ms. Le fond reste intact. Les zones tactiles suivent chaque tuile et s’activent à 45 % d’opacité. Toutes les tuiles partagent une petite surface de rendu pendant leur fondu. **Réduire les animations** supprime cette transition.

Pour générer un aperçu hors ligne, lancez la commande suivante à la racine du dépôt puis ouvrez `out/Montre-1.10.0.html`. Le rendu utilise le code de la montre avec un morceau, une heure et des batteries de démonstration. La lecture au ralenti permet d’inspecter les transitions sans démarrer SteamVR.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/preview-wrist.ps1
```

Dans l’onglet **Horloge** de l’aperçu, les graduations se déploient à partir de midi. Les aiguilles effectuent chacune un balayage, puis rejoignent l’heure locale. La trotteuse avance en continu et le pivot marque les secondes. Le calcul part de l’heure de chaque image et du temps écoulé depuis le début de la séquence. Il reste synchronisé après une perte de suivi.

Le réveil du lecteur échantillonne les ressorts de [Wear Material 3](https://developer.android.com/reference/kotlin/androidx/wear/compose/material3/MotionScheme). Le bouton de lecture devance les deux autres commandes. Les boutons passent de capsules indépendantes à un groupe joint. La pochette passe du disque à la rosette en lecture. Les couleurs et la jauge de batterie utilisent le ressort sans dépassement. Les formes et les déplacements utilisent des ressorts spatiaux. Le minutage et les formes sont adaptés à l’écran allongé de MixMic.

## Vérification

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/test-motion.ps1
build.cmd release
```

Le test des ressorts couvre les inversions en cours de mouvement, les trois régimes d’amortissement, les effets optiques depuis l’arrêt, le retour au repos et l’échantillonnage à 30, 60, 120 et 144 Hz. Ces fréquences servent à comparer la trajectoire mathématique. La cadence, les vibrations et la visibilité dans un casque dépendent aussi de Windows, SteamVR et du matériel.
