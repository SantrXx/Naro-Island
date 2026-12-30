<h1 align="center">Naro Island · 1.2</h1>
<p align="center">
  <strong>A cat-shaped notch for Windows 10 and 11</strong><br>
  Hover over the ears to open the panel. Move the pointer away to get your screen back.
</p>

[Русский](README.md) · **English** &nbsp; | &nbsp; Free · Portable · 3 MB ZIP · [GPL-3.0-only](LICENSE.txt)

<p align="center">
  <a href="https://github.com/SantrXx/Naro-Island/releases/download/1.2/Naro-win10-x64.zip"><strong>Download Naro 1.2 for Windows x64 ↓</strong></a>
  · <a href="https://github.com/SantrXx/Naro-Island/releases/tag/1.2">Release notes</a>
  · <a href="https://github.com/SantrXx/Naro-Island/issues">Report a bug</a>
</p>

## What you can do with Naro

- **Take screenshots, edit images and record your screen.** Capture a region, add arrows and captions in the ShareX editor, or record a walkthrough with PC audio and your microphone.
- **Record voice notes or dictate straight into a text field.** With TinyASR, words appear in the notch as you speak, even offline.
- **Translate selected text with one shortcut.** Highlight a phrase and press your chosen shortcut. The translation stays on screen until you close it.
- **Read text and QR codes on screen.** Press **Ctrl+Alt+T** to copy text from an image with OCR or **Ctrl+Alt+Q** to scan a QR code without your phone.
- **Check the weather, control music and manage Windows.** Switch audio devices, adjust volume and brightness, connect to a VPN or shut down your PC from the panel.

The editor, offline speech models and FFmpeg for screen recording with sound are optional downloads. To translate a selection, choose a provider and assign a shortcut.

**Less than 1% of 16 GB of RAM in our test.** Across 12 samples taken over one minute on Windows 10, the Naro 1.2 background process averaged 66 MB of private working set and 154 MB including shared pages. Usage varies with the task and active extensions.

<p align="center">
  <img src="https://raw.githubusercontent.com/SantrXx/Naro-Island/1.2/docs/images/en-overview.png" width="47%" alt="Overview with media controls, a reminder, system usage and the file shelf">
  &nbsp;
  <img src="https://raw.githubusercontent.com/SantrXx/Naro-Island/1.2/docs/images/en-capture.png" width="47%" alt="Capture panel with recording, audio sources, voice recorder, OCR and QR codes">
  <br><sub>Overview and Capture · Naro 1.2 with sample data</sub>
</p>

## Make Naro your own

<p align="center">
  <img src="https://raw.githubusercontent.com/SantrXx/Naro-Island/main/docs/images/notch-ears.png" width="32%" alt="Collapsed notch with cat ears">
  <img src="https://raw.githubusercontent.com/SantrXx/Naro-Island/main/docs/images/notch-clock.png" width="32%" alt="Smooth notch showing the time">
  <img src="https://raw.githubusercontent.com/SantrXx/Naro-Island/main/docs/images/notch-weather.png" width="32%" alt="Cat ears with the outdoor temperature">
  <br><sub>Cat ears · Smooth notch with a clock · Weather in the notch</sub>
</p>

**You can hide the notch completely when idle.** Turn on **Settings → General → Hide the idle notch**. To bring back the panel, move the pointer to the center of the top edge, press **Ctrl+Alt+Space** or double-click the tray icon.

In **Settings → Appearance**, you can even choose how the cat reacts to your pointer.

| Customize | Options |
| --- | --- |
| Colors and backgrounds | Pick an accent, enter RGB or HEX, or match the current album artwork. Use your own photo behind the clock and weather. Let the player background pulse with the audio. |
| Size | Set the panel scale from 65% to 145%, the base width from 440 to 800 and the notch size from 65% to 175%. |
| Animation | Set transitions to last 120–1,200 ms or turn them off. Toggle idle movements and the cat’s gaze separately. |
| Widgets | Choose cat ears or a smooth outline. Show the time, weather, music, a timer, CPU usage or battery level in the notch. |

## Get started

