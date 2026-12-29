# Korvi test results

## 1.3.1 release checks

The Windows x64 build passed 290 JavaScript tests and 581 reported Windows checks, including the local browser handoff and WinForms checks. The release build used Node.js 24.20.0 and .NET SDK 10.0.405 with the locked dependency set. The installer’s embedded packages matched the Chromium and Gecko builds, guides and notices. The project signature and SHA-256 were verified before publication.

The pre-release DataNodes test used the regular Chrome profile and the installed Manager with the fixes that shipped in 1.3.1. The installed builds still carried the 1.3 label at the time. Three generated ZIPs of 8 MiB each were uploaded as a guest. They contained test text only. The extension collected the links in one tab and started Manager with **DataNodes only**. One Cloudflare checkbox and Chrome’s multiple-download prompt required interaction.

| Archive | Bytes received in Manager | Compared with original | Final state |
| --- | ---: | --- | --- |
| 01 | 97,966 | All received bytes matched | Paused |
| 02 | 97,966 | All received bytes matched | Paused |
| 03 | 114,350 | All received bytes matched | Paused |

A local test script paused only this batch once each partial file contained data. All three sources used a numbered DataNodes server over HTTPS on port 8443. No FileKeeper or fallback page was attached. The three browser copies were paused at zero bytes. The existing queue’s byte counts, states and settings were unchanged. This check covered startup and pause only. It did not measure throughput, resume, archive completion or large-file behavior.

The update tests check that versions 1.3 and 1.3.0 offer the 1.3.1 installer and that 1.3.1 does not offer itself again.

## Automatic media setup in 1.3

