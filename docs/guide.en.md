# Remote Go Guide

[简体中文](guide.zh-CN.md) | English

Use a Chromecast Remote to dictate ideas and change requests to Codex, check the result, and keep iterating. When building a website, the same remote can switch, refresh, and annotate the preview.

> UI labels below are quoted from the English interface. Switch the interface language with the language button in the top-right corner of the main window.

## First run

1. Open Remote Go. When pairing succeeds, the window shows **Chromecast Remote connected**. Press the small round button in the middle of the large ring at the top (OK) and check **Last Button** in the lower-left corner.
2. Under **Preset**, choose **Agent Coding**, then turn on **Go**. In macOS **Privacy & Security → Accessibility**, enable Remote Go so it can send shortcuts. If the remote is connected but no buttons arrive, check **Input Monitoring** from the permissions entry at the bottom of the window, grant it, then quit and reopen Remote Go.
3. If prompted, allow Remote Go to use Bluetooth. Once you see **Voice button connected · Try pressing and releasing it**, press the dedicated Voice button once and confirm the voice signal indicator shows an event.
4. Open your local dev URL in Codex's built-in browser, for example `http://localhost:3000`. Your dev server serves the site; the remote switches layouts, refreshes, and annotates through Codex.

## Dictate with the Voice button

The Voice button is the dark button with a dot, on the right of the first row below the large ring. If the selected microphone isn't found, click **Get Remote Go Mic…** on the right to locate the local installer; if there is none on this Mac, it opens the releases page. You don't need the audio driver if you only use buttons. After installing [Remote Go Mic](../Driver/RemoteGoMic/README.md), select **Remote Go Mic** as the microphone in both Remote Go and your dictation app.

In Doubao Input, you can use **Fn** as the hold-to-talk shortcut and **Fn + Left Control** as the hands-free shortcut. Open the voice button settings in Remote Go and record the same shortcuts. Hold the Voice button to talk, release to stop. With **Double-press Voice** enabled, press twice quickly to start continuous dictation, and press once more to stop.

## Remap buttons on the remote diagram

The left side shows the remote and the selected button; the right side holds presets, app mappings, and button actions. The gear menu at the top has entries for **Input Monitoring** and **Accessibility**. The signal button in the top-right corner of the remote area is **Learn Button**.

Click a physical button on the front diagram and pick an action from the categorized menu on the right. Choose **Keyboard & Navigation → Keyboard Shortcut** to record a single key or a key combination. After clearing a mapping you can configure it again from the diagram. Changes save to the current preset immediately.

When a button is mapped to a key or key combination, a short press sends it once; holding it repeats according to your Mac's keyboard settings and stops when you release. For example, map a button to Delete and hold it to keep deleting characters to the left of the cursor.

The diagram covers all 15 buttons: the direction ring, OK, Voice, Back, Home, Mute, Volume Up/Down, YouTube, Netflix, Power, and Input. The click targets for Volume Up/Down are on the right side of the remote. You can also click **Learn Button** and press a physical button to locate it. Only buttons the remote reports over Bluetooth can trigger mappings on the Mac. If Power, Input, Mute, or Volume only send infrared to the TV, you can still edit them on the diagram, but the Mac won't receive them.

## Switch and save whole button sets

- **Agent Coding** keeps the buttons you saved before. The direction ring sends the keyboard's ↑ ↓ ← →, so it works in any app.
- **Watch Video** is tuned for YouTube. OK plays or pauses, a short Home press toggles full screen, Left/Right rewind/fast-forward, and the side volume buttons and Mute control the Mac's system volume.
- **Autosaved**: edits go straight into the current preset; there is no separate Save button.
- **Manage Presets → Duplicate Preset…** copies the whole mapping set and switches to the copy after you name it. Remap in the new preset; the original keeps its mappings.
- **Manage Presets** can also create a blank preset, and rename or delete custom presets. Every switch and edit is saved on this Mac.
- **Hold Home to Switch Presets** for about half a second to switch between **Agent Coding** and **Watch Video** by default. The current preset briefly appears at the top of the screen and you stay in the same window. Click Home on the diagram to turn the long press off or pick any two saved presets. A short Home press runs whatever the current preset assigns to Home.

