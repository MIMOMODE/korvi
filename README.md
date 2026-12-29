# <img src="assets/mark.svg" width="46" height="46" alt="" align="absmiddle"> Korvi 1.3.1

**Download files, organize multipart transfers and save media on Windows.** Send a game page from Chrome, Opera, Brave, Firefox or Zen to Korvi Manager or JDownloader 2. [Choose MP4 or MP3 directly on a compatible player](#download-from-a-player), or import links, torrents and playlists in Manager. The extension supports English, French and Arabic.

**[Download the Windows installer · x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe)** · [Release notes and verification](https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1) · [User guide](docs/GUIDE.md) · [Français](docs/GESTIONNAIRE-FR.md) · [العربية](docs/README.txt)

**Upgrading from 1.3?** [Run the 1.3.1 installer](#install-korvi-on-windows) to update both the extension and Manager. Pause active transfers, exit Manager from the tray, run setup and reload the extension. Keep the original folders and partial files in place.

![Korvi Manager showing a collapsed batch alongside a single download](docs/manager.png)

## What you can do in 1.3.1

| To… | Start here |
| --- | --- |
| Choose a game, language, DLC or optional pack | [Select files before checking links](#choose-fitgirl-files). |
| Use DataNodes without switching hosts | [Paste full file pages](#send-a-datanodes-batch) into the extension and start one batch. |
| Inspect a running download | Expand a group and select [**… → Connections**](docs/GUIDE.md#inspect-active-connections) beside a file. |
| Send a FitGirl, DODI or Online-Fix page | [Send a page to the manager](#send-a-page-to-the-manager). |
| Import up to 3,000 HTTPS links | [Paste a list or open a TXT file](#import-a-list-of-links) in Manager with **Ctrl+I**. |
| Choose which downloads go to Manager | [Enable browser tools](#choose-what-the-browser-sends) for the sites you select. |
| Download video or audio from a website | [Enable player buttons](#download-from-a-player) for one site or all HTTPS sites. |
| Save unprotected video or extract an audio track | [Choose a source and track](#save-a-video-or-export-audio) with **Ctrl+M**. |
| Find a missing volume or explain an error | Expand the group, then open **… → Details → Diagnostics**. Preview the report before copying it. |

Windows alerts group failures by batch. Korvi retries temporary HTTPS failures and respects server delays. See the [release notes](docs/RELEASE-1.3.1.md) and [test coverage](docs/TESTING.md).

> [!IMPORTANT]
> Use only content you have permission to download. **Auto-start torrents** is on by default for eligible DODI and Online-Fix articles with Korvi Manager. Peers can see your IP address and receive data. Turn it off in the extension’s **Settings** before adding pages if you want to review first.
>
> Korvi includes no game files. If Windows blocks a download, check **Windows Security → Protection history**.

## Install Korvi on Windows

**[Download Korvi for Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe)**. The single EXE includes Korvi Manager and the browser extension. Stay online for setup. The media tools need about 181 MB of downloads and at least 400 MiB free on your Windows drive.

1. If you’re updating, finish or pause your transfers and exit Manager from the tray. Keep your download folders, partial files and `%LOCALAPPDATA%\Korvi` in place to preserve your queue and settings.
2. [Verify the installer](docs/GUIDE.md#verify-a-download) and run it. Select your **Browser**. To change where new downloads go, click **Choose** beside **Folder for new downloads**. Click **Install and open**.
3. Wait for **Manager and media tools ready**. Korvi [downloads, verifies and configures](docs/GUIDE.md#automatic-media-setup) FFmpeg, FFprobe, yt-dlp and its own copy of Node.js for your Windows account. You don’t need to select any tools.
4. If Korvi is already loaded from the same folder, click **Reload** on the extension card. Otherwise, click **Copy path** in setup and follow the table for your browser. Disable any older copy loaded from another folder.

| Choose your browser and download folder | Wait for the media tools |
| --- | --- |
| ![Browser dropdown in Korvi Setup](docs/setup.png) | ![Setup downloading FFmpeg and FFprobe for Chrome](docs/setup-media-progress.png) |

| Browser | Page to open if needed | What to do |
| --- | --- | --- |
| Chrome | `chrome://extensions/` | Turn on **Developer mode**, choose **Load unpacked**, paste the folder path and click **Select Folder**. |
| Opera or Opera GX | `opera://extensions/` | Setup opens Extensions automatically. Turn on **Developer mode**, click **Load unpacked** and select the copied folder. |
| Brave | `brave://extensions/` | Turn on **Developer mode**, click **Load unpacked** and select the copied folder. |
| Firefox or Zen | `about:debugging#/runtime/this-firefox` | Click **Load Temporary Add-on…**, paste the copied path to `manifest.json` and click **Open**. Repeat after each browser restart. |

Pin Korvi to the toolbar, refresh your open tabs and choose **Settings → Downloads → Open Korvi Manager** to check the connection. Sending a transfer starts Manager automatically. From the Windows Start menu, **Korvi Manager** opens the queue and **Korvi Setup** lets you add a browser or repair your installation. The Firefox and Zen reload shortcuts help you load the temporary add-on again.

[Chrome instructions](docs/setup-chrome.png) · [Opera instructions](docs/setup-opera.png) · [Firefox instructions](docs/setup-firefox.png) · [Brave instructions](docs/setup-brave.png) · [Zen instructions](docs/setup-zen.png)

**Using JDownloader 2?** Select **JDownloader** under **Download manager** and open JDownloader on the same PC. The same installer includes the extension for both managers. For live progress, [connect MyJDownloader](docs/GUIDE.md#live-jdownloader-progress).

## Download from a player

1. Open a page with a video or audio player. In **Korvi → Settings → Browser**, select **Only on this site** or **MP4 & MP3 on all HTTPS sites**. Approve the browser’s permission request. For an embedded player, you may need to allow the player’s site too.
2. Start playback. If several players are visible, move the pointer over the one you want. Click **MP4** for video with sound or **MP3** for audio. Use **×** to hide the controls and **K** to show them again.
3. Follow the transfer in Korvi Manager. Your choice of manager for game downloads stays the same. On an audio-only player, MP4 contains only sound. Silent videos support MP4 only.

<img src="docs/player-video.png" width="650" alt="MP4 and MP3 buttons in the upper-right corner of a video player">

<img src="docs/player-audio.png" width="460" alt="Download controls above an audio player">

**On YouTube**, open Korvi while watching a public video. Check the title and duration, then choose **MP4 video**, **MP3 audio** or **Show on this site** to add buttons to the player.

<img src="docs/popup-youtube.png" width="354" alt="Korvi showing the video title, duration and download choices on YouTube">

If a YouTube link expires or returns HTTP 403, Manager checks for fresh links once. If your transfer had already failed before you updated Korvi, select it and click **Retry**.

Use the buttons only for media you have permission to download. Korvi supports [compatible HTTPS players](docs/GUIDE.md#download-from-a-player), including direct files and some on-demand HLS and DASH playlists. Live broadcasts, DRM, videos requiring sign-in and players without an accessible source are unsupported.

## Choose what the browser sends

These optional settings work independently of the player buttons. Each starts off.

- **Right-click menu** adds **Download with Korvi** to HTTPS links and media. Check the suggested name before sending it.
- **Media in this tab** adds a video button at the top of the popup. Click it to inspect the current page.
- **Browser downloads** lets you authorize specific sites. Add the file domain under **Site rules** and the page domain if different. Choose **Ask**, **Browser** or **Korvi**. Other sites stay in your browser. You can filter by size and file extension.

The browser keeps a file if Manager cannot confirm the handoff. For an eligible transfer, the extension waits for Manager to receive data and save the job before cancelling the paused browser copy. Check both queues if the extension reports an uncertain handoff.

| Browser settings in French | Media available on a sample page |
| --- | --- |
| ![Browser options, with ordinary downloads off](docs/popup-browser.png) | ![Select a direct video or playlist from the active tab](docs/popup-media.png) |

## Import a list of links

In Manager, click **Import links** or press **Ctrl+I**. Paste one HTTPS address per line or drop a local TXT file. Use `https://example.org/download?id=12 | Guide.pdf` to set a file name. **Check headers** asks the source for names and sizes. Edit flagged rows or select **Queue valid links only** to skip them. **Set folders** chooses destinations for new imports by category.

![Manager flags a repeated URL and a missing filename before adding a batch](docs/manager-links.png)

## Save a video or export audio

For direct MP4 or WebM links, choose **Add download**. To save an unprotected HLS or DASH video or export audio, press **Ctrl+M** in Manager. Korvi [configures the tools during setup](docs/GUIDE.md#automatic-media-setup).

| **Media → Video link** | **Media → Audio tools** |
| --- | --- |
| Inspect the playlist, select quality, audio and optional subtitles, then queue an MKV. | Open a local file and choose **Original** to copy a compatible track, or export MP3, AAC, Opus, FLAC or WAV. |
| ![Select 1080p video, French audio and Arabic subtitles](docs/manager-video.png) | ![Choose an audio track and preview the export size](docs/manager-audio.png) |

Only save media you have permission to keep. Live broadcasts, encrypted streams and players without a usable source link are unsupported. Gaming mode defers media processing.

<details>
<summary>Optional · Use your own media tools</summary>

If you prefer your own executables, open **Media → YouTube tools** in Manager. Select the programs and FFmpeg folder you trust, then click **Save tools**. [Check the supported versions](docs/GUIDE.md#automatic-media-setup) before changing the defaults.

![Optional tool selection with example paths for yt-dlp, Node.js and FFmpeg](docs/manager-youtube.png)

</details>

## Try a small download

In the desktop app, click **Add download**. Enter the following values and confirm with **Add download**. This example uses the W3C sample PDF and only tests the desktop manager.

| Field | Value |
| --- | --- |
| HTTPS or magnet | `https://www.w3.org/WAI/ER/tests/xhtml/testfiles/resources/pdf/dummy.pdf` |
| File name | `sample.pdf` |
| Game folder | `Getting started` |
| SHA-256 | `3df79d34abbca99308e79cb94461c1893582604d68329a41fd4bec1885e6adb4` |

Look for **Complete**. Click the folder icon on the row to find `Getting started\sample.pdf`. The tested file was **13,264 bytes**. If the source changes, confirm its new digest with the publisher before trusting it.

## Send a DataNodes batch

1. Select **Korvi Manager** in the extension settings. Paste one DataNodes page per line in **Extraction**. Each link should include the filename, as in `https://datanodes.to/example1234/Sample.zip`.
2. Click **Extract links**, review the checked files and choose **Start in Korvi Manager**. Pasted lists use **DataNodes only**. This mode keeps FileKeeper and other mirrors out of the batch.
3. Leave the DataNodes tab open. Complete any site check and review Chrome’s multiple-download prompt if it appears. Korvi checks each page in turn and pauses matching browser transfers before sending the whole selection to Manager.

Start with a small batch. There is a [15-minute window for link collection](docs/GUIDE.md#datanodes-only). In Manager, check that the received byte count increases. A link count alone does not confirm that the server is sending data.

## Choose FitGirl files

Click **Download with Korvi** on a FitGirl page or paste the address into **Extract**. If the page lists separate packs, Korvi shows **Choose files** before it checks the hosts.

1. Keep **Game** checked. Clear **Languages** and **Options**. Clear **DLC** too if it’s available and you only want the base game.
2. Expand **Languages** and check **French**. Korvi selects all four parts of that pack in this example. With the 145 base files, the total is **149 of 241**.
3. Choose **Links only** to check the selection without starting a transfer, or **Start in Korvi Manager** to send one batch when every selected link is ready.

| Select one language | Check the total before starting |
| --- | --- |
| ![The French pack has four selected parts](docs/fitgirl-languages-en.png) | ![145 game files, four language files and no optional files](docs/fitgirl-selection-en.png) |

[Français](docs/GESTIONNAIRE-FR.md#choisir-les-fichiers-fitgirl) · [العربية](docs/fitgirl-languages-ar.png)

**On a metered connection**, check the selection first. Even **Links only** uses data to contact the hosts. The counter shows how many files you selected. Their sizes can vary. A torrent can include packs you left unchecked.

## Send a page to the manager

| 1. Paste a page and choose **Extract links** | 2. Check the selected parts and choose **Start in Korvi Manager** |
| --- | --- |
| ![Extract tab with a sample page address](docs/overview.png) | ![Four resolved parts ready to send to Korvi Manager](docs/parts.png) |

1. Open **Settings → Downloads → Game languages** and choose the packs you want. An empty selection includes every language. Turn off **Include optional files** to skip recognized extras. These choices apply to your next extraction.
2. On a supported FitGirl, DODI or Online-Fix article, click **Download with Korvi**. You can also paste the page into **Extract**, or use a complete FitGirl list or single FuckingFast part.
3. If **Choose files** appears, [check your packs](#choose-fitgirl-files) first. For a multipart download, keep **Direct links** selected. In the example above, **4 of 4 direct links** means all four discovered parts are ready. If a part is missing, filter by **Missing links** and use **Retry**. The extension can check matching FileKeeper and DataNodes mirrors. **Refresh links** renews expired links when available.
4. Click **Start in Korvi Manager** or **Start in JDownloader**. To send complete file batches automatically, enable **Auto-start selected files**. Torrent automation is a separate switch. A missing volume, ambiguous match or host challenge can still stop the job.

Korvi checks that Manager received the batch. If you see **Send unconfirmed**, check the desktop queue before trying again. A queued batch may still be waiting for a slot, a scheduled start or torrent metadata.

If a FitGirl selection is incomplete, **Use torrent** may offer a matching torrent from the page. Confirm only if you want the entire torrent. Peers can see your IP and may receive data from you.

### Queue several pages

Open **Queue**, paste one page per line and choose **Add to queue**. Up to 40 pages can wait in the queue. The extension processes them one at a time. The desktop manager can download several files at once. Keep the browser running for queued extractions and link renewal.

| Choose what starts automatically | Add several pages at once |
| --- | --- |
| ![Settings with file automation off and torrent automation on](docs/popup-settings.png) | ![Two fictional pages entered on separate lines](docs/queue.png) |

## Control speed, storage and extraction

| Desktop mode | When to use it | Limits for new downloads |
| --- | --- | --- |
| **Balanced** | Everyday downloads | Defaults to 3 files and 4 connections per file. Change both in Settings. |
| **Full speed** | Large transfers on an idle connection | No app speed cap. Up to 16 HTTP streams per file and 160 peers per torrent. Server and disk limits still apply. |
| **Gaming** | Keep downloading while playing | Defaults to 1 MiB/s, starts one stream at a time, mutes alerts and defers extraction. |

- **Change folders** with **Settings → Downloads → Download location → Choose → Save settings**. Only new transfers use the new location. Existing transfers keep their saved paths.
- **Schedule overnight** by setting the start hour to `22` and the end hour to `6`. Equal hours allow downloads all day. Enable **Start at Windows sign-in** to reopen the installed manager after a restart.
- **Keep downloading** by choosing **Minimize to tray** when closing the window. **Exit app** saves the queue and stops transfers. Reset **Don’t ask again** under **Settings → App behavior → When closing the window**.
- **Extract archives** only if you trust the source. Both extraction options start off. [See the extraction guide](docs/GUIDE.md#extract-an-online-fix-game-and-apply-its-repair) for requirements, output folders and failure handling.

Expand a group to inspect individual files. Drag from empty space to select multiple rows or hold Ctrl while dragging to add to your selection. [See the expanded queue](docs/GUIDE.md#download-controls).

![Schedule downloads during a daily time window](docs/manager-schedule.png)

The screenshots use fictional examples. Compare the [local transfer and media measurements](docs/BENCHMARK-MEDIA.md) and the [earlier benchmarks](docs/BENCHMARKS.md). Your connection, host and disk affect throughput.

## Troubleshooting

| What you see | What to check |
| --- | --- |
| Setup cannot finish downloading media tools | Check your connection and free space, then click **Retry tools**. Setup reuses verified components. |
| The MP4 and MP3 buttons are missing | [Allow the site](#download-from-a-player), reload the tab and start playback. On an embedded player, check access to the host of the player itself. |
| The popup cannot find the running manager | Run the installer once for the same Windows account. Starting a development EXE alone leaves the browser integration unregistered. Reload the extension and try **Open Korvi Manager**. |
| A host asks for verification | Complete the check on the host if you trust it, then choose **Retry**. A deleted file needs a matching mirror. |
| The file counter is moving but Manager is empty | Keep the browser open. FileKeeper can require a countdown per file. Direct mode sends the batch once all selected links are ready. |
| JDownloader accepted a package but shows no progress | Check **LinkGrabber** and **Downloads**. Local acceptance only confirms receipt. Connect MyJDownloader to track actual transfers. |
| A completed archive has no extracted folder | Check **Attention**, free space, the extraction settings and Gaming mode. If a file is missing, check **Windows Security → Protection history**. |
| The updater shows no new version | Use the [1.3.1 installer](https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1) for this upgrade. It updates both components. Exit Manager from the tray first, then reload the extension. |

## More resources

[Full guide and privacy details](docs/GUIDE.md) · [Release notes](docs/RELEASE-1.3.1.md) · [Changelog](CHANGELOG.md) · [Test results](docs/TESTING.md) · [Build from source](docs/GUIDE.md#development) · [Signing and publishing](docs/RELEASING.md)

If you [report an issue](https://github.com/MIMOMODE/korvi/issues), include the version, browser, manager, steps and error text. Redact personal paths, login details, paste keys and signed download URLs.
