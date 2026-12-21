# Placement de la montre dans SteamVR

Sur Windows, ouvrez **Réglages › Placement de la montre** et choisissez un poignet. Dans le casque, le bouton en haut à droite du cadran ouvre le réglage du poignet actif.

1. Sélectionnez **Orienter vers moi**.
2. Tenez la manette du poignet choisi à la position où vous voulez lire la montre. Regardez-la et gardez la tête et le poignet immobiles un instant.
3. Affinez, si nécessaire, la position en centimètres, les angles en degrés et la largeur du cadran, puis sélectionnez **Enregistrer**. Vous pouvez enregistrer ou annuler depuis le bureau ou le cadran.

L’orientation assistée garde le centre du cadran et sa largeur. Chaque poignet dispose de son réglage enregistré. La prévisualisation reste un brouillon jusqu’à son application. Pour orienter un cadran déjà tourné à l’envers, lancez la commande depuis Windows.

Les flèches du clavier et les boutons **−** et **+** de la montre permettent les mêmes petits ajustements. Un pas déplace le cadran de 5 mm, le tourne de 3° ou modifie sa largeur de 5 % de la taille standard, selon le réglage choisi.

## Repères utilisés

- SteamVR attache le cadran à la manette associée au rôle gauche ou droit. Le compositeur suit le mouvement de cette manette. MixMic lui transmet une nouvelle matrice locale lorsque le placement change. [Valve · Placement relatif à un appareil](https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayTransformTrackedDeviceRelative)
- OpenVR utilise un repère direct en mètres avec +X vers la droite, +Y vers le haut et −Z vers l’avant. MixMic échantillonne le casque et les manettes dans le même repère. Il ramène ensuite la rotation calculée dans le repère local de la manette. [Valve · Repères, rôles et poses](https://github.com/ValveSoftware/openvr/blob/master/docs/Driver_API_Documentation.md#poses)
- SteamVR règle la largeur du cadran en mètres. Sa hauteur découle du rapport de la texture, ce qui conserve la forme de la montre lorsqu’on la redimensionne. [Valve · Largeur des overlays](https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayWidthInMeters)
- L’alignement attend des poses suivies et stables, avec le cadran dans la direction générale du casque. Après huit secondes sans pose exploitable, le brouillon précédent reste disponible. Les seuils de visibilité sont des choix propres à MixMic. Ils conservent une marge entre l’apparition et la disparition du cadran.

## Vérification des calculs

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/test-wrist-placement.ps1
```

Le test vérifie l’orientation sur les deux mains, les fortes inclinaisons, la conservation du centre et de la taille, les poses invalides et le changement de repère commun au casque et à la manette.