## Share community presets

1. Select the preset to share, choose **Manage Presets → Export Current Preset…**, and save the `.remote-go.json` file. It contains the preset's default mappings and per-app overrides, ready to upload or share as a file.
2. To use a file someone shared, choose **Manage Presets → Import Preset…** and pick the JSON file. Review the buttons and app overrides in the preview, then click **Import Preset**.
3. Select the imported preset from the **Preset** list. Duplicate names get a number appended automatically.

The file format is `format: "remote-go-preset"`, version `1`. Community authors should configure the buttons in Remote Go first and then export, so the uploaded file imports directly. The format only contains the preset name, button mappings, app overrides, and the names of those apps.

## Interface language

Click the language button in the top-right corner of the main window. The Chinese interface shows "English"; the English interface shows "简体中文". The interface switches immediately and remembers your choice.

## App-specific mappings

Under **App-Specific Mappings** on the right, choose Codex, Claude, Grok Bot, WorkBuddy, or Doubao Work, then click a button on the diagram and pick an action. Click **Add App…** to choose any other installed app. Remote Go applies the mapping for whichever app is in front. Only buttons you changed for that app override the preset's defaults. Use **Reset to Default** to remove an override, and **Disable Button** to make the button do nothing in that app. App mappings are saved and duplicated together with the preset.

## Switch apps with Input

In the default Agent Coding and Watch Video mappings, a short press on **Input** (bottom-right of the front) lists the apps running on your Mac. Select one with the arrows and press OK to open it. Press Back or tap Input again to close the list. You can also assign **Switch Apps** to another button.

## Pointer Mode

Turn on **Pointer Mode** at the top of the Remote Go window, or hold **Input** for one second. The screen shows "Pointer Mode · Hold Input to Exit" while it's on. Tap the arrows to nudge the Mac pointer, hold to accelerate, release to stop. Tap OK to left-click, press twice quickly to double-click, and hold for about 0.55 seconds to right-click. Tap the side volume buttons to scroll one step, hold to keep scrolling. Back deletes backward, and holding it keeps deleting. Hold Input for one second again to exit; a short press on Input exits Pointer Mode and opens the app list. On exit the screen shows "Pointer Mode Off" and the banner dissolves into small particles. With Reduce Motion enabled in macOS, only the text is shown.

You can assign **Toggle Pointer Mode** to any other button the Mac can detect. The switch at the top of the window toggles it directly.

## Watch Video preset

| Remote button | Default action |
| --- | --- |
| OK | YouTube Play/Pause (K) |
| ← / → | YouTube Back 10 Seconds / YouTube Forward 10 Seconds (J / L) |
| ↑ / ↓ | Up Arrow / Down Arrow; YouTube player volume when the progress bar has focus |
| Volume Up / Volume Down, Mute | System Volume Up / System Volume Down, or System Mute; hold volume to keep adjusting |
| Home | Player Full Screen; hold to switch presets |
| Back | Esc / Back, to leave full screen |
| YouTube | Open YouTube in the default browser |
| Netflix | Toggle YouTube Captions (C, when the video has captions) |
| Input | Switch Apps; hold 1 second to toggle Pointer Mode |
| Power | Toggle Remapping. Tap to pause remapping, then tap again to resume. Only Power works while paused. |

