# Korvi 1.3 · Installer et utiliser Korvi Manager

[Télécharger Korvi pour Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3/Korvi-Manager-v1.3-setup.exe) · [Version 1.3 sur GitHub](https://github.com/MIMOMODE/korvi/releases/tag/v1.3) · [Notes de version](RELEASE-1.3.md) · [English](GUIDE.md) · [العربية](README.txt)

**Si tu télécharges uniquement depuis FitGirl, DODI ou Online-Fix, tu n’as rien à activer.** Le bouton sur la fiche, la sélection des fichiers et langues, la file par jeu et le choix de JDownloader restent disponibles. Les trois options de la section **Navigateur** sont désactivées à la première installation. Elles utilisent Korvi Manager directement.

## Installer ou mettre à jour sur Windows x64

Le fichier **Korvi-Manager-v1.3-setup.exe** contient Manager et l’extension. Tu n’as pas besoin des archives du code source proposées par GitHub. [Vérifie le programme](GUIDE.md#verify-a-download) avec les empreintes et la signature du projet dans les [notes de version](RELEASE-1.3.md).

1. Si tu mets Korvi à jour, laisse les transferts se terminer ou mets-les en pause, puis quitte Manager depuis l’icône près de l’horloge. Conserve le dossier `%LOCALAPPDATA%\Korvi`, tes dossiers de téléchargement et les fichiers partiels.
2. Lance le programme avec le même compte Windows. Dans **Browser**, choisis ton navigateur puis clique sur **Install and open** et **Copy path**. Pour Opera GX, choisis **Opera**.
3. Si l’extension est déjà chargée depuis le dossier de Korvi, recharge-la sur la page des extensions. Sinon, suis les instructions du tableau. Actualise ensuite les onglets ouverts.
4. Dans l’extension, choisis **Réglages → Ouvrir Korvi Manager** pour vérifier la connexion. Relance les transferts en pause. Si une source a changé ou ne permet pas la reprise, le fichier concerné peut devoir repartir de zéro.

| Navigateur | Page à ouvrir au besoin | Action |
| --- | --- | --- |
| Chrome, Opera ou Brave | `chrome://extensions/`, `opera://extensions/` ou `brave://extensions/` | Active le mode développeur, clique sur **Charger l’extension non empaquetée** et sélectionne le dossier `%LOCALAPPDATA%\Korvi\extension`. |
| Zen ou Firefox | `about:debugging#/runtime/this-firefox` | Clique sur **Charger un module complémentaire temporaire**, colle le chemin `%LOCALAPPDATA%\Korvi\firefox\manifest.json` puis clique sur **Ouvrir**. |

Dans **Démarrer → Korvi**, **Korvi Manager** ouvre la file. **Korvi Setup** sert à ajouter un autre navigateur ou à réparer les fichiers. Zen et Firefox retirent le module temporaire à chaque redémarrage du navigateur. Utilise **Reload Korvi in Zen** ou **Reload Korvi in Firefox**, puis recharge le même fichier. Aucune réinstallation de Manager n’est nécessaire.

| Charger le dossier dans Chrome | Retrouver le fichier dans Zen |
| --- | --- |
| ![Chemin du dossier à sélectionner dans Chrome](setup-chrome.png) | ![Chemin du fichier manifest.json pour Zen](setup-zen.png) |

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
- **Folder name** nomme le dossier du lot. **Category → Set folders** permet d’affecter un dossier aux nouveaux imports de chaque catégorie. **Reset** revient au dossier général. Termine avec **Save folders**. Les anciens transferts gardent leur emplacement.
- Vérifie le nombre affiché sur le bouton **Queue**, puis clique dessus. Déplie le lot dans Manager pour suivre chaque fichier.

![Import des liens avec une URL répétée et un fichier à nommer](manager-links.png)

## Utiliser le navigateur

Ouvre **Réglages → Navigateur** dans l’extension. Les trois fonctions sont indépendantes.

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

Pour revenir au fonctionnement initial, désactive les trois options. La désactivation de la prise en charge automatique retire les autorisations de sites de cette fonction. L’autorisation de téléchargement peut aussi servir à récupérer une pièce jointe torrent. Les paramètres de téléchargement des jeux restent séparés.

## Enregistrer une vidéo

Pour un lien direct MP4 ou WebM, choisis **Add download**. Pour assembler un MKV à partir d’une vidéo à la demande ou exporter une piste audio, installe séparément FFmpeg et FFprobe. Les directs, flux chiffrés et contenus protégés par DRM sont exclus. Enregistre uniquement les vidéos auxquelles tu as droit.

1. Choisis une compilation Windows depuis [la page de téléchargement de FFmpeg](https://ffmpeg.org/download.html), par exemple [Windows Essentials](https://www.gyan.dev/ffmpeg/builds/). Vérifie l’empreinte publiée de l’archive et décompresse-la dans un emplacement stable.
2. Ouvre **Media** (Ctrl+M) → **Audio tools → Choose tools**. Sélectionne le dossier `bin` contenant `ffmpeg.exe` et `ffprobe.exe`. Vérifie le chemin et les empreintes avant de confirmer. Les empreintes des deux fichiers diffèrent de celle de l’archive.
3. Manager vérifie les deux exécutables approuvés avant utilisation. Après leur mise à jour, sélectionne-les et vérifie-les à nouveau. **Disable** oublie cette association.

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
