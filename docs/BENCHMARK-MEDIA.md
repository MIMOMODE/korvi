# Banc d’essai local des transferts et des médias

**Résultat principal.** Avec un plafond Gaming réglé à 32 Mio/s, le transfert de 96 Mio est passé de 4,00 à 26,23 Mio/s en médiane. Le moteur a récupéré le fichier en une requête et vérifié son empreinte SHA-256. Le plafond par défaut reste à 1 Mio/s.

Après correction, le banc a validé 75 transferts ou lots chronométrés, soit 660 requêtes simulées, sans erreur ni octet de contenu retéléchargé. Il a également vérifié cinq fois la mise en attente des vidéos HLS en mode Gaming. Le pic du processus de mesure a atteint 84,2 Mio, hors interface et processus FFmpeg et FFprobe. Le banc travaille dans un dossier isolé sans utiliser de téléchargement existant.

Ces résultats mesurent le moteur Windows sur des données synthétiques locales. Ils ne prédisent ni le débit Internet ni les performances relatives de Korvi et d’un autre client.

## Lecture des tableaux

Chaque paire indique **médiane / p95** sur cinq passages. Avec cinq valeurs, le p95 au rang supérieur correspond au maximum observé. Une valeur élevée est favorable pour le débit et défavorable pour un délai. Les pics mémoire donnent le maximum échantillonné sur les cinq passages. Le nombre de requêtes est celui d’un passage.

## Fichiers et vidéo

| 24 × 32 Kio | Premier octet (ms) | Fin (ms) | Mio/s | CPU (%) | Pic RAM (Mio) | Requêtes |
|:--|--:|--:|--:|--:|--:|--:|
| Balanced | 32,3 / 38,3 | 397,6 / 719,1 | 1,89 / 2,06 | 2,92 / 6,25 | 81,5 | 24 |
| Full speed | 27,4 / 33,3 | 309,2 / 377,2 | 2,43 / 2,59 | 2,53 / 4,49 | 84,3 | 24 |
| Gaming | 30,4 / 31,9 | 857,0 / 913,0 | 0,88 / 0,94 | 0,68 / 1,70 | 83,8 | 24 |

| 96 Mio | Premier octet (ms) | Fin (ms) | Mio/s | CPU (%) | Pic RAM (Mio) | Requêtes |
|:--|--:|--:|--:|--:|--:|--:|
| Balanced | 30,6 / 32,3 | 1835,9 / 4733,1 | 52,29 / 403,75 | 1,14 / 7,80 | 81,5 | 4 |
| Full speed | 23,1 / 30,9 | 657,8 / 1232,5 | 145,95 / 661,53 | 2,08 / 7,40 | 81,0 | 4 |
| Gaming, plafond 32 Mio/s | 29,3 / 37,9 | 3660,5 / 4024,3 | 26,23 / 27,99 | 0,24 / 1,25 | 83,8 | 1 |

| HLS à la demande | Premier octet (ms) | Fin (ms) | Mio/s | CPU (%) | Pic RAM (Mio) | Requêtes |
|:--|--:|--:|--:|--:|--:|--:|
| Balanced | 47,7 / 89,3 | 447,6 / 1059,0 | 4,01 / 4,29 | 3,96 / 5,44 | 82,3 | 9 |
| Full speed | 49,9 / 51,0 | 531,9 / 1120,4 | 3,37 / 4,19 | 4,96 / 5,94 | 83,7 | 9 |

Les petits fichiers utilisent chacun une seule requête. Les deux profils rapides découpent ici les 96 Mio en quatre blocs de 24 Mio. Le mode Gaming télécharge un seul fichier et emploie un seul flux. La vidéo de huit secondes contient 1 881 128 octets de segments H.264 et AAC. Le chronomètre inclut la lecture du manifeste, les huit segments, l’assemblage MKV, les contrôles et l’enregistrement final. Gaming reporte la vidéo sans contacter la source.

## Vérification du limiteur Gaming

| Plafond, taille | Premier octet (ms) | Fin (ms) | Mio/s | CPU (%) | Pic RAM (Mio) | Requêtes |
|:--|--:|--:|--:|--:|--:|--:|
| 16 Kio/s, 16 Kio | 29,6 / 34,0 | 1056,8 / 1061,5 | 0,0148 / 0,0151 | 0,09 / 0,28 | 83,8 | 1 |
| 1 Mio/s, 1 Mio | 25,3 / 27,0 | 1063,6 / 1086,2 | 0,94 / 0,95 | 0,09 / 0,65 | 83,8 | 1 |
| 32 Mio/s avant, 96 Mio | 32,5 / 54,6 | 24003,6 / 25139,9 | 4,00 / 4,04 | 0,26 / 0,31 | 80,7 | 1 |
| 32 Mio/s après, 96 Mio | 29,3 / 37,9 | 3660,5 / 4024,3 | 26,23 / 27,99 | 0,24 / 1,25 | 83,8 | 1 |

Le limiteur précédent calculait chaque attente à partir du réveil précédent. Sur cette machine, demander environ 2 ms pour 64 Kio pouvait bloquer le flux pendant un cycle d’horloge Windows bien plus long. Le limiteur commun compense désormais jusqu’à 32 ms de retard et regroupe les attentes de moins de 8 ms. Il ne change pas la résolution système. Le banc échoue si un transfert se termine plus de 10 ms avant la durée minimale imposée par le plafond. La série « avant » utilise le même fichier et le même plafond, avec une version antérieure aux changements du limiteur et du partage des connexions HTTP. La charge de fond a varié entre les deux séries. La durée inclut les écritures et la gestion de la file, ce qui explique un débit utile inférieur au plafond.

