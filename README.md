# ScreenPrompt

Show an AI assistant what you mean. ScreenPrompt records your screen, lets you mark up the parts that matter, transcribes
what you said on your own computer, and hands you a prompt with pictures to paste into Claude Desktop, Codex Desktop or
any other app that takes text and images.

It comes in two versions that work independently of each other:

| | Windows app | Web version |
|---|---|---|
| Runs as | Tray app, .NET 10 and Windows Forms | Static page with a small local Node server |
| Screenshots of an area | Yes | No, but you can grab frames from a video |
| Recording | Area, window or screen, with microphone and computer audio | What your browser can share |
| Drawing while recording | Yes | No. You can mark moments and draw afterwards |
| Transcription | Local, with whisper.cpp | No |
| Review, cuts, black boxes | Yes | Yes, plus cropping and coloured frames |
| Clipboard | Text, pictures and the finished video file | Text and PNG; the video is downloaded |
| Editable projects | `.screenprompt` files | A JSON file with the edits, without media |

The user interface is in Swedish, and so are the documents in `docs/` and `.planning/`. This README gives the Swedish
button names in bold where you need them.

## Contents

- [The Windows app](#the-windows-app)
- [The web version](#the-web-version)
- [Privacy](#privacy)
- [Build and verify](#build-and-verify)
- [Project layout](#project-layout)
- [Status and limitations](#status-and-limitations)
- [Licence](#licence)

## The Windows app

### Requirements

- Windows x64 with the .NET 10 Desktop Runtime, the Visual C++ x64 Runtime and Media Foundation.
- `ffmpeg` and `ffprobe` 7 or later on PATH for recording and video editing. The app does not ship or download them.

There is no ready-made download. [Build it from source](#build-and-verify) and start `ScreenPrompt.exe`. The app stays in
the tray when you close the main window. Click the icon for a small panel with **Ny skärmbild**, **Spela in…** and **Öppna video…**.
During a recording the panel has **Ta bild** and **Stoppa och granska** instead. Double-click the icon to open the main window, and choose **Avsluta** in its menu to
quit.

### Shortcuts

| Shortcut | What it does |
|---|---|
| `Ctrl+Alt+Shift+S` | Takes a screenshot of an area. During a recording it grabs a frame from the video source |
| `Ctrl+Alt+Shift+R` | Opens the recording dialog, or stops the recording |
| `Ctrl+C` | Copies the finished picture in the image editor, or the rendered video file in the video review |

PrintScreen is left to other tools. If another program already uses a shortcut, the buttons still work.

### Record

Choose an area, a window or a screen. An area has to fit on one screen. Microphone and computer audio are on from the
start when the devices exist, each with its own switch and device list. You choose which audio to transcribe separately
from the audio in the exported video.

| Quality | Limit |
|---|---|
| **Snål** (default) | 720p at 20 frames per second |
| **Normal** | 1080p at 30 frames per second |
| **Originalstorlek** | Keeps larger dimensions |

Drawing mode has pen, circle, box, arrow, text and cover. Turn it off to click in the programs underneath. A recording
holds up to 48 drawing changes and stops after five minutes.

### Transcribe and prepare the prompt

When you stop, the prompt review opens and transcribes on your computer, if the model is installed. Choose automatic
language, Swedish or English. The transcript follows your current cuts and keeps the language you spoke.

- The original transcript is read-only. The prompt draft is a separate text that you edit, and it survives a new
  transcription. ScreenPrompt adds a plain frame around your words. No language model rewrites them or adds goals of its own.
- Tick the pictures you want to include and put them in order.
- **Kopiera text**, **Kopiera bilder** and **Kopiera prompt och bilder** copy to the clipboard. The receiving app decides
  which formats it pastes, so use the separate buttons if it takes one format at a time.
- The app sends no messages to Claude or Codex. You paste.

**The model.** The first time, the app downloads whisper.cpp 1.9.2 (8.2 MB) and the multilingual model
`ggml-base-q5_1` (59.7 MB) when you click the button for it. Versions and SHA-256 hashes are pinned in
`WhisperPins.cs`. After that, local transcription needs no network.

**Live text** is an option that is off by default. It works through chunks of about 20 seconds, one at a time, and tells
you when it skips old chunks to catch up. The transcription after you stop covers the whole timeline.

**An external service** is a separate option for your own HTTPS endpoint with a compatible multipart transcription API.
You approve the audio transfer for each job. The app encrypts the service key with Windows user encryption and keeps it
out of the project file. It does not switch from local to external transcription on its own.

### Edit and copy

Scrub through the original video on the timeline, trim the ends, cut out a section in the middle, or cover part of the
picture with a black box for a time interval. Times refer to the original video, also after a cut. Open any frame in the
image editor to mark it up and copy it.

**A saved project keeps the original material.** It can contain things you covered or cut from the export. The project
file holds the original video, the separate audio files, the markings, the cuts and the chosen pictures. An exported MP4
contains the rendered video and the chosen audio only.

### Start with Windows

You can turn on autostart in the main window or in the tray menu. The app blocks it for an unsigned copy inside OneDrive,
because Microsoft Defender removed such a copy (`SuspiciousFileInRunKey`) on the machine where I tried it. The switch is
greyed out with an explanation, `--enable-autostart` exits with code 3 without writing anything, and `--status` gives the
reason in `autoStartBlockedReason`. You can still turn an existing autostart off.

### Resources and working files

In the tray the app runs no recording engine, video decoder or AI model. Version 1.0.0 measured 0 % CPU and 48.6 MiB of
working set at rest, and 79.8 MiB at rest after three transcription jobs, one of them cancelled. The recording process ends when you stop.

Working files live in `~/.screenprompt`. Set `SCREENPROMPT_DATA_ROOT` to use another folder, and keep the path short: a
test run with long paths gave an error in the transcription engine. Sessions are cleaned up after seven days, or when the
cache passes 5 GiB. Projects you have saved are not touched.

## The web version

Start it from the project folder with Node.js installed:

```powershell
powershell -NoProfile -File scripts/Start-Web.ps1
```

The script starts a hidden server on `http://127.0.0.1:42730` and opens the page. Use `-Port` for another port and
`-NoOpen` to skip the browser. Stop the server with:

```powershell
powershell -NoProfile -File scripts/Stop-Web.ps1
```

### From recording to prompt

1. **Starta inspelning** opens your browser's share dialog. You can also import a video of up to 5 minutes, 128 MiB and
   3840 × 2160.
2. During the recording, press `M` or **Markera tidpunkt** to mark up to 24 moments. In Chrome and Edge,
   **Kontrollfönster** opens a small window on top of other programs with a clock and the buttons for marking and stopping.
3. Review the video: trim the ends, remove sections, crop, and add black boxes or coloured frames for a time interval. A
   black box hides what is under it. A frame only draws an outline.
4. **Ta bild** grabs the current frame, and **Ta bilder vid alla tidpunkter** grabs one at each marked moment. You can
   keep 12 pictures. Mark them up with pen, ellipse, rectangle, arrow, text or a black cover.
5. Write your explanation and shape the prompt draft.
6. **Kopiera prompt** copies the draft. **Ladda ned promptpaket** gives you a ZIP with `prompt.txt` and the chosen
   pictures, flattened to PNG. **Exportera redigerad video** renders the video in real time at up to 720p and 20 frames
   per second.

| Key | What it does in the review |
|---|---|
| `K` | Play and pause |
| `,` and `.` | Step 0.1 s back or forward |
| `M` | Mark the current time |
| `Ctrl+Z` | Undo the last removal |

**Spara redigeringar** saves your cuts, boxes, crop and marks as a JSON file without any video, pictures or text. Open
the same video later and load the file to continue. The page has no project library, so download what you want to keep
before you close the tab.

The theme follows your system, and you can choose light or dark. The full guide is in
[docs/WEBBVERSION.md](docs/WEBBVERSION.md) (Swedish).

## Privacy

- Recording, editing, transcription and export run on your own computer. The web version loads no models and no external
  services, and its content security policy blocks connections to other sites.
- The Windows app goes online in two cases: when you click to download the transcription model, and when you have set up an
  external transcription service and approve a job.
- Exports contain the flattened result. If an export fails, the app shows the error and does not fall back to the original
  video.
- `.screenprompt` projects contain the uncut original. Share the exported file instead.

## Build and verify

You need Windows x64 and the .NET 10 SDK (`global.json` pins 10.0.401 with roll-forward to the latest patch).

```powershell
powershell -NoProfile -File scripts/Build.ps1 -OutputDirectory artifacts/candidate/win-x64
```

The script wants a new, empty output folder. Verify the exact DLL files you built:

```powershell
powershell -NoProfile -File scripts/Verify-Release.ps1 -ApplicationDirectory artifacts/candidate/win-x64 -ReportDirectory artifacts/verification/native
```

The verifier runs six test suites. It needs synthetic sample files and the transcription engine, which are not in Git.
Point to your own with `-VideoSource`, `-SpeechSource`, `-RuntimeDirectory` and `-ModelPath`, and use `-Preflight` to check
them without running the tests. The tests use generated films and sounds and a covered test window. They do not record your
desktop or microphone.

`scripts/Verify-Scripts.ps1` tests the build and packaging scripts themselves, with stand-ins for Git, .NET and the app.

Run the web version's unit tests with Node.js:

```powershell
node --test "web/tests/*.test.mjs"
```

`web/tests/browser-proof.mjs`, started by `scripts/Verify-Web.ps1`, runs the page in Chromium through Playwright. Set
`PLAYWRIGHT_MODULE` to the path of your Playwright module first.

`scripts/Package.ps1` and `scripts/Package-Web.ps1` create ZIP files with a manifest of hashes. They require a clean
commit and refuse to overwrite an earlier package. Binaries, recordings and reports go in `artifacts/`, which Git ignores.

## Project layout

```
src/ScreenPrompt.Windows          tray app, editors, review windows
src/ScreenPrompt.CaptureWorker    recording, in a process of its own
src/ScreenPrompt.CaptureContract  messages between the app and the worker
src/ScreenPrompt.Media            FFmpeg, projects, timeline, export
src/ScreenPrompt.Transcription    whisper.cpp, external service, prompt text
tests/                            verification programs for Windows
web/                              the web version and its tests, no npm packages at runtime
scripts/                          build, verify, package, measure
docs/                             guides and test reports (Swedish)
.planning/                        requirements, plans and decisions (Swedish)
```

Third-party parts are listed with versions, hashes and sources in [docs/BEROENDEN.md](docs/BEROENDEN.md):
[ScreenRecorderLib](https://github.com/sskodje/ScreenRecorderLib) 7.0.1 for recording,
[whisper.cpp](https://github.com/ggml-org/whisper.cpp) 1.9.2 for transcription, and your own FFmpeg.

## Status and limitations

I built ScreenPrompt for my own use. The version number follows the web version, 1.22.1. The Windows app's features date
from 1.0.2.

- The automated checks pass, but hands-on tests with different microphones, screens, scaling levels and receiving apps
  are not finished. The open ones are listed in `.planning/phases/05-version-1-0-och-slutverifiering/05-HUMAN-UAT.md`.
- The web version has been verified in Chromium 151. Which sources you can share, and whether computer audio comes along,
  depends on your browser.
- Transcription quality for Swedish and for mixed languages has not been measured. Noise can produce words you did not say,
  so read the transcript.
- Recording uses software encoding, because Media Foundation's hardware encoder gave picture errors on the Radeon machine
  I tested. Export uses the graphics card when it works and tells you when it falls back to the CPU.
- The Windows app is unsigned, so Windows and antivirus programs may warn you.

## Licence

I have not chosen an open-source licence, so ordinary copyright applies. You can read the code and fork it on GitHub under
GitHub's terms. Ask me before you use it in something else. Third-party parts keep their own licences.