1. Extract **all files** from [Naro-win10-x64.zip](https://github.com/SantrXx/Naro-Island/releases/download/1.2/Naro-win10-x64.zip) into a writable folder and run **Naro.exe**.
2. Hover over the cat or press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd>. The interface starts in Russian. Choose **Параметры → Основные → Язык интерфейса → English**, save and restart from the tray.
3. Replay the interactive tour from the tray. Reassign conflicting keys in **Settings → Shortcuts**. Choose an accent and a notch style in **Appearance**.

Requires Windows 10 version 1809 or later or Windows 11, x64, with .NET Framework 4.8 or later. To upgrade from an earlier release, quit Naro from the tray and run the new copy from a fresh folder. Settings and workspace data live in `%LOCALAPPDATA%\Naro`. If you start Naro at sign-in, save settings again after moving it.

## Things to try

| Task | How it works |
| --- | --- |
| Move files between windows | Drag files onto the ears and choose **Add to shelf**. The shelf stores copies. Select several with Ctrl or Shift, make a ZIP or send them over your local network with LocalSend. |
| Look inside a file | Press **Space** on a shelf item or search result, or **Ctrl+Alt+Shift+P** in File Explorer. Zoom into images and PDFs or seek through audio and video. |
| Copy text you cannot select | Press **Ctrl+Alt+T** and draw around the text. OCR runs on your PC. Translate the result or turn it into a note. |
| Record a walkthrough | **Ctrl+Alt+S** captures a region. **Ctrl+Alt+Shift+R** starts and stops a region recording. Choose PC audio, your microphone or both in **Capture**. |
| Dictate a message | Download TinyASR under **Settings → Dictation**, focus a text field and press **Ctrl+Alt+D**. Words appear in the notch as you speak. Press the shortcut again to finish. |
| Pick up where you left off | **Ctrl+Alt+V** opens clipboard history. **Workspace** holds pinned notes, a text editor, a stopwatch and recurring reminders. |
| Stay in a game | Skip a track or switch audio devices from the panel. Let the player background pulse with PC audio, or show FPS and ping over a game. |

## Search, calculate and run commands

Press <kbd>Alt</kbd> + <kbd>Space</kbd>. Search handles typos and English/Russian keyboard layout mix-ups. Press Enter to copy a calculation.

| Type | Result |
| --- | --- |
| `100 km/h to m/s` | 27.78 m/s |
| `100 EUR to USD` | Currency conversion with a dated reference rate |
| `/timer 25m` | A 25-minute timer |
| `/qr https://github.com/SantrXx/Naro-Island` | A QR code you can copy or save as PNG |
| `/color`, `/ruler`, `/top` | Pick a color, measure pixels or pin a window |

## Extensions and privacy

- **Settings → Extensions** offers QuickLook for extra preview formats, FFmpeg for video with sound, MP3 and media conversion, Magick.NET for images and the ShareX editor for annotating screenshots. These are separate downloads.
- **Offline speech**. TinyASR bundles English, Russian and Ukrainian in one language pack. Choose a whisper.cpp model for more languages. Transcribing files to TXT or creating SRT or VTT subtitles also requires FFmpeg.
- **Network access**. Cloud dictation sends audio to the provider you choose. MyMemory receives text after you give permission. For local translation, connect LibreTranslate or Ollama. LocalSend sharing starts off. You can turn off GitHub update checks in General settings.

## User guide

<details>
<summary><strong>First run, updates and appearance</strong></summary>

### First run

The first launch of this build offers a nine-step tour inside the panel. Try the QR and file preview actions, go back or press Esc to skip. Replay it from the tray menu. Keyboard layout notifications start off for new profiles. Existing preferences are preserved.

Zoom images and PDF pages with +, − or Ctrl and the mouse wheel. Fit resets the view. Drag the bottom right corner or double-click the title to expand and restore the window. Audio and video seeking becomes available once Windows reports a duration. Naro contacts a running QuickLook or starts it from a standard installation folder on first use. If QuickLook is elevated, exit it from its tray menu and try preview again.

Install QuickLook 4.6.0 directly in **Settings → Extensions** or choose **Install QuickLook · 134 MB** in an unsupported preview. Naro downloads the portable archive from GitHub, checks SHA-256, extracts it and retries the file. Allow about 445 MB during installation and 307 MB afterwards. QuickLook runs separately and stays in the tray.

In **Settings → Appearance**, enable the player background pulse to react to all PC audio. The player uses album artwork when available. Matching the rest of Naro to the artwork is a separate preference. The background rises smoothly with each beat and fades between hits. If animation stutters, try **Software rendering for the panel** in the same section. WPF chooses acceleration by default. This option takes effect immediately on the main Naro window only.

### Install, update and choose a language

Use **Check for updates** in the tray. Naro checks GitHub Releases 15 seconds after startup and then every 12 hours. Turn this off in **Settings → General**. Click the new version notification, then **Update and restart**. Finish ongoing recordings and file jobs first. The portable folder must be writable. Naro verifies the size, GitHub SHA-256 digest, ZIP contents and product version before replacing application files. The updater keeps a backup in `.naro-update-…\previous` and attempts rollback if replacement fails or the new process exits immediately. Settings and extensions live separately.

Keep NAudio.Core.dll and NAudio.Wasapi.dll (2.2.1, MIT) beside Naro.exe. Extract the entire ZIP into a permanent folder and run Naro.exe. Windows 10 x64 version 1809 or later and .NET Framework 4.8 are required. To update manually, quit the previous copy from the tray first. Your settings and workspace are stored in %LOCALAPPDATA%\Naro.

Open **Settings → General → Interface language** and select **English** or **Русский**. Save settings, quit Naro from the tray, and open it again. Russian is the default. Windows dialogs, OCR language and speech recognition language have independent settings.

To start Naro at sign-in, enable the option under **Settings → General**. If you move the portable folder, save settings again to update the startup path.

### Overview and appearance

- **Overview** has the clock, upcoming reminder, weather, system usage, app audio controls and file shelf. The battery indicator appears when Windows reports a battery.
- **Appearance** controls the accent, notch size, panel scale, animation and idle widget. Options include clock, weather, music, timer, system load and battery. **General** controls hover, open and close delays, and hiding the notch when idle or over a full-screen window.
- The player uses Windows media sessions. Select the cover or track to choose a player. Seeking and media controls depend on the session. For Yandex Music, Naro uses Windows accessibility to find the Like button of the current track. Clicking the heart can briefly reveal the player to refresh its state. A dashed heart means the change could not be verified. Check the mark in the player before retrying. Spotify uses a keyboard shortcut.
- Left-click the speaker or microphone to mute or unmute it. Right-click to select a default device. The mixer opens the Windows app volume mixer. Apps with their own audio-device settings can keep using a different device.

</details>

<details>
<summary><strong>Search and keyboard shortcuts</strong></summary>

### Search and shortcuts

Alt+Space opens search for apps, files and folders. Enter opens the selection. Ctrl+Enter shows the selected file in File Explorer. Shift+Enter searches the web. Use the arrow keys to select and Esc to dismiss. File search combines the Windows index with a bounded scan of user folders. Start with a folder path to search inside it. Matching apps from Start and built-in tools appear before files.

| Input | Enter action |
| --- | --- |
| `2490*0.85` or `(100+20)*15%` | Copy the calculation |
| `2h45m to min` | Copy 165 min |
| `/timer 25 min` | Start or replace the timer |
| `/downloads` | Open Downloads |
| `/mic off` or `/sound on` | Change the default device’s mute state |
| `powershell` | Find and open Windows PowerShell |

Type a slash for command suggestions. English and Russian aliases work in either interface language.

| Default shortcut | Action |
| --- | --- |
| Ctrl+Alt+Space | Open the panel |
| Ctrl+1 through Ctrl+4 | Switch panel tabs |
| Ctrl+Alt+S | Area screenshot |
| Ctrl+Alt+Shift+S | Screenshot of the entire selected monitor |
| Ctrl+Alt+R | Start or stop screen recording |
| Ctrl+Alt+Shift+R | Select a region to record or stop recording |
| Ctrl+Alt+D | Start or stop dictation |
| Ctrl+Alt+T | Recognize text in a screen area |
| Ctrl+Alt+Q | Read a QR code |
| Ctrl+Alt+V | Clipboard history |
| Ctrl+Alt+F | File shelf |
| Ctrl+Alt+P | Select a game ping area |

Change global shortcuts under **Settings → Shortcuts**. Select a field and press the keys. Backspace or Delete clears the assignment.

</details>

<details>
<summary><strong>Capture, OCR and dictation</strong></summary>

### Screenshots, screen recording and dictation

Right-click the camera or video icon in Overview to choose a mode. All four commands are also in the tray. Unless you select a monitor in settings, capture uses the screen under the pointer. Either recording shortcut stops the current video.

- Hold **Shift** while dragging for a square. Press **Space** to reuse the last region if it fits the current monitor. Right-click or press **Esc** to cancel.
- Browse up to six recent items with the arrows in **Capture → Results**. Large screenshots can reduce the number of items. The list is kept in memory only for this session. Clearing it preserves files and the clipboard.
- Click the thumbnail to enlarge a screenshot. Click again or press **Esc** to close. Save screenshots as PNG, reveal saved files in Explorer, or send recognized text to Notes. Select an excerpt first to use just that text.
- On a pinned screenshot, **Ctrl+C** copies the original, **Ctrl+wheel** adjusts opacity and **Ctrl+0** resets size and opacity. Right-click for more actions.

Use **Capture** to take an area or full-screen screenshot, record video, recognize text or scan a QR code. Esc cancels an area selection. In the screenshot notification, use the actions for text, QR or adding a copy to the shelf. The folder icon shows saved files in File Explorer. Pin an area screenshot from the notification or Capture to open it above other windows. Use the mouse wheel to zoom, drag to move it, and hover near an edge to reveal the close button. Pinning saves a PNG and places the image on the clipboard. HTTP and HTTPS QR links open in your default browser. Other QR results can be copied.

**Settings → Capture** controls the monitor, screenshot delay, PNG and clipboard options, output folder, frame rate, resolution, quality and OCR language. Audio recording is off by default. MP4 and MKV require FFmpeg with gdigrab and libx264. Naro looks next to the executable and in supported ShareX or Krita installations. AVI uses the built-in MJPEG recorder and has an approximate 1.8 GB per-recording limit. OCR and QR processing run locally.

**Settings → Dictation** defaults to Groq with `whisper-large-v3-turbo`. With a GroqCloud account, you can dictate for free within the [Free plan limits](https://console.groq.com/docs/rate-limits). Create an [API key](https://console.groq.com/keys) and paste it into settings. Windows protects the key for your account. Recordings are sent to Groq. You can also choose OpenAI or a local whisper.cpp server at `http://127.0.0.1:8080/inference`. The local server receives no API key.

Click in the target field, press **Ctrl+Alt+D**, dictate, then press the shortcut again. Keep the field focused until recognition finishes. Naro saves the WAV, copies the transcript and pastes it at the cursor or over the selection. If Naro cannot identify the field, press **Ctrl+V**. Auto-paste skips passwords and read-only fields. Use **WAV** to retry a recording. Recording is capped at ten minutes. The default output is the Naro folder under Videos.

</details>

<details>
<summary><strong>Workspace and notifications</strong></summary>

### Workspace and notifications

Right-click the timer icon in Overview for 5, 10, 15, 25, 45 or 60 minutes. During a countdown, use the same menu to pause, resume or add a minute. When the countdown is visible in the upcoming event row, pause and resume are available there too.

**Ctrl+F** searches notes, the editor or clipboard history. Notes search includes titles and body text. Use **Ctrl+N** to create a note or pin a note to keep it at the top. In the editor, **F3** and **Shift+F3** cycle through matches. **Esc** closes the search bar. **Ctrl+O** opens a file and **Ctrl+S** opens the Save dialog. The timer’s **+1 min** button works while running or paused.

Click the Download complete notification to open the file or folder. Its folder button shows the item in File Explorer.

- **Notes** and **Editor** preserve your selected note and draft. The editor reads UTF-8 and Windows-1251 and saves UTF-8. Font size and wrapping are in **Settings → Tools**.
- **Clipboard history** supports search, pinning and copying with Enter or double-click. Under **Settings → Clipboard and shelf**, choose what to track and whether to collapse after copying. Text in history is stored locally without encryption.
- Drag files onto the **File shelf** to keep copies. Drag them out to copy them to File Explorer. Shift-click to select a range. Delete and Remove from shelf immediately remove the selected copies. Enable removal after a successful drag in Settings if desired.
- **Workspace → Time** contains the timer, stopwatch and reminders. Select a date and time for a reminder. Choose a repeat interval in minutes, hours, days or weeks. Missed repeats are grouped into one alert after sleep. Timer and reminder sounds have a separate switch.
- **Do not disturb** hides general notifications. **Settings → Sounds** controls the sound of each event group. **Notifications** controls download tracking, layout, power and device messages. Completed downloads can be shown in File Explorer.
- Naro retries failed saves and attempts recovery from a backup if data is damaged. Files with the damaged suffix may contain personal data. When moving data to another Windows account, enter the dictation key again.

</details>

<details>
<summary><strong>Shelf, preview, sharing and quick commands</strong></summary>

### Files and extensions

Drop onto the closed notch to choose an action. Esc or an outside click cancels. Dropping on the open shelf immediately makes copies. Use Ctrl or Shift for multiple items, right-click or Shift+F10 for actions, Space for built-in image and text preview (first 65,536 characters). More is also available on capture notices and clipboard files. Pick a new name for ZIP output. Reparse points stop archiving. The header shows a tasks button after a job starts.

In Work → Shelf use Ctrl or Shift to select files. Drag any selected row to transfer the group, or press Ctrl+C and paste in Explorer.

Settings → Extensions offers optional FFmpeg and FFprobe installation and a local benchmark. Disabling it preserves external encoder discovery. The external ShareX editor opens a copy in `%LOCALAPPDATA%\Naro\Editor`. Saving to the copy returns a result to the screenshots folder. Commands without a connected handler report that limitation before processing or sending files.

### Sharing and quick commands

- Choose Send only or Send and receive under Settings → LocalSend. Sharing starts off. Receiving requires a private Windows network. Naro uses HTTPS, local IPv4 addresses and UDP/TCP port 53317. Firewall rules remain unchanged. You can set a six-digit PIN.
- Select shelf files and press the arrow or Ctrl+Enter. Zip directories first. Enter an address manually if discovery fails. Verify the address and certificate fingerprint. A two-minute wait uses the remembered address and certificate. Refresh the list if the IP has changed. Leave LocalSend open on the iPhone through the transfer. A PIN field appears only when the recipient requests one.
- Uncheck unwanted files before accepting. Downloads go to Downloads → Naro. Accepted plain text up to 64 KiB offers a Copy button.
- Try `/qr Hello`, `100 km/h to m/s`, `32 °F to °C` or `2 ha to m²` in Alt+Space. Enter copies the value and unit. QR supports PNG, clipboard and shelf. Search checks keyboard layouts and typos on a limited candidate list. Space in the results list or on the shelf toggles QuickLook if its pipe is available. Tested with the running [portable version 4.6.0](https://github.com/QL-Win/QuickLook/releases/tag/4.6.0). Select a file in Explorer and press **Ctrl+Alt+Shift+P** (customizable in Settings → Shortcuts). Click Preview on the Overview or Work shelf, in Tools or the tray, or enter `/preview` in Alt+Space. Without a selection, choose a file. Use the Preview button or F3 in search results. Space or Esc closes the viewer. Built-in previews cover images, PDF pages, DOCX text, folder and ZIP listings, and up to 65,536 characters of plain text including SRT and VTT. Press ▶ for audio or video supported by Windows codecs. Space in an input field still types a space.
- Try `36мс в кмч`, `260$ в руб` or `100 EUR to USD`. Naro requests the [Bank of Russia table](https://www.cbr.ru/development/SXML/) on demand, without sending the query. For missing pairs or if the bank is unreachable, Naro downloads the daily [Exchange API](https://github.com/fawazahmed0/exchange-api) table via jsDelivr. Both rates come from a single table. Try codes like `1 BHD to JMD` or common names like `100 euros to yen`. Rates show the reference date and are kept in memory for an hour. If refresh fails, a cached result is labelled.

</details>

<details>
<summary><strong>Recording, transcription, conversions and editing</strong></summary>

### Recording, processing and editing

Enable sound in Capture when needed. Use the adjacent menu to select an output, microphone or both. MP4 and MKV with audio require FFmpeg. AVI stays silent. Voice Recorder offers WAV, MP3 (192 kbps) and FLAC. The last two require FFmpeg. Encoding failure preserves the WAV. In Settings → Capture, choose a shared folder and optional overrides for screenshots, video, voice recorder and dictation. Empty fields inherit the shared folder, which defaults to Videos → Naro. Upgrading a profile that saves directly to the desktop routes screenshots and edited images to Videos → Naro. Clear that override to use the shared folder again. Select Show in folder after recording. The floating video audio panel is off by default. Enable it in Settings → Capture. Closing it keeps recording. On Windows 10 before version 2004, the panel can appear in the video. Repeat the recording shortcut to stop. Enable Pulse player background to PC audio in Settings → Appearance to change the player background color in response to all system output.

For live offline speech, open **Settings → Dictation**, set the language to `ru`, `en` or `uk`, select **TinyASR**, download and enable the pack, then save. If installed, select **On this computer**. The one-time Hugging Face download is about 35.34 MB. Words appear in the notch while you dictate and may be revised. Click the text or use the dictation shortcut again to finish. Naro copies or pastes the final transcript according to your preferences. For files, install FFmpeg and FFprobe and choose TXT, SRT or VTT.

For whisper.cpp in Settings → Dictation, choose multilingual Tiny, Base or Small, download and enable the model, then save settings. Local whisper.cpp uses the CPU without Python, a server or cloud uploads. For files choose Transcribe or Subtitles under More. Select the track, language and TXT, SRT or VTT. The converter shares FFmpeg and FFprobe. Disable Ask about the format before transcribing to reuse the configured language and format. Multiple audio tracks still require a choice. TXT, SRT and VTT files up to 4 MiB automatically copy to the clipboard. Click the notification to edit the result. Timer notifications open Workspace → Time.

Settings → General can skip prompts for audio recording, deleting notes and clearing history. Recipient verification, installations and sensitive system actions still require approval. External ShareX receives a working copy without an extra Naro prompt.

Settings → Extensions installs FFmpeg, Magick.NET, the ShareX editor and LibreHardwareMonitor sensors. Extension files live under `%LOCALAPPDATA%\Naro\extensions`. Installation verifies SHA-256. Compression and conversion write new files. The decimal MB limit applies to each file. Images support PNG, JPEG and WebP. Video supports MP4, MKV and WebM. Increase an unreachable limit or change format.

Edit uses the installed ShareX.ImageEditor 22.5.0 extension. Its private .NET 11 runtime runs separately from Naro. Press Return to Naro · flattened PNG. The editor uses a private copy under `%LOCALAPPDATA%\Naro\Editor`. The finished PNG goes to the screenshots folder. Cover sensitive data with an opaque fill and inspect the final file. Without the extension, an installed ShareX can open a working copy.

</details>

<details>
<summary><strong>System controls and game overlay</strong></summary>

### System and performance overlay

**System → Controls** has VPN, Bluetooth, brightness, theme and power. VPN Auto selects Happ when installed and no Windows profile is specified. Happ uses its currently selected server. The optional VPN country badge queries the public IP through Cloudflare. Bluetooth needs a supported adapter. Brightness requires a laptop display controller or DDC/CI. Internet pause puts a temporary rule in Windows Firewall for outbound internet traffic. It can interrupt other apps. Resume restores access. If an interrupted helper leaves a rule active, check the outbound Naro Internet Pause rule or restart Windows.

**System → Internet** tests the configured host with ICMP and falls back to TCP port 443 where applicable. The Cloudflare speed test uses approximately 25 MB. Weather comes from Open-Meteo.

Toggle the overlay beside the Overview or System usage meters, in the tray, or under **Settings → Overlay**. Choose metrics, font size and row or column layout. The window defaults to the upper left and passes clicks through. Exclusive full-screen windows can cover it.

- The bundled Intel PresentMon measures FPS for supported active apps. Click the graph button to start FPS monitoring and approve the Windows prompt for NaroMeter.exe. Click the graph again to retry after cancelling the prompt. Allow a few seconds after switching apps. GPU and FPS availability depend on the driver and presentation mode.
- For CS2, set frame time and ping to Always under **Game → Telemetry**. Naro reads the game’s visible numbers and can use those FPS figures when PresentMon is unavailable. For another game, display its ping and press Ctrl+Alt+P to select the number. Naro remembers that area per game. You can clear saved areas in Overlay settings.
- PING is read from the game. ICMP is measured against the configured host outside supported game profiles. If data is unavailable, the overlay shows a dash. Images sampled for telemetry stay in memory.

</details>

<details>
<summary><strong>Desktop tools, sensors and translation</strong></summary>

### Windows tools

- Workspace → Tools offers a color picker, ruler and window pinning. In Alt+Space use `/color`, `/ruler` or `/top`. Click for HEX or Shift+click for RGB. The ruler copies the width and height in pixels. Esc cancels. Repeat pinning to undo a pin applied by Naro. New shortcuts are unassigned until configured.
- Settings → Overlay supports a global layout and per-executable profiles. Install the sensor extension and use Find LibreHardwareMonitor sensors. A dash means no reading. Leave Windows protections in place. If exclusive full-screen mode hides the overlay, try borderless mode.
- Translate from a custom shortcut, clipboard history, OCR or Tools. The shortcut uses UI Automation on the active window. Fallback copying requires an empty or plain-text clipboard. Paste manually if selection capture is unavailable. Select a provider and direction in Settings → Tools and assign Translate in Shortcuts. Once you allow network translation, the shortcut immediately translates selected text. The window stays open until dismissed. MyMemory receives up to 500 UTF-8 bytes per HTTPS query URL. Naro splits longer selections. For offline use run LibreTranslate at `127.0.0.1:5000` or Ollama at `127.0.0.1:11434` with the exact installed local model name from `ollama list`. Install these services separately. It never switches to a cloud provider on failure.

</details>

## Source and license

[1.2 source package](https://github.com/SantrXx/Naro-Island/releases/download/1.2/Naro-source.zip) · [SHA-256 checksums](https://github.com/SantrXx/Naro-Island/releases/download/1.2/SHA256.txt) · [Browse the 1.2 tag](https://github.com/SantrXx/Naro-Island/tree/1.2)

© 2026 AlexG. Starting with 1.2, Naro's own code is available under the [GNU General Public License version 3 only](LICENSE.txt) (`GPL-3.0-only`), without warranty. You may study, modify and redistribute it under these terms. Previous releases retain their original terms. [Third-party licenses and credits](THIRD_PARTY_NOTICES.md) are also available under **Settings → About → Licenses**.

<details>
<summary><strong>Build Naro and verify the release</strong></summary>

Extract `Naro-source.zip` into a fresh folder. Open PowerShell at its root on Windows x64 with .NET Framework 4.8 and the system WinRT metadata.

```powershell
.\build.ps1
.\build.ps1 -Package
.\tools\CheckRelease.ps1
```

The first command creates `build\Naro.exe`. The second creates both ZIPs and `SHA256.txt` in `release`. The last checks the portable ZIP and runs Naro with an isolated test profile. To check a download, compare the output of `Get-FileHash .\Naro-win10-x64.zip` with `SHA256.txt`.

The main build works offline. Libraries, their sources and the prebuilt speech worker are under `vendor`. Intel PresentMon is a separate executable at the root. See the [Rust build instructions](THIRD_PARTY_NOTICES.md#offline-speech-worker) to rebuild the worker from `tools/NaroSpeech.rs`. When distributing the binary ZIP online, provide equivalent access to the matching source alongside it at no extra charge.

</details>
