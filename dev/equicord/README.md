# Notifications XSOverlay dans MixMic

MixMic reçoit les notifications envoyées par le plugin **XSOverlay** officiel d'Equicord. Aucun plugin MixMicBridge séparé n'est requis.

## Réglages

1. Dans Equicord, activer **XSOverlay**.
2. Garder **Prefer UDP** désactivé.
3. Régler **WebSocket Port** sur `42071` pour correspondre au récepteur local de MixMic.
4. Dans MixMic, ouvrir les réglages Smart Island et activer **Discord via XSOverlay**.

MixMic reprend le titre, le contenu, l'avatar, la durée, l'opacité et le son de la notification. Les alertes d'appel sont affichées en lecture seule : MixMic n'envoie aucune commande de réponse à Discord.

MixMic reçoit les notifications sur `127.0.0.1`. Les préférences des serveurs, catégories, salons et fils restent dans Discord. Le filtrage strict des messages privés individuels et des serveurs non muets dépend de la modification locale du plugin XSOverlay. L’archive MixMic ne modifie pas Discord et ne contient pas cette modification. Avec le plugin standard, la montre reprend les notifications transmises par celui-ci.
