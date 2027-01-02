# Remote Go: install guide for agents

Installing on Windows? See the [Windows install and build notes](../Windows/README.md).

Give this page to an agent that can operate your Mac, and say whether you want remote dictation. A first install sets up Remote Go only. Install Remote Go Mic later if you need the remote's microphone.

> Please install Remote Go by following https://github.com/Clawborn/remote-go/blob/main/docs/install-for-agents.en.md. Start with key remapping only. When I need to pair the remote or grant a permission in System Settings, tell me exactly which step to take.

## 1. Check this Mac

- The target needs Apple silicon and macOS 15 or later. `sysctl -n hw.optional.arm64` returns `1` on ARM64; `sw_vers -productVersion` prints the macOS version. An agent in a remote sandbox can only download or prepare files; finishing the install needs access to this Mac.
- Look for `/Applications/Remote Go.app`, `~/Applications/Remote Go.app`, and the location of any running instance. For an existing install, read `CFBundleShortVersionString` and `CFBundleVersion` from `Contents/Info.plist` to decide whether an upgrade is needed. If `RemoteGoDevelopmentBuild` is `true`, keep the existing development build unless the user explicitly asks for a release build.

## 2. Download a release and verify it

Open the [latest release](https://github.com/Clawborn/remote-go/releases/latest) and take `Remote-Go-<version>-macOS-arm64.zip` and `SHA256SUMS.txt` from the same version. **Source code** in the asset list is a source archive. Command-line agents can query the [GitHub Releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) directly; public releases need no sign-in.

```sh
work_dir=$(mktemp -d "${TMPDIR:-/tmp}/remote-go-install.XXXXXX")
curl --fail --silent --show-error --location --retry 2 \
  https://api.github.com/repos/Clawborn/remote-go/releases/latest \
  -o "$work_dir/release.json"
/usr/bin/plutil -extract assets json -o - "$work_dir/release.json"
```

From the output, take the ZIP's `name` and `browser_download_url`, and the `browser_download_url` of `SHA256SUMS.txt`. Set them as `zip_name`, `zip_url` and `sums_url` in the same shell, then run the commands below. Unpack only after the checksum passes.

```sh
(
  set -eu
  cd "$work_dir"
  curl -fsSL --retry 2 "$zip_url" -o "$zip_name"
  curl -fsSL --retry 2 "$sums_url" -o SHA256SUMS.txt
  awk -v file="$zip_name" '$2 == file || $2 == "*" file' SHA256SUMS.txt > selected.sha256
  test -s selected.sha256
  /usr/bin/shasum -a 256 -c selected.sha256
  /usr/bin/ditto -x -k "$zip_name" unpacked
  /usr/bin/codesign --verify --strict 'unpacked/Remote Go.app'
  /usr/bin/plutil -extract CFBundleIdentifier raw 'unpacked/Remote Go.app/Contents/Info.plist'
)
```

Expect the checksum to print `OK` and the bundle identifier to be `me.tianrun.remotedesk`. The unpacked `.app` sits next to the optional Remote Go Mic `.pkg`. If verification fails, first check that both downloads come from the same release.

## 3. Install, pair and grant permissions

1. On a first install, copy `Remote Go.app` to `/Applications` and open it, for example with `ditto "$work_dir/unpacked/Remote Go.app" '/Applications/Remote Go.app'`, provided no app of that name is already there. When updating, quit the old version normally, keep a backup, then replace it in place with the complete new `.app`. Keep the user's settings and presets.
2. Pair in **System Settings → Bluetooth** on the Mac. The user holds the Chromecast remote's **Back and Home** buttons until the light blinks, then selects the remote on the Mac. [Google pairing help](https://support.google.com/chromecast/answer/10109990)
3. Open Remote Go, choose **Agent Coding** and turn on **Go**. Ask the user to allow Remote Go under **Privacy & Security → Accessibility** so it can send keystrokes. If keys can't be read, check **Input Monitoring** too. If a Bluetooth access prompt appears, ask the user to confirm it.
4. Ask the user to press an arrow key on the remote and confirm that **Last Button** in Remote Go changes, then confirm in a safe text field that the arrows move the cursor.

You can also run `'/Applications/Remote Go.app/Contents/MacOS/RemoteDesk' --self-test` on the target Mac to run the built-in tests; adjust the path if the app lives elsewhere. Physical keys still need the steps above.

Signing and notarization status of release builds is stated in the release notes. If macOS blocks the app from opening, tell the user the official download source and what the system prompt says, and let the user decide whether to continue through macOS's own flow. You can also start from the [build-from-source steps](../README.en.md#build-from-source); first check that Xcode or the Command Line Tools are installed. [Apple: safely open apps on your Mac](https://support.apple.com/en-us/102445)

## 4. Set up voice dictation (optional)

1. Only if the user wants the remote's microphone, open the `Remote-Go-Mic-*.pkg` that ships in the same ZIP. The user completes administrator authorization in the macOS installer. If a working Remote Go Mic is already installed, just select it.
2. Confirm **Remote Go Mic** appears in **Audio MIDI Setup**. If the installer finished but the device is missing, ask the user to restart the Mac when convenient and check again.
3. Select **Remote Go Mic** both in Remote Go's voice-key settings and in the user's dictation app, and match the dictation shortcut. For Doubao, use a long press of **Fn**; for hands-free mode, set **Fn + Left Control** and record the same combo in Remote Go as **Double-press Voice**. Respond to Bluetooth or microphone prompts for the features in use.
4. In an empty text field, say a sentence once from the Mac keyboard and once from the remote, and confirm text appears. The system and other apps keep using whatever default microphone the user has chosen.

## 5. Report back

Tell the user the verified app version, install path, the remote key test result, and whether dictation was set up and verified. If you could only download, verify or install, list the remaining permission, physical-key or voice tests specifically.

[User guide](guide.en.md) ([中文](guide.zh-CN.md)) · [Remote Go Mic driver](../Driver/RemoteGoMic/README.md) · [Changelog](../CHANGELOG.md)
