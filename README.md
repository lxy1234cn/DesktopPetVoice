# DesktopPetVoice

Windows 上的桌面宠物语音输入工具（WPF）。它在屏幕角落显示一个简单的几何桌宠，使用本机 SenseVoiceSmall + Silero VAD 做离线语音识别，把转写文字插入当前获得焦点的输入框。

当前版本：**v0.4.0**

本版特性：

- **原生外观**：EXE、管理窗口标题栏、系统托盘和任务管理器统一使用桌宠本体图标；管理窗口使用 Windows 11 Fluent 原生主题，跟随系统明暗主题。
- **鼠标触发**：左键单击桌宠开始/结束听写（约 300ms 防抖，点击不抢输入框焦点），右键单击桌宠打开管理窗口；关闭管理窗口后尽量把焦点还给打开前的窗口。
- **双击右 Ctrl 触发**：与 F9 并存，两个入口都启用；两次单击间隔 ≤250ms。
- **回车方式选项**：默认手动回车；可在管理窗口切换为“插入后自动回车”。

其他特性：

- 形态：圆形几何桌宠 + 系统托盘 + 管理窗口
- 全局热键：默认 `F9`（可在管理窗口修改）
- 默认不开机自启
- 语音识别完全在本机进行，音频不离开电脑

## 功能

- 桌宠：透明、置顶、可拖动；显示待机、录音中、识别中、成功、失败状态。左键单击开始/结束听写（不抢焦点），右键单击打开管理窗口。
- 触发：`F9`（可改）、双击右 Ctrl、左键单击桌宠。空闲时开始录音；录音中再次触发立即结束并识别。触发不改变前台窗口。
- 管理窗口：Windows 11 Fluent 原生风格，跟随系统深浅色；标题栏左上角、EXE、托盘和任务管理器显示同一个桌宠图标。
- 双击右 Ctrl 规则：只按住右 Ctrl，期间不按其他键，按住不超过 400ms；第一次松开后 250ms 内再干净地按一次。其他键会打断，右 Ctrl 组合键不受影响。
- 本地识别：复用 `%USERPROFILE%\.dsh\speech-to-text\sensevoice\models` 下的 SenseVoiceSmall int8 ONNX 和 Silero VAD 模型。
- 静音自动结束：默认连续静音 1.8 秒后自动停止（可设为 1.2 / 1.8 / 2.5 秒）。
- 插入：剪贴板粘贴（默认）或 Unicode 直接输入；插入前核对前台窗口，焦点变化或插入失败时把文字放进剪贴板并提示。
- 回车：默认“手动回车”；可在管理窗口选择“插入后自动回车”。自动回车会等约 150ms 并再次确认前台窗口没变，然后模拟 Enter；是否等于发送由目标软件决定。
- 托盘图标：打开管理窗口 / 退出；默认不在系统启动项里。
- 最近转写：管理窗口内显示本次运行最多 20 条。

## 快速开始

1. 从 [Releases](https://github.com/lxy1234cn/DesktopPetVoice/releases) 下载自包含包 `DesktopPetVoice-v0.4.0-win-x64.zip` 并解压。
2. 首次使用准备模型：双击包内的 `setup-models.cmd`（会从 Hugging Face / HF-Mirror 下载固定版本的模型文件并校验 SHA-256）。已有 DSH 语音输入模型缓存时可跳过。
3. 连接麦克风并确认 Windows 允许桌面应用使用麦克风。推荐使用有线耳机麦克风。
4. 双击 `DesktopPetVoice01x02.exe`，右下角会出现蓝色桌宠。
5. 先用鼠标点击要输入文字的输入框，再按 `F9`（或双击右 Ctrl），或左键单击桌宠，说完后保持安静约 1.8 秒，识别文字会插入光标处。
6. 默认检查文字后自己按回车；如果在管理窗口开启了“插入后自动回车”，则由程序模拟按回车。

> 程序默认不开机自启；可以在桌面为 `DesktopPetVoice01x02.exe` 创建快捷方式，快捷方式图标会使用 EXE 内嵌的桌宠图标。

详细运行环境、模型路径、构建与发布步骤见 [部署说明](Docs/Deploy/部署说明.md)。

## 从源码构建

环境：Windows 10/11 x64、.NET 9 SDK。

```powershell
dotnet build DesktopPetVoice01x02\DesktopPetVoice01x02.csproj -c Release
```

发布自包含包（目标机器不需要安装 .NET）：

```powershell
dotnet publish DesktopPetVoice01x02\DesktopPetVoice01x02.csproj -c Release -r win-x64 --self-contained true -o dist\DesktopPetVoice-v0.4.0-win-x64
```

## 模型说明

模型文件**不在本仓库中**，也不包含在默认的编译包中。模型文件较大（int8 模型约 239 MB），并且有其独立的模型许可和署名要求。部署方案使用官方固定地址和 SHA-256 校验值，通过 `deploy/setup-models.ps1` 下载：

- `sensevoice-onnx\model.int8.onnx`
- `sensevoice-onnx\tokens.txt`
- `silero\silero_vad.onnx`

完整地址、校验值和许可说明见 [部署说明](Docs/Deploy/部署说明.md)。

## 已知限制

- 需要先用鼠标点击目标输入框；工具不会自动寻找输入框。
- 管理员权限窗口、锁屏/UAC 界面、游戏等受系统限制的场景不能插入文字。
- 自动回车是模拟 Enter 键：是否发送、换行或搜索取决于目标软件。
- 界面目前只有中文。

## 仓库结构

```text
DesktopPetVoice01x01/         仓库根目录
├─ DesktopPetVoice01x02/      WPF 源码
├─ deploy/                    模型下载脚本与发布包使用说明
├─ Docs/Design/               需求、架构、交互、风险、实施文档
├─ Docs/Deploy/               部署说明
└─ README.md
```

## 相关文档

- [需求与范围](Docs/Design/01_需求与范围.md)
- [架构设计](Docs/Design/02_架构设计.md)
- [界面与交互设计](Docs/Design/03_界面与交互.md)
- [风险与待验证问题](Docs/Design/04_风险与待验证问题.md)
- [实施与验证](Docs/Design/05_实施与验证.md)
- [部署说明](Docs/Deploy/部署说明.md)
