# Release history

## 1.3.1 · DataNodes batches and download folders

[Windows installer](https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe) · [Release notes and verification](docs/RELEASE-1.3.1.md) · [Test results](docs/TESTING.md#131-release-checks)

- Paste full DataNodes file pages in the extension or select **DataNodes only** for compatible files. Korvi waits for the entire selection and keeps renewals on the same provider. Site checks and browser permissions still apply.
- Support named archives on numbered DataNodes HTTPS servers using port 8443. Retry eligible downloads with a single request when the host rejects ranges. Report the failing host and explain the next step.
- Choose the folder for new downloads during setup. Store audio and video together in their respective **Music** and **Videos** folders, with numbered filenames for collisions. Existing jobs retain their paths.
- Open **… → Connections** on an active HTTPS transfer to inspect the server, response, requested range, speed and received bytes.
- Explain blocked torrent entries in the local details dialog while keeping member names out of shared diagnostics.

## 1.3 · Browser downloads, media tools and batch recovery

[Download Korvi 1.3](https://github.com/MIMOMODE/korvi/releases/tag/v1.3) · [Release notes and verification](docs/RELEASE-1.3.md) · [Illustrated guide in French](docs/GESTIONNAIRE-FR.md)

If you installed the earlier 1.3 build, [run the updated installer](README.md#install-korvi-on-windows) and reload the extension. Your queue and settings stay in place. The version number is unchanged.

- Korvi Setup downloads, verifies and configures FFmpeg, FFprobe, yt-dlp and a private copy of Node.js for your Windows account. [Silent setup](docs/GUIDE.md#automatic-media-setup) also installs the tools. Browser permissions remain under your control.
- Enable [MP4 and MP3 buttons](README.md#download-from-a-player) for one site or all HTTPS sites. On YouTube, the popup shows the current video’s title and duration alongside both format choices. Live broadcasts, protected content and videos requiring sign-in are unsupported.
- Opt in to a link menu, a scan of visible media sources in the current tab and ordinary HTTPS downloads on selected sites. A two-step handoff checks for actual file data and a saved queue entry before cancelling a paused browser transfer.
- Import pasted links or TXT lists, fix filenames, check headers and choose category folders in Manager. Preview a redacted transfer report before copying it.
- Save supported unencrypted HLS/DASH videos on demand. Extract a local audio track or convert to MP3, AAC, Opus, FLAC or WAV.
- Recheck public YouTube links once on HTTP 403 or 410. Resume previously saved bytes only for matching tracks.
- Clear the selection rectangle when dragging ends, including when you release outside the list. Repainting or shrinking the rectangle leaves the empty area clean.
- Share HTTP connection limits across downloads, test lower parallelism on sustained transfers with stable throughput, slow down after host throttling and account for Windows timer rounding in Gaming mode.
- Separate Start menu entries open Manager, Setup or the Zen/Firefox reload guide. A temporary add-on still needs to be loaded each time the browser restarts.
- Choose the base game, language packs, DLC and optional files before checking FitGirl links. Korvi groups multipart packs and excludes standalone executables so one unsupported file cannot block the entire batch.
- Restore FileKeeper archive links on pages that now use a temporary file address and a download token. Korvi still checks the filename and file code and waits for the host’s countdown.
- Retry transient link failures, identify missing files, report batch refusals by file number and show the schedule or torrent issue in the popup.
- Summarize failures by batch and space Windows alerts. Split desktop and extension settings by task and validate manual transfers in place.

## 1.2 · Automatic retries, Brave and Zen support

[Download Korvi 1.2](https://github.com/MIMOMODE/korvi/releases/tag/v1.2) · [Release notes and verification](docs/RELEASE-1.2.md)

- Korvi Manager retries interrupted HTTPS files up to six times while the rest of the batch continues. Expand a batch to see the next attempt. Scheduled retries survive restarts and respect server delays.
- If you already have the original 1.2 build, rerun the updated installer to get automatic retries.
- Choose Brave or Zen in Windows setup. Brave opens Extensions and uses the Chromium folder. Zen opens the temporary add-on page and uses the Firefox manifest.
- Keep each browser family’s native messaging registration and add-on files when switching browsers.

## 1.1 · Grouped downloads and queue confirmation

[Download Korvi 1.1](https://github.com/MIMOMODE/korvi/releases/tag/v1.1) · [Release notes and verification](docs/RELEASE-1.1.md)

- Collapse a multipart batch into one row with combined progress and speed. Expand it to manage individual files.
- Drag from empty space to select several rows. Hold Ctrl to add to the selection.
- Check the batch ID and file count in Korvi Manager after sending. The extension shows **Send unconfirmed** if it cannot verify the transfer.
- Open Extensions directly in Opera and Opera GX during installation, including when the browser starts closed. Retry from setup if needed.
- Offer **Use torrent** when direct links are incomplete and the FitGirl page provides one matching torrent. This sends the whole torrent only after confirmation.

## 1.0 · Windows x64 and browser extension

[Download the release](https://github.com/MIMOMODE/korvi/releases/tag/v1.0) · [Setup and first download](README.md) · [Release notes](docs/RELEASE-1.0.md)

[One Windows installer](https://github.com/MIMOMODE/korvi/releases/download/v1.0/Korvi-Manager-v1.0-setup.exe) now installs Korvi Manager and lets you choose Chrome, Opera or Firefox. Setup opens the selected browser and shows the exact folder or manifest to load. Firefox requires reloading the temporary add-on after each restart. Reinstalling preserves the download library. Opera and Opera GX open a local setup guide on startup. If the browser cannot start, you can retry without reinstalling.

### Transfer reliability and extraction

- Repaint only changed download rows, keep rate and size in fixed positions and show torrent checking separately from received bytes.
- Add an independent Online-Fix extraction setting. Unpack the completed game and overlay a matching Fix Repair inside a new staged folder.
- Allow up to 16 HTTP streams per large file and 160 peers per torrent in Full speed. Slow public Online-Fix torrents can use matching, piece-verified Pixeldrain mirrors.
- Check hexadecimal revisions on Online-Fix releases such as Windrose. Reconnect when the manager closes between requests and avoid duplicating a submission after a lost reply.
- Recognize Online-Fix torrent buttons that lead through a countdown to a public MEGA folder. Check the shared client, archive sequence and torrent identity before sending a magnet to Korvi Manager. Skip the separate launcher button.
- Match English and Russian Online-Fix game versions, including numeric releases and build numbers. Avoid labeling DODI base torrents with separately linked patches when no base version is published. Limit NTFS allocation for new large Online-Fix archive partials.
- Start a single matching torrent or magnet automatically for new DODI and Online-Fix requests in Korvi Manager. The new **Auto-start torrents** setting is on by default and independent of archive submission. Reuse a matching pending row after validating its saved metadata. Keep local imports and restored jobs under manual control.
- Resolve FileKeeper torrent pages using an isolated cookie session and the host’s countdown. Check the returned torrent name and use validated public trackers. Match audio-only selective repack descriptions with their release tags.
- Create sparse NTFS partial files for large DODI catalog data archives so out-of-order writes only allocate the pieces received.
- Recover DODI releases with unavailable destinations using numbered share titles and unique metadata matches. Verify selective pack lists and minimum sizes, separate base versions from patch links and exclude small trailing web shortcuts from supported catalog transfers.
- Match DODI host filenames with or without a dash before the label. Preserve subtitles and sequel numbers, reject conflicting versions and ambiguous catalog results, and recognize numbered `.doi` data files.
- Use a public magnet fallback for DODI when the advertised torrent name, article title and repack size match one catalog result. Verify the actual info hash and metadata before starting. Recognize numbered DODI data archives.
- Collect matching browser torrent attachments for the current DODI job after host verification. The Windows manager checks the metadata and preserves the original file.
- Follow DODI’s Zovo countdowns and try supported torrent hosts. Show the real destination when verification is required. Auto-start can pick up a released link on the matching host page. Retry reuses resolved host pages.
- Prefer a single torrent on DODI and fall back to complete archives. Test the extension’s actual native request against the Windows manager and a local seeder.
- Delete active, paused or finished selections directly with Delete. A separate action keeps files on disk. Fixed the exception when removing multiple rows.
- Full speed now writes parallel HTTP ranges into one temporary file and verifies completed ranges while later ones arrive.
- Resolve public Online-Fix torrent directories and standard DODI redirects for automatic transfers. The Windows manager checks the article, torrent identity and members before starting the payload. Local imports still require review.
- Rebuilt the desktop dashboard with a live graph, filters, search, multiselect, game folders and per-file actions.
- Added Balanced, Full speed and Gaming modes and a saved close preference. The tray menu still offers an explicit exit.
- Reduced idle work, reused buffers, avoided copying single-stream payloads and batched queue writes.
- Refreshed the desktop queue on popup open and cleared deleted or cancelled transfers without losing extracted URLs.

### Windows manager and browser integration

- Added a self-contained Windows x64 download manager, per-user native messaging installer, automatic startup on send and an optional JDownloader destination.
- Added parallel HTTP ranges, queue recovery, mirror fallback, renewed links, checksums, schedules, bandwidth controls, progress graphs, opt-in archive extraction and desktop alerts.
- Added article parsing for DODI and Online-Fix, review of intermediary links and consent before peer transfers. No downloaded software runs automatically.
- The extension now has a fixed identifier. Load Korvi manually and recheck settings. The suite and setup use detached project signatures.

### Signed updates and progress tracking

- Process a persistent queue of game pages sequentially with pause, reorder and recovery controls.
- Track newly submitted packages through MyJDownloader with real byte counts, speed and ETA. Local Click’n’Load remains available.
- Display cover artwork, version, repack number and posting date when available.
- Add configurable desktop alerts, animated controls, wait countdowns and reduced-motion support.
- Require signed GitHub update archives with a pinned verification key. A one-time manual reload is required for the new permissions.

### Browser interface and selection

- Start extraction from a supported FitGirl article and monitor it in the toolbar popup.
- Choose game languages and optional files once. Review the selection before manual transfer.
- Continue in the background, resume interrupted jobs and reopen up to 20 local history entries with fresh links.
- Use light, dark or system appearance with English, French and Arabic interfaces.
- Keep update installation in a compact window and use the existing manifest permissions.
- Require Chrome 127 or a compatible Chromium browser for opening the popup from a game page.
