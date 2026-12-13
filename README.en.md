# Naro 1.0 for Windows 10

[Русская документация](README.md)

[Download](https://github.com/SantrXx/Naro-Island/releases)

The Naro source code is available under the [MIT License](LICENSE.txt). The bundled libraries and tools have their own [licenses and attribution notices](THIRD_PARTY_NOTICES.md).

Naro is a portable desktop assistant. Hover over the cat at the center of the top edge, click the notch, double-click Naro in the tray, or press Ctrl+Alt+Space to open the panel. Click the cat to collapse the panel. Pin it to keep it open when the pointer leaves.

## Install, update and choose a language

Extract the entire ZIP into a permanent folder and run Naro.exe. Windows 10 x64 version 1809 or later and .NET Framework 4.8 are required. To update, quit the previous copy from the tray first. Your settings and workspace are stored in %LOCALAPPDATA%\Naro.

Open **Settings → General → Interface language** and select **English** or **Русский**. Save settings, quit Naro from the tray, and open it again. Russian is the default. Windows dialogs, OCR language and speech recognition language have independent settings.

To start Naro at sign-in, enable the option under **Settings → General**. If you move the portable folder, save settings again to update the startup path.

## Overview and appearance

- **Overview** has the clock, upcoming reminder, weather, system usage, app audio controls and file shelf. The battery indicator appears when Windows reports a battery.
- **Appearance** controls the accent, notch size, panel scale, animation and idle widget. Options include clock, weather, music, timer, system load and battery. **General** controls hover, open and close delays, and hiding the notch when idle or over a full-screen window.
- The player uses Windows media sessions. Select the cover or track to choose a player. Seeking and media controls depend on the session. The heart sends a shortcut to Yandex Music or Spotify. Its fill indicates that a command was sent. Windows does not report the actual liked state.
- Left-click the speaker or microphone to mute or unmute it. Right-click to select a default device. The mixer opens the Windows app volume mixer. Apps with their own audio-device settings can keep using a different device.

## Search and shortcuts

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
| Ctrl+Alt+R | Start or stop screen recording |
| Ctrl+Alt+D | Start or stop dictation |
| Ctrl+Alt+T | Recognize text in a screen area |
| Ctrl+Alt+Q | Read a QR code |
| Ctrl+Alt+V | Clipboard history |
| Ctrl+Alt+F | File shelf |
| Ctrl+Alt+P | Select a game ping area |

Change global shortcuts under **Settings → Shortcuts**. Select a field and press the keys. Backspace or Delete clears the assignment.

## Screenshots, screen recording and dictation

Use **Capture** to take an area or full-screen screenshot, record video, recognize text or scan a QR code. Esc cancels an area selection. In the screenshot notification, use the actions for text, QR or adding a copy to the shelf. The folder icon shows saved files in File Explorer. Pin an area screenshot from the notification or Capture to open it above other windows. Use the mouse wheel to zoom, drag to move it, and hover near an edge to reveal the close button. Pinning saves a PNG and places the image on the clipboard. HTTP and HTTPS QR links open in your default browser. Other QR results can be copied.

**Settings → Capture** controls the monitor, screenshot delay, PNG and clipboard options, output folder, frame rate, resolution, quality and OCR language. Recordings use no audio. MP4 and MKV require FFmpeg with gdigrab and libx264. Naro looks next to the executable and in supported ShareX or Krita installations. AVI uses the built-in MJPEG recorder and has an approximate 1.8 GB per-recording limit. OCR and QR processing run locally.

For dictation, set the API key and compatible HTTPS endpoint under **Settings → Dictation**. The default model is gpt-4o-mini-transcribe. The Windows account protects the stored key. Change the key when switching service origin. Stop dictation with the same button or shortcut. Naro saves WAV audio, sends it to the selected service if a key is available, and copies the transcript. The WAV button lets you retry with an existing recording. Recording is capped at ten minutes. The default output is the Naro folder under Videos.

## Workspace and notifications

Click the Download complete notification to open the file or folder. Its folder button shows the item in File Explorer.

- **Notes** and **Editor** preserve your selected note and draft. The editor reads UTF-8 and Windows-1251 and saves UTF-8. Font size and wrapping are in **Settings → Tools**.
- **Clipboard history** supports search, pinning and copying with Enter or double-click. Under **Settings → Clipboard and shelf**, choose what to track and whether to collapse after copying. Text in history is stored locally without encryption.
- Drag files onto the **File shelf** to keep copies. Drag them out to copy them to File Explorer. Shift-click to select a range. Delete and Remove from shelf immediately remove the selected copies. Enable removal after a successful drag in Settings if desired.
- **Workspace → Time** contains the timer, stopwatch and reminders. Select a date and time for a reminder. Choose a repeat interval in minutes, hours, days or weeks. Missed repeats are grouped into one alert after sleep. Timer and reminder sounds have a separate switch.
- **Do not disturb** hides general notifications. **Settings → Sounds** controls the sound of each event group. **Notifications** controls download tracking, layout, power and device messages. Completed downloads can be shown in File Explorer.
- Naro retries failed saves and attempts recovery from a backup if data is damaged. Files with the damaged suffix may contain personal data. When moving data to another Windows account, enter the dictation key again.

## System and performance overlay

**System → Controls** has VPN, Bluetooth, brightness, theme and power. VPN Auto selects Happ when installed and no Windows profile is specified. Happ uses its currently selected server. The optional VPN country badge queries the public IP through Cloudflare. Bluetooth needs a supported adapter. Brightness requires a laptop display controller or DDC/CI. Internet pause puts a temporary rule in Windows Firewall for outbound internet traffic. It can interrupt other apps. Resume restores access. If an interrupted helper leaves a rule active, check the outbound Naro Internet Pause rule or restart Windows.

**System → Internet** tests the configured host with ICMP and falls back to TCP port 443 where applicable. The Cloudflare speed test uses approximately 25 MB. Weather comes from Open-Meteo.

Toggle the overlay beside the Overview or System usage meters, in the tray, or under **Settings → Overlay**. Choose metrics, font size and row or column layout. The window sits at the upper left and passes clicks through. Exclusive full-screen windows can cover it.

- The bundled Intel PresentMon measures FPS for supported active apps. Click the graph button to start FPS monitoring and approve the Windows prompt for NaroMeter.exe. Click the graph again to retry after cancelling the prompt. Allow a few seconds after switching apps. GPU and FPS availability depend on the driver and presentation mode.
- For CS2, set frame time and ping to Always under **Game → Telemetry**. Naro reads the game’s visible numbers and can use those FPS figures when PresentMon is unavailable. For another game, display its ping and press Ctrl+Alt+P to select the number. Naro remembers that area per game. You can clear saved areas in Overlay settings.
- PING is read from the game. ICMP is measured against the configured host outside supported game profiles. If data is unavailable, the overlay shows a dash. Images sampled for telemetry stay in memory.

## Build and verify

Place Intel PresentMon 2.6.1 x64 at the project root. The build checks SHA-256 809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A. The Windows .NET Framework compiler and WinRT metadata are used.

~~~powershell
.\build.ps1 -Package
.\tools\CheckRelease.ps1
~~~

The portable ZIP is written to release\Naro-win10-x64.zip. The verification script checks the files and runs the unpacked application with isolated test data. The ZIP includes the Naro license, the licenses for Intel PresentMon, NAudio and ZXing.Net, and the third-party attribution notices.
