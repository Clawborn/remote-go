# Remote Go for Windows

界面、默认按键、飞鼠模式和预设文件都与 macOS 版一致。目前是 Windows 11 预览版。已在 Windows 11 上用模拟的蓝牙遥控器测试配对和按键，在 Windows Server 2025 上测试通过蓝牙说话，**还没有用实物遥控器验收**。

## 第一次使用

1. 下载与电脑匹配的 ZIP，Intel／AMD 选 x64，Windows on ARM 选 ARM64。整包解压到自己有权限的目录，双击 `RemoteGo.exe`。无需另装 .NET。
2. 在「设置 → 蓝牙和设备 → 添加设备」中配对。按住 Chromecast 遥控器的返回和主页键，直到指示灯开始闪烁，再在 Windows 上选择遥控器。[Google 配对说明](https://support.google.com/chromecast/answer/10109990)
3. 打开右上角的 **Go**，按一下方向键，看右下角「最近按键」有没有变化。没有变化时，先看下面的「收不到普通按键」。

关闭窗口后，Remote Go 留在托盘继续工作。点托盘图标重新打开，右键可以暂停、设置登录时启动或退出。

## 按键

- 短按信源键打开应用列表，方向键选择，确定打开，返回关闭。长按信源键 1 秒进入或退出飞鼠模式。
- 飞鼠模式下，方向键移动指针，确定键短按左击、连按双击、按住右击，音量键滚动，返回键删除文字。
- 长按主页键切换两个预设，可以在主页键的设置里选择是哪两个。
- 电源键暂停或恢复改键。30 分钟没有操作会自动暂停。
- 点遥控器图上的按键修改映射，也可以给单个应用设置不同的映射。
- macOS 版导出的预设可以直接导入，快捷键里的 Command 会换成 Ctrl。

打开 Codex、Claude 会优先切换到已有窗口。聚焦输入框和切换会话依赖这些应用公开的无障碍信息，结果可能随应用版本变化。查看 Codex 用量需要已登录的 Codex CLI。

## 听写

Remote Go 负责按下听写软件的快捷键，文字由听写软件识别。默认快捷键是 Windows 自带听写的 **Win + H**。使用其他听写软件时，在语音键的设置里录入相同的快捷键，可以只用一个修饰键，例如右 Alt。

没有额外设置时，由电脑麦克风收音。要用遥控器的麦克风，Windows 需要一个虚拟声卡：

1. 安装 [VB-CABLE](https://vb-audio.com/Cable/)，然后重启电脑。
2. 在语音键设置的「遥控器麦克风」里选择它。首次启动时如果已经装好，会自动选中。
3. 在听写软件里选择界面提示的麦克风，通常是 CABLE Output。

按下遥控器语音键时，听写软件听到遥控器的声音。用键盘听写时，Remote Go 会把电脑麦克风接过去，不用来回切换。退出 Remote Go 后，这个虚拟麦克风没有声音，需要在听写软件里换回电脑麦克风。

## 与 macOS 版的差别

- **收不到普通按键**：有些批次的遥控器发出的按键数据比它声明的短，Windows 会直接丢弃，方向键、确定键等都不能用，语音键不受影响。[各批次的格式记录](https://github.com/zfdang/remote-buddy-windows/blob/main/docs/g9n9n-compatibility.md)。绕过它需要用管理员权限修改系统蓝牙进程，Remote Go 没有这样做。遇到时，请在齿轮菜单里选「复制诊断信息」，附在 [Issue](https://github.com/Clawborn/remote-go/issues) 里。内容只有版本、按键代码和声卡名称。
- **虚拟麦克风**：macOS 版自带 Remote Go Mic，退出后会自动隐藏。Windows 版要借助 VB-CABLE。
- **系统动作**：Windows 会同时执行音量、静音、主页、返回键自带的动作。Remote Go 打开时会拦下来自遥控器的这些动作，暂停时交还给 Windows。
- Windows 不允许普通应用向以管理员身份运行的窗口发送按键。

## 构建和自检

在 Windows 安装 .NET 10 SDK，从仓库根目录运行。Windows on ARM 将 `win-x64` 改成 `win-arm64`。

```powershell
dotnet run --project Windows/Tests/RemoteGo.Tests.csproj -c Release
dotnet publish Windows/RemoteGo/RemoteGo.csproj -c Release -r win-x64 --self-contained true -o dist/Remote-Go-win-x64
dist/Remote-Go-win-x64/RemoteGo.exe --self-test shots
```

第一条检查按键报告、预设、快捷键和语音协议，在 macOS 上也能运行。最后一条在真实桌面上模拟遥控器按键，检查输入、飞鼠和应用切换，并把界面截图和结果存进 `shots`，运行时会移动鼠标和发送按键。装有 VB-CABLE 时，`--audio-test` 会检查声音能否送到录音端。

发布时，ZIP 文件名需要包含 `win-x64` 或 `win-arm64`，检查更新时靠它识别 Windows 版。音频输出使用 [NAudio](https://github.com/naudio/NAudio)。遥控器图随包附带原始 MIT 许可。