After opening a YouTube video, click the player once so it receives shortcuts. [YouTube keyboard shortcuts](https://support.google.com/youtube/answer/7631406?hl=en-GB)

## Agent Coding preset

A short Home press cycles through your three most recent Codex chats. With Codex in front, the side Volume Up moves to the previous item in the sidebar and Volume Down to the next, moving through the expanded list and stopping at either end. While remapping is on, Remote Go records the most recently opened local Codex chats it can detect, storing only chat IDs. If there aren't enough, it falls back to Codex's three most recently updated chat slots. After switching it tries to focus the input box so the dot Voice button can start dictation right away.

With Codex in front, hold Volume Up for one second to see the remaining usage and reset time of the Codex CLI account you're signed in with. The usage overlay closes after a few seconds and the current chat keeps focus.

With Grok Bot in front, tap Volume Up for the previous sidebar item and Volume Down for the next, stopping at either end. After switching it focuses the input box. Choose Grok Bot under **App-Specific Mappings** to change these two buttons.

To jump between agents quickly, map a spare button to **Switch Between Codex and Claude**; it tries to focus the target app's current chat. The Input app list can also switch to WorkBuddy and Doubao Work.

| Remote button | Action |
| --- | --- |
| Home | Tap to cycle the three most recent Codex chats and focus the input box; hold to switch presets |
| Volume Up | Tap for the previous sidebar item; hold 1 second to show Codex usage |
| Volume Down | Next item in the Codex sidebar |
| Mute | Esc |
| ↑ / ↓ / ← / → | The matching arrow keys |
| Select Chat (assignable to any button) | Opens the chat picker in Codex or Claude; press again in the picker to close it |
| YouTube | Switch to Codex and restore the cursor in the visible chat input |
| Netflix | Switch to Claude desktop and restore the cursor in the visible chat input |
| Voice Button (dot icon) | Sends Fn on hold by default; a double-press shortcut can be set separately |
| OK | Sends Return in the current setup; works in Codex and Claude |
| Input | Switch between apps running on the Mac |
| Power | Press once to pause remapping, again to resume. Requires the Mac to receive the Power button over Bluetooth |

Once the chat picker is open, move with Up/Down and press OK to open the selected chat. Select Chat only works in supported apps.

After closing the window you can reopen it from the menu bar. Check **Start in Menu Bar at Login** in the menu bar to have Remote Go wait in the background for the remote after login. It pauses automatically after 30 minutes without remote use; press Power to resume.

## Audio source and verification

Dictation started from the Mac keyboard uses the Mac's microphone; dictation started from the remote uses the remote's microphone. Both reach your dictation app through the selected loopback microphone. If another app needs its own microphone, select its input device in that app.

Hold-to-talk and continuous dictation from the remote last up to 30 minutes per session. After quitting Remote Go, select the Mac's built-in microphone in your dictation app to keep dictating from the keyboard.

The built-in self-test covers HID, key repeat, preset migration, shortcuts, and ATVV decoding. After installing, verify dictation from both the Mac keyboard and the remote, and check that it recovers after the Bluetooth connection drops and reconnects.

## Rebuild and upgrade

Run `./build.sh` in the repository root; the app is written to `dist/Remote Go.app`. If remapping stops working after reinstalling or updating from the same location, check the Accessibility permission in System Settings.

## Implementation references

- Google's button diagram and description identify the dedicated Voice button. [Google button guide](https://support.google.com/chromecast/answer/10116742)
- The front diagram and button numbering follow vRemoter, whose MIT license ships with the app. [vRemoter](https://github.com/VincentKingHsu/vRemoter)
- vRemoter recorded the press and release ATVV notifications on the same remote family. [vRemoter hardware log](https://github.com/VincentKingHsu/vRemoter/issues/18)
- ATVVoice verified ATVV audio from the Chromecast Voice Remote G9N9N on Linux. Pilot also implements button mapping and voice dictation for this remote on Linux. [ATVVoice](https://github.com/b0o/ATVVoice) · [Pilot](https://github.com/irelandqlan/pilot)
- See OpenAI's documentation for the built-in browser's controls and layout shortcuts. [Codex built-in browser](https://help.openai.com/en/articles/20001277-using-the-built-in-browser-in-the-chatgpt-desktop-app)

## Check for updates

Choose **Check for Updates…** from the app menu or the gear menu to see the release notes of the latest GitHub release and open the release page to download it. **Automatically Check for Updates** is a per-Mac setting: when on, Remote Go checks once a day and shows a notice when a new version is available; you decide whether to download and replace. A failed check never interrupts you, and the app never installs or restarts by itself.
