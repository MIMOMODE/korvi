# Building and publishing Korvi

Use Windows x64, Node.js 22.15+, PowerShell 7 and the .NET 10 SDK. The 1.2 release uses Node.js 24.20.0 and SDK 10.0.405. Keep the extension manifest key and the allowed native origin synchronized.

## Build from a clean checkout

```powershell
npm run build
npm run check
pwsh -NoProfile -File scripts/suite.ps1 -Unsigned
```

The suite command restores locked dependencies, runs the extension and desktop tests and publishes a self-contained installer. The desktop build regenerates the embedded extension, guides and notices from the same inputs as the standalone ZIP. The packaging step checks the published EXE’s embedded SHA-256 against those inputs before signing. Use a clean output directory for unsigned builds. Only distribute verified release files.

The extension’s numeric `version` and `version_name` must match the public version, currently `1.2`. Set the manager’s `InformationalVersion` to the same value. Node and .NET use `1.2.0` for package metadata. Use the exact public version prefixed with `v` for the release tag.

## Sign a release

The public P-256 key is pinned in `src/update/publickey.js`. The signing account protects the private key using Windows DPAPI. Keep signing material outside the repository. Retain the existing protected signing identity when upgrading the build tools. Back up the signing profile securely. Losing the key requires an authenticated manual installation or a transition release signed before the key was lost.

Run `npm run suite` in the maintainer’s signing profile. This produces three primary files in `dist`, each with its own `.sha256` and `.sig`.

| File | Purpose |
| --- | --- |
| `Korvi-v1.2.zip` | Deterministic extension archive with `manifest.json` at its root |
| `Korvi-Manager-v1.2-setup.exe` | Recommended single download with the manager, native host, extension, guides and notices |
| `Korvi-Suite-v1.2.zip` | Local compatibility archive for packaging tests |

Signatures use ECDSA P-256, SHA-256 and the 64-byte IEEE P1363 format. The build checks exact bytes, SHA-256, signatures and rejection of modified bytes. Use `npm run sign` and `npm run verify` for the extension alone. See [Verify a download](GUIDE.md#verify-a-download) for independent verification.

## Publish the reviewed tag

1. Review the source, inventory, permissions and [test coverage](TESTING.md). Confirm the setup filename ends in `-setup.exe`. Verify the popup, manager, automation settings and queue in an isolated profile.
2. For [Korvi 1.2](https://github.com/MIMOMODE/korvi/releases/tag/v1.2), keep only the verified setup EXE in the release assets. Keep the ZIPs and verification files with the local build. The [release notes](RELEASE-1.2.md) show the EXE’s SHA-256 and Base64 project signature under **Verify the installer**. Use the signature for the published bytes.
3. Check that GitHub reports one uploaded asset with the expected filename, size and SHA-256. Verify the public download and its signature. GitHub supplies two source archives separately.
4. Check the extension’s update feed. A 1.2 installation ignores the matching version. To upgrade from 1.0 or 1.1, use the 1.2 installer and reload the extension. The in-browser updater requires a versioned extension ZIP and detached signature, which installer-only releases omit.

For subsequent releases keep the displayed version, download names, tagged sources and release documentation in sync.
