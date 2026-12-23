## [Download Korvi 1.2 for Windows x64 (.exe)](https://github.com/MIMOMODE/korvi/releases/download/v1.2/Korvi-Manager-v1.2-setup.exe)

**You only need `Korvi-Manager-v1.2-setup.exe`.** It installs Korvi Manager and saves the extension for the browser you choose. You can skip GitHub’s two **Source code** links.

[Illustrated guide](https://github.com/MIMOMODE/korvi/blob/v1.2/README.md) · [Français](https://github.com/MIMOMODE/korvi/blob/v1.2/docs/LIS-MOI.txt) · [العربية](https://github.com/MIMOMODE/korvi/blob/v1.2/docs/README.txt)

### What’s new in 1.2

- **Automatic retries** keep the rest of a batch moving when one HTTPS file loses its connection or a server is temporarily unavailable. Manager retries the affected file up to six times, even after you restart the app. Expand the batch to see the next retry time. Keep your browser open for expired links.
- **Brave** joins the browser picker. Setup opens Extensions even when Brave starts closed.
- **Zen** opens the temporary add-on page. Setup copies the path to the Firefox-compatible manifest when you click **Copy path**.
- You can run setup again to add another browser. Your Manager settings, download library and existing browser folders stay in place.

### Update an existing installation

**Already on 1.2?** If you installed it before the retry fix, download the EXE again. The extension skips updates with the same version number.

Let transfers finish or pause them, then exit Korvi Manager from the system tray. Run the 1.2 installer and select your browser. If you already loaded Korvi in Chrome or Opera, click **Reload** on the Korvi card. In Firefox, reload the temporary add-on. Use the installer for this upgrade.

### Set up a browser

1. Run **Korvi-Manager-v1.2-setup.exe** and choose **Chrome**, **Opera**, **Firefox**, **Brave** or **Zen**. For Opera GX choose **Opera**.
2. Click **Install and open**, then **Copy path**.
3. Follow the steps for your browser below. If the page doesn’t open automatically, enter the address in the browser.

| Browser | Setup page | Last step |
| --- | --- | --- |
| Brave | `brave://extensions/` | Turn on **Developer mode**, choose **Load unpacked** and select the copied folder. |
| Zen | `about:debugging#/runtime/this-firefox` | Choose **Load Temporary Add-on…** and open the copied `manifest.json`. Repeat after restarting Zen. |
| Chrome | `chrome://extensions/` | Turn on **Developer mode**, choose **Load unpacked** and select the copied folder. |
| Opera or Opera GX | `opera://extensions/` | Turn on **Developer mode**, choose **Load unpacked** and select the copied folder. |
| Firefox | `about:debugging#/runtime/this-firefox` | Choose **Load Temporary Add-on…** and open the copied `manifest.json`. Repeat after restarting Firefox. |

| Brave | Zen |
| --- | --- |
| ![Load the Korvi extension in Brave](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.2/docs/setup-brave.png) | ![Load Korvi as a temporary add-on in Zen](https://raw.githubusercontent.com/MIMOMODE/korvi/v1.2/docs/setup-zen.png) |

Keep the installed files in place. Choose **Settings → Open Korvi Manager** in Korvi to test the connection.

<details>
<summary>Verify the installer (optional)</summary>

In PowerShell, run `Get-FileHash -Algorithm SHA256 -LiteralPath ".\Korvi-Manager-v1.2-setup.exe"` from the download folder. Compare the full result with the value below.

**SHA-256**

```text
754fca6cf704be18c03918796e8cf8e22342282c14f0fcf93b04a6d22d42cb50
```

**Project signature** (ECDSA P-256, SHA-256, IEEE P1363, Base64)

```text
ZBq21mKPUdVMl/hbKBgsJBinrm+jXWCUE9mKn+2z+1eA9XmF2rax1QuN9/7HurBpkXDIzhKAQS7OSHG/n2toUA==
```

[How to verify the signature](https://github.com/MIMOMODE/korvi/blob/v1.2/docs/GUIDE.md#verify-a-download). The EXE has no Windows Authenticode signature.

</details>

### Before adding pages

**Auto-start torrents** defaults to on for eligible DODI and Online-Fix pages with Korvi Manager. Turn it off in the extension’s **Settings** to review first. Peers can see your IP and receive data. Host challenges, missing files or ambiguous matches may stop automatic handling.

Only download authorized files. Both extraction options default to off. Korvi includes no game files. If Windows blocks a download, check **Windows Security → Protection history**.

[Full guide](https://github.com/MIMOMODE/korvi/blob/v1.2/docs/GUIDE.md) · [Test coverage and limitations](https://github.com/MIMOMODE/korvi/blob/v1.2/docs/TESTING.md) · [Changelog](https://github.com/MIMOMODE/korvi/blob/v1.2/CHANGELOG.md)
