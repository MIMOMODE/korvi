# Korvi 1.3.1 user guide

[Quick start and example](../README.md) · [Français](GESTIONNAIRE-FR.md) · [العربية](README.txt) · [Release notes](RELEASE-1.3.1.md) · [GitHub release](https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1)

The [Windows x64 installer](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe) includes Korvi Manager and the browser extension. [Install both](#install-the-windows-suite) to send downloads from your browser. If you use FitGirl, DODI or Online-Fix, keep your usual game settings and choice of [JDownloader](#jdownloader-and-recovery) or Korvi Manager. The optional browser tools use Korvi Manager directly.

**Upgrading from 1.3?** [Update both components](#updates) to use DataNodes batches, choose the destination during setup and inspect HTTPS connections.

| I want to… | Go to |
| --- | --- |
| Verify the installer before opening it | [Verify a download](#verify-a-download) |
| Paste a list or import a text file | [Import HTTPS links](#import-https-links) |
| Send a link or take over browser downloads | [Choose what the browser sends](#choose-what-the-browser-sends) |
| Get MP4 and MP3 buttons on a website | [Download from a player](#download-from-a-player) · [Automatic media setup](#automatic-media-setup) |
| Save a video or export an audio track | [Save a video](#save-a-video) · [Export audio](#export-audio) |
| Check a failed transfer or copy a report | [Troubleshoot an incomplete batch](#troubleshoot-an-incomplete-batch) |
| Choose a folder, limit speed or schedule downloads | [Performance and window behavior](#performance-and-window-behavior) |
| Pause, resume or delete files | [Download controls](#download-controls) |
| Select languages, recover missing parts or queue several pages | [Choose files](#choose-files-and-extract) · [Queue and game details](#queue-and-game-details) |
| Understand automatic matching and archive extraction | [Torrents](#dodi-online-fix-and-torrents) · [Extraction](#extract-an-online-fix-game-and-apply-its-repair) |
| Track speed and time remaining in JDownloader | [Live JDownloader progress](#live-jdownloader-progress) |
| Review data access, update or uninstall | [Permissions](#permissions-and-privacy) · [Updates](#updates) · [Uninstall](#remove-or-upgrade-the-windows-app) |

> [!WARNING]
> Use only files you have permission to download. Peers can see your IP and receive data. With Korvi Manager, **Auto-start torrents** is enabled by default for eligible DODI and Online-Fix pages. Turn it off before adding a page if you want to review first. Keep security software on. If Windows blocks a file, leave it in quarantine. A matching hash alone cannot tell you whether a third-party file is safe.

## Verify a download

On the [Korvi 1.3.1 release page](https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1), download **Korvi-Manager-v1.3.1-setup.exe**. You can ignore GitHub’s source archives. The [1.3.1 release notes](RELEASE-1.3.1.md) give the installer’s SHA-256 and project signature.

Open PowerShell in your download folder. Run the following command and compare all 64 characters in the **Hash** column with the published SHA-256. Uppercase and lowercase are equivalent.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath ".\Korvi-Manager-v1.3.1-setup.exe"
```

For an independent signature check, use Node.js 22.15+ and a trusted Korvi checkout with the project public key. From the checkout, run the following commands in PowerShell. Adjust the path if you saved the EXE outside Downloads. At the prompt, paste the Base64 project signature from the release notes.

```powershell
$signature = Read-Host "Paste the Base64 project signature"
node --input-type=module -e "import { readFile } from 'node:fs/promises'
import { verifySignature } from './src/update/signature.js'
await verifySignature(await readFile(process.argv[1]), Buffer.from(process.argv[2], 'base64'))
console.log('Verified Korvi installer signature')" "$HOME\Downloads\Korvi-Manager-v1.3.1-setup.exe" $signature
```

The check reads the installer without running it. Look for **Verified Korvi installer signature**. If either check fails, stop and verify the download source. The signature covers the installer only.

## Install the Windows suite

1. [Download the Windows x64 installer](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe) and [verify it](#verify-a-download). Windows may show an unknown publisher because the EXE lacks Authenticode signing. If you are [upgrading](#updates), pause transfers and exit Korvi Manager from the tray first.
2. Stay online for the [automatic media setup](#automatic-media-setup). The first run downloads about 181 MB and needs at least 400 MiB free on your Windows drive. Run **Korvi-Manager-v1.3.1-setup.exe**. Select your **Browser**. For Opera GX, choose **Opera**. To change your download location, click **Choose** beside **Folder for new downloads**. Click **Install and open**. Existing transfers keep their original paths.
3. Wait for **Manager and media tools ready**, then click **Copy path**. Follow the instructions for your browser. If it already has Korvi loaded from the same folder, reload that entry and refresh your open tabs.

| Browser | Page to open if needed | What to do |
| --- | --- | --- |
| Chrome | `chrome://extensions/` | Turn on **Developer mode**, choose **Load unpacked**, paste the folder path and click **Select Folder**. |
| Opera or Opera GX | `opera://extensions/` | Setup opens Extensions automatically. Turn on **Developer mode**, click **Load unpacked** and select the copied folder. |
| Brave | `brave://extensions/` | Turn on **Developer mode**, click **Load unpacked** and select the copied folder. |
| Firefox or Zen | `about:debugging#/runtime/this-firefox` | Click **Load Temporary Add-on…**, paste the copied path to `manifest.json` and click **Open**. Repeat after each browser restart. |

**After restarting Zen or Firefox** open **Start → Korvi → Reload Korvi in Zen** or **Reload Korvi in Firefox**. Click **Copy path**, then **Load Temporary Add-on…** in the browser and open the copied file. If your build has no shortcuts, open the page in the table and paste `%LOCALAPPDATA%\Korvi\firefox\manifest.json` directly in the file picker. Keep AppData. Reloading the add-on leaves the desktop queue intact. This temporary installation still requires browser confirmation after each restart.

Use **Start → Korvi → Korvi Manager** to open your queue. Use **Korvi Setup** to add a browser or repair the installed files.

| Chrome | Opera | Firefox |
| --- | --- | --- |
| ![Choose a Chrome folder](setup-chrome.png) | ![Choose an Opera folder](setup-opera.png) | ![Select the Firefox manifest](setup-firefox.png) |

Setup installs the manager for your Windows account and registers its native messaging host. Keep the browser files in place. You can remove the installer. Pin Korvi and refresh open game tabs. Choose **Settings → Downloads → Download manager → Korvi Manager**, then **Open Korvi Manager** to check the connection.

| What you need | Where to find it |
| --- | --- |
| Chrome, Opera and Brave folder | `%LOCALAPPDATA%\Korvi\extension` |
| Firefox and Zen manifest | `%LOCALAPPDATA%\Korvi\firefox\manifest.json` |
| Manager and native host | `%LOCALAPPDATA%\Korvi\bin\Korvi.Manager.exe` |
| Media tools | `%LOCALAPPDATA%\Korvi\tools` |
| Offline instructions | `<browser> setup.html` in `%LOCALAPPDATA%\Korvi` |
| Quick guides | `README.txt` and `LIS-MOI.txt` in `%LOCALAPPDATA%\Korvi` |
| Chrome, Opera and Brave ID | `dnibkfmeiinplijgbpdinhdippkhefli` |
| Firefox and Zen ID | `korvi@mimomode.github.io` |

**Opera and Opera GX.** Click **Install and open Opera** even if the browser is closed. You may briefly see the Korvi guide before Extensions opens. If the guide stays open, click **Open Opera** in setup to retry or enter `opera://extensions/` in the address bar. Retrying keeps the installed files in place.

**Brave.** Choose **Install and open Brave**. The installer opens a local guide before navigating to Extensions. If you still see the guide, use **Open Brave** to retry or enter `brave://extensions/` yourself.

**Firefox and Zen.** The bundled add-on uses Firefox 140 or later and works in compatible builds of [Zen](https://docs.zen-browser.app/user-manual/extensions). [Mozilla’s temporary loader](https://extensionworkshop.com/documentation/develop/temporary-installation-in-firefox/) removes the unsigned add-on at restart. Use the same `manifest.json` each time. The manager and files stay installed.

| Brave | Zen |
| --- | --- |
| ![Select the unpacked folder in Brave](setup-brave.png) | ![Load the temporary manifest in Zen](setup-zen.png) |

To add another browser, run setup again and select it. Chrome, Opera and Brave share one folder. Firefox and Zen share a separate folder. For Edge, select the Chrome option, then load the Chromium folder in `edge://extensions/`. If the folder is already loaded, click **Reload** on its card. Disable older copies loaded from other folders.

With Korvi Manager, **Auto-start torrents** defaults to on for eligible DODI and Online-Fix articles. Peers can see your IP address and receive data. **Auto-start selected files** controls complete archive batches separately.

## Import HTTPS links

For a single file, choose **Add download** (Ctrl+N) in Korvi Manager. For a batch, **Import links** (Ctrl+I) accepts up to 3,000 public HTTPS links. A TXT file must be UTF-8 and no larger than 4 MiB.

1. Choose **Paste links** or **Open TXT**. Use one address per line. Add ` | filename.ext` to set a name. You can try this sample to see how Korvi flags a duplicate without starting a download.

   ```text
   https://example.org/field-recording.wav
   https://example.org/notes.pdf
   https://example.org/notes.pdf
   https://example.org/download?id=42 | Transcription.pdf
   ```

2. For your own files, **Check headers** asks each server for names and sizes. Edit **File name** if needed. Correct flagged rows or select **Queue valid links only** to leave them out.
3. Choose a **Category** and enter a **Folder name**. For a media playlist, **Batch name** labels the group in your queue. Audio files go to **Music** and video files to **Videos**. Korvi adds a number when a filename is taken. Use **Set folders → Choose → Save folders** to customize the destinations. Existing downloads stay where they are.
4. Check the number on the **Queue** button, then click it. Expand the batch in Manager to see each file.

![Link import with a repeated address and a missing file name](manager-links.png)

## Choose what the browser sends

Open **Settings → Browser** in the extension. The options below work independently of the [buttons on a player](#download-from-a-player).

| Tool | How to use it |
| --- | --- |
| **Right-click menu** | Right-click an HTTPS link, image, audio file or video and choose **Download with Korvi**. Check the source and file name, then select **Send to Korvi**. |
| **Media in this tab** | Open a public HTTPS page, click the video button in the popup and select an available source. Scanning runs only when you ask. Embedded players and temporary `blob:` links may have no usable source. |
| **Browser downloads** | Allow download access. Under **Site rules**, add the file domain without a path, for example `downloads.example.org`. If the page uses a different domain, add that too. Permissions cover subdomains. Other sites keep downloading in the browser. |

<img src="popup-browser.png" width="365" alt="Optional browser tools and download rules"> <img src="popup-media.png" width="365" alt="Media sources detected in a tab">

Choose **Ask** to decide for each eligible download, **Korvi** for automatic transfers or **Browser** to make an exception. The most specific rule for the file domain wins. To limit transfers to large archives, try **Minimum size (MiB)** of `50` and **Included file types** of `zip, 7z`. Files of unknown size stay in the browser when you set a positive minimum.

With **Ask**, closing the prompt keeps the file in your browser. When you choose Korvi, the browser pauses while Manager checks the file. Korvi cancels the browser copy only after Manager confirms its queue entry. If Manager is unavailable or outside scheduled hours, check the browser. If you see an uncertain result, check both queues before retrying.

Automatic transfers require a public HTTPS download. Private windows, redirects, downloads submitted by forms using POST, programs, torrents and supported game sources are excluded. Turn off **Browser downloads** to stop automatic transfers. Sites that also use player buttons may retain access.

## Automatic media setup

After you click **Install and open**, Korvi downloads, verifies and configures FFmpeg, FFprobe, yt-dlp and a private copy of Node.js for your Windows account. You can use the [player buttons](#download-from-a-player) without selecting programs or changing the system PATH. Setup reuses verified components when you run it again.

![Korvi Setup downloading FFmpeg and FFprobe for Chrome](setup-media-progress.png)

If setup cannot finish downloading the tools, check your connection and free space, then click **Retry tools** in Korvi Setup. This retries the tools without reinstalling Manager. Keep the installed tools in `%LOCALAPPDATA%\Korvi\tools`.

![Retry tools in Korvi Setup when a media download fails](setup-media-retry.png)

<details>
<summary>Install without opening the setup window</summary>

Close Manager from the tray before replacing a running version. From the folder with the installer, run this PowerShell command. It preserves configured browsers and defaults to Chrome on a fresh installation.

```powershell
$setup = Start-Process -FilePath .\Korvi-Manager-v1.3.1-setup.exe -ArgumentList '--install-silent' -WindowStyle Hidden -Wait -PassThru
$setup.ExitCode
```

To target one browser, add its name after `--install-silent` in the argument string. Choose Chrome, Opera, Brave, Firefox or Zen. Exit code 0 means the local files and tools are ready. Code 1 indicates an installation error, 2 an unsupported browser, 3 a media tool failure and 4 a timeout. The browser still controls extension loading and website permissions.

</details>

<details>
<summary>Use your own media tools instead</summary>

Open **Media → YouTube tools** in Manager. Select the standalone Windows [yt-dlp.exe](https://github.com/yt-dlp/yt-dlp/releases/latest), [Node.js](https://nodejs.org/en/download/) 22+ or [Deno](https://docs.deno.com/runtime/getting_started/installation/) 2.3+, and the folder containing `ffmpeg.exe` and `ffprobe.exe`. Check the paths and hashes before approving the programs. If you replace a program, approve it again.

![Custom YouTube tool selection with example paths](manager-youtube.png)

To change only FFmpeg and FFprobe, choose **Media → Audio tools → Choose tools** and select their shared folder. Use a trusted [Windows FFmpeg build](https://ffmpeg.org/download.html).

</details>

## Download from a player

You can save media you have permission to keep from compatible HTTPS players. The buttons use Manager even if you selected JDownloader for games. Your browser asks for access when you first enable the buttons for a site or for all HTTPS sites.

1. On a page with a player, open **Korvi → Settings → Browser**. Enable **Only on this site** or **MP4 & MP3 on all HTTPS sites** and accept the browser permission. On YouTube, you can also open Korvi and choose **Show on this site**.
2. Start the video or audio. Move the pointer over the player you want if several are visible. Choose **MP4** to save a video with its audio or **MP3** for sound only. Click **×** to minimize the buttons and **K** to reopen them.
3. Follow the transfer in Manager. Gaming mode defers processing. Allow space for the source files and the exported file.

<img src="player-video.png" width="650" alt="Download buttons on a sample video player">

<img src="player-audio.png" width="460" alt="MP4 and MP3 buttons above a web audio player">

<img src="popup-youtube.png" width="354" alt="YouTube title, duration and the Show on this site shortcut">

On an audio-only player, **MP4** saves an audio track in an MP4 container. Silent videos only support **MP4**. MP3 conversion uses 320 kb/s and keeps existing MP3 audio without re-encoding. A higher output bitrate cannot recover detail lost in the original recording.

If the buttons are missing, grant access to the player’s site too, reload the tab and start playback. Korvi also offers both formats in the popup on a YouTube watch page. Use public videos that work without signing in. The buttons support direct files and compatible on-demand HLS or DASH playlists. Some players use temporary `blob:` addresses without a usable source. Live broadcasts, DRM and streams requiring cookies or access verification are unsupported.

**YouTube stopped at 0 B?** When a public stream returns HTTP 403 or 410, Manager checks for fresh links once. It resumes a partial file only when the tracks still match. If the row was already marked **Failed** before you updated, select it and click **Retry** once. Check for a second copy in the queue first.

To hide the buttons, turn off the all-sites option and remove individually authorized sites. Review the extension’s site access in your browser to revoke a broad permission.

## Save a video

For a direct MP4 or WebM link, use **Add download**. For an unencrypted HLS or DASH video on demand, use the playlist URL. The installer [sets up FFmpeg and FFprobe](#automatic-media-setup). Save only media you have permission to download. Live streams, DRM, encrypted segments and some complex playlists are unsupported.

1. Choose **Media → Video link**, paste the public `.m3u8` or `.mpd` link and click **Inspect**. You can also select a playlist from **Media in this tab**.
2. Choose **Video quality**, audio and optional subtitles. Available tracks depend on the quality. Check the file name and click **Queue video**. Manager saves an MKV in the **Video** category.

![Video quality, audio and subtitle selection in Korvi Manager](manager-video.png)

Allow space for the temporary tracks and final MKV. Size estimates depend on the playlist’s duration and bitrate. On resume, Manager checks saved segments. If the playlist changed, inspect a fresh link and start a separate transfer. Video downloads wait until you leave **Gaming** mode.

## Export audio

Choose **Media → Audio tools → Open media** and select a local file, or use **Extract audio…** on a completed video. Choose the track and format, then click **Export audio** and select a new destination. The source stays intact.

| Format | Use it to |
| --- | --- |
| **Original** | Copy a compatible track without re-encoding or further quality loss. |
| **MP3**, **AAC** or **Opus** | Choose a smaller file or a format your player accepts. |
| **FLAC** or **WAV** | Prepare audio for editing. A larger file cannot restore detail lost in the source. |

![Audio export with two available language tracks](manager-audio.png)

Keep the audio window open. Switching to **Gaming** interrupts conversion and it starts again when you leave that mode. Local exports do not resume after closing Manager.

## Performance and window behavior

Select a mode in the dashboard or the tray menu. The choice survives restart. All modes respect scheduled hours.

To change the download location, open **Settings → Downloads → Download location → Choose**, pick a writable folder and select **Save settings**. **Default** restores the original location. This applies to new batches from both the extension and the desktop. Existing files and partial transfers keep their original paths, even after restart. JDownloader uses its own settings.

| Mode | What changes |
| --- | --- |
| Balanced | Uses the file count, connections and optional rate cap in Settings. The defaults are 3 files and 4 streams per file. |
| Full speed | Removes the app rate cap and allows at least 4 simultaneous files and up to 16 streams per new HTTP file, 160 peers per torrent and 256 peers in total. Real throughput depends on the server, disk, network and available ranges. |
| Gaming | Uses the lower of the configured gaming rate (1 MiB/s by default) and any existing Balanced cap. It starts one file with one stream, lowers the app priority, limits torrent uploads, mutes manager alerts and postpones new extraction. |

For a new large HTTP download, select **Full speed** before starting. When the server supports ranges, the manager writes them directly into one temporary file and verifies them in order as they arrive. It records flushed offsets about every eight seconds and on interruption. Older partial downloads keep their original layout until they finish.

The stream settings are upper limits. Files up to 24 MiB use one stream. Larger files can use several if the server supports byte ranges. Korvi can reduce the connection count for comparable transfers and adjust it based on throughput. The HTTPS engine shares a limit of 32 open responses across all jobs, with up to 16 per host. Segmented video has lower limits. See the [download benchmarks](BENCHMARKS.md) and [media tests](BENCHMARK-MEDIA.md).

When switching, eligible active ranged transfers are requeued and continue from saved pieces. Existing non-resumable transfers can finish under the shared rate limit. Ongoing extraction can finish. Tune the gaming cap to leave bandwidth for your game. No fixed cap guarantees latency on every connection.

### Example settings for a second drive

1. Click the gear in the Windows app and select **Choose** under **Download location**.
2. Pick a writable folder such as `D:\Downloads\Korvi` and select **Save settings**.
3. Reopen Settings to check the saved path. Add a new batch named `Distant Shores`. Its folder icon opens `D:\Downloads\Korvi\Distant Shores` if that name is available.
4. To limit downloads to the night, set **Start hour (local)** to `22` and **End hour** to `7`. Reset both to `0` to download all day.

| Download location and extraction | Daily schedule |
| --- | --- |
| ![Download location and extraction choices](manager-settings.png) | ![Schedule spanning midnight](manager-schedule.png) |

Use **Speed limits** for connection and bandwidth settings. Open **App behavior** for startup, close behavior and alerts.

### Keep the queue running

![Close prompt with Exit app, Minimize to tray and Don’t ask again](close.png)

Close the window to choose between **Minimize to tray** and **Exit app**. **Don’t ask again** remembers the choice under **Settings → App behavior → When closing the window**. The title bar minimize button sends the window to the taskbar. **Exit manager** in the tray always quits the app.

Search by title or filename with Ctrl+F. Ctrl+N adds a transfer. Open a row’s game folder with the folder icon.

## Download controls

A multipart batch starts collapsed. Its row shows combined progress and speed. Click the arrow beside the title to see the files. With the group focused, use Right to expand, Left to collapse or Enter to toggle.

Drag from empty space below the rows or the narrow left margin to select several downloads. Hold Ctrl to add to your selection. Drag toward the top or bottom edge to scroll. Select the group row to act on all its files, or expand the group and select individual files. Check your selection before deleting.

![Korvi Manager showing the individual downloads inside an expanded batch](manager-expanded.png)

**Delete download and files…** permanently deletes the selected downloads and partial files. Extracted copies stay on disk. To keep all files, use **Remove from list…**. To retry later, use **Cancel download** to keep both the row and its data. To delete files, select the rows, press **Delete** and confirm. Manager stops active transfers first. The extension refreshes progress on its next sync and retains the extraction links.

After sending, the extension checks that the batch appears in Manager. **Send unconfirmed** means it could not verify receipt. Open Manager, clear any search or filter and check **All** before retrying. A confirmed batch can still be queued, paused or waiting for metadata.

- **Queue** shows the current manager's batch progress. Use the desktop window for individual files, the speed chart, ETA, details and torrent approval. Choose **Minimize to tray** to keep working in the background.
- Desktop **Settings** control 1–12 simultaneous jobs, 1–16 HTTP connections per file, a shared KiB/s target, daily local start/end hours, notifications and automatic extraction. Equal hours allow all day. An end before the start crosses midnight. The engine uses fewer connections for small files or servers without range support. Limits apply to payload traffic and may fluctuate.
- By default, files are in `%USERPROFILE%\Downloads\Korvi\<game title>`. Batches with the same title receive numbered suffixes. Older batches retain their original locations so partial files remain resumable. Cancel retains partial data for Retry. Remove drops a queue entry and leaves its files on disk. Balanced and older multipart transfers can need twice the file size during assembly. The Full speed direct path needs space for one copy plus a small checkpoint. Unpacking needs additional space.
- The queue and settings persist under `%LOCALAPPDATA%\Korvi\data`. Windows DPAPI protects the stored queue, including signed URLs, for the current user. Downloaded files and cached torrent metadata are ordinary files. Enable **Start at Windows sign-in** in desktop Settings for automatic launch at Windows sign-in. Otherwise reopen the manager. A server must support ranges and provide a matching validator or expected hash for byte-level resume. Other transfers restart from zero.
- **Automatic retries** apply to individual HTTPS files in Korvi Manager. After a timeout, dropped connection or temporary server error, Manager releases the download slot and retries up to six times. The usual waits are 3, 10, 30, 60, 120 and 300 seconds. Link renewal can change this timing, and a host can ask for a longer wait. Expand the batch to see the next retry time. Pause, cancel or remove the file to stop retries. A persistent failure, disk error or failed integrity check needs attention.
- A host may require a verified browser session even if you can open its links by hand. Enable **Find missing parts on FileKeeper, then DataNodes** before sending a batch. If the host rejects a part, Manager can try the matching FileKeeper volume after the host’s countdown. Keep the browser open for link renewal. Choose **… → Retry** on a failed batch to retry without downloading completed parts again.
- For a missing volume, select **DataNodes → Korvi** and allow optional download access. Leave the tab open. Korvi waits for the free button to become available. Complete any check the site requests. If the button remains after the countdown, click it.
- For 15 minutes Korvi watches only the last part opened this way. It pauses the matching browser transfer and imports its link. If you clicked **Start** in the file picker within the last 15 minutes, the unchanged selection goes to Manager once every selected part is ready. Otherwise click **Start** when ready.
- If automatic import fails, pause the browser transfer and choose **Import DataNodes link** in Korvi. Avoid sending a file that the browser already finished.
- SHA-256 is calculated on HTTP completion and checked when an expected digest is available. In **Add download** you can enter a digest from a trusted source. **Extract other archives** supports unencrypted ZIP, RAR and 7z archives after the batch completes. It writes to a separate `.contents` folder. Keep all volumes together. The manager never launches downloaded programs.

### DataNodes only

Select **Korvi Manager** under **Settings → Downloads**. In **Extraction**, paste full DataNodes file pages, one per line. Use distinct file IDs and filenames. For example, a two-volume list has this shape. The example addresses are placeholders.

```text
https://datanodes.to/example01/Sample.part01.rar
https://datanodes.to/example02/Sample.part02.rar
```

Choose **Extract links**, check the files, then click **Start in Korvi Manager**. For pasted lists the extension selects **DataNodes only**. You can also select that mode for a batch when every checked item has a matching DataNodes page.

Korvi uses one tab for the selected files, waits for the free controls and checks the filename. The browser may request download access for Korvi and separate permission for DataNodes to download multiple files. Respond to any verification shown by the host. A matching browser transfer normally pauses while Manager takes over. A very small file can finish in the browser first, in which case you may also have a browser copy.

The selection goes to Manager when all its links are ready. The 15-minute window starts with the first page. Use smaller batches if the host imposes long waits. Close the tracked tab to stop collection. If collection stops, check the list before retrying. Neither the initial transfer nor link renewal uses FileKeeper in this mode.

### Inspect active connections

Expand a batch and choose **… → Connections** on a file. Check the server, HTTP response, byte range, bytes received and speed for each active HTTPS transfer. A reused connection may lack an IP address. The list clears when the transfer finishes. BitTorrent peer addresses stay private.

![Two active connections serving different ranges of the same file](connections.png)

## DODI, Online-Fix and torrents

If Manager blocks a torrent, check the filename and type in the warning or **Details**. A single script or shortcut can block the entire torrent. Choose a source without that file.

With **Korvi Manager** selected, paste a new article, use its page button or add it to the queue. **Auto-start torrents** sends a single matching torrent or magnet to the manager automatically. Disable this setting to wait for **Start in Korvi Manager**. That button starts a matching torrent directly after the manager validates it. DODI prioritizes a single torrent file, then a magnet or a complete set of archives. Online-Fix reads the public torrent directory and ignores the separate repair directory. The selected torrent can still include a repair archive. When the article specifies a game version or build and there are versioned torrent files, the extension requires an exact match. The manager checks the torrent name, members and identity before starting the payload. Peers see your IP address and may receive data from you.

If a public Online-Fix directory torrent is still slow after 20 seconds, the manager can use matching Pixeldrain files listed by Online-Fix Hosters. A **Web mirror** label indicates recent mirror activity. This uses the same transfer, file layout, pause controls and piece hashes. The manager skips private torrents, incomplete or ambiguous mirror lists and entries marked dangerous. Availability and host limits still apply.

### Extract an Online-Fix game and apply its repair

In Korvi Manager open **Settings**, enable **Extract Online-Fix games and apply Fix Repair** and select **Save settings**. This switch defaults to off, independent of **Extract other archives**. It applies to eligible completed downloads still in the queue as well as new downloads. Gaming mode defers new extractions.

The manager uses the standard Online-Fix archive password automatically. For encrypted multipart RARs install WinRAR in the standard Windows Program Files folder so the manager can use its UnRAR reader. It reads self-extracting volumes as data only when the archive format is supported. The manager stages one main archive set and its matching repair, if present, before publishing a new **Game** folder under the transfer’s folder. Matching files are replaced only in this fresh copy. The original archives remain available. No program from the archive runs. Hash checks do not establish software safety.

If Windows blocks a repair file or the final integrity check fails, leave the file in quarantine. The manager blocks another extraction attempt after a repair verification failure. Inspect **Attention** and the transfer details.

If **Game** already exists, move it before choosing **Retry extraction** from the row menu. For other failures, check Details, the available disk space and the downloaded volumes. **Attention** lists failed extractions. Keep enough free space for both the archives and the extracted game.

### Host checks and matching rules

For Online-Fix pages such as DayZ (DayZavr), use the updated Windows manager and extension together. The torrent button can lead through an Online-Fix countdown to a public MEGA folder. The native host waits for the countdown, retrieves a single torrent and checks its integrity and multipart client name. The extension receives the verified magnet. The share key stays out of browser history and saved transfer requests. The manager uses its list of public trackers for this route. Passwords, challenges, multiple targets and unknown formats stop automatic resolution. A self-extracting first volume can be an executable. The manager never runs it. A matching hash does not certify that an installer is safe.

Keep the small Zovo countdown window visible. The extension follows the publisher’s Visit link, checks the resulting host page and tries alternatives. In Auto-start mode it can request the public **Free Download** step for a matching Up-4ever torrent. A filename on a form alone cannot start a download.

Auto-start can search Torrents CSV using the game title and DODI label. It checks the host filename when available. If a countdown has no usable destination, the DODI share heading must agree with the numbered game article. Only one matching public info hash can qualify. The manager retrieves metadata by hash from iTorrents or requests it from peers if the cache is unavailable. It checks the hash, full name, exact byte count, visibility and file list before downloading. It uses a limited set of public trackers for these magnets. These checks cannot authenticate the publisher or certify an installer. The extension shows **Magnet · Torrents CSV** on matching rows.

The matcher keeps sequels, years and subtitles distinct and rejects conflicting versions, ambiguous hashes and incomplete results. If a separate update link explains a newer headline version, the queue displays the base repack version when known and omits the patch version otherwise. The patch is excluded. For a selective release, the manager checks the mandatory archives plus the smallest language pack against the published minimum and compares all optional filenames before starting the full torrent. Matching metadata alone cannot establish the exact build or included DLC.

A FileKeeper link can end in `.torrent` and still lead to an HTML countdown. The manager keeps the session in memory for that request, checks the advertised filename and fetches the signed file without sending the session to the file server. Retry reopens the original host page. A password or CAPTCHA stops the request. If a previous transfer is waiting in **Review**, extracting the same article again can reuse the row and folder. The manager checks the cached torrent against the new request before starting. A mismatch leaves the pending transfer untouched.

An audio list on a DODI article describes supported languages. If the post omits specific pack filenames, the catalog match requires matching release tags and a compatible minimum size. Only listed languages qualify. Some voices may be integrated into the main archive, so the torrent can have fewer individual voice packs.

On NTFS, the manager creates sparse partial files for large DODI data archives and Online-Fix `-OFME` archives, including multipart RAR files. Early pieces can land near the end of a file without reserving the entire gap. Explorer may display a large logical size while the value under **Properties → Size on disk** remains small. Completing a transfer still requires space for all the files.

Some older catalog torrents end with a small web shortcut sharing the installer’s last piece. For a verified, flat DODI archive and installer layout the manager marks that file as skipped before starting, redirects overlapping bytes into an inert cache file and removes it when the transfer stops. Other shortcut layouts are rejected.

If the catalog has no unambiguous match and a host needs verification, open the matching torrent page from the result and complete the host’s check. Keep that page open. For the first 15 minutes after starting the current job, Auto-start can detect a newly loaded matching host page and look for a single visible torrent link. **Retry** checks open pages and the saved destinations without repeating resolved countdowns. Restarting the browser or opening another job ends this automatic follow-up. A blocked, deleted or ambiguous file may remain unavailable.

When a supported page advertises the exact torrent filename, choose **Open and collect torrent**. Allow the browser’s optional downloads permission to collect attachments. Complete any verification on the host. Leave the browser’s download destination at the Windows profile’s default Downloads folder and keep the original filename. For 15 minutes the extension can match a newly completed download by source, filename and time. The updated manager checks size, modification time, torrent identity, members and title before queuing it. It preserves the original file. A different download folder, a renamed file, missing origin information or denied permission may require **Open torrent**. The extension cannot solve a CAPTCHA.

When a FitGirl page lists a single matching torrent and the direct selection is incomplete, you can choose **Use torrent** in Korvi Manager mode. This requires your confirmation and sends the entire torrent, including optional files. Peers can see your IP and may receive data from you. If no match is available, retry the direct links.

Local files opened with **Open torrent** and restored jobs retain the existing review flow. Turn off **Auto-start torrents** to choose when to send fresh article torrents. File and piece checks cannot establish publisher identity or rule out malware. Scan downloads before opening anything. Use only authorized files.

## Troubleshoot an incomplete batch

- Select **Show missing parts** to see the affected files. A host can leave some links unchecked. Wait for a rate limit to expire or complete the host’s check, then use **Retry**. Check the full selection before sending.
- A confirmed handoff means Manager has the files in its queue. Check **Settings → Schedule** for the daily window. Unknown sizes use a completed file count until the total is known.
- Open **Attention** and double-click a file for details. A missing file, invalid filename, duplicate destination, unavailable peer and failed hash check require different actions. For a local torrent use **Open torrent**. For a magnet, review the request to contact peers and verify the file list before starting.
- To share an issue, choose **… → Details → Diagnostics** on the affected row. Check the report, then click **Copy report**. It includes the version, mode, state, issue category, progress and retry counts. It omits file names, paths, identifiers, links and raw error text. You decide where to paste it. Korvi sends nothing automatically.
- Set extension notifications under **Settings → Display and alerts**. In Manager use **Settings → App behavior → Desktop notifications**. Manager groups batch results and spaces Windows notifications at least ten seconds apart.

## Remove or upgrade the Windows app

Exit from the tray before installing a newer manager. To unregister the integration, run `& "$env:LOCALAPPDATA\Korvi\bin\Korvi.Manager.exe" --unregister` in PowerShell after exiting. Remove the extension through the browser. The app directory, library and downloads remain until you remove them. Back up anything you want to keep.

## Choose files and extract

When you open a FitGirl page with separate packs, Korvi waits for your selection before checking file hosts. Select a category to toggle all its files. Expand **Languages**, **DLC** or **Options** to choose individual packs. **Game** includes the base files and any content built into them. **Not listed** means no separate pack was identified by filename.

To get the base game and French in this example, keep **Game** checked and clear **Languages** and **Options**. Expand **Languages** and check **French**. The 145 game files and four language files add up to **149 of 241**. Leaving **Options** clear skips 52 multiplayer volumes and one bonus file. Korvi lists the standalone executable separately and leaves it out of the batch.

| Select the French pack | Check the selected categories |
| --- | --- |
| ![French selected with all four parts](fitgirl-languages-en.png) | ![149 of 241 files selected](fitgirl-selection-en.png) |

**Links only** checks the selected files without sending them. **Start in Korvi Manager** checks the chosen links and sends one complete batch. Queued articles use your saved preferences.

**Waiting for the batch to appear?** Keep the browser open while the file count changes. FileKeeper may require a separate countdown for each file. At five seconds per file, 149 files take over 12 minutes even before network delays. In Manager, check the received byte count to confirm that data has started arriving.

- In **Settings → Game languages**, choose one or more packs or use the browser language. An empty selection includes all languages. **Include optional files** is on by default. Settings apply to new extractions. Interface language is independent from game language.
- Click **Download with Korvi** near the download mirrors on a supported game page. Alternatively, open the toolbar popup to use the detected page, paste a game URL or enter a full FitGirl list or single FuckingFast part.
- Recognized language and optional files follow the saved preferences. Unknown files remain selected. An explicitly requested single part is always included. File selection relies on filenames and cannot split a language embedded in a larger archive.
- The extension reads the available lists and resolves selected files. It checks FileKeeper and then DataNodes for matching files when needed. Manual backup lists must belong to the same edition. Host limits, countdowns and human verification still apply.
- Search or filter the results. The header checkbox controls visible rows. Click **Retry** after selecting skipped files or completing a host check. Use **Refresh links** if signed links have expired.
- Select a format to copy, export or send. Direct mode requires every selected link. Partial and host-page formats are explicit choices. A continuous number sequence cannot prove the last volume exists or verify archive integrity.

## Queue and game details

Open **Queue**, paste one game page per line and click **Add to queue**. The queue normalizes and deduplicates URLs. A batch that would exceed 40 entries is rejected in full. Remove finished items to free space. Clicking the page button on another game while extraction is running adds it to the queue.

- Games are processed one at a time through extraction and optional submission. The selected manager controls simultaneous downloads after handoff. New matching DODI and Online-Fix torrents start by default in Korvi Manager. For archives or JDownloader, enable **Auto-start selected files** before adding a batch for unattended submission.
- Use ↑ to run a waiting game next. Pausing the queue takes effect after the current game. Pausing an extraction stops that job and holds the line. Review incomplete items with **View**. After an interruption, resume the remaining queue and review any uncertain submission before resending.
- The queue persists independently of history until entries are removed. Recent results can be reopened during the current session. Older or expired results require fresh extraction. Saved game information includes the cover URL, version, repack number and article posting date when available. The date refers to the article publication.
- Motion follows the system’s reduced-motion setting. Host countdowns and JDownloader connection retries show remaining time when known.

## Live JDownloader progress

Local Click’n’Load remains available without an account. Its acknowledgment confirms receipt only. For actual package progress use the [MyJDownloader API](https://my.jdownloader.org/developers/).

1. Sign in to MyJDownloader in the JDownloader desktop app and keep the device online.
2. Open **Settings → JDownloader tracking** in the extension, sign in there and select the device. A single device is selected automatically. Confirm the device before turning on **Auto-start selected files**.
3. Submit a new selection. The extension sends an encrypted add-links request with a unique package marker. It reads the package’s downloaded bytes, total size, speed and reported ETA from JDownloader. **Queue** shows transfers from this browser session. Renaming the package or removing its marker can prevent matching. Unknown ETA and offline devices are shown explicitly.
4. Sign in again after restarting the browser or if the session expires. **Use local mode** disconnects the extension and clears the session’s monitor. Changing devices or disconnecting does not cancel existing JDownloader downloads.

The extension checks active packages about every five seconds while the popup is open and about every 30 seconds in the background. Browser scheduling can delay checks. **Settings → Display and alerts → Desktop notifications** has independent switches for extraction and download events. Connected mode reports observed activity. Local mode reports an accepted start request. Desktop alerts depend on browser and OS permissions.

## JDownloader and recovery

**Start in JDownloader** requests immediate download through the selected service. It does not run an installer. Enable **Auto-start selected files** to send a complete selection automatically. A missing pack, unresolved part, gap, warning, selection change or previously submitted job prevents automatic sending.

In local mode, if JDownloader is closed, the popup shows a reminder and the badge reads **JD**. The worker retries the local connection until it succeeds or you cancel. A transfer with an uncertain response is never retried automatically. Check LinkGrabber and Downloads before sending again. JDownloader may request confirmation.

One extraction runs at a time. Close the popup freely and reopen it to check progress. Pause and resume reuse resolved links during the current browser session. If the worker is interrupted, reopen the popup and resume. After a browser restart, use **History → Reopen** to retrieve fresh links with your previous choices. Reopened jobs always wait for a manual send. Paste entries require their full URL again after the key leaves the session.

## Updates

Download **Korvi-Manager-v1.3.1-setup.exe** from the [1.3.1 release page](https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1) to update Manager and the extension together. The update checker directs you to the Windows installer for this release.

1. Finish or pause active transfers and exit Manager from the tray. Keep the original download folders, partial files and `%LOCALAPPDATA%\Korvi` in place.
2. [Verify the installer](#verify-a-download), run it under the same Windows account and choose your browser.
3. [Reload the extension](#install-the-windows-suite) in each browser you use. Refresh open tabs. Open Manager and resume paused jobs. If the server cannot resume a file or the source has changed, that file may need to start again.

## Permissions and privacy

| Access | Purpose |
| --- | --- |
| Native messaging | Exchange validated transfers and status with the Windows app. |
| FitGirl, its paste domain, DODI and Online-Fix | Show a button on supported articles, read the page and decrypt lists locally. |
| uploads.online-fix.me and zovo.to | Read public torrent indexes on HTTPS port 2053 and follow supported countdowns. |
| hosters.online-fix.me and pixeldrain.com | The desktop app can request a public mirror listing and byte ranges for a slow Online-Fix torrent. No browser session or API key is sent. |
| torrents-csv.com | Search by game title and DODI label on eligible automatic extractions. No host URL, login or cookies are sent to the catalog. The desktop sends the public info hash to itorrents.net. |
| SwiftUploads, Up-4ever and FileCrypt | Read public host pages and check matching open pages for a visible torrent after verification. |
| declarativeNetRequest | A temporary rule blocks navigation away from Zovo in the extension’s countdown tab. It is removed with the helper. |
| FuckingFast, FileKeeper and DataNodes | Resolve links and inspect redirects belonging to the extension. A matching open tab can be used after verification. |
| MyJDownloader API | Optional sign-in and encrypted device requests. The device receives the selected links and package name. The password is used in memory for login. Session keys and transfer stats stay in browser session storage. |
| Notifications and alarms | Show desktop events and check active transfers while the popup is closed. |
| Cover images | Load HTTPS images from supported cover hosts without a referrer. Image hosts receive normal network requests when covers appear. |
| Localhost | Contact JDownloader at `127.0.0.1:9666`. |
| GitHub API and release assets | Check and download releases on request. |
| Local storage and the approved directory | Save preferences, history, the update folder handle and a temporary update flag. |
| Downloads, optional | **DataNodes → Korvi** watches for and pauses the requested volume to import its link. Torrent imports on supported hosts send a filename, size and timestamp to the local app. They exclude the download path and signed host URL. If you enable **Browser downloads**, Korvi can pause, resume or cancel matching browser downloads. |
| Active tab and context menus | Show the optional HTTPS link action. Inspect the selected page on request or identify the current YouTube video when you open Korvi. |
| Optional HTTPS sites | Match eligible browser downloads or display player buttons on authorized HTTPS sites. The player sends the selected source to Manager only after a click. A site can be used by more than one option. |

When you send a file to Manager, the browser can temporarily store its URL for this session. Korvi keeps a download ID, timestamp, request ID and transfer stage to recover interrupted handoffs. Manager receives the selected URL, file name, request ID and any known size or media type. URLs can contain private tokens. Korvi excludes browser cookies, authorization headers and local download paths from this message.

The current job, paste keys and resolved links use browser session storage. Remove queue entries separately if you want to remove saved queue metadata. History keeps up to 20 distinct sources on this device with titles, timestamps, counts, status, pack choices and up to 250 individual filename or multipart group overrides per job. It omits paste keys, manual mirror URLs and signed links. Remove individual entries or clear all under **History**. Turning off history prompts to clear existing entries. Clearing history leaves the current session visible until you select **New extraction**.

Use the extension only for files you are authorized to download. This project is independent of the hosting services and JDownloader.

## Development

For the extension use Node.js 22.15 or newer. The extension tests work offline.

```sh
npm run build
npm run check
```

The Windows build generates the embedded extension with Node.js 22.15+. Use the .NET 10 SDK, NuGet and PowerShell 7. Run `dotnet restore desktop/Korvi.Manager.csproj --locked-mode` and `npm run desktop:test`. Build the complete unsigned kit with `pwsh -NoProfile -File scripts/suite.ps1 -Unsigned`. Maintainers can run `npm run suite` to build and verify the signed kit.

Use `npm run sign` with PowerShell 7 and the maintainer’s Windows signing profile to build and sign a release. Run `npm run verify` to check it. Never commit or distribute signing secrets.

The build generates `release-files.json`, a reproducible ZIP and its SHA-256 file in `dist/`. The check validates the inventory and runs the offline tests.

| Path | Contents |
| --- | --- |
| `manifest.json`, `index.html`, `_locales/`, `assets/` | Toolbar entry point, translations and local artwork |
| `engine/`, `desktop/`, `native-messaging/` | Transfer engine, Windows UI and isolated browser bridge |
| `src/page.js` | Isolated game-page button |
| `src/launch.js` | Background jobs, checkpoints, history and browser integration |
| `src/core/` | Preferences, extraction, local decryption, host resolvers and JDownloader |
| `src/ui/`, `src/update/` | Popup, release verification, installation and recovery |
| `src/vendor/dom.js` | Local LinkeDOM 0.18.12 worker build and license notices for inert HTML parsing |
| `tests/`, `scripts/`, `docs/` | Offline tests, release tooling and user guides |

See [Test results and remaining checks](TESTING.md) and [Publishing a release](RELEASING.md) for the update contract and validation steps.
