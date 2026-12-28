# Smart Island 2.0

Ouvre **Smart Island › Préférences › Smart Island 2.0** pour régler la taille au poignet de 100 à 145 % (118 % par défaut). **Activité en direct** montre en priorité le chronomètre en cours, puis la musique au réveil. Touche le bouton pour mettre en pause ou reprendre, ou le titre pour ouvrir le cadran.

Le **mode sommeil**, désactivé par défaut, attend 45 secondes de forte inclinaison du casque avant de passer à une horloge noire. Les notifications ordinaires sont ignorées. Redresse la tête une seconde ou touche l’horloge pour quitter la veille.

## Préférences

Dans **Smart Island › Préférences**, règle la luminosité de la montre de 20 à 100 %. Le réglage agit sur le cadran et sur les alertes, sans éclaircir le noir AMOLED. Wrist Lab reprend ce réglage.

Le regroupement Discord est actif par défaut. Les messages rapprochés portant le même titre XSOverlay, généralement le pseudo et le salon, actualisent la bannière visible ou en attente pendant six secondes à partir du dernier message. Seul le dernier texte est conservé dans la bannière. Une alerte fermée termine le groupe. Les appels restent séparés.

Le mode **Ne pas déranger en VRChat** est désactivé par défaut. Il s’applique quand SteamVR est connecté, que la montre est active, que VRChat tourne et que l’envoi de musique est activé. Les bannières restent visibles. Les appels, les erreurs, les batteries faibles et les pertes de suivi gardent leurs alertes selon tes réglages sonores. L’importation de la liste d’amis VRChat se trouve aussi dans **Préférences**.

Ouvrir `out/Smart-Island.html` dans un navigateur pour revoir les scènes. Les pochettes originales, les noms, les niveaux des trackers et le signal audio sont simulés. Les images proviennent du rendu C# de la montre. Le lecteur HTML fonctionne hors ligne, sans accès à SteamVR, au micro ou au serveur de notifications. Cliquer sur un événement pour le rejouer ou, en pause, afficher son état ouvert.

## Sur le poignet

Dans **Réglages › Cadrans et widgets › Affichage et visualiseur**, choisir un poignet. Activer **Smart Glance** pour démarrer en capsule. Le bouton **Smart Island** ouvre les options de notifications, de couleurs et de trackers. Lorsque SteamVR est connecté, **Tester au poignet** envoie un exemple local.

