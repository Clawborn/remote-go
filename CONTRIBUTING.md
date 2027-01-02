# Contributing to Remote Go

Thanks for helping. Remote Go is a small project; issues and focused pull requests are both welcome.

## Before you open a pull request

- For anything larger than a bug fix, open an issue first so we can agree on the shape.
- Keep one change per pull request. Don't mix refactors with behaviour changes.
- Update `CHANGELOG.md` under **待发布** for user-visible changes.

## Build (macOS)

Requirements: Apple silicon, macOS 15+, Xcode or Command Line Tools (`swiftc`). There is no Xcode project or SwiftPM package; `build.sh` calls `swiftc` directly.

```sh
./build.sh                       # builds dist/Remote Go.app (ad-hoc signed)
"dist/Remote Go.app/Contents/MacOS/RemoteDesk" --self-test
```

Local builds are marked as development builds (`RemoteGoDevelopmentBuild` in Info.plist) so the update checker can tell them apart from releases. Set `REMOTE_GO_RELEASE_BUILD=1` only when cutting a release.

### Tests

```sh
# update checker tests
swiftc -parse-as-library Sources/Updates.swift Tests/UpdatesTests.swift -o /tmp/UpdatesTests && /tmp/UpdatesTests
# Windows core tests (run on any OS with .NET 10)
dotnet run --project Windows/Tests/RemoteGo.Tests.csproj -c Release
```

### Permissions after rebuilding

Builds are ad-hoc signed, so macOS may treat each rebuild as a new app. If remote keys stop working after a rebuild, re-grant **Accessibility** and **Input Monitoring** (and **Microphone** if you use dictation) in System Settings → Privacy & Security. This is expected and not a bug.

## Mic driver (Driver/RemoteGoMic)

The driver is derived from BlackHole and is licensed **GPL-3.0** (see `Driver/RemoteGoMic/LICENSE.txt`), separately from the app. Changes to files under `Driver/` are contributed under GPL-3.0. Keep the BlackHole attribution intact.

## Windows

The Windows port lives in `Windows/` and is a preview. It shares the `.remote-go.json` preset format with macOS: **any change to preset actions or the preset version must update Swift (`Sources/Presets.swift`, `Sources/Remote.swift`) and C# (`Windows/RemoteGo/Core.cs`) in the same pull request**, with tests on both sides.

## Reporting bugs

Please include: Remote Go version (or commit), macOS / Windows version, remote model, which key and which target app, and the output of `"Remote Go.app/Contents/MacOS/RemoteDesk" --self-test`. The bug report template asks for these.

## AI-assisted contributions

AI-assisted contributions are fine. Say so in the pull request description, and make sure you have read and run the change yourself — you are responsible for it.

## License

By contributing you agree that your contribution is licensed under the license of the files you change: MIT for the app (see `LICENSE`), GPL-3.0 for `Driver/RemoteGoMic`.
