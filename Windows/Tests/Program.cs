using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using RemoteGo;

static void Check(bool condition, string test)
{
    if (!condition) throw new InvalidOperationException(test);
}

Check(RemoteButtons.DecodeReport([1,3,7])!.SequenceEqual([ButtonId.Up, ButtonId.Ok]), "Chromecast HID keys");
Check(RemoteButtons.DecodeReport([3,3])!.SequenceEqual([ButtonId.Up]), "duplicate selectors");
Check(RemoteButtons.DecodeReport([1,7])!.SequenceEqual([ButtonId.Ok]), "one-byte selector");
Check(RemoteButtons.DecodeReport([1,0]) is { Length: 0 }, "one-byte release");
Check(RemoteButtons.DecodeReport([0,0x11,0,0,0,0,0,0,0])!.SequenceEqual([ButtonId.Source]), "eight-byte selector without report ID");
Check(RemoteButtons.DecodeReport([2,0x24,0x02])!.SequenceEqual([ButtonId.Back]), "consumer usage report");
Check(RemoteButtons.DecodeReport([2,0x89,0x01,0])!.SequenceEqual([ButtonId.Source]), "alternate Input usage");
Check(RemoteButtons.DecodeReport([2,0,0]) is { Length: 0 }, "consumer usage release");
Check(RemoteButtons.DecodeReport([1,0,0,0]) is { Length: 0 }, "padded release report");
Check(RemoteButtons.DecodeReport([2,3,0]) is null, "unrelated report ID");
Check(RemoteButtons.DecodeReport([1,255,0]) is null, "invalid selector");
var settings = new Settings();
Check(settings.Active.Get(ButtonId.Ok).Stroke is { Key: 13 }, "Return mapping");
Check(settings.Active.Get(ButtonId.Plus, Settings.Apps[0].Id).Action == Actions.Previous, "Codex override");
Check(settings.Active.Active(ButtonId.Plus, null) is null, "volume stays free outside Codex");
var codexOnly = new Rule(ButtonId.Plus, "", Actions.Reload, CodexOnly: true);
Check(codexOnly.AppliesTo(Settings.Codex) && !codexOnly.AppliesTo(Settings.Claude), "Codex-only rule from macOS");
var edited = new Settings().Active;
edited.Remove(ButtonId.Plus, Settings.Codex);
Check(edited.Override(ButtonId.Plus, Settings.Codex) is null, "remove app override");
edited.Set(edited.Get(ButtonId.Ok) with { Action = Actions.None }, null);
Check(edited.Get(ButtonId.Ok).Action == Actions.None && edited.Rules.All(rule => rule.Id != ButtonId.Ok), "clear mapping");
Check(Actions.All.Distinct().Count() == Actions.All.Length, "actions listed once");
Check(settings.HomePresets.Destination(Settings.CodingId) == Settings.VideoId, "Home switches preset");
Check(new HomeSwitch(true, "gone", "gone").Resolve(settings.Presets) is { FirstId: Settings.CodingId, SecondId: Settings.VideoId }, "Home preset fallback");

Check(Gestures.PointerSpeed(160) == 125 && Gestures.PointerSpeed(5000) == 1100, "pointer speed");
Check(Gestures.Clamp((5, 5), (-20, 50), [(0, 0, 100, 100)]) == (0, 50), "pointer stays on screen");
Check(Gestures.Clamp((99, 5), (120, 5), [(0, 0, 100, 100), (100, 0, 200, 100)]) == (120, 5), "pointer crosses screens");
Check(Gestures.MoveSelection(ButtonId.Down, 1, 7, 5) == 6 && Gestures.MoveSelection(ButtonId.Left, 0, 7, 5) == 6
    && Gestures.MoveSelection(ButtonId.Up, 1, 7, 5) == 1, "app switcher moves");

static Shortcut? Record(params (ushort Key, bool Down)[] keys)
{
    var builder = new ChordBuilder();
    foreach (var (key, down) in keys) if (builder.Add(key, down, out var chord)) return chord;
    throw new InvalidOperationException("chord did not finish");
}
Check(Record((0x5b, true), ('H', true)) == new Shortcut('H', KeyMods.Windows), "record Win + H");
Check(Record((0xa5, true), (0xa5, false)) == new Shortcut(0xa5), "record Right Alt");
Check(Record((0xa2, true), (0x5b, true), (0x5b, false), (0xa2, false)) == new Shortcut(0x5b, KeyMods.Control), "record Ctrl + Win");
Check(Record((0x1b, true)) is null, "Esc cancels");
Check(Keys.Format(new('P', KeyMods.Control | KeyMods.Shift)) == "Ctrl + Shift + P" && Keys.Format(new(0xa5)) == "Right Alt", "shortcut labels");