- La capsule passe de 272 × 84 au repos à 396 × 206 pour la musique et le chrono dans la texture de 416 × 640. Sur un cadran déjà déployé, l’alerte occupe le haut de la montre. Les commandes de lecture restent accessibles.
- Le fond de Smart Island reste toujours noir opaque `#000000`, au repos, en transition et dans les notifications du cadran ouvert. Le fond d’écran, la palette et le réglage AMOLED du cadran complet ne modifient jamais ce noir. Les angles extérieurs restent transparents.
- La vague sous le titre indique la progression quand la durée est connue. Toucher une alerte ouvre la liste des batteries sur la page du tracker concerné et le met en évidence. Un message long affiche un numéro de page. Toucher la notification avance d’une page et ajoute cinq secondes de lecture. Le dernier toucher la ferme.
- La couleur des accents est calculée au chargement de la pochette. Sans pochette exploitable, la montre reprend sa palette. La nuit garde la priorité sur la couleur des accents. La réduction des animations supprime les transitions.
- La batterie utilise le seuil choisi dans **Outils › Alertes**. Les alertes des appareils VR couvrent le casque, les manettes et les trackers. Elles indiquent le branchement, la charge complète, le débranchement, la batterie faible, la connexion et les pertes ou retours de suivi selon les informations du pilote. La charge doit rester stable une demi-seconde avant affichage.
- Seule la capsule annonce la musique, les changements de lecture, le micro et l’envoi audio. Le réglage du volume reste silencieux. Le chronomètre et les mises à jour gardent leurs alertes.
- **VRChat** est facultatif. MixMic suit les nouvelles lignes « Received Notification » des [journaux locaux VRChat](https://help.vrchat.com/hc/en-us/articles/9521522810899-Where-do-I-find-my-Output-Logs-and-Crash-Dumps). La montre affiche le nom et le type d’événement pour les boops, invitations, demandes d’invitation, réponses et demandes d’amis reconnus. Une modification du format ou l’absence de ligne dans le journal peut empêcher la détection. Les anciens messages ne sont pas rejoués à l’activation.
- Une perte de suivi ou une batterie faible peut interrompre une annonce moins prioritaire. La file accepte huit notifications en attente et regroupe les événements par appareil ou par titre. Les annonces en attente expirent après 9 s pour la musique, 20 s pour une application et 60 s pour un tracker. Les informations sont conservées en mémoire uniquement.

Les transitions utilisent des ressorts de position et des ressorts sans dépassement pour le texte et les couleurs, suivant [MotionScheme de Wear Material 3](https://developer.android.com/reference/kotlin/androidx/wear/compose/material3/MotionScheme). Les dimensions et les durées sont propres à MixMic.

## Notifications d’autres applications

Lorsque **Discord via XSOverlay** est actif (par défaut), une application sur ce PC peut envoyer une notification via `ws://127.0.0.1:42071/?client=Studio`. Utiliser un client de bureau sans en-tête Origin. Le port est distinct de [celui de XSOverlay](https://xsoverlay.vercel.app/Developer/websocket-api/connecting).

Le serveur reprend [l’enveloppe WebSocket de XSOverlay](https://xsoverlay.vercel.app/Developer/websocket-api/overview) et une partie de [SendNotification](https://xsoverlay.vercel.app/Developer/websocket-api/commands/notifications). Voici un exemple avec Node.js 22 ou plus récent.

```js
const socket = new WebSocket('ws://127.0.0.1:42071/?client=Studio')
socket.addEventListener('open', () => {
  socket.send(JSON.stringify({
    target: 'xsoverlay',
    command: 'SendNotification',
    jsonData: JSON.stringify({
      title: 'Minuteur terminé',
      content: 'Pause de 5 minutes',
      sourceApp: 'Studio',
      timeout: 4
    })
  }))
  socket.close()
})
```

- La cible peut aussi être `mixmic`. Le champ `jsonData` accepte une chaîne JSON ou un objet. Les champs affichés sont `sourceApp`, `title` et `content`. Durée de 1 à 10 secondes, 4 par défaut. Les icônes `warning` et `error` changent la couleur de l’alerte.
- L’avatar intégré peut être en PNG, JPEG ou WebP si le codec Windows est présent (128 × 128 et 48 Kio maximum). Une initiale le remplace si nécessaire. Les sons sont générés localement selon le volume et le profil reçu. Aucun fichier ni lien fourni par le client n’est ouvert.
- La boucle locale accepte quatre connexions simultanées, des messages de 8 Kio maximum et cinq messages par seconde par connexion. Le nom source est déclaratif. Désactiver l’option coupe les connexions et retire les messages externes en attente.
- Pour le [plugin XSOverlay d’Equicord](https://github.com/Equicord/Equicord/tree/main/src/plugins/xsOverlay), le récepteur accepte les origines Discord stable, PTB et Canary et des trames de 256 Kio. Désactiver **Prefer UDP** et choisir **42071** pour MixMic et Wrist Lab. Les appels s’affichent en lecture seule. Le plugin ne fournit pas la photo de l’appelant.

## Sons et confidentialité

Depuis **Smart Island › Sons et vibrations**, choisis une sortie physique, règle le volume et sélectionne une famille. Touche un événement pour l’écouter. Tu peux le couper ou importer un WAV PCM 16 bits mono ou stéréo, entre 8 et 48 kHz, de trois secondes maximum. Le mode **Nuit discrète** réduit le volume à 35 % en mode nuit.

Les 15 sons de **Céleste** sont intégrés au programme. Les notifications d’une même famille partagent une courte mélodie. La perte de suivi donne les deux premières notes de la déconnexion. Une fermeture normale de VRChat reprend le motif neutre de départ. Avec Python et NumPy, la commande `python tools/celeste.py` régénère les WAV et le lecteur hors ligne `out/Celeste.html`. Le bouton **Comparer** joue une famille dans l’ordre.

Le **mode streamer** abrège les pseudos et les mentions reconnues des notifications Discord et VRChat et cache les avatars. Le texte des messages reste visible. Aucun historique consultable n’est créé.

Le journal VRChat peut aussi signaler les changements de monde et les déconnexions. Pour les arrivées et les départs, copie l’[export des amis VRCX](https://github.com/vrcx-team/VRCX/blob/d3a4de583c45287e943147cf266d8d7418326478/src/views/Tools/dialogs/ExportFriendsListDialog.vue) complet, en CSV avec son en-tête ou en JSON. Dans **Montre › Filtres › Amis VRChat**, choisis **Coller VRCX**. Le bouton **Fichier** accepte aussi ces formats et les listes TXT avec un pseudo ou ID par ligne.

MixMic reconnaît les anciens exports CSV conservés dans le fichier local sans les modifier. Chaque nouvel import VRCX valide remplace la liste par les identifiants uniques, sans les mémos. Le nombre de contacts s’affiche dans Filtres. Réimporte la liste après un changement d’amis. Les arrivées initiales sont ignorées pendant douze secondes.

Les préférences de silence des serveurs et salons sont accessibles au client Discord. Elles ne figurent pas dans les trames XSOverlay. Le filtrage des MP individuels et des salons autorisés dépend de la version locale modifiée du plugin Equicord. Les MP de groupe sont exclus.

## Reproduire l’aperçu

Depuis la racine du dépôt sous Windows avec les dépendances de compilation de MixMic et Node.js 22 ou plus récent, lancer les commandes suivantes.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/preview-island.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/test-island.ps1 -Socket
```

La commande de prévisualisation génère le HTML autonome, la boucle animée `out/Smart-Island.png` et la planche fixe `out/Smart-Island-apercu.png`. L’option `-Socket` du second script nécessite que le port local 42071 soit libre. Sans cette option, la vérification s’effectue sans ouvrir de port.
