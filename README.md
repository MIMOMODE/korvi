# <img src="assets/mark.svg" width="46" height="46" alt="" align="absmiddle"> Korvi 1.2

**Queue pages in Chrome, Opera, Firefox, Brave or Zen. Manage the downloads on Windows.** Korvi finds file links, groups the parts by title and sends your selection to Korvi Manager or JDownloader 2. The extension supports English, French and Arabic.

**[Download the Windows installer · x64](https://github.com/MIMOMODE/korvi/releases/download/v1.2/Korvi-Manager-v1.2-setup.exe)** · [Release notes and verification](https://github.com/MIMOMODE/korvi/releases/tag/v1.2) · [User guide](docs/GUIDE.md) · [Français](docs/LIS-MOI.txt) · [العربية](docs/README.txt)

![Korvi Manager showing a collapsed batch alongside a single download](docs/manager.png)

**Updated in 1.2** — Korvi Manager automatically retries interrupted HTTPS downloads up to six times. Expand a batch to see when each file will retry. If you installed 1.2 before this fix, run the updated installer to get it.

Choose **Brave** or **Zen** in the installer. Brave loads the extension folder. Zen loads a temporary add-on that you need to reload after each browser restart. [See both setup screens](docs/GUIDE.md#install-the-windows-suite).

Click the arrow beside a batch to see its files. Drag from empty space to select several rows, or hold Ctrl while dragging to extend the selection. [See the expanded view](docs/GUIDE.md#download-controls).

*The screenshots use fictional titles and sample progress. For measured speeds, CPU and memory use, see the [benchmark results](docs/BENCHMARKS.md).*

> [!IMPORTANT]
> Use only content you have permission to download. **Auto-start torrents** is on by default for eligible DODI and Online-Fix articles with Korvi Manager. Peers can see your IP address and receive data. Turn it off in the extension’s **Settings** before adding pages if you want to review first.
>
> Korvi includes no game files. If Windows blocks a download, check **Windows Security → Protection history**.

## Install Korvi on Windows

**Already have Korvi?** Let active downloads finish or pause them. Exit Manager from the tray, run the new installer for the same browser and reload Korvi on the extensions page. Your settings and download library stay in place.

**[Download Korvi for Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.2/Korvi-Manager-v1.2-setup.exe)**. This single EXE includes Korvi Manager and the browser extension. You can delete the installer after setup.

1. Exit any running Korvi Manager from the tray. [Verify the installer](docs/GUIDE.md#verify-a-download) and run it.
2. Choose **Chrome**, **Opera**, **Firefox**, **Brave** or **Zen** in the **Browser** dropdown. Click **Install and open** for that browser.
3. Click **Copy path**, then follow the matching row below.

If the installer only lists three browsers, select **Chrome** for Brave or **Firefox** for Zen. Copy the path, then open the page below in your preferred browser.

| Browser | Page to open if needed | What to do |
| --- | --- | --- |
| Chrome | `chrome://extensions/` | Turn on **Developer mode**, choose **Load unpacked**, paste the folder path and click **Select Folder**. |
| Opera or Opera GX | `opera://extensions/` | Setup opens Extensions automatically. Turn on **Developer mode**, click **Load unpacked** and select the copied folder. |
| Brave | `brave://extensions/` | Turn on **Developer mode**, click **Load unpacked** and select the copied folder. |
| Firefox or Zen | `about:debugging#/runtime/this-firefox` | Click **Load Temporary Add-on…**, paste the copied path to `manifest.json` and click **Open**. Repeat after each browser restart. |

![Korvi Setup with the Browser dropdown before installation](docs/setup.png)

Keep the installed files in place. Pin Korvi to the toolbar, refresh any open game tabs and choose **Settings → Open Korvi Manager** in the extension to check the connection. Sending a transfer starts the manager automatically.

[Chrome instructions](docs/setup-chrome.png) · [Opera instructions](docs/setup-opera.png) · [Firefox instructions](docs/setup-firefox.png) · [Brave instructions](docs/setup-brave.png) · [Zen instructions](docs/setup-zen.png)

**Already installed?** If Korvi is loaded from this folder, click **Reload** on its card. If you loaded a previous copy from another folder, disable that copy before loading this one. The installer keeps your Korvi Manager settings and downloads.

**Using JDownloader 2?** Select **JDownloader** under **Download manager** and open JDownloader on the same PC. The same installer includes the extension for both managers. For live progress, [connect MyJDownloader](docs/GUIDE.md#live-jdownloader-progress).

## Try a small download

In the desktop app, click **Add download**. Enter the following values and confirm with **Add download**. This example uses the W3C sample PDF and only tests the desktop manager.

| Field | Value |
| --- | --- |
| HTTPS or magnet | `https://www.w3.org/WAI/ER/tests/xhtml/testfiles/resources/pdf/dummy.pdf` |
| File name | `sample.pdf` |
| Game folder | `Getting started` |
| SHA-256 | `3df79d34abbca99308e79cb94461c1893582604d68329a41fd4bec1885e6adb4` |

Look for **Complete**. Click the folder icon on the row to find `Getting started\sample.pdf`. The tested file was **13,264 bytes**. If the source changes, confirm its new digest with the publisher before trusting it.

## Send a page to the manager

| 1. Paste a page and choose **Extract links** | 2. Check the selected parts and choose **Start in Korvi Manager** |
| --- | --- |
| ![Extract tab with a sample page address](docs/overview.png) | ![Four resolved parts ready to send to Korvi Manager](docs/parts.png) |

1. Open **Settings → Game languages** and choose the packs you want. An empty selection includes every language. Turn off **Include optional files** to skip recognized extras. These choices apply to your next extraction.
2. On a supported FitGirl, DODI or Online-Fix article, click **Download with Korvi**. You can also paste the page into **Extract**, or use a complete FitGirl list or single FuckingFast part.
3. For a multipart download, keep **Direct links** selected. In the example, **4 of 4 direct links** means all four discovered parts are ready. If a part is missing, filter by **Missing links** and use **Retry**. The extension can check matching FileKeeper and DataNodes mirrors. **Refresh links** renews expired links when available.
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

- **Change folders** with **Settings → Download location → Choose → Save settings**. Only new transfers use the new location. Existing transfers keep their saved paths.
- **Schedule overnight** by setting the start hour to `22` and the end hour to `7`. Equal hours allow downloads all day. Enable **Start at Windows sign-in** to reopen the installed manager after a restart.
- **Keep downloading** by choosing **Minimize to tray** when closing the window. **Exit app** saves the queue and stops transfers. Reset **Don’t ask again** under **Settings → When closing the window**.
- **Extract archives** only if you trust the source. Both extraction options start off. [See the extraction guide](docs/GUIDE.md#extract-an-online-fix-game-and-apply-its-repair) for requirements, output folders and failure handling.

## Troubleshooting

| What you see | What to check |
| --- | --- |
| The popup cannot find the running manager | Run the installer once for the same Windows account. Starting a development EXE alone leaves the browser integration unregistered. Reload the extension and try **Open Korvi Manager**. |
| A host asks for verification | Complete the check on the host if you trust it, then choose **Retry**. A deleted file needs a matching mirror. |
| JDownloader accepted a package but shows no progress | Check **LinkGrabber** and **Downloads**. Local acceptance only confirms receipt. Connect MyJDownloader to track actual transfers. |
| A completed archive has no extracted folder | Check **Attention**, free space, the extraction settings and Gaming mode. If a file is missing, check **Windows Security → Protection history**. |
| The updater shows no new version | **Settings → Check for updates** looks for a newer signed extension. Download Korvi Manager updates from the release page and exit the tray app before running setup. |

## More resources

[Full guide and privacy details](docs/GUIDE.md) · [Release notes](docs/RELEASE-1.2.md) · [Changelog](CHANGELOG.md) · [Test results](docs/TESTING.md) · [Build from source](docs/GUIDE.md#development) · [Signing and publishing](docs/RELEASING.md)

If you [report an issue](https://github.com/MIMOMODE/korvi/issues), include the version, browser, manager, steps and error text. Redact personal paths, login details, paste keys and signed download URLs.
