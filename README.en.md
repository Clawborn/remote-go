<div align="center">
  <img src="docs/images/remote-go.png" alt="Remote Go icon" width="96">
  <h1>Remote Go</h1>
  <p>Turn a Chromecast voice remote into an AI controller for your Mac.</p>
  <p><a href="README.md">简体中文</a> · English</p>
</div>

Switch sessions, trigger dictation and send messages in Codex, Claude, Grok Bot and other apps — from your couch, with a remote. Remote Go supports visual key remapping, per-app mappings that switch automatically, preset import/export, and a Pointer Mode that drives the Mac pointer with the arrow keys. The language button in the top-right corner switches the UI between Simplified Chinese and English.

**macOS requirements:** Apple silicon Mac, macOS 15 or later, and a Chromecast voice remote with Bluetooth HID. Available buttons depend on the remote model and firmware.

**Windows 11 preview** · [Download test build](https://github.com/Clawborn/remote-go/releases/tag/windows-preview-1) · [Usage and compatibility](Windows/README.md)

## Launch film

[![Remote Go — Keep your ideas moving](docs/images/remote-go-launch.png)](https://github.com/Clawborn/remote-go/releases/download/v1.5.31/Remote-Go-Launch-EN-ZH-1080p.mp4)

[Download the film (MP4)](https://github.com/Clawborn/remote-go/releases/download/v1.5.31/Remote-Go-Launch-EN-ZH-1080p.mp4) · [English/Chinese subtitles (SRT)](https://github.com/Clawborn/remote-go/releases/download/v1.5.31/Remote-Go.en-zh.srt)

46 seconds, English narration with bilingual subtitles, 1080p / 60 fps. UI flows are shown as motion graphics; Doubao voice input needs Remote Go Mic and Doubao dictation set up.

## Install

**Let an agent install it** · Send the [agent install guide](docs/install-for-agents.en.md) to your agent and tell it whether you only need remapping or also remote voice dictation.

1. Download the macOS ARM64 ZIP from [GitHub Releases](https://github.com/Clawborn/remote-go/releases/latest). Unzip and drag `Remote Go.app` into Applications. If you want to use the remote's microphone, also run `Remote-Go-Mic-0.1.0.pkg` from the same ZIP. The app is ad-hoc signed and the driver package is not yet signed or notarized by Apple. On first launch macOS blocks the app because it isn't notarized; on macOS 15 and later Control-click → Open no longer gets past this, so open **System Settings → Privacy & Security**, click **Open Anyway** next to Remote Go, and confirm with your password. If you'd rather not, build from source (see below). [Apple: safely open apps on your Mac](https://support.apple.com/102445)
2. Pair the remote in **System Settings → Bluetooth**. To enter pairing mode, hold the remote's Back and Home buttons until the light starts blinking. [Google pairing help](https://support.google.com/chromecast/answer/10109990)
3. Open Remote Go, choose **Agent Coding**, and turn on **Go**. Grant Remote Go access under **Privacy & Security → Accessibility**. If button presses aren't detected, also check **Input Monitoring**; to read the dedicated voice button, allow Bluetooth access when prompted.
4. Press an arrow or OK and check that **Last Button** in the window updates.

## Default mapping

| Button | Agent Coding |
| --- | --- |
| D-pad, OK | Arrow keys, Return |
| Voice Button (dot) | Hold to send your dictation shortcut; double-press can trigger a second shortcut |
| Back | Open the session picker in Codex or Claude |
| Home | Press to cycle the last three Codex sessions; hold to switch presets |
| Volume Up / Volume Down | Previous / next item in the Codex or Grok Bot sidebar; hold Volume Up in Codex to show usage |
| YouTube / Netflix | Switch to Codex / Claude, keep the current view, and put the cursor back in the visible chat input |
| Mute | Esc |
| Power | Press to pause or resume remapping (needs a remote that sends the Bluetooth power signal) |
| Input | Press to switch apps; hold one second to toggle **Pointer Mode** |

In **Pointer Mode** on the Mac, the D-pad moves the pointer; OK clicks (press), double-clicks (double-press) or right-clicks (hold); the volume buttons scroll; Back deletes. Hold the Input button (bottom right) for one second to leave. A "Pointer Mode Off" banner appears and dissolves into particles; with **Reduce motion** on, only the text is shown. Use **App-Specific Mappings** to customise WorkBuddy, Doubao Work or any other installed app. Hold Home to switch to **Watch Video**, with mappings for YouTube play, seek, captions and full screen.

Under **Manage Presets** you can export a `.remote-go.json` file to share. The recipient previews the buttons and per-app mappings first, then imports the file as a new preset.

[Full guide](docs/guide.en.md) ([中文](docs/guide.zh-CN.md)) · [Changelog](CHANGELOG.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

## Voice dictation

1. Install [Remote Go Mic](Driver/RemoteGoMic/README.md). Select **Remote Go Mic** both in Remote Go's voice-button settings and as the microphone in your dictation app. If you already have BlackHole 2ch, you can select that instead.
2. Match Remote Go's voice shortcut to your dictation app. With Doubao, set **Hold mode** to **Fn** and **Hands-free mode** to **Fn + Left Control**. In Remote Go, tick **Double-press Voice** and record the hands-free shortcut with the button next to it.
3. Holding the remote uses the remote's microphone; triggering from the Mac keyboard uses the Mac's microphone. Allow microphone access when Remote Go first asks.
4. Remote dictation runs for up to 30 minutes. Release or press again to stop early. After quitting Remote Go, switch your dictation app back to the built-in microphone.

## Menu bar and pausing

Tick **Start in Menu Bar at Login** to keep Remote Go running in the background. Remapping resumes when the remote connects; a manual pause is kept. After 30 minutes without remote input Remote Go pauses itself — press the remote's Power button to resume. While paused, the Mac keyboard's dictation shortcut still works.

## Updates

Choose **Check for Updates…** from the Remote Go app menu, the menu bar, or the gear at the top of the window to see the latest GitHub release and its notes, and open the release page to download. No GitHub sign-in is needed. Quit the old version and replace the app in place; your presets are kept. Remote Go Mic doesn't need reinstalling for app updates.

With **Automatically Check for Updates** on, the app checks after launch and again once 24 hours have passed since the last successful check. New versions show a banner and a menu item; download and replacement always need your confirmation, and background network errors never pop up.

Local source builds are labelled **This Is a Local Development Build** and never claim to match a release just because the version numbers match. Maintainers build releases with `REMOTE_GO_RELEASE_BUILD=1 ./build.sh` and sign and verify them separately.

## Build from source

On an Apple silicon Mac with Xcode or the Xcode Command Line Tools, run from the repository root:

```sh
./build.sh
'./dist/Remote Go.app/Contents/MacOS/RemoteDesk' --self-test
open './dist/Remote Go.app'
```

The script compiles with Swift and ad-hoc signs the app; no extra libraries are needed. The self-test covers HID reports, key repeat, preset migration, shortcuts, ATVV decoding, bilingual strings and preset file I/O. Bluetooth hardware and third-party app interaction still need testing on a real Mac. If remapping stops working after an update, try granting Accessibility permission again.

## Permissions and data

Remapping uses macOS Accessibility and Input Monitoring. Remote audio arrives over Bluetooth; Remote Go routes it to the selected loopback microphone, and your dictation app transcribes it. Accessibility, Bluetooth and microphone access are requested per feature. Presets and recent Codex session IDs are stored locally. The usage panel queries your current account quota through the installed Codex CLI.

## License

The Remote Go app is released under the [MIT License](LICENSE). The Remote Go Mic driver in `Driver/RemoteGoMic` is derived from BlackHole and stays under [GPL-3.0](Driver/RemoteGoMic/LICENSE.txt). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