const string releases = """
    [{"tag_name":"v1.7.0","html_url":"https://github.com/Clawborn/remote-go/releases/tag/v1.7.0","draft":false,"prerelease":false,"assets":[{"name":"Remote-Go-1.7.0.zip"}]},
     {"tag_name":"v1.6.1","html_url":"https://github.com/Clawborn/remote-go/releases/tag/v1.6.1","draft":false,"prerelease":false,"body":"n","assets":[{"name":"Remote-Go-1.6.1-win-x64.zip"}]},
     {"tag_name":"windows-preview-1","html_url":"https://github.com/Clawborn/remote-go/releases/tag/windows-preview-1","draft":false,"prerelease":true,"assets":[{"name":"win-x64.zip"}]}]
    """;
Check(Updates.Pick(releases, "x64")?.Tag == "v1.6.1" && Updates.Pick(releases, "arm64") is null, "only offer releases with a Windows download");
Check(settings.Active.Get(ButtonId.Netflix).Action == Actions.Claude, "Agent launch");
Check(settings.Presets[1].Get(ButtonId.Netflix).Action == Actions.Captions, "Video captions");
Check(MacKeys.Translate(15, 1 << 20) == new Shortcut('R', KeyMods.Control), "cross-platform shortcut");

var path = Path.Combine(Path.GetTempPath(), "remote-go-tests-" + Guid.NewGuid().ToString("N"));
try
{
    var config = Path.Combine(path, "settings.json");
    var custom = settings.Active.Get(ButtonId.Up).WithShortcut(new('P', KeyMods.Windows | KeyMods.Shift));
    settings.Active.Set(custom, null);
    settings.Save(config);
    Check(Settings.Load(config).Active.Get(ButtonId.Up).Stroke == custom.Stroke, "settings round trip");
    File.WriteAllText(config, """{"presets":[{"id":"mine","name":"Mine","rules":[],"appRules":{}},null,{"id":"bad","name":"Bad"}],"activeId":"bad","customApps":null,"home":null}""");
    var repaired = Settings.Load(config);
    Check(repaired.Presets.Select(preset => preset.Id).SequenceEqual(["mine", Settings.CodingId, Settings.VideoId])
        && repaired.Active.Id == "mine" && repaired.CustomApps.Count == 0 && File.Exists(config + ".unreadable"), "repair damaged settings");
    File.WriteAllText(config, "{oops");
    Check(Settings.Load(config).Presets.Count == 2 && File.ReadAllText(config + ".unreadable") == "{oops", "keep unreadable settings");
    var file = Path.Combine(path, "fixture.remote-go.json");
    File.WriteAllText(file, """
        {"format":"remote-go-preset","version":1,"name":"macOS fixture",
        "applications":[{"id":"com.openai.codex","name":"Codex"}],
        "rules":[{"id":{"page":12,"usage":65},"name":"确定","action":"键盘快捷键","keyCode":36,"modifiers":0,"codexOnly":false}],
        "appRules":{"com.openai.codex":[{"id":{"page":12,"usage":233},"name":"音量 +","action":"上一个 Codex 会话","keyCode":53,"modifiers":0,"codexOnly":false}]}}
        """);
    var imported = PresetFile.Read(file);
    Check(imported.Rules[0].Stroke is { Key: 13 }, "import macOS preset");
    Check(imported.AppRules["com.openai.codex"][0].Id == ButtonId.Plus, "import app override");
    Check(imported.AppsToRegister(Settings.Apps).Count == 0, "built-in apps stay registered");
    File.WriteAllText(file, JsonSerializer.Serialize(imported with { Version = 2 }, Settings.Json));
    try { _ = PresetFile.Read(file); throw new InvalidOperationException("accepted unknown format version"); }
    catch (InvalidDataException) { }
    File.WriteAllText(file, """
        {"format":"remote-go-preset","version":1,"name":"appRules only",
        "applications":[{"id":"com.example.named","name":"Named App"}],
        "rules":[{"id":{"page":12,"usage":65},"name":"确定","action":"向上","keyCode":53,"modifiers":0,"codexOnly":false}],
        "appRules":{
        "com.example.already":[{"id":{"page":12,"usage":66},"name":"向上","action":"向上","keyCode":53,"modifiers":0,"codexOnly":false}],
        "com.example.named":[{"id":{"page":12,"usage":67},"name":"向下","action":"向下","keyCode":53,"modifiers":0,"codexOnly":false}],
        "com.example.orphan":[{"id":{"page":12,"usage":68},"name":"向左","action":"向左","keyCode":53,"modifiers":0,"codexOnly":false}],
        "com.openai.codex":[{"id":{"page":12,"usage":233},"name":"音量 +","action":"上一个 Codex 会话","keyCode":53,"modifiers":0,"codexOnly":false}]}}
        """);
    var partial = PresetFile.Read(file);
    var registered = partial.AppsToRegister(Settings.Apps.Concat([new AppEntry("com.example.already", "Already")]));
    Check(registered.Select(app => (app.Id, app.Name)).SequenceEqual([
        ("com.example.named", "Named App"),
        ("com.example.orphan", "com.example.orphan"),
    ]), "register appRules apps missing from applications");
}
finally { if (Directory.Exists(path)) Directory.Delete(path, true); }