## Concurrence sur un fichier de 384 Mio

| Limite / pic observé | Premier octet (ms) | Fin (ms) | Mio/s | CPU (%) | Pic RAM (Mio) | Requêtes |
|:--|--:|--:|--:|--:|--:|--:|
| 1 / 1 | 27,2 / 30,9 | 640,3 / 3791,1 | 599,72 / 671,03 | 5,19 / 6,16 | 83,9 | 1 |
| 2 / 2 | 29,0 / 35,8 | 4315,6 / 10379,5 | 88,98 / 330,98 | 1,97 / 5,81 | 84,1 | 2 |
| 4 / 4 | 27,0 / 30,7 | 2161,5 / 6451,9 | 177,65 / 446,65 | 2,89 / 6,82 | 84,2 | 4 |
| 8 / 8 | 30,3 / 32,9 | 962,6 / 12344,7 | 398,90 / 438,13 | 5,53 / 8,36 | 83,1 | 8 |
| 16 / 16 | 28,3 / 33,1 | 4489,8 / 8858,1 | 85,53 / 340,12 | 2,07 / 6,23 | 84,0 | 16 |

En mode Balanced, le moteur a atteint 599,72 Mio/s en médiane avec un flux et 85,53 Mio/s avec seize flux. Sur cette source en mémoire sans bridage par connexion, le mode à un seul flux peut calculer l’empreinte pendant l’écriture. En parallèle, Balanced assemble et vérifie plusieurs fichiers temporaires. Une source distante qui plafonne le débit de chaque connexion peut donner un classement différent.

## Contrôle supplémentaire sur 2 Gio

Chacun des deux modes a traité une fois un fichier de 2 Gio dont le SHA-256 était fourni. Ces deux mesures isolées s’ajoutent aux 75 essais ci-dessus et ne permettent pas d’estimer une médiane ou un p95.

| Mode | Premier octet (ms) | Fin (ms) | Mio/s | CPU (%) | Pic RAM (Mio) | Requêtes | Pic de flux |
|:--|--:|--:|--:|--:|--:|--:|--:|
| Balanced | 77,0 | 25141,5 | 81,46 | 1,69 | 83,7 | 4 | 4 |
| Full speed | 31,9 | 29683,5 | 68,99 | 0,94 | 84,0 | 16 | 15 |

Les deux fichiers ont passé le contrôle d’intégrité sans octet dupliqué. Sur cet essai unique, Balanced a fini plus tôt avec quatre requêtes. Full speed a demandé seize plages, avec un maximum observé de quinze lectures simultanées. La concurrence maximale ne garantit pas le débit maximal, notamment sur une source locale où le disque peut limiter le transfert.

## Portée du réglage adaptatif

La série publiée précède l’ajout du réglage adaptatif par hôte. Chaque mesure démarre avec une nouvelle instance du gestionnaire, donc aucune ne peut déclencher l’apprentissage sur plusieurs fichiers successifs. Les tests Windows vérifient avec une horloge simulée que la réduction du nombre de connexions est temporaire, qu’un résultat dégradé restaure le réglage initial et que les transferts simultanés ne créent pas de référence artificielle. Une mesure Internet sur des séries de fichiers comparables reste nécessaire pour en chiffrer le gain éventuel.

## Reproduire la mesure

Depuis la racine du dépôt, sur Windows avec le SDK .NET 10, indiquer le dossier local d’une installation de confiance contenant `ffmpeg.exe` et `ffprobe.exe` pour la vidéo.

```powershell
$env:KORVI_TEST_FFMPEG = 'C:\ffmpeg\bin'
dotnet run --project tools/TransferBench -c Release -- --sweep --gib-once
```

- Sans la variable, les essais HLS sont omis. Sans `--sweep`, le banc omet les 25 essais de concurrence. L’option `--gib-once` ajoute les deux contrôles de 2 Gio si le disque temporaire dispose de plus de 8 Gio libres. L’option `--gib` remplace le fichier de 96 Mio par 2 Gio et allonge fortement le test Gaming. Elle n’a pas été utilisée ici.
- Le [programme](../tools/TransferBench/Program.cs) imprime une ligne par essai puis les agrégats. La file, le choix des outils et les sorties utilisent un dossier temporaire unique supprimé en fin de test. Prévoir de l’espace pour les blocs et le fichier assemblé. Le balayage de concurrence lit 9,375 Gio de données utiles et peut écrire près du double.
- Configuration mesurée sous Windows build 26300, 16 processeurs logiques, .NET 10.0.16, FFmpeg 9.1 essentials. La source est un gestionnaire HTTP interne qui répond à `bench.test`, avec prise en charge des plages et une attente demandée de 8 ms par réponse. Pas de socket, de DNS, de TLS ni de limite par flux. Les fichiers synthétiques répètent un octet connu. FFmpeg génère une mire et une piste silencieuse avant les mesures.
- Trois échauffements exclus et ordre alterné par rotation. Le temps part de la soumission à la file et se termine après publication et sauvegarde. Le premier octet est la première lecture de contenu utile, hors manifeste. Le débit correspond au nombre d’octets utiles divisé par la durée totale. Le moteur vérifie les empreintes attendues des fichiers synthétiques, puis le banc contrôle également leur taille.
- Le CPU correspond au temps processeur du banc divisé par le temps écoulé et par 16. La mémoire résidente du même processus est échantillonnée à chaque boucle avec une attente demandée de 10 ms. Ces chiffres incluent la source simulée et les tampons conservés entre essais. Ils excluent l’interface, le navigateur et les processus FFmpeg et FFprobe. Les plages de mesure courtes, la charge de fond et les caches du système peuvent beaucoup faire varier les chiffres.