The Windows x64 installer pins the archive and executable SHA-256 digests for [FFmpeg and FFprobe 9.1 Essentials](https://github.com/GyanD/codexffmpeg/releases/tag/9.1), [Node.js 24.24.0](https://nodejs.org/dist/v24.24.0/SHASUMS256.txt) and [yt-dlp 2026.12.12](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12). Tool versions are independent of the Korvi version.

- An isolated online setup recovered from a simulated connection failure using the FFmpeg mirror. A second run reused all four tools with the network disabled. Replacing the staged downloader with invalid bytes triggered a fresh download of only that component.
- Offline tests cover an invalid digest, short and oversized streams, unexpected redirects, cancellation, concurrent installation and browser selection. The window fixture exercises the progress display and retry without reinstalling the app.

A silent upgrade of an existing 1.3 installation kept the saved queue and settings byte-for-byte intact. The installed Manager passed `--verify-media`. Using the resulting tool configuration, a separate test exported the NASA recording below as H.264/AAC MP4 and MP3. Both files passed their checksum checks and decoded to the end.

## Player buttons and YouTube recovery in 1.3

The player tests use a separate browser profile and an isolated queue. They do not change the installed Windows host.

- A public video initially returned HTTP 403 for both tracks. A second resolution with format checks returned HTTP 206 for each. An isolated test then injected an initial 403 and exercised the Manager’s automatic recovery against the same public video. It saved and verified a checkpoint after the first 8 MiB of the 1,046,965,714-byte video track. The test stopped there. Separate fixtures cover 410 recovery, a second denial, authorization errors and refusing to mix different revisions.

- Chromium exercised the page controls on a [NASA helicopter recording](https://www.youtube.com/watch?v=y5niGi4k9vQ) and on two sample pages using the MDN [flower video](https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4) and [dinosaur sound effect](https://interactive-examples.mdn.mozilla.net/media/cc0-audio/t-rex-roar.mp3). The test profile preauthorized the HTTPS sites. A test adapter relayed the browser messages to the actual Manager dispatcher through a local pipe. All five exported files decoded fully. The NASA sample yielded a 1920 × 1080 H.264/AAC MP4 and a 320 kb/s MP3, both about 165 seconds long.
- Synthetic browser tests covered a change of video without a reload, YouTube embeds, ad transitions, protected content, a player in an open shadow root, fullscreen wrappers, several players, permission changes and ambiguous playlists. Those tests used a simulated Manager. Firefox 162 also loaded the Gecko build in an isolated profile with a preauthorized test site. Real clicks on both page buttons reached a simulated native port.
- For the Windows tests, set `KORVI_TEST_FFMPEG` to a trusted FFmpeg directory. Set `KORVI_TEST_YTDLP` and `KORVI_TEST_JS_RUNTIME` to the full paths of approved local executables to include the standalone resolver checks. Run `npm run desktop:test`. The resolver uses generated media and metadata by default. To test a short public video you may download, set `KORVI_TEST_YOUTUBE_ID` to its 11-character ID before testing. This requests both outputs over the network.

## FitGirl file selection

The local Chromium test used a saved copy of the Modern Warfare (2019) article. All host and Manager replies were simulated and the browser was offline. The picker was checked in English, French and Arabic. Its 242 entries included a standalone executable, 145 base files, 43 language volumes, 52 multiplayer volumes and a bonus file. The two mirrors listed the exact same files. No extra list or part requests ran before selection. The tests sent 145 game files, 149 game and French files, and 241 eligible files in three independent batches. A second fixture exercised a separate DLC.

An independent Windows test rejected the original batch with a file type error. The filtered batch entered the native Manager as one group and received simulated bytes.

### Live transfer and pause

The live test used the 145 base files and four French volumes from the same article. The primary host returned HTTP 403. The extension resolved 149 distinct signed FileKeeper links after the host’s countdowns. The FileKeeper tests also cover the older fixed form address, the per-file address, the download token and rejection of unrelated form destinations.

A local test controller submitted the extension’s batch to the installed Windows Manager 1.3 through its native interface. With one connection limited to 8 KiB/s, Manager reported **Downloading**. The controller requested a pause on the first positive byte count. The first file held 1,024 bytes with a RAR header. After restarting Manager, all 149 entries remained paused, with zero failures, zero speed and the original settings restored.

This verifies the start of the first transfer and the saved queue. The test stopped before downloading the remaining volumes, verifying the full archive or extracting it. Host availability and signed URLs can change.

## 1.3 release checks

The updated 1.3 build passed 203 extension tests and 608 Windows checks, counting the browser-to-Manager fixture and the WinForms run once each. The embedded setup contains 56 files per browser family, including the file inventory. These checks are separate from the published 1.2 release below.

- The Windows selection test reuses a graphics surface across repaints. It checks the outline and fill, reverses a drag and verifies that no overlay pixels remain in the empty area after release inside or outside the control, loss of mouse capture, Escape or cancellation. The selected files remain selected.
- The extension coordinator and native port adapter exchanged real length-prefixed messages with a DEBUG Manager process. The browser events and HTTP server were simulated. Manager refused a login page, accepted one 262,147-byte file, saved it and reported completion. The test compared every byte and verified that the browser would resume the first item and cancel only the confirmed second one.
- Additional checks cover lost acknowledgements, duplicate submissions, private destinations, unsafe and mismatched content, a change after restart, 3,000-link list validation, host throttling, connection limits, cancellation and diagnostic redaction. Seven clock-controlled checks exercise the per-host range controller, including overlapping transfers, failed trials, recovery after slower performance and idle expiration.
- Chromium with an isolated profile downloaded a 4 MiB fixture from a local HTTPS server. It paused and cancelled on a simulated positive native receipt, resumed on refusal and left an instantly completed file alone. Site grants for these tests were preconfigured or simulated. Chromium’s real permission removal preserved the game origins. During 1.3 development, the popup tests on Chrome for Testing 160, Brave 1.101.68 and Opera GX 142 used a simulated host. Chrome for Testing and Brave loaded the Chromium files extracted from the Windows test payload. The regular Chrome 159 automation API did not offer unpacked extension installation, so its normal installation flow still needs a manual check. An isolated Firefox 162 session verified localized settings and saved options. Zen 1.25.1b loaded the unsigned Gecko bundle and an instrumented copy verified initialization and right-to-left layout. All five browser setup choices were also exercised in WinForms.
- Synthetic FFmpeg fixtures cover decoding exported audio, packet equality after stream copy, silent inputs, truncated external tracks, MKV assembly, HLS and DASH, captions, range requests, HTTP 503, restart recovery and a changed manifest. Live and encrypted streams are rejected. The [local measurements](BENCHMARK-MEDIA.md) cover transfer modes, 1 to 16 connections and two additional 2 GiB transfers.
- To run these checks locally, install the project’s build dependencies, restore the desktop project, set `KORVI_TEST_FFMPEG` to the trusted folder containing both Windows executables and run `npm run check` and `npm run desktop:test`. Without this environment variable, the Windows suite skips the real encoder tests. The encrypted RAR fixture also needs WinRAR.

- Offline fixtures exercised 150, 173 and 300 links, three consecutive transient errors, a rate limit, an access challenge and a failed item at position 137. The native test submitted a 150-file batch twice, verified an unchanged queue and completed the last healthy file after 149 failures. It observed one start event and one failure summary. No desktop audio recording was used.
- Windows tests exercised isolated Start menu shortcuts, both reload windows, inline transfer errors, torrent metadata, group details, daily hours and notification controls. A local test peer supplied torrent data. These tests do not establish the availability of a specific external host, tracker or game.
- During development, Zen 1.25.1b loaded the same unsigned package in two consecutive headless sessions with one disposable profile. Each session explicitly loaded the add-on. A separate instrumented popup checked language switching. Chromium tested both settings pages in French, English and Arabic and switching between download managers.

## 1.2 release checks

The Windows suite passed 151 extension tests and 340 desktop assertions. The UI checks covered five browser choices, guide text, the copied path and missing-browser recovery. Separate installation checks covered clean installs, switching browser families and preserving both native host manifests.

The 1.2 popup passed the offline Chromium checks for four sample files, the queue and all three languages. Zen loaded the 1.2 add-on and displayed the popup in a temporary profile. The installer and suite passed project signature and SHA-256 verification.

### Automatic retries

Simulated hosts dropped connections, returned empty responses, requested a longer delay and supplied expired links. The tests verified that other files could use the free slot, a restarted transfer resumed at byte 2,048, and a failed parallel stream in Full speed mode recovered with the expected file hash. They also checked the retry limit and that pausing, cancelling or removing a file stopped retries. In the Windows tray test, the last file recovered from HTTP 503 without a click.

### Browser compatibility

The following checks used the development build with the five-browser picker. Each browser package in 1.2 matched that build except for the manifest version and the file inventory.

| Test | Result |
| --- | --- |
| Brave 1.101.68 | The installer reached the visible Extensions page with its toolbar both on a cold start and in an existing session. The packaged extension loaded with its pinned ID, registered the page action and displayed the settings in English and Arabic. |
| Zen 1.25.1b | Setup found the installed browser and supplied the temporary add-on page and manifest. Zen loaded the unmodified package with its pinned ID. A test copy with a popup helper checked the page action, English layout and right-to-left Arabic layout. |
| Windows native messaging | Both browsers exchanged a status request with a temporary test host restricted to Korvi. Brave used the Chrome registration and Zen used Mozilla’s. The test removed both entries. No live download was started. |
| Regression checks | Chrome and Opera GX opened Extensions with the browser closed and running. Firefox loaded the temporary add-on and passed the popup checks. |
| Signed build | All 47 files in each browser package matched the tested payload and the signed local suite. The installer signature and SHA-256 verified. |

The tests used isolated profiles. Zen and Firefox ran headlessly.

## 1.1 release checks

The release build was tested on Windows x64 with Node.js 24.20.0 and .NET SDK 10.0.405. [Reproduce the build](RELEASING.md) or [try the sample download](../README.md#try-a-small-download).

| Check | Result |
| --- | --- |
| Extension inventory and automated tests | 151 passed, none skipped |
| Desktop engine and installer | 281 assertions passed |
| One-file setup | Checked the extracted file inventory, native host manifest, repeat installation, locked files, rollback, newer extensions and preservation of existing data in an isolated installation directory |
| Browser selector | Checked all three choices, pinned browser identities, the copied path, browser-specific native host manifests, switching between browsers and missing-browser instructions. File tests use a test registration callback. |
| Opera GX | An isolated installation and a fresh browser profile reached the visible Extensions page with its toolbar. A second launch reached the same page in the running browser. A simulated launch error preserved **Copy path** and **Open Opera**. Retry did not reinstall the app. |
| Browser packages | Verified the Chromium and Firefox manifests, identities and setup screens. The live Firefox 162 popup check in English and Arabic was on 1.0. Firefox removes temporary add-ons at restart. |
| Desktop window | Group expansion and collapse, drag selection, stable progress updates, layout, search, filters, extraction settings, modes, deletion, close preference, tray and exit passed |
| Packaged extension in Chromium | Verified the extension ID, version, default automation switches, extraction of four simulated parts, queue input and English, French and Arabic layouts in a temporary profile |
| Queue confirmation | Tested a matching batch, a missing batch, a mismatched file count and a lost reply. The extension checks Manager before reporting a successful handoff. |
| Release packaging | Extension ZIP, installer and suite matched the build and passed SHA-256 and project signature checks. Altered bytes failed signature verification. |

**Coverage limits.** The screenshots use simulated data. The desktop HTTPS example completed on 1.0 with the expected SHA-256 and size of 13,264 bytes. A live multipart batch transferred data during development of 1.1. A separate optional torrent test reached metadata and connected to peers but ended before a verified piece was received. These checks cover a sample of hosts. The release checks did not repeat a full Windows reboot, a fresh Edge installation or an end-to-end transfer with a real MyJDownloader account. Results from earlier builds appear below.

## Earlier integration runs

These measurements describe development builds. Host availability, content and transfer rates can change. A successful start means that bytes arrived. It does not imply that a full download finished or that its contents were safe.

### Dirt Town full download and repair check on December 16, 2026

**The download and automatic extraction completed. The resulting game failed the final file check.** Windows Defender quarantined `OnlineFix64.dll` as `Trojan:Win32/Kepavll!rfn` (detection event 1116 and successful quarantine event 1117). No game program or repair code ran. Quarantine stayed in place and the test files were removed.

Dirt Town v0.1.0 was the smallest of the 22 tested releases. The packaged extension’s runner processed the live article and generated a single automatic submission in 1.68 seconds. A test harness passed that message to the Release manager’s native dispatcher with an empty, isolated library, Full speed and Online-Fix extraction enabled. The regular library and its preferences were unchanged. No reviewer, retry or separate extraction command was involved.

| Check | Observation |
| --- | --- |
| Download | 348,895,540 bytes across the main RAR and Fix Repair RAR. The saved torrent matched the reference byte for byte. A separate pass verified all 1,331 pieces, including the archive boundary and final partial piece. |
| Extraction | The manager entered extraction at 249.69 seconds and reported completion at 251.33 seconds after dispatch. Both archives were password protected. |
| Repair | All five repair paths overlapped game files and had identical SHA-256 values in the two archives. The first listing contained 142 files. Hashes alone cannot establish which copy was written last. |
| Independent verification | All 137 other files and four of five repair files matched the expected SHA-256 values and retained their Windows download marks. The fifth repair file was inaccessible during verification and Defender confirmed quarantine. |

The initial build reported success after moving files. The revised build captures the repair digests during decompression and verifies every expected file from the merged staging tree before publishing it. A failed check stops publication, appears under **Attention** and reaches the extension as a failure. The manager suppresses retries of a failed repair check. This is a point-in-time integrity check. A security product may still remove a file later. Leave quarantined files in quarantine.

The new checks passed with harmless removed, locked and changed files, a conflicting destination, a restart, native status polling and 22 encrypted fixture layouts. The live payload was not downloaded again after the detection.

### Twelve further Online-Fix games on December 16, 2026

**12 of 12 transferred game data.** Six tests used the button on a live article and six pasted a URL into the packaged extension. Each automatically created one transfer in the installed manager with Auto-start torrents enabled. No test used Send or Review. Nine started with peers on the first run. The three others initially showed zero completed pieces after about 256 seconds. The updated manager can now use a matching public web mirror when a torrent is slow. It checks the listed files and range responses and lets the torrent engine verify the data. A mirror cannot override the torrent’s piece hashes.

Each test checked the article, title, version, torrent filename, total size and stored info hash against separately collected metadata. After pausing, I read one complete piece **from the main game archive** for each title, calculated SHA-1 and compared it with the original torrent's piece table. All 12 matched, totaling 22.5 MiB of independently checked game data. The test excluded repair-only pieces. Receipt of metadata, an active label or a nonzero connection count alone would have failed.

| Game | Release | Entry | Transfer | Sample (s) | Piece | Verified KiB | Fresh run (s) |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: |
| Dawson Oaks Trailer Park | v1.0.4 | paste | peers | 6.9 | 1572 | 512 | — |
| Elden Ring | v1.17.2 | page | peers | 125.7 | 10518 | 4096 | — |
| Far Cry 3 | v1.05 | page | peers | 37.6 | 2935 | 2048 | — |
| MOGGED Looksmaxx or Die | v1.0.1.132 | page | peers | 11.9 | 3082 | 1024 | — |
| PAYDAY 3 | v1.0.0.0.1036060 | paste | peers | 20.3 | 13683 | 2048 | — |
| Plants vs Zombies Battle for Neighborville | v1.0.0.0 | page | peers | 35.3 | 5179 | 2048 | — |
| Plants vs Zombies Garden Warfare | v1.0.3.0 | paste | peers | 16.1 | 1985 | 1024 | — |
| Plants vs Zombies Garden Warfare 2 | v1.0.12.0 | page | mirror | 25.0 | 0 | 2048 | 22.1 |
| Subnautica | Build 03102025 | page | peers | 24.2 | 2066 | 1024 | — |
| Subnautica Below Zero | Build 03102025 | paste | mirror | 34.7 | 13 | 1024 | 36.0 |
| The Crew Motorfest | Build 07102026 | paste | mirror | 23.2 | 0 | 4096 | 23.1 |
| We Were Here Tomorrow | v1.3.0 | paste | peers | 28.3 | 4616 | 2048 | — |

Sample time starts at browser test setup for the peer runs and at the final resume for the mirror runs. Piece indices start at zero. I reused the three original stalled batches to avoid duplicates. One Motorfest retry timed out at 121 seconds. Below Zero’s first retry reached only its repair file. Both received game data on the next run. To check that an ordinary start works without a resume, I also submitted each of these three sources once to the Release manager engine in an empty, isolated library. All three reached a verified game piece on their first attempt with the web mirror active and no review or resume action. The last column measures that separate run from submission to the stop threshold, including enough data to get past Below Zero’s repair.

The 12 test entries and the previous ten were left paused. The new set would require 272.2 GiB just for the original downloads. These checks establish that the selected releases start and match their torrent metadata. They do not establish that a full download will finish, that every game is supported or that a third-party archive is safe to run.

### Extraction, interface and performance on December 16, 2026

- With **Extract Online-Fix games and apply Fix Repair** enabled, a real loopback torrent delivered password-protected RAR volumes and an encrypted-header repair. The test checked every decrypted byte across a volume boundary, file replacement, new files, unchanged files and the original archives. Additional checks covered cancellation, mismatched repairs, unsafe paths, an existing target, opt-out, restart, retry and Gaming mode.
- A separate Release test matched the 22 saved torrent layouts using local encrypted text archives with their original filenames, directories, volume count and torrent order. All 22 passed, including single archives, zero-padded and out-of-order sets and a 17-volume set. No game payload was unpacked or executed.
- The window tests covered idle redraws, 12 successive rate changes, selection, scrolling, torrent checking progress and the settings switch. The desktop suite also verified a web-seed-only download across an archive boundary with zero torrent peers.
- [18 HTTP measurements](BENCHMARKS.md) cover the 16-stream limit, the earlier eight-stream limit and Balanced. Every file passed SHA-256. FitGirl and DODI were covered by regression tests in this round. The 12 new live launches were all Online-Fix.

### Online-Fix across ten more games on December 16, 2026

All ten requests started receiving game data in the installed Windows manager. Each used a fresh Chromium profile with the packaged extension, Korvi Manager selected and **Auto-start torrents** enabled. Five tests clicked the extension button on the live article. Five supplied an article URL through the popup's paste handler. Each created exactly one new transfer without a Send or Review click.

For each batch I checked the article URL, title, game version, torrent filename, total size and saved info hash against the article and independently retrieved torrent metadata. I paused each test after progress, then read a complete piece from the partial game archive on disk and compared its SHA-1 with the reference torrent's piece table. All ten matched, totaling 8.5 MiB of independently checked pieces. The table uses zero-based piece numbers. Seconds run from test setup to the first positive progress sample and include page loading and peer discovery.

| Game | Release | Entry | Seconds | Peers | Piece | Verified KiB |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Barotrauma | v1.15.38.1 | Pasted URL | 19.5 | 1 | 474 | 512 |
| Dirt Town | v0.1.0 | Pasted URL | 18.2 | 1 | 317 | 256 |
| Escape Academy 2 Back 2 School | Build 10112026 | Pasted URL | 14.3 | 2 | 1735 | 512 |
| Hytale | v0.8.1 | Page button | 21.5 | 1 | 1411 | 512 |
| Meltdown Crew | v192 | Page button | 14.9 | 1 | 761 | 512 |
| Minecraft Dungeons II | v1.2.2.0 | Page button | 17.4 | 2 | 2001 | 2048 |
| No Asteroids | v1.0.11 | Pasted URL | 8.5 | 2 | 418 | 256 |
| over the hill | Build 14102026 | Page button | 25.2 | 1 | 2687 | 1024 |
| Phasmophobia | v0.21.0.0 | Pasted URL | 103.0 | 8 | 4594 | 2048 |
| Windrose | v0.10.0.8.10.dd411cfd | Page button | 42.9 | 2 | 6757 | 1024 |

Windrose exposed a missing version check for hexadecimal revisions. I tested its live transfer after fixing the parser. A separate regression test reproduced a stale native connection between requests. The extension now reconnects before the next unsent request and avoids replaying an add whose outcome is unknown. No Asteroids ran live after both changes.

I replayed all ten articles and twelve more through the final extension code, using captured article HTML and live torrent listings. The extra games were Dawson Oaks Trailer Park, Elden Ring, We Were Here Tomorrow, MOGGED Looksmaxx or Die, PAYDAY 3, the three Plants vs Zombies titles Garden Warfare, Garden Warfare 2 and Battle for Neighborville, The Crew Motorfest, Subnautica, Subnautica Below Zero and Far Cry 3. A simulated native host disconnected immediately after the status reply. All 22 cases reconnected and sent exactly one matching request. The twelve extra games were extraction and handoff checks only.

These results cover public torrent directories with identifiable releases. Access restrictions, missing or conflicting releases, and swarms without available pieces can still prevent an automatic download. The checks stopped after initial progress. No game was installed or run, and a matching piece cannot establish software safety.

### Online-Fix DayZavr on December 16, 2026

The live DayZ (DayZavr) article reproduced the empty extraction. Its torrent button uses the same type of outbound URL as the launcher and store buttons. The torrent link leads to a five-second countdown and a public MEGA folder holding one 252,096-byte torrent.

An isolated Chromium profile tested a pasted URL with automatic submission off, then a fresh profile clicked the extension button on the actual game page using the default settings. Both returned `DayZavr_Torrent.torrent` and the same info hash. I compared these against independently retrieved metadata and the installed manager's saved torrent. The article listed v1.30.164289 and the folder identified the 1.30 series. The exact installed build was not tested.

The button created one manager transfer without review. The torrent contains nine numbered volumes, two documents and one ZIP totaling 25,967,459,802 bytes. The first volume is a self-extracting executable. The manager reported 2,097,024 bytes of progress with one peer and 398,694 B/s. I paused that test and confirmed the saved progress. No executable was opened. File integrity and naming checks cannot establish software safety.

A separate pass captured the updated extension's selections for Moon Sweepers, Dark Souls II, Scam With Your Friends, Dub Together, Meltdown Crew and Sonic Pico Park. Those checks stopped before submission. The desktop suite also tested a complete synthetic multipart transfer from a loopback peer, altered ciphertext, wrong client names, incomplete volume sets, conflicting versions and ambiguous countdown pages.

### Live article-to-manager checks on December 16, 2026

I tested nine new games on Windows using isolated Chromium profiles, the unpacked development extension and the installed Korvi Manager. Each test submitted one article in the extension with the default **Auto-start torrents** setting. There were no clicks on Send or Review. Each request created one new transfer in the installed manager. I matched its batch, source article, title, torrent name, exact size and cached info hash against the test inputs. Online-Fix reference metadata came directly from each article’s torrent directory. DODI reference metadata came from the earlier catalog checks and was compared with the live article’s edition, release details and published size.

Each row below shows an observed progress sample. The manager estimates bytes from completed torrent pieces. **Downloading** alone does not qualify as transferred data. The tests paused new rows after observing progress or a timeout. No installer ran. The original cancelled Carbon row was left alone.

| Source | Game | Release evidence | Progress in bytes | Peers |
| --- | --- | --- | ---: | ---: |
| DODI | Resident Evil 5 | Gold Edition, 2.8 GB listing | 4,190,749 | 2 |
| DODI | Bloodborne | Complete Edition article, 24.9 GB listing | 2,097,107 | 5 |
| DODI | Blackwood | Supporter Edition article, 6.5 GB base repack | 0 | 0 |
| DODI | Sniper Ghost Warrior 3 | Season Pass Edition article, 36.4 GB listing | 0 | 0 |
| Online-Fix | Moon Sweepers | v1.0.5 | 262,106 | 1 |
| Online-Fix | Dark Souls II Scholar of the First Sin | v1.03 and four game archives. The mod is v0.0.3. | 2,097,030 | 2 |
| Online-Fix | Scam With Your Friends | v0.1.82 | 1,048,474 | 3 |
| Online-Fix | Sonic Pico Park | v1.0.2 | 523,899 | 5 |
| Online-Fix | Dub Together | Build 26092026 | 18,087,672 | 2 |

Seven of nine transfers received data. Blackwood and Sniper Ghost Warrior 3 entered Downloading automatically with matching metadata. Each stayed at zero bytes with no connected peers throughout the initial 210-second observation and the retry after restarting the manager. Blackwood also had a separate five-minute retry. Neither qualifies as a successful data transfer. All nine tests ended paused.

The first six tests exposed a labeling problem. Blackwood’s v20261111 is a separate AiO patch, and its base build is unspecified. New extractions omit that patch version from the transfer title. The existing test row retains the original headline. DODI catalog metadata alone cannot prove that every advertised DLC or build is in the installed game. Online-Fix game versions were checked against the torrent and its main archive names. The extension now checks advertised versions in English and Russian before picking among versioned torrent files. A second pass on the original six articles captured the updated extension requests without resubmitting them. Meltdown Crew v192 was also checked at the request stage only.

Sonic Pico Park and Sniper Ghost Warrior 3 exercised the updated extension against the installed manager. Dub Together exercised the final extension and manager together, starting with the manager closed. The test’s separate monitoring port disconnected during startup. A direct native poll confirmed progress on the same batch. The new NTFS sparse archive occupied 31.62 MiB at a logical length of 615.75 MiB. For the earlier Online-Fix tests, reclaiming all-zero ranges from five paused test partials returned 8,740 MiB. Their SHA-256 hashes and lengths stayed identical.

### FIFA 19 automatic start on December 16, 2026

A fresh Chromium profile loaded the packaged extension with **Auto-start torrents** enabled by default. Entering the live DODI FIFA 19 article and starting extraction sent one request directly to the installed Windows manager. No desktop review or second send was needed. The manager reused the pending transfer’s ID, destination, info hash and 44,634,350,131-byte size. The extension’s new batch ID matched the persisted entry. The other cancelled game stayed cancelled.

The manager reported **Downloading**, eight peers, 8,388,338 bytes of progress and 145,976 B/s at the first nonzero sample. Progress is estimated from the percentage of pieces complete. The torrent’s piece length is 8 MiB. The test covers the start of the transfer only. No installer was run.

The loopback regression test checks a mismatched size, preservation of the original row on failure, reuse of a verified row, duplicate delivery of the same batch and completed transfer from a local peer. Extension tests cover the separate archive and torrent settings and prevent restored jobs from starting automatically.

### FIFA 19 and FileKeeper recovery

The saved manual transfer for FIFA 19 Update 4 contained a FileKeeper landing page ending in `.torrent`. A sessionless redirect resulted in HTTP 404. The patched manager used a fresh, per-request session and the ordinary five-second free countdown. The signed endpoint delivered 107,644 bytes of torrent metadata. No cookies were forwarded to the file server.

An isolated Chromium extraction of the live article reached the public catalog fallback when the countdown destinations were unavailable. The generated request matched the FileKeeper info hash, name and 44,634,350,131-byte total. The desktop validator accepted the 11 members, including nine individual voice packs. The live Retry action on the installed manager reached Review on the existing row. No duplicate entry was created. These checks establish matching torrent metadata and do not verify installer safety.

Regression cases cover session isolation, filename mismatches, verification gates, invalid countdowns, repeated forms, conflicting game numbers and release tags, and the difference between listed audio choices and a mandatory list of files.

### Live DODI tests on December 16, 2026

An isolated Chromium profile loaded the unpacked extension and fetched each original DODI article. The extension visited the normal countdown pages, read the DODI share headings and queried the public catalog. Two separate extractions produced identical titles and transfer details for all seven articles. The test captured the generated native requests to check the metadata first, then submitted one request per game through the installed Korvi Manager bridge. The test paused each transfer after the manager reported a nonzero byte count.

The table records the first positive progress sample. Byte counts are the manager’s estimate based on verified torrent progress. A queue entry, a peer connection or an active state alone did not qualify. Peer counts are the number of open connections at that sample.

| Original article | Progress in bytes | Peers | Release check |
| --- | ---: | ---: | --- |
| Need for Speed Carbon Remastered | 4,193,214 | 1 | Peer metadata recovered after the public cache returned a truncated response. Internet shortcut excluded. |
| Need for Speed Payback Deluxe Edition | 4,193,416 | 3 | Matched the single-decimal size printed as 15.4 GB. |
| Need for Speed The Run Limited Edition | 8,384,547 | 2 | Verified the 4.2 GB minimum and eight voice packs. |
| Fable Anniversary | 8,385,814 | 3 | Verified the 2.7 GB minimum and six voice packs. |
| Watch Dogs 2 Gold Edition | 8,387,542 | 3 | Verified the 17.4 GB minimum, nine voice packs, bonus content and ultra textures. |
| Stronghold Crusader Definitive Edition | 3,144,779 | 1 | Base v2.8. Separate v2.8.2 update excluded. |
| The Sims 4 Deluxe Edition | 4,194,100 | 11 | Base v1.121.361.1020. Separate v1.130.84 update excluded. |

The Run connected to peers but showed zero progress in the initial 105-second sample. The Sims 4 hit a disk write error. Both entries were retried in place. The Windows manager now creates sparse partials for large catalog archives on NTFS. Empty space in the original test partials was reclaimed after checking the blocks for zeros and comparing SHA-256 before and after. A separate loopback test verified that only the expected data and setup files were published when a small web shortcut shared the last piece.

Stronghold and The Sims 4 use the base game version shown inside the repack description. Their newer headline versions refer to separate patch links. Those patches were excluded. The selective torrents contain all languages and optional packs. The minimum-size check compares the mandatory files and smallest language pack with the advertised figure.

These tests cover transfer start and metadata matching. They do not establish publisher authenticity, installer safety, the actual installed game version or completion of a full download. No installer was executed.

### Earlier cross-game matching tests

Before the live checks above, a separate test used 12 other games and repeated Need for Speed Rivals as a control. The test replayed article fields and host filename responses in the extension runner, queried the live public catalog when eligible and intercepted the native request. The desktop validator read actual torrent metadata from the public cache. This exercise did not visit each original article in a live browser, start new game downloads, contact peers or run installers.

| Outcome | Games | Observed evidence |
| --- | --- | --- |
| Metadata accepted | Resident Evil 5 Gold Edition, Sniper Ghost Warrior 3, Blackwood, Bloodborne, Digimon Story Time Stranger | One matching catalog entry. The metadata matched the hash, full torrent name and exact byte count, and passed the game title and member checks. |
| Incomplete metadata | Need for Speed Carbon Remastered | The matching catalog entry led to a truncated metadata response. The manager can request fresh metadata from peers. That recovery was not exercised on this game. |
| Size mismatch | Need for Speed Payback | The published size was outside the matching tolerance. |
| Minimum size only | Need for Speed The Run, Fable Anniversary, Watch Dogs 2 Gold Edition | A minimum size could not identify the complete torrent. |
| Conflicting versions | Stronghold Crusader Definitive Edition, The Sims 4 | The article heading and body disagreed. An additional older Sims 4 listing failed the manager’s internal filename check. |
| Control passed | Need for Speed Rivals | The metadata matched the same 7,295,782,944-byte release. The installed manager still reported the earlier transfer complete after replacement. The saved queue was unchanged. |

Public examples used to reconstruct the input fields include the DODI listing for Resident Evil 5 and other releases, Bloodborne and Digimon listings and the Carbon Remastered listing. These listings do not authenticate the publisher. Even a matching hash only identifies the torrent metadata. A filename that omits the edition or version cannot independently establish the exact bundled build.

### Other checks and previous runs

- The public magnet fallback was tested using the previously observed DODI host result, the article title and the advertised 6.8 GB size. The extension runner queried the live Torrents CSV service. The returned info hash matched the independent index listings and the SHA-1 of the metadata's raw info dictionary. The two files totaled 7,295,782,944 bytes. The installed manager accepted the generated request through its native bridge and reported 2,306,138,286 bytes downloaded from two peers during the test. Verification covered transfer start and progress. No installer was run and publisher authenticity was not established.
- Offline tests covered ambiguous and incorrect public listings, tracker replacement with an unchanged info hash, exact metadata size and filename checks, numbered DODI data archives, and a catalog magnet transfer from a local peer.
- Retested all four supplied Rivals links in Chrome for Testing. Navigation to the resulting host pages showed verification on SwiftUploads and both FileCrypt pages. Up-4ever showed the matching torrent filename. The public free step returned a CAPTCHA. Those four hosts provided no direct download. The separate public catalog supplied the working magnet.
- A disposable Chrome profile downloaded a 90-byte test torrent from localhost. Its actual completion event, filename, referrer, size and download status matched the browser filter. Independent worker tests checked duplicate events, opt-in and stale or unrelated records. The manager decoded the extension's attachment request, rejected changed files and wrong titles, preserved the original torrent and completed a loopback transfer from cached metadata after restart.
- The installed Windows executable matched the updated package. A status request through its native bridge launched the manager and confirmed browser torrent support with an empty queue. The persisted library hash stayed unchanged.
- Selection tests stopped active ranges, handled a pending pause, removed multiple paused rows, deleted queued and cancelled jobs, preserved unrelated files, rejected a changed completed file and recovered from a sharing violation. The hidden dashboard test confirmed the destructive dialog defaults to Cancel, then confirmed five selected removals and observed both queue and list become empty. These tests used disposable files. The torrent test exercised a synthetic reviewed partial file without contacting peers.
- Online-Fix testing used a public Windows-1251 article and its public torrent directory. The production extension runner selected one .torrent. The Windows manager deserialized that handoff and its HTTP client fetched 37,729 bytes of metadata. The two listed files passed identity and game-name checks. This test stopped before tracker or peer contact.
- The browser blocked the DODI article itself. A disposable Chrome for Testing profile ran the production resolver on the four supplied Zovo links from a Need for Speed Rivals article. It reached SwiftUploads, Up-4ever and two FileCrypt pages. No tab rule remained after cleanup. SwiftUploads and both FileCrypt pages returned HTTP 403. Up-4ever listed an 18 KB torrent. Its public Free Download step returned a verification challenge with no direct file. The host discovery test ended at verification.
- In a separate Chrome profile, the open-page check ignored a local test page's hidden link and ad, then detected a single visible torrent after the page changed. Worker tests covered duplicate tab events and an explicit retry that skipped previously resolved countdowns. The live post-verification page was unavailable.
- The Windows test script generated the DODI native request from a local article, a redirect and a simulated host using the extension runner. The debug manager dispatched the same JSON request twice, queued one transfer and completed it without a review prompt. The test used a local metadata response and a loopback seeder.
- Two independent manager jobs for the DODI and Online-Fix article shapes transferred a four-byte test file from a real MonoTorrent seeder on the loopback interface. The tests disabled DHT, discovery and port forwarding, used no trackers and confirmed completion, integrity, and the Windows download mark without an approval step. No game payloads were downloaded.
- Settings tests verified changing, resetting and cancelling a download location. Existing and new transfers with the same game title completed in separate folders after a restart. Incorrect paths were rejected. HTTP tests covered the first response, single-stream SHA-256, stale validators, adaptive ranges and restoring legacy or uneven partial files.
- The manager tests switched a synthetic multi-range transfer from Full speed to Gaming, observed serial continuation, and verified the final SHA-256. Mode defaults, notification suppression, simultaneous transfer counts, saved close preferences, folder normalization, duplicate titles and legacy locations were checked.
- An isolated native window rendered the dashboard at two sizes. Tests exercised filtering, search, mode selection, hiding to the tray, quitting, settings, and the idle timer. The preview in the README shows synthetic transfer data.
- In a disposable Chrome for Testing profile, a simulated native queue reported 30.4% and then cancellation while the popup was closed. Reopening the French UI removed the progress card and preserved the original links. Deleting a second batch while the popup remained open also cleared the card. No unrequested submission occurred. The queue and JDownloader mock regressions passed.
- A separate status-only probe from the development extension reached the desktop process through the installed Chrome host. The final manager update was applied while idle. The installed executable matched the packaged build, the saved queue file hash and empty queue were unchanged across the final restart, and the new process answered a passive status request.

See [47 new verified transfers and the earlier 82 trials](BENCHMARKS.md) for the internet and loopback benchmarks. In-game latency and frame rates were not measured. The earlier prototype results follow.

## Initial prototype

Tested locally on Windows x64 with Node 24.20.0, the .NET 10 SDK and an isolated Chrome for Testing profile. Signing again changes the detached signature. Build outputs may change with the SDK.

### Repeatable checks

Run these commands from the repository root in PowerShell 7 on Windows.

```powershell
npm run build
npm run check
dotnet restore desktop/Korvi.Manager.csproj --locked-mode
npm run desktop:test
dotnet package list --project desktop/Korvi.Manager.csproj --vulnerable --include-transitive --no-restore
```

- All 60 JavaScript tests passed. These cover article parsing, URL validation, mirror selection, native messaging, JDownloader, release policy, queue recovery and other extension behavior.
- All 44 desktop assertions passed. The Debug target uses synthetic HTTP responses, a small offline torrent and local ZIP and 7z fixtures. Checks cover concurrent byte ranges, resume, hashes, bad payloads, mirrored and expired URLs, notification events, scheduling, settings, saved queues, archive extraction, traversal rejection, torrent identity and approval. The NuGet check reported no known vulnerable packages from its configured source.
- The maintainer build verified detached P-256 signatures and rejected changed data for the extension, setup and suite. The extracted suite's extension files matched the release inventory. A direct stdio check against the packaged executable accepted the extension's origin for a passive status request and rejected a foreign origin.

### Browser and desktop integration

A disposable extension copy used a temporary native host name pointed at the Debug executable. The test host used an empty isolated library and synthetic 6 MiB files. In Debug builds only, setting `KORVI_TEST_HOME` selects the fake peer and temporary storage. Create a file named `stop` in that directory to exit the test process. The Release build ignores those switches.

The test opened the popup, selected a synthetic DODI article, submitted the extracted file and verified the queue in Chrome. With a 512 KiB/s cap the graph appeared, Pause and Resume changed the engine state, and the file reached its expected size after closing Chrome mid-transfer. Passive polling left a closed manager closed. The test host registrations were removed. JDownloader and MyJDownloader used local mocks. Cached article checks covered FitGirl volumes, a DODI intermediary list and a public Online-Fix article with no visible files.

The initial prototype used simulated JDownloader devices. Windows notification delivery depends on system settings.