var modern = VoiceFormat.Read([11,1,0,2,3,0,2])!;
Check(modern is { Modern: true, Codec: 2, FrameBytes: 2 }, "ATVV capabilities");
Check(VoiceFormat.Read([11,1,0,2,3,0,0]) == null, "reject zero ATVV frame size");
var decoder = new AtvvDecoder();
decoder.Reset(modern.Codec);
Check(decoder.Convert([0x77], modern).Length == 0, "hold partial ATVV frame");
var pcm = decoder.Convert([0x77], modern);
Check(pcm.Length == 8 && BinaryPrimitives.ReadInt16LittleEndian(pcm) == 11, "ATVV ADPCM samples");
decoder.Reset(1);
Check(decoder.Convert([0x77,0x77], modern).Length == 16, "8kHz to 16kHz audio");

// Packet order as documented for G9N9N remotes, not recorded here: the button press starts the stream, and letting go ends it.
var session = new AtvvSession();
var sent = new List<string>();
var heard = 0;
var interrupted = 0;
bool? button = null, captureOnPress = true;
session.Send += bytes => sent.Add(Convert.ToHexString(bytes));
session.Samples += bytes => heard += bytes.Length;
session.Interrupted += () => interrupted++;
session.Button += down => { button = down; if (down && captureOnPress == true) session.Capture(true, 0); };
session.Control([0x0b, 1, 0, 2, 3, 0, 4, 1, 0, 0x1a], 0);
Check(session.Ready, "voice session ready");
session.Control([4, 3, 2, 0x5f], 0);
Check(button == true && sent.Count == 0, "the press already streams, so nothing is requested");
session.Audio([1, 2, 3, 4], 10);
Check(heard == 16, "audio while held");
session.Tick(2600);
Check(interrupted == 1, "silence ends the session");
sent.Clear();
session.Control([0, 2], 2700);
Check(button == false, "release");
session.Control([4, 3, 2, 0x60], 3000);
session.Audio([1, 2, 3, 4], 3100);
session.Control([0, 2], 3200);
Check(sent.SequenceEqual(["0C00"]), "hands-free asks for a new stream after release");
session.Control([4, 0, 2, 0], 3250);
session.Audio([1, 2, 3, 4], 3300);
Check(heard == 48, "hands-free audio continues");
session.Capture(false, 3400);
Check(sent[^1] == "0D00", "stop closes the stream");
session.Control([4, 0, 2, 0], 3500);
session.Audio([1, 2, 3, 4], 3600);
Check(heard == 48, "a late reply does not restart audio");
captureOnPress = false;
session.Control([4, 3, 2, 0x61], 4000);
session.Audio([1, 2, 3, 4], 4100);
Check(button == true && heard == 48, "buttons work without using the microphone");
session.Control([0, 2], 4200);
session.Capture(true, 4300);
session.Control([0x0c, 0x0f, 0xff], 4400);
Check(interrupted == 2, "refused microphone is reported");

var english = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(EnglishJsonPath()))
    ?? throw new InvalidOperationException("English.json did not parse");
var sources = Path.Combine(Path.GetDirectoryName(EnglishJsonPath())!, "..", "..", "Windows", "RemoteGo");
foreach (var source in Directory.GetFiles(sources, "*.cs").Where(name => !name.EndsWith("SelfTest.cs")))
    foreach (Match literal in Regex.Matches(File.ReadAllText(source), "\"([^\"\\\\\\n]*[\u4e00-\u9fff][^\"\\\\\\n]*)\""))
    {
        var text = literal.Groups[1].Value;
        if ("豆包工作 简体中文 写一条消息 输入消息 发送消息 提示词 会话 对话历史".Split(' ').Contains(text)) continue;
        Check(english.TryGetValue(text, out var value) && !string.IsNullOrWhiteSpace(value), $"English in {Path.GetFileName(source)}: {text}");
        Check(text.Split("%@").Length == value!.Split("%@").Length, "English arguments: " + text);
    }

Console.WriteLine("Remote Go checks passed: HID, profiles, macOS preset import, keyboard mappings, ATVV PCM, English strings and appRules registration.");

static string EnglishJsonPath([CallerFilePath] string source = "") =>
    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "Sources", "Resources", "English.json"));
