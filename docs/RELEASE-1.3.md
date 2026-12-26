## [Download Korvi 1.3 for Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3/Korvi-Manager-v1.3-setup.exe)

**Choose `Korvi-Manager-v1.3-setup.exe`.** This one download installs Korvi Manager and extracts the browser extension. GitHub’s source archives are for developers.

[English guide](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/GUIDE.md) · [Guide illustré en français](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/GESTIONNAIRE-FR.md) · [العربية](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/README.txt)

### Upgrade from 1.0, 1.1 or 1.2

1. Pause active downloads. Exit Manager from its tray icon and run the 1.3 installer for the same Windows account.
2. Select your browser and choose **Install and open**. Keep your existing Korvi folder. Setup preserves your library, download paths and settings.
3. Reload the extension on its extensions page and refresh open tabs. On a first install, follow the on-screen guide to load the extension. For Firefox and Zen, use the **Reload Korvi** shortcut in Start after each browser restart. The add-on is temporary until signed by Mozilla.

The Windows Start menu now has separate **Korvi Manager** and **Korvi Setup** shortcuts. Use the installer to update both components together.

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

**Media tools** require a separate trusted [FFmpeg and FFprobe installation](https://ffmpeg.org/download.html) for playlist assembly and audio export. Configure both in **Media → Audio tools → Choose tools**. Direct files work without them. Live broadcasts and protected streams are unsupported.

<details>
<summary>Verify the installer</summary>

Open PowerShell in the download folder and run `Get-FileHash -Algorithm SHA256 -LiteralPath ".\Korvi-Manager-v1.3-setup.exe"`. The installer is 54,310,951 bytes.

**SHA-256**

```text
9053fd1d16fd2ab808ddb29c46890ad45d87b80a365f0a754575eb74b48c70cd
```

**Project signature** (ECDSA P-256, SHA-256, IEEE P1363, Base64)

```text
2hntHWSsPqwHNGapS4yBxeDWTB4ZpZJcDivWkqThJh/ScKw9VeQY6WCqOuMzqPsv68aD/wx+ZO59DwF6+5/lRA==
```

[Verify the signature using the project public key](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/GUIDE.md#verify-a-download). This EXE has no Windows Authenticode signature.

</details>

Use content you have permission to download. **Auto-start torrents** defaults to on for eligible DODI and Online-Fix transfers. Peers can see your IP and receive data. Turn it off in the extension to review first. No game files are bundled.

[Changelog](https://github.com/MIMOMODE/korvi/blob/v1.3/CHANGELOG.md) · [Tests and limitations](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/TESTING.md) · [Local performance measurements](https://github.com/MIMOMODE/korvi/blob/v1.3/docs/BENCHMARK-MEDIA.md)
