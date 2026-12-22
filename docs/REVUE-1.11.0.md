# Revue locale de MixMic 1.11.0

## Périmètre

Recherche des références de versions et des incohérences dans les sources, les ressources, les notices et la procédure de publication. Lecture ciblée des chemins de rendu OpenVR, d’entrée, de capture audio, de lecture Windows, de personnalisation, de suivi et de mise à jour. Exécution locale des six suites prévues par le workflow GitHub. Cette revue ne couvre pas chaque ligne de code ni les pilotes installés chez les utilisateurs.

## Corrections

| Constat | Changement |
| --- | --- |
| Les variantes de Roboto Flex utilisées pour les libellés restent statiques. | Les chiffres de l’heure interpolent désormais les contours de la police au réveil et lors des interactions. Les textes longs gardent une largeur stable. |
| Le cadran entier pouvait être recalculé alors que seule la musique changeait. | En vue musicale stable sans pointeur, seul le rectangle de la tuile musicale est redessiné et transmis à la texture D3D11. Les réessais utilisent une image complète. |
| La capsule pouvait perdre ses chiffres avant l’arrivée du cadran suivant. | Le fondu suit la visibilité du cadran entrant. Un contrôle échantillonne les trois cadrans non musicaux toutes les 25 ms pendant l’ouverture. |
| La phase de l’onde sautait au bouclage. | Les deux composantes de l’onde ont la même période. L’analyse suit sa propre échéance pour éviter de sauter une mesure à chaque rafraîchissement de 33 ms. |
| Windows peut sélectionner un autre lecteur lorsque la source choisie est inactive. | Quand l’identifiant du lecteur ne correspond pas à celui de l’application choisie, la montre suspend le visualiseur. Le câble virtuel reste une source distincte. |
| Une réponse GitHub 404 était interprétée comme une absence de mise à jour. | Un message signale la version introuvable. Un horodatage futur ne bloque plus durablement la recherche. Masquer un rappel permet les vérifications ultérieures pendant la même session. |
| Le guide attribuait à l’heure et aux outils le même geste. | La date et les quatre points ouvrent les outils. L’heure replie le cadran musical lorsque Smart Glance est actif. Les réglages du poignet sont accessibles depuis les pages Paroles et Affichage. |

## Mesures hors casque

- Les 689 contrôles de la montre, les 199 contrôles de placement, les 4 246 contrôles des ressorts et les 147 contrôles de voix passent. Les essais de fond personnalisé et de récupération après fermeture normale ou interruption passent également.
- Le cadran statique n’a déclenché aucun nouveau dessin sur 600 appels simulés. La dernière génération de l’aperçu a pris en moyenne 3,60 ms de dessin par image sur 883 images, sans compter la transmission au casque. Les images, le ralenti, la boucle et les quatre réveils ont été vérifiés.
- L’analyse audio lit 1 024 échantillons stéréo par canal sur demande. Le traitement fréquentiel reste hors du rappel audio. Le silence numérique saute la transformée. La demande expire au bout d’une seconde sans renouvellement. Les cadences visées pour le visualiseur sont 30 Hz de jour, 20 Hz de nuit et 15 Hz dans la capsule.
- Le numéro 1.11.0 concorde entre les métadonnées de l’exécutable, l’archive et les notes. Le ZIP contient `MixMic/MixMic.exe`, son fichier de configuration, le modèle ONNX et les notices. Son empreinte SHA-256 concorde avec le fichier associé.

## À valider ou compléter

- **SteamVR et VRChat** — contrôler sur casque les passages répétés entre veille et lecture, les pertes de suivi, les deux poignets, le tableau de bord ouvert puis fermé, les fonds personnalisés et le chemin de secours sans D3D11. Mesurer la régularité des images et la charge CPU/GPU dans le jeu. Les tests de rendu ne permettent pas de conclure à l’absence de scintillement dans le compositeur.
- **Audio** — l’aperçu injecte un signal synthétique. Valider sur le PC de jeu le passage de Spotify à un navigateur, la pause, la reprise, VB-Cable et l’absence d’envoi au micro lorsque celui-ci est coupé. Les identifiants de session Windows peuvent varier selon le lecteur.
- **Langues** — les nouveaux écrans ont leurs libellés français et anglais. Les douze catalogues supplémentaires ne couvrent pas encore toutes les nouvelles chaînes. Le texte manquant apparaît en anglais.
- **Mises à jour** — les réponses de l’API ont été simulées. La mise à niveau depuis GitHub vers cette archive reste à vérifier après publication.

Voir aussi [le rendu de la montre](MOTION.md) et [la planche Smart Glance](screenshots/fr/smart-glance.png).
