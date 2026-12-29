## [Download Korvi 1.3.1 for Windows x64](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe)

One installer updates **Korvi Manager and the browser extension**. If you use 1.3, pause transfers, exit Manager from its tray icon and run the EXE under the same Windows account. Keep your existing download folders and partial files in place. Reload Korvi in the browser and refresh your open tabs.

[English guide](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/GUIDE.md) · [Guide en français](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/GESTIONNAIRE-FR.md) · [العربية](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/README.txt)

### What changed

- **DataNodes batches.** Paste full file pages into the extension, one per line. Select the files and start one batch in Korvi Manager. **DataNodes only** keeps other hosts out of the selection and link renewal. Both components now recognize named archives on numbered DataNodes servers using HTTPS port 8443.
- **Transfer recovery.** When an eligible archive host rejects byte ranges, Manager can retry with a single request. Failure details identify the host. Blocked torrent filenames appear in local details and stay out of shared diagnostics.
- **Download folders.** Choose the destination for new transfers during setup. Music and video downloads go into shared **Music** and **Videos** folders. Korvi numbers duplicates to avoid overwriting existing files.
- **Live connections.** Open **… → Connections** on a running HTTPS file to see its server, available IP and port, HTTP status, byte range, received bytes and speed.

| Choose a destination in Setup | Inspect a running transfer |
| --- | --- |
| ![Setup with the folder for new downloads](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3.1/docs/setup.png) | ![Example of two HTTP streams for one file](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.3.1/docs/connections.png) |

### Using DataNodes

Keep the tab open and complete any verification requested by the host. Chrome may ask for permission to download multiple files. Korvi waits for all selected links before sending the batch. Use small groups that fit within the 15-minute collection window. See the [step-by-step guide](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/GUIDE.md#datanodes-only).

The [live check](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/TESTING.md#131-release-checks) used three generated 8 MiB ZIP files. All three started in Manager without FileKeeper. The test paused them after 310,282 bytes in total and verified every received byte against the originals. A Cloudflare prompt required a click. Larger batches and uninterrupted transfers were outside this check.

### Installation notes

Stay online for the first installation. Setup verifies and configures the media tools. Select your browser and follow the loading instructions. Firefox and Zen still require reloading the temporary extension after a browser restart.

<details>
<summary>Verify the installer</summary>

The installer is 54,436,860 bytes. Run this command in PowerShell from the folder containing the download.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath ".\Korvi-Manager-v1.3.1-setup.exe"
```

**SHA-256**

```text
6a0b62f5c562f0e11cb5459b23c89c77c446ea402d61f178bd31295389fd4935
```

**Project signature** (ECDSA P-256, SHA-256, IEEE P1363, Base64)

```text
b1xC8OWuVTwZHu31wnOX93y35vMzDfKfEbhI3kM/ZeqQZ2cmCfCdZItSIlC0uo/lV/rVY7ti2DO/qGSd4GChvQ==
```

[Verify the signature with the project public key](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/GUIDE.md#verify-a-download). The EXE has no Windows Authenticode signature.

</details>

[Changelog](https://github.com/MIMOMODE/korvi/blob/v1.3.1/CHANGELOG.md) · [Tests and limitations](https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/TESTING.md)

Use files you have permission to download. Automatic torrent starts are enabled by default for eligible sources. Peers can see your IP address and receive data. You can turn this off in the extension settings. No game files are included.
