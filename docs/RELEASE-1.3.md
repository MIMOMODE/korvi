## [Download Korvi 1.3 for Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3/Korvi-Manager-v1.3-setup.exe)

**Already running 1.3?** Download the EXE again to get MP4 and MP3 buttons on supported players, automatic media setup and a fix for expired YouTube links. The version number is unchanged, so **Check for updates** will skip this build.

[English guide](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/GUIDE.md) · [Guide illustré en français](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/GESTIONNAIRE-FR.md) · [العربية](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/README.txt)

### Install or update Korvi

1. Pause active downloads. Exit Manager from its tray icon and run the 1.3 installer for the same Windows account.
2. Choose Chrome, Opera, Brave, Firefox or Zen and click **Install and open**. Stay online while Setup verifies and configures FFmpeg, FFprobe, yt-dlp and a private copy of Node.js. Allow about 181 MB of downloads and 400 MiB of free space on the Windows drive. Your library, settings and partial files stay in place.
3. Reload the extension on its extensions page and refresh open tabs. On a first install, follow the on-screen guide to load the extension. For Firefox and Zen, use the **Reload Korvi** shortcut in Start after each browser restart. The add-on is temporary until signed by Mozilla.

| Choose your browser | Automatic media setup |
| --- | --- |
| ![Korvi Setup ready to install for Chrome](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/setup.png) | ![Setup downloading FFmpeg and FFprobe](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/setup-media-progress.png) |

If a download fails during installation, check the connection and free space, then choose **Retry tools**. Setup reuses verified files on subsequent installations. The Start menu includes separate **Korvi Manager** and **Korvi Setup** shortcuts.

### Save MP4 or MP3 from a player

1. Open **Korvi → Settings → Browser** on a page with a player. Choose **Only on this site** or **MP4 & MP3 on all HTTPS sites** and approve the browser permission.
2. Start playback and choose **MP4** or **MP3** on the player. On YouTube you can also check the title and duration in the extension popup.
3. Follow the transfer in Manager. If a public YouTube stream returns HTTP 403 or 410, Manager checks for fresh links once. It resumes partial transfers only when the tracks match. For a job that failed before the upgrade, select its row and click **Retry**.

![MP4 and MP3 controls on a video player](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/player-video.png)

![MP4 and MP3 controls on an audio player](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/player-audio.png)

The buttons work with accessible media sources, including supported on-demand HLS and DASH playlists. Live broadcasts, protected streams and videos that require sign-in are unsupported.

### Choose which downloads to send

Your FitGirl, DODI and Online-Fix workflow stays available, including the choice of Korvi Manager or JDownloader. The additional browser tools use Manager and start **off**. Under **Settings → Browser**, enable the right-click menu, media detection in the current tab or ordinary downloads for specific sites. The browser keeps the transfer when Manager cannot confirm it.

![Korvi Manager with a collapsed group and a completed archive](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/manager.png)

- Press **Ctrl+I** to paste HTTPS links or open a TXT list. Check names, duplicates and destinations before adding up to 3,000 files.
- Press **Ctrl+M** to save a supported HLS or DASH video on demand or export a local audio track. Choose **Original** for stream copy, or MP3, AAC, Opus, FLAC or WAV for conversion.
- Open **… → Details → Diagnostics** for a report you can preview and copy without URLs, file names or personal paths.
- Manager groups alerts, respects host retry delays and can use fewer connections on repeated large transfers. Gaming mode limits speed and defers media work.

| Import links | Select video quality and tracks |
| --- | --- |
| ![Review a repeated link and a missing name](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/manager-links.png) | ![Choose video, audio and subtitles](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3/docs/manager-video.png) |

<details>
<summary>Verify the installer</summary>

Open PowerShell in the download folder and run `Get-FileHash -Algorithm SHA256 -LiteralPath ".\Korvi-Manager-v1.3-setup.exe"`. The installer is 54,391,457 bytes.

**SHA-256**

```text
c15513b9000f92cd281b3e87ef7fcd22493347f883fd4e7304cebe0fa470fadb
```

**Project signature** (ECDSA P-256, SHA-256, IEEE P1363, Base64)

```text
h5DCSX8QsOoa8sO516zvwN0ReaBvZ8g9RfX7dfPSz2n8p6WfszVThW93KRQkcy3PAPf32HZE3DKlLM2sREJJJg==
```

[Verify the signature using the project public key](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/GUIDE.md#verify-a-download). This EXE has no Windows Authenticode signature.

</details>

Use content you have permission to download. **Auto-start torrents** defaults to on for eligible DODI and Online-Fix transfers. Peers can see your IP and receive data. Turn it off in the extension to review first. No game files are bundled.

[Changelog](https://github.com/MIMOMODE/korvi/blob/v1.3/CHANGELOG.md) · [Tests and limitations](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/TESTING.md) · [Local performance measurements](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/BENCHMARK-MEDIA.md)
