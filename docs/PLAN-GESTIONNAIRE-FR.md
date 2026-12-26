# Korvi comme gestionnaire de téléchargements généraliste

**État de Korvi 1.3** — Les fonctions des cinq étapes sont disponibles dans la [version 1.3](https://github.com/MIMOMODE/korvi/releases/tag/v1.3). Le [guide pratique](GESTIONNAIRE-FR.md) présente les réglages et limites actuels. Les critères ci-dessous restent des objectifs de validation pour les prochaines versions. Les [mesures locales](BENCHMARK-MEDIA.md) concernent un serveur simulé.

Le parcours FitGirl, DODI et Online-Fix garde la priorité. Les téléchargements ordinaires demandent une autorisation par domaine. Le module Gecko reste temporaire tant que le XPI n’est pas signé. Les directs et les contenus protégés restent hors du périmètre de la version 1.3. Le réglage des connexions réagit aux limitations de l’hôte et compare les débits des transferts successifs. Ses seuils sont couverts par des tests à horloge simulée. Leur effet sur différents réseaux reste à mesurer.

## Principes retenus

Livrer d’abord **Télécharger avec Korvi** sur un clic droit, avec un vrai accusé de réception du gestionnaire. Ajouter ensuite la prise en charge facultative des téléchargements ordinaires. Réserver le traitement vidéo et audio à un module local chargé à la demande. Un utilisateur qui télécharge uniquement des fichiers garde une application légère.

Conserver une seule installation Windows, avec des accès distincts à Korvi Manager, Korvi Setup et au rechargement du module temporaire. Pour Zen et Firefox, obtenir une signature Mozilla avant de présenter le module comme permanent. Une distribution [non répertoriée](https://extensionworkshop.com/documentation/publish/signing-and-distribution-overview/) permet de conserver la distribution chez Korvi. Tester le XPI signé après deux redémarrages et lors d’une mise à jour.

## Parcours visés

| Situation | Ce que fait Korvi | Si la source est incompatible |
| --- | --- | --- |
| Clic droit sur un PDF, une archive ou une image | Propose le nom, la taille connue, le dossier et la file de destination. | Laisse l’utilisateur ouvrir le lien dans son navigateur. |
| Téléchargement lancé par le navigateur | Propose une prise en charge selon les règles du site, du type et de la taille. | Laisse le navigateur terminer le fichier si Manager ne confirme pas. |
| Collage de 150 liens | Signale les doublons, fichiers sans nom et liens invalides avant l’envoi. Propose un dossier commun et un choix explicite des lignes valides. | Conserve la liste et permet de corriger la ligne qui bloque. |
| Vidéo accessible et autorisée | Affiche les résolutions réellement disponibles, la piste sonore, les sous-titres et une taille estimée si elle est calculable. | Explique la limite, par exemple un flux protégé ou une source temporaire sans URL exploitable. |
| Vidéo locale vers audio | Choix de la piste, aperçu du format et de la taille, puis extraction de l’original ou conversion. | Conserve le fichier source et un diagnostic exploitable. |

## Étape 1 — Fichiers et liens directs

1. Ajouter le menu contextuel sur les liens et médias. Proposer aussi le collage multiple dans Manager, un import TXT et le glisser-déposer. L’utilisateur choisit les dossiers par catégorie et les actions anti-doublon.
2. Réutiliser le moteur HTTPS existant. Déterminer le nom à partir de `Content-Disposition`, puis de l’URL. Garder le nom modifiable. Vérifier les noms réservés, la longueur du chemin et la cohérence entre type annoncé et contenu. En cas de doute, afficher une demande de nom ou laisser le navigateur gérer le fichier.
3. Conserver la vérification des redirections, des destinations publiques et des types à risque. Ne jamais lancer automatiquement le fichier reçu. Laisser la vérification de Windows active.
4. Ajouter un identifiant de demande durable et une commande de consultation par identifiant. Le gestionnaire confirme uniquement après enregistrement durable de la file. Après perte d’un accusé, consulter la demande existante avant toute répétition.
5. Afficher séparément **Ajouté**, **Programmé**, **En attente de l’hôte**, **En transfert**, **À vérifier** et **Terminé**. Ne déclarer le démarrage qu’à réception de données. Si la taille manque, afficher les octets reçus et le nombre de fichiers terminés.

**Critère de livraison.** Tester sur chaque navigateur une requête simple, la même requête envoyée deux fois, un accusé perdu, un nom absent, une redirection, une erreur de disque, une reprise après redémarrage et 150 puis 300 liens. Aucun téléchargement silencieusement perdu et aucune double écriture.

## Étape 2 — Prise en charge automatique, sur activation

- Trois choix par site avec priorité à la règle la plus précise. **Navigateur**, **Demander**, **Korvi**. Commencer avec **Demander** après activation. Conserver une action immédiate **Garder dans le navigateur**.
- Demander la permission de gérer les téléchargements seulement à l’activation. Pour les fichiers HTTPS admissibles, tenter une pause côté navigateur, vérifier que Manager accepte la source et a bien démarré la réception dans un délai court, puis annuler le doublon du navigateur. Si la pause échoue, le fichier a déjà fini, le gestionnaire est indisponible, l’horaire bloque ou l’accusé est incertain, interrompre la prise en charge et restaurer le navigateur. Un délai d’expiration côté Manager doit annuler un transfert provisoire orphelin.
- Écarter les formulaires POST, liens `blob:` ou `data:`, contenus liés à une session privée, fichiers déjà jugés dangereux, téléchargements de Korvi lui-même et demandes générées par l’extension. Ne jamais exporter les cookies ou les en-têtes d’authentification vers Manager. Ne pas activer la prise en charge en navigation privée par défaut.
- Utiliser les API de [menus de Chrome](https://developer.chrome.com/docs/extensions/reference/api/contextMenus) et de téléchargements [Chrome](https://developer.chrome.com/docs/extensions/reference/api/downloads) et [Firefox](https://developer.mozilla.org/en-US/docs/Mozilla/Add-ons/WebExtensions/API/downloads). La notification de création peut arriver après le début du transfert. Prévoir une voie de secours pour les petits fichiers qui finissent immédiatement. Ne pas dépendre de [webRequestBlocking](https://developer.chrome.com/docs/extensions/reference/api/webRequest) sous Manifest V3.

**Critère de livraison.** Surveiller les boucles et pertes entre navigateur et gestionnaire. Vérifier les scénarios de veille, fermeture du popup, panne du service, profil temporaire, révocation de permission, téléchargement très court et deux clics concurrents. Un seul propriétaire du fichier à la fin de chaque essai.

## Étape 3 — Vidéos accessibles

1. Commencer par les sources directes MP4 et WebM accessibles sans authentification. Un bouton **Médias de cet onglet** ne parcourt que la page choisie. Un indicateur discret sur le lecteur reste facultatif. Éviter l’observation permanente de tous les sites.
2. Ajouter ensuite les vidéos à la demande HLS et DASH non chiffrées. Lire les manifestes et regrouper les variantes par titre, définition, codec, langue et débit. Distinguer la taille annoncée d’une estimation. Une URL de lecteur seule ne garantit pas une source téléchargeable.
3. Télécharger les segments avec des limites globales et par hôte. Réutiliser les contrôles de destination sur chaque URL et redirection. Sauvegarder les numéros de segments et l’identité du manifeste. En cas d’expiration, vérifier la correspondance avant de réutiliser des données.
4. Assembler les pistes localement, contrôler la durée et la synchronisation, puis publier le fichier final par renommage. Si le format ne permet pas de conserver les codecs, proposer un autre conteneur. Reporter les directs en continu à une phase distincte.
5. Afficher **Flux protégé** ou **Accès requis** sur les contenus verrouillés. Aucun déchiffrement DRM, contournement d’accès ou récupération d’identifiants. Utiliser uniquement des médias que l’utilisateur est autorisé à enregistrer.

**Critère de livraison.** Jeu de médias de test produits pour le projet, avec deux pistes audio, sous-titres, segments manquants, URL expirée, coupure réseau, annulation et espace insuffisant. Contrôler le nombre de pistes, la durée et la lecture du début à la fin.

## Étape 4 — Audio et qualité

| Choix proposé | Usage |
| --- | --- |
| **Original** par défaut | Extraire la piste existante sans la réencoder si le conteneur le permet. Par exemple, conserver une piste AAC dans un fichier M4A ou Opus dans un conteneur compatible. |
| **MP3** | Compatibilité étendue. Choix de débit, dont 320 kbit/s si l’encodeur le permet. |
| **AAC ou Opus** | Proposer des profils adaptés à la taille et à l’appareil de lecture. |
| **FLAC ou WAV** | Travail audio ou archivage. Convertir une piste déjà compressée ne restaure pas les informations perdues. |

Employer [FFmpeg en copie de flux](https://ffmpeg.org/ffmpeg.html#Streamcopy) lorsque possible. Afficher le codec et le débit d’origine, ne jamais promettre une qualité supérieure à la source. Faire tourner le module facultatif en processus séparé, sur des fichiers locaux validés, avec arguments structurés, entrée réseau désactivée et temporaires isolés. Aucun remplacement de l’original sans action explicite. Contrôler la provenance et la signature du module, puis vérifier les [conditions de redistribution de la compilation choisie](https://www.ffmpeg.org/legal.html) avant intégration.

**Critère de livraison.** Comparer les paquets audio utiles avant et après une extraction sans réencodage. Pour une conversion, vérifier la piste, le nombre de canaux, la durée et la lecture. Tester aussi les vidéos muettes et les noms comportant des espaces ou des caractères arabes.

## Étape 5 — Performance et exploitation

- Garder un budget commun de connexions, de bande passante et d’écritures disque pour les fichiers et les segments. Tester 1, 2, 4, 8 et 16 connexions. Réduire la concurrence quand le débit plafonne ou quand l’hôte répond 429. Respecter les délais de l’hôte.
- En mode Gaming, limiter le débit, différer les conversions et l’extraction, regrouper les alertes et réduire les rafraîchissements. En mode Full speed, mesurer le débit réellement utile. Les petites ressources doivent pouvoir finir en une seule requête.
- Mesurer sur le même PC et le même serveur une série de petits fichiers, un fichier de plusieurs Gio et une vidéo segmentée. Faire cinq passages par mode, alterner les clients, relever médiane et p95, CPU, pic mémoire, erreurs, temps avant le premier octet et octets retéléchargés. Séparer les tests sur serveur contrôlé des tests Internet. Ne publier aucune promesse de vitesse avant ces mesures.
- Conserver les journaux localement. Retirer les paramètres d’URL, jetons et chemins personnels d’un rapport de diagnostic. Fournir un bouton de copie avec aperçu. Prévoir des tests d’installation par-dessus la version en cours, de reprise des transferts et de désactivation complète de chaque nouvelle fonction.

## Estimations initiales

| Lot | Estimation indicative pour une personne | Condition de passage |
| --- | --- | --- |
| Liens, noms, import et accusé de réception | 1 à 2 semaines | Reprise et dédoublonnage vérifiés |
| Prise en charge des téléchargements | 1 à 2 semaines | Retour au navigateur garanti en cas d’échec |
| Vidéos directes et extraction audio locale | 1 à 2 semaines | Lecture et conservation de la source vérifiées |
| HLS et DASH à la demande | 2 à 4 semaines | Reprise, pistes et synchronisation vérifiées |
| Compatibilité et mesures de performance | 1 à 2 semaines | Tests sur Chrome, Opera, Brave, Firefox et Zen |

Ces durées supposent la réutilisation du moteur actuel. Elles excluent les délais de signature des boutiques et la maintenance spécifique à certains sites. Le premier lot donne déjà un usage quotidien sans imposer de module multimédia.
