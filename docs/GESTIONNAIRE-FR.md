# Korvi 1.3.1 · Installer et utiliser Korvi Manager

[Télécharger Korvi pour Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe) · [Version 1.3.1 sur GitHub](https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1) · [Notes de version](RELEASE-1.3.1.md) · [English](GUIDE.md) · [العربية](README.txt)

**Si tu télécharges uniquement depuis FitGirl, DODI ou Online-Fix, tu n’as rien à activer.** Le bouton sur la fiche, la sélection des fichiers et langues, la file par jeu et le choix de JDownloader restent disponibles. Les boutons MP4 et MP3 utilisent Korvi Manager et demandent ton autorisation avant de s’afficher sur les sites.

**Tu utilises déjà la version 1.3 ?** Mets tes transferts en pause, quitte Manager depuis la zone de notification et lance le nouvel installateur. Recharge ensuite Korvi dans ton navigateur. Conserve les anciens dossiers et les fichiers partiels pour retrouver ta progression.

## Installer ou mettre à jour sur Windows x64

Le fichier **Korvi-Manager-v1.3.1-setup.exe** contient Manager et l’extension. Tu n’as pas besoin des archives du code source proposées par GitHub. [Vérifie le programme](GUIDE.md#verify-a-download) avec les empreintes et la signature du projet dans les [notes de version](RELEASE-1.3.1.md).

1. Si tu mets Korvi à jour, laisse les transferts se terminer ou mets-les en pause, puis quitte Manager depuis l’icône près de l’horloge. Conserve le dossier `%LOCALAPPDATA%\Korvi`, tes dossiers de téléchargement et les fichiers partiels.
2. Garde ta connexion Internet pour la [configuration automatique des outils](#configuration-automatique-des-outils-multimédias). Prévois environ 181 Mo de téléchargement et au moins 400 Mio libres sur le disque Windows. Lance le programme avec le même compte Windows. Dans **Browser**, choisis ton navigateur. Pour Opera GX, choisis **Opera**. Pour changer le dossier des prochains téléchargements, clique sur **Choose** à côté de **Folder for new downloads**, puis sur **Install and open**. Les transferts déjà dans ta file gardent leur emplacement.
3. Attends le message **Manager and media tools ready**. Si l’extension est déjà chargée depuis le dossier de Korvi, recharge-la sur la page des extensions. Sinon, clique sur **Copy path** et suis les instructions du tableau. Actualise ensuite les onglets ouverts.
4. Dans l’extension, choisis **Réglages → Ouvrir Korvi Manager** pour vérifier la connexion. Relance les transferts en pause. Si une source a changé ou ne permet pas la reprise, le fichier concerné peut devoir repartir de zéro.

| Navigateur | Page à ouvrir au besoin | Action |
| --- | --- | --- |
| Chrome, Opera ou Brave | `chrome://extensions/`, `opera://extensions/` ou `brave://extensions/` | Active le mode développeur, clique sur **Charger l’extension non empaquetée** et sélectionne le dossier `%LOCALAPPDATA%\Korvi\extension`. |
| Zen ou Firefox | `about:debugging#/runtime/this-firefox` | Clique sur **Charger un module complémentaire temporaire**, colle le chemin `%LOCALAPPDATA%\Korvi\firefox\manifest.json` puis clique sur **Ouvrir**. |

Dans **Démarrer → Korvi**, **Korvi Manager** ouvre la file. **Korvi Setup** sert à ajouter un autre navigateur ou à réparer les fichiers. Zen et Firefox retirent le module temporaire à chaque redémarrage du navigateur. Utilise **Reload Korvi in Zen** ou **Reload Korvi in Firefox**, puis recharge le même fichier. Aucune réinstallation de Manager n’est nécessaire.

| Charger le dossier dans Chrome | Retrouver le fichier dans Zen |
| --- | --- |
| ![Chemin du dossier à sélectionner dans Chrome](setup-chrome.png) | ![Chemin du fichier manifest.json pour Zen](setup-zen.png) |

## Choisir les fichiers FitGirl

Ouvre la fiche avec **Télécharger avec Korvi** ou colle son adresse dans **Extraction**. Si la fiche propose des packs séparés, la fenêtre de Korvi attend ton choix avant de contacter les hébergeurs. Les préférences s’appliquent à la sélection de départ. Les jeux ajoutés à la file utilisent tes réglages habituels.

- **Jeu** regroupe les fichiers de base. Une langue déjà intégrée au jeu reste incluse.
- **Langues** permet de choisir des packs entiers. Un fichier partagé par deux langues reste indivisible.
- **DLC** regroupe les extensions identifiées par leur nom. **Non proposé** signifie qu’aucun pack distinct n’a été identifié.
- **Options** regroupe notamment le multijoueur et les bonus.

Clique sur la flèche pour voir les packs. La case d’une catégorie coche ou décoche tout son contenu. Sur la fiche illustrée, le jeu seul compte 145 fichiers. Le français en ajoute 4 et le multijoueur 52. Korvi exclut l’exécutable isolé avant l’envoi du lot.

Pour prendre uniquement le jeu et le français, laisse **Jeu** coché. Décoche **Langues**, **Options** et les éventuels **DLC**. Déplie **Langues**, puis coche **Français**. Les quatre parties sont sélectionnées ensemble.

| Choisis le français | Vérifie les 149 fichiers sélectionnés |
| --- | --- |
| ![Le pack Français et ses quatre parties cochées](fitgirl-languages-fr.png) | ![145 fichiers de base, quatre fichiers de langue et aucune option](fitgirl-selection-fr.png) |

**Liens seuls** recherche les liens de la sélection sans démarrer le transfert. **Démarrer dans Korvi Manager** les recherche puis envoie le lot complet. Le compteur indique le nombre de fichiers. La taille en gigaoctets dépend du contenu des packs.

Garde le navigateur ouvert pendant les comptes à rebours de FileKeeper. Sur un gros lot, la recherche peut durer plusieurs minutes avant que Manager affiche la première ligne. En 4G, cette vérification consomme aussi des données. L’option torrent peut inclure les packs décochés.

### Relancer les parties en échec

Si un lien fonctionne dans le navigateur mais donne une erreur HTTP 403 dans Manager, l’hébergeur peut exiger une session vérifiée ou un nouveau lien. Garde **Chercher les parties manquantes sur FileKeeper puis DataNodes** coché avant d’envoyer le lot. Si le serveur refuse une partie, Manager peut alors essayer la même archive sur FileKeeper. Le site impose son propre compte à rebours pour chaque fichier.

- Si le lot est déjà en échec, ouvre son menu **… → Retry**. Les parties terminées restent en place.
- Pour une partie manquante, clique sur **DataNodes → Korvi** et autorise l’accès facultatif aux téléchargements. Garde l’onglet ouvert. Korvi attend que DataNodes active son bouton gratuit. Termine toute vérification demandée par le site. Si le bouton reste affiché après le décompte, clique dessus.
- Korvi surveille uniquement la dernière partie ouverte, pendant 15 minutes. Dès qu’il reconnaît son téléchargement, il le met en pause dans le navigateur et importe le lien. Si tu avais cliqué sur **Démarrer** dans le sélecteur, le lot part dans Manager une fois la sélection complète, sans changement de sélection, dans les 15 minutes suivant la demande. Sinon, clique sur **Démarrer** quand tous les liens sont prêts.
- Si l’import automatique échoue, mets la partie en pause dans le navigateur et clique sur **Importer le lien DataNodes** dans Korvi. Si le navigateur a déjà terminé le fichier, évite de le lancer une deuxième fois.
- Si seul un pack facultatif manque, décoche-le dans **Options** pour lancer le jeu de base. Une archive en plusieurs parties exige toutes ses parties.

## Utiliser DataNodes uniquement

1. Choisis **Korvi Manager** dans les réglages de l’extension. Dans **Extraction**, colle un lien DataNodes par ligne avec le nom du fichier à la fin, comme dans cet exemple fictif `https://datanodes.to/example01/Archive.part01.rar`.
2. Clique sur **Extraire les liens**, vérifie les fichiers cochés puis clique sur **Démarrer dans Korvi Manager**. Une liste collée utilise **DataNodes uniquement**. Ce mode est aussi disponible quand chaque fichier sélectionné possède un lien DataNodes correspondant.
3. Garde l’onglet ouvert. Le navigateur peut demander une autorisation pour Korvi et une autre pour les téléchargements multiples du site. Termine les éventuels contrôles de DataNodes.

Korvi traite les pages une par une. Il suspend la copie du navigateur dès qu’il reconnaît le fichier. Un petit fichier peut finir dans le navigateur avant cette pause. Le lot part dans Manager une fois tous les liens prêts. Vérifie que le compteur d’octets augmente pour chaque fichier.

Le suivi dure **15 minutes pour l’ensemble du lot**. Réduis la sélection si les délais du site sont trop longs. Ferme l’onglet DataNodes pour arrêter la collecte. Dans ce mode, Korvi ne passe pas par FileKeeper, même pour renouveler un lien.

## Garder tes réglages de jeu

Dans l’extension, choisis le gestionnaire, les langues du jeu et les fichiers facultatifs sous **Réglages → Téléchargements**. Utilise **Télécharger avec Korvi** sur la fiche ou colle une adresse dans **Extraction**. Pour plusieurs jeux, ajoute jusqu’à 40 fiches dans **File**, une adresse par ligne. Garde le navigateur ouvert pour le renouvellement des liens compatibles.

Avec Korvi Manager, le démarrage automatique des torrents est activé par défaut pour les fiches DODI et Online-Fix compatibles. Les pairs peuvent voir ton adresse IP et recevoir des données. Désactive cette option avant d’ajouter une fiche si tu souhaites vérifier le torrent. Télécharge uniquement les contenus auxquels tu as droit. Une empreinte correcte ne garantit pas qu’un fichier est sûr.

## Ajouter un fichier ou une liste

Dans Manager, **Add download** (Ctrl+N) ajoute un fichier HTTPS ou un torrent. **Import links** (Ctrl+I) accepte du texte collé ou déposé et un fichier TXT local. Tu peux aussi déposer un fichier torrent ou un média local sur la fenêtre principale.

Utilise une adresse par ligne. Le caractère `|` permet de donner un nom à une adresse qui ne contient pas de nom de fichier. Voici une liste fictive pour essayer les contrôles sans lancer de téléchargement.

```text
# Les lignes de commentaire sont ignorées
https://example.org/field-recording.wav
https://example.org/notes.pdf
https://example.org/notes.pdf
https://example.org/download?id=42 | Transcription.pdf
```

- La limite est de **3 000 liens** et de **4 Mio** par fichier TXT. Utilise UTF-8. Les doublons de lien et de nom, les adresses invalides et les noms manquants sont indiqués par ligne.
- Pour retrouver les noms et les tailles, clique sur **Check headers**. Manager interroge les serveurs indiqués dans la liste, jusqu’à quatre liens à la fois. **Stop checks** interrompt la recherche. La saisie manuelle d’un nom garde la priorité.
- Modifie la colonne **File name** ou corrige le texte. Coche **Queue valid links only** uniquement si tu veux ignorer les lignes signalées.
- **Folder name** nomme le dossier du lot. Pour une liste de médias, **Batch name** nomme le lot dans la file. Korvi range les pistes dans **Music** et les vidéos dans **Videos**. Pour personnaliser ces emplacements, utilise **Category → Set folders**, puis **Save folders**. Si un nom existe déjà, Korvi ajoute un numéro au nouveau fichier.
- Vérifie le nombre affiché sur le bouton **Queue**, puis clique dessus. Déplie le lot dans Manager pour suivre chaque fichier.

![Import des liens avec une URL répétée et un fichier à nommer](manager-links.png)

### Voir les connexions et comprendre un blocage

Déplie le lot et clique sur **… → Connections** à côté du fichier. Chaque ligne indique le serveur, la réponse HTTP, la plage d’octets, le volume reçu et le débit. Une connexion réutilisée peut ne pas afficher d’adresse IP. La liste se vide quand le transfert se termine. Les adresses des pairs BitTorrent restent masquées.

![Deux connexions HTTPS actives sur des plages différentes du même fichier](connections.png)

Si Manager bloque un torrent, lis le nom du fichier dans le message ou dans **Details**. Un seul script ou raccourci peut bloquer tout le torrent. Choisis une source qui ne contient pas ce fichier.

## Utiliser le navigateur

Ouvre **Réglages → Navigateur** dans l’extension. Ces fonctions sont indépendantes des boutons sur les lecteurs.

| Option | Utilisation |
| --- | --- |
| Menu du clic droit | Sur un lien HTTPS, une image ou un média, choisis **Télécharger avec Korvi**. Vérifie le domaine et le nom. Si le nom reste inconnu, Manager permet de le compléter. |
| Médias de cet onglet | Clique sur le bouton vidéo en haut de l’extension. Il inspecte le document principal de l’onglet choisi. Sélectionne une des sources visibles. |
| Téléchargements du navigateur | Autorise l’accès aux téléchargements, puis ajoute les domaines voulus sous **Règles par site**. Sans règle applicable, le navigateur continue son téléchargement. |

<img src="popup-browser.png" width="365" alt="Réglages du navigateur avec deux options activées"> <img src="popup-media.png" width="365" alt="Liste de médias d’essai dans l’extension">

Pour essayer la prise en charge automatique, ajoute le domaine du fichier sans chemin, par exemple `downloads.example.org`. Si la page de départ utilise un autre domaine, ajoute-le également. Les autorisations couvrent les sous-domaines. Limite-les aux sites dont tu as besoin. La règle la plus précise pour le fichier l’emporte.

- Avec **Demander**, le téléchargement continue dans le navigateur tant que tu n’acceptes pas. Fermer la proposition le laisse continuer.
- Avec **Korvi**, le transfert commence sans question pour les fichiers admissibles. **Navigateur** crée une exception. **Par défaut** suit le choix général pour les domaines ajoutés.
- Pour les gros fichiers uniquement, fixe **Taille minimale (Mio)** à `50` et **Extensions à inclure** à `zip, pdf, mp4`, par exemple. Une taille inconnue ne passe pas un seuil positif. Un champ de types vide accepte tous les formats pris en charge.

Le navigateur met le fichier en pause pendant que Manager vérifie les premiers octets et sa destination. L’extension annule cette copie uniquement après confirmation de l’enregistrement dans la file. Si le gestionnaire est indisponible, que le créneau de téléchargement est fermé ou que le serveur ne fournit pas de fichier exploitable, le navigateur garde le transfert. Un petit fichier peut déjà être terminé. En cas d’accusé incertain, vérifie les deux files avant de relancer.

Le transfert automatique exige une requête GET publique en HTTPS et une correspondance fiable avec le téléchargement. Il écarte notamment les transferts privés, les redirections, les formulaires POST, les liens locaux, les programmes, les torrents et les sources de jeux gérées séparément. Korvi ne transmet aucun cookie ni en-tête d’authentification au gestionnaire. Une adresse signée peut elle-même contenir un secret. Évite de la publier dans un rapport.

Pour arrêter les transferts automatiques, désactive **Téléchargements du navigateur**. Les sites également autorisés pour les boutons MP4 et MP3 peuvent conserver leur accès. L’autorisation de téléchargement peut aussi servir à récupérer une pièce jointe torrent. Les paramètres de téléchargement des jeux restent séparés.

## Configuration automatique des outils multimédias

Garde ta connexion Internet pendant l’installation. Après le clic sur **Install and open**, Korvi télécharge et vérifie FFmpeg, FFprobe, yt-dlp et sa propre copie de Node.js. Il configure ces quatre programmes pour ton compte Windows sans modifier le PATH du système. Tu peux lancer ton premier téléchargement sans sélectionner de fichiers ni de dossiers.

![Téléchargement de FFmpeg et FFprobe pendant l’installation pour Chrome](setup-media-progress.png)

Korvi réutilise les composants déjà vérifiés. L’option [d’installation silencieuse](GUIDE.md#automatic-media-setup) permet de mettre à jour Korvi et ses outils sans ouvrir la fenêtre de configuration. Le navigateur conserve le contrôle des autorisations.

Si le téléchargement des outils échoue, vérifie ta connexion et l’espace disponible, puis clique sur **Retry tools** dans Korvi Setup. Cette action reprend la configuration des outils sans réinstaller Manager. Laisse les outils dans `%LOCALAPPDATA%\Korvi\tools`.

![Bouton Retry tools après une coupure réseau pendant l’installation](setup-media-retry.png)

<details>
<summary>Choisir tes propres outils</summary>

Dans **Media → YouTube tools**, sélectionne [yt-dlp.exe](https://github.com/yt-dlp/yt-dlp/releases/latest), [Node.js](https://nodejs.org/en/download/) 22 ou plus récent ou [Deno](https://docs.deno.com/runtime/getting_started/installation/) 2.3 ou plus récent, puis le dossier contenant `ffmpeg.exe` et `ffprobe.exe`. Vérifie les chemins et les empreintes avant de confirmer. Si tu remplaces un programme, approuve-le à nouveau.

Pour changer uniquement FFmpeg et FFprobe, ouvre **Media → Audio tools → Choose tools** et sélectionne leur dossier commun. Choisis une [version Windows de FFmpeg](https://ffmpeg.org/download.html) provenant d’une source fiable.

</details>

## Télécharger depuis un lecteur

Utilise ces boutons uniquement pour les contenus que tu as le droit de télécharger. Le navigateur demande ton autorisation quand tu les actives pour la première fois sur un site ou sur tous les sites HTTPS.

1. Sur une page avec un lecteur, ouvre **Korvi → Réglages → Navigateur**. Active **Sur ce site** ou **MP4 et MP3 sur tous les sites HTTPS** et accepte la permission du navigateur. Sur YouTube, tu peux aussi ouvrir Korvi et choisir **Afficher sur ce site**.
2. Lance la lecture. Si la page contient plusieurs lecteurs, survole celui qui t’intéresse. Clique sur **MP4** pour la vidéo avec son ou sur **MP3** pour la piste audio. La croix réduit la barre et le bouton **K** la réaffiche.
3. Suis le transfert dans Manager. Le mode Gaming le reporte. Prévois de la place pour la source et le résultat.

<img src="player-video.png" width="650" alt="Boutons MP4 et MP3 dans un lecteur vidéo">

<img src="player-audio.png" width="460" alt="Boutons MP4 et MP3 au-dessus du lecteur audio">

<img src="popup-youtube.png" width="354" alt="Titre de la vidéo YouTube, durée et raccourci Show on this site dans Korvi">

Sur un lecteur audio seul, le MP4 contient uniquement du son. Une vidéo muette ne produit pas de MP3. La conversion MP3 utilise 320 kbit/s et conserve sans réencodage les pistes déjà en MP3.

Si la barre manque, autorise aussi le site du lecteur intégré et recharge la page. Les liens directs et les listes HLS ou DASH à la demande compatibles sont pris en charge. Les directs, les contenus protégés et les vidéos exigeant une connexion ne fonctionnent pas. Certaines adresses temporaires `blob:` ne permettent pas d’identifier le fichier.

**YouTube reste à 0 octet ?** Après une erreur HTTP 403 ou 410, Manager recherche une fois des liens valides. Il reprend un fichier partiel uniquement si les pistes correspondent toujours. Si le transfert affichait déjà **Failed** avant la mise à jour, vérifie qu’il n’est pas en double dans la file puis clique une fois sur **Retry**.

Pour retirer les boutons, désactive l’option globale et supprime les sites autorisés individuellement. Pour révoquer l’accès global, vérifie aussi les autorisations de Korvi dans le navigateur.

## Enregistrer une vidéo

Pour un lien direct MP4 ou WebM, choisis **Add download**. Korvi configure FFmpeg et FFprobe pendant l’installation. Les directs, flux chiffrés et contenus protégés par DRM sont exclus. Enregistre uniquement les vidéos auxquelles tu as droit.

Pour un flux HLS ou DASH à la demande, sélectionne-le dans **Médias de cet onglet** ou utilise **Media → Video link**. Colle l’adresse du manifeste `.m3u8` ou `.mpd`, puis clique sur **Inspect**. Choisis une définition, une piste audio et éventuellement des sous-titres compatibles. La liste des pistes s’adapte à la définition. Modifie le nom du MKV puis clique sur **Queue video**.

![Sélection d’une variante HLS et des pistes compatibles](manager-video.png)

La taille est une estimation quand le manifeste donne une durée et un débit. Manager vérifie les segments sauvegardés lors de la reprise. Si le manifeste change, il évite de mélanger des versions différentes. Inspecte alors le nouveau lien. Prévois de l’espace pour les pistes temporaires et le fichier final.

Si la vidéo n’apparaît pas, le lecteur peut fonctionner dans un cadre intégré ou n’exposer qu’une adresse `blob:`. Korvi analyse uniquement les sources visibles dans le document principal. Certains manifestes complexes restent incompatibles.

## Extraire ou convertir l’audio

Dans **Media → Audio tools → Open media**, sélectionne un fichier local. Tu peux aussi déposer la vidéo sur Manager ou utiliser **Extract audio…** sur un fichier multimédia terminé. Choisis la piste, le format, puis **Export audio** et un nouveau chemin.

| Format | Quand le choisir |
| --- | --- |
| Original | Conserver la piste compatible sans réencodage. C’est le choix par défaut. |
| MP3 à 320 ou 192 kbit/s | Écouter sur des appareils compatibles MP3. |
| AAC à 256 ou 128 kbit/s, Opus à 192 ou 96 kbit/s | Réduire le volume selon le lecteur cible. |
| FLAC ou WAV PCM 24 bits | Faire du montage ou archiver. Ces formats ne restaurent pas les détails déjà perdus. |

![Pistes française et anglaise dans l’outil audio](manager-audio.png)

L’original est conservé. Le mode **Gaming** reporte les téléchargements HLS et DASH, la conversion et l’extraction. Une conversion interrompue par ce mode recommence après sa désactivation tant que la fenêtre reste ouverte. L’export audio local ne reprend pas après fermeture de Manager.

## Comprendre une attente ou une erreur

- Un lot peut être enregistré en attente du créneau choisi sous **Settings → Schedule**. Déplie le lot pour voir quel fichier attend une nouvelle tentative. Une erreur HTTP 429 peut imposer un délai commun aux transferts du même serveur.
- Pour vérifier une erreur, ouvre **… → Details → Diagnostics**. Relis l’aperçu puis clique sur **Copy report**. Le rapport contient des compteurs, le mode et une catégorie d’erreur. Il exclut les adresses, noms de fichiers, identifiants, chemins et réponses brutes des serveurs. Rien n’est envoyé automatiquement.
- **Full speed** autorise jusqu’à 16 connexions par fichier quand le serveur prend en charge les plages d’octets. Les fichiers de 24 Mio ou moins utilisent normalement une seule requête. L’ensemble du moteur HTTPS partage un plafond de 32 réponses ouvertes et de 16 par hôte. Les segments vidéo ont des limites supplémentaires. Le débit réel dépend du serveur, du réseau et du disque.
- Sur une série de gros fichiers comparables, Manager peut essayer deux fois moins de connexions après deux transferts stables d’au moins huit secondes. Si le débit utile baisse de plus de 5 %, il revient à la limite précédente pour le fichier suivant. Cette observation temporaire reste en mémoire. Elle ne change ni le découpage des fichiers repris ni le débit choisi en Gaming.

Consulte les [mesures locales](BENCHMARK-MEDIA.md), les [essais de validation](TESTING.md) et la [feuille de route](PLAN-GESTIONNAIRE-FR.md).
