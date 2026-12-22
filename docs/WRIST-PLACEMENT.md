# Placement de la montre dans SteamVR

Sur Windows, ouvrez **Réglages › Placement de la montre** et choisissez un poignet. Dans le casque, l’icône des curseurs à droite du cadran ouvre le réglage du poignet actif.

Le calage utilise 250 ms de mesures stables du casque et de la manette. Les mesures invalides interrompent cet échantillonnage. Ensuite, SteamVR suit directement la manette. Pendant le réglage, la zone de visibilité est élargie pour pouvoir déplacer la montre.

1. Sélectionnez **Caler au poignet**. Levez la main comme pour lire l’heure, regardez-la et restez immobile un instant. Si le cadran est hors de vue, lancez le calage depuis le PC.
2. Pour affiner la pose, fermez le tableau de bord SteamVR. Visez le cadran avec l’autre manette, serrez le grip et déplacez ou tournez la main. Le cadran pivote autour de son centre.
3. Pour modifier la largeur, gardez le grip enfoncé, maintenez aussi la gâchette et avancez la main pour agrandir ou reculez pour réduire. Relâchez la gâchette pour reprendre le déplacement.
4. Relâchez le grip et choisissez **Enregistrer** ou la croix pour annuler. Chaque poignet garde son propre réglage.

**Caler au poignet** estime une position à partir de la manette et du casque. MixMic décale le centre d’une demi-largeur de cadran plus 2,3 cm vers le côté du poignet choisi, de 1,6 cm vers le bas et de 5 cm vers le casque dans le repère de lecture. Ce point de départ est propre à MixMic. La position anatomique exacte du poignet dépend de la manette et de la prise en main. **Face à moi** (sur PC, **Orienter vers moi**) conserve la position et modifie uniquement l’orientation. Les deux commandes préservent la largeur.

La saisie directe fonctionne aussi sur le cadran et la capsule. Visez ou approchez la manette avant de serrer le grip. Après 160 ms, la montre reprend le mouvement depuis le début de la prise, même si le pointeur a quitté le cadran. Si le suivi disparaît pendant un déplacement ou si vous ouvrez le tableau de bord, le cadran retrouve sa position d’avant la saisie. SteamVR peut également transmettre les boutons au jeu.

[Voir la montre](screenshots/fr/poignet-recalage.png) · [Voir les réglages PC](screenshots/fr/placement-pc.png)

Les flèches du clavier et les boutons **−** et **+** de la montre permettent les mêmes petits ajustements. Un pas déplace le cadran de 5 mm, le tourne de 3° ou modifie sa largeur de 5 % de la taille standard, selon le réglage choisi.

## Repères utilisés

Le geste reprend les [commandes de XSOverlay](https://xsoverlay.vercel.app/getting-started/controls) et son [réglage de déplacement au poignet](https://xsoverlay.vercel.app/settings/wrist). La restriction au mode Placement et le retour au réglage initial depuis le PC suivent les [conseils du développeur d’OVR Toolkit](https://steamcommunity.com/app/1068820/discussions/0/4330854430921555667/). Le lissage pendant la saisie filtre la pose relative des deux mains sur 25 ms. Le suivi normal reste assuré par SteamVR.

- SteamVR attache le cadran à la manette associée au rôle gauche ou droit. Le compositeur suit le mouvement de cette manette. MixMic lui transmet une nouvelle matrice locale lorsque le placement change. [Valve · Placement relatif à un appareil](https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayTransformTrackedDeviceRelative)
- OpenVR utilise un repère direct en mètres avec +X vers la droite, +Y vers le haut et −Z vers l’avant. MixMic échantillonne le casque et les manettes dans le même repère. Il ramène ensuite la rotation calculée dans le repère local de la manette. [Valve · Repères, rôles et poses](https://github.com/ValveSoftware/openvr/blob/master/docs/Driver_API_Documentation.md#poses)
- SteamVR règle la largeur du cadran en mètres. Sa hauteur découle du rapport de la texture, ce qui conserve la forme de la montre lorsqu’on la redimensionne. [Valve · Largeur des overlays](https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayWidthInMeters)
- L’alignement attend des poses suivies et stables, avec le cadran dans la direction générale du casque. Après huit secondes sans pose exploitable, le brouillon précédent reste disponible. Les seuils de visibilité sont des choix propres à MixMic. Ils conservent une marge entre l’apparition et la disparition du cadran.

## Vérification des calculs

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/test-wrist-placement.ps1
```

Le test vérifie l’orientation sur les deux mains, les fortes inclinaisons, la conservation du centre et de la taille, les poses invalides et le changement de repère commun au casque et à la manette.
