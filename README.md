# 俄罗斯方块 · Tetris

使用 C#、.NET 10 和 Windows Forms 开发的像素风俄罗斯方块。棋盘为 **12 列 × 16 行**，支持同屏双人、局域网联机和双 AI 观战。

## 快速开始

在 Windows 上安装 [.NET 10 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) 和 Git，打开 PowerShell 执行以下命令。

```powershell
git clone https://github.com/Evean-Coder/Tetris.git
cd Tetris
dotnet run --project Tetris.App -c Release
```

使用 VS Code 时，打开包含 `Directory.Build.props` 的仓库根目录，安装 Microsoft C# 扩展，在集成终端执行最后一条命令即可。首次启动会自动还原依赖并编译。

## 选择模式

| 主菜单按键 | 模式 | 玩法 |
| :---: | --- | --- |
| 1 | 单人挑战 | 持续消行，挑战个人最高分 |
| 2 | 双人对战 | 两人共用一块键盘，各自控制一块棋盘 |
| 3 | 人机对战 | 与自动玩家对战 |
| 4 | AI 观战 | 观看两个 AI 对战，按 Tab 切换 1、2、4 倍速 |
| 5 | 局域网对战 | 两台电脑通过 TCP 连接，也可在本机开两个窗口体验 |

## 操作与计分

主菜单可使用鼠标、上下方向键和 Enter。

| 模式 | 左右移动 | 顺时针旋转 | 软降 | 硬降 |
| --- | --- | --- | --- | --- |
| 单人挑战、人机对战、局域网 | ← / → 或 A / D | ↑ 或 W | ↓ 或 S | 空格或 Enter |
| 双人对战，左侧玩家 | A / D | W | S | 空格 |
| 双人对战，右侧玩家 | ← / → | ↑ | ↓ | Enter |

按 P 暂停或继续，M 返回菜单，F2 切换音效，F3 独立切换背景音乐，F11 切换全屏。离线时按 R 重新开局，窗口失焦会自动暂停。观众只控制播放和菜单，无法移动方块。AI 1 使用稳健策略，AI 2 更重视多行攻击。双方独立规划，受到攻击的一方重新计算路径。

拖动窗口边框即可改变尺寸。宽屏左右并排，接近方形时将统计区移至棋盘下方，细长竖屏时上下排列。全程保持方格等比，极小窗口的文字会随画面缩小。

同屏、人机、双 AI 和局域网对战中，双方获得相同的方块序列，各自独立计时与计分。一次消除 2、3、4 行，分别给对手增加 1、2、3 行灰色垃圾，每次攻击留出一个贯通的缺口。单行消除只计分。垃圾可以正常消除。被顶出棋盘或无法生成下一块时判负，对方获胜。

一次消除 k 行得 100 × k 分，显示使用十六进制。例如两行增加 200 分，等于 `0xC8`。每累计十行升一级，下落间隔从 760 毫秒起每级减少 65 毫秒，最短 90 毫秒。

## 声音设置

移动、旋转、软降、硬降和自然落地分别有声音反馈。长按时重复音量降低，手动撞墙或旋转受阻时有轻提示。移动使用数字脉冲，旋转使用上滑音，硬降和落地使用轻量电子短音。消行时，合成器琶音与落地声叠加。一次消除 1 至 4 行有不同旋律，攻击和升级可以同时发声。自动下落不逐格发声，电脑落地使用较轻的提示音。

默认循环播放 Korobeiniki 的柔和 8-bit 风格电子版本，约 48 秒一轮。点击右上角的喇叭，分别点击“音效”和“音乐”切换开关。两项都关闭时喇叭显示静音。再次点击喇叭、点击菜单外或按 Esc 收起菜单。按 F3 可切换背景音乐，关闭后重新开启从当前位置继续。F2 控制消行和落地等音效，与音乐开关互不影响。菜单音量稍高，对局时降低，暂停时进一步降低。设备不可用时关闭音乐，游戏仍可运行。音乐内嵌在程序集，无需联网。

音轨由 uncle-sheepsky / DURU-AI 以 CC0 1.0 发布，本项目对高频和音量做了柔化处理。来源和许可见 [音乐许可说明](THIRD_PARTY_NOTICES.md)，许可原文随源码和发布版提供。

## 局域网对战

1. 两台电脑运行同一版本，连接允许设备互访的同一个局域网。按 5，房主选择“创建房间”，点击“本机 IP”切换到正在使用的网卡。默认 TCP 端口为 8888，端口被占用时可更换。创建后记下房间地址和随机生成的六位房间码。
2. 另一台电脑按 5，选择“加入房间”，输入房主的 IPv4、端口及房间码。点击输入框或按 Tab 切换，退格逐字删除，Delete 清空，Enter 确认。若无法连接，检查网卡地址、端口、防火墙对该专用网络的入站许可和 Wi-Fi 设备隔离设置。
3. 双方点击“准备”，倒计时三秒后开始。青色是自己，粉色是对手。P 可同步暂停和恢复。联机时失焦仅释放按键，结算后双方都按 R 才会再战。按 M 主动离开会结束房间。
4. 同机演示时打开两个游戏窗口，房主选择 127.0.0.1，加入方也输入 127.0.0.1。跨电脑时使用房主在局域网中的实际地址。

房主处理移动、计时、攻击与胜负，加入方发送操作。TCP 消息使用长度前缀和 UTF-8 JSON。每秒发送心跳，连接关闭或三秒未收到消息时冻结棋局。两边保持程序开启，加入方在三十秒内凭会话令牌自动重连。恢复后同步棋盘并重新倒计时。超时返回房间设置。关闭房主程序会结束本局，进程重启无法恢复内存中的会话。适合可信局域网内两人使用。

## 本地存档

高分默认保存在 `%LOCALAPPDATA%\CSharpTetris\highscore.xml`。首页显示真人总最高分。单人挑战和局域网本机成绩分别保存。同屏双人按玩家 1 / 2、人机按真人 / 电脑、观战按 AI 1 / 2 各自保存历史最高分。旧版汇总分保留，无法区分来源的成绩不分配给各席位。首次没有存档会从零开始。读取损坏或无法访问的文件时，游戏会显示提示，仍可继续。保存失败时，本次进程内仍可看到新的记录。

## 发布 Windows 版本

在仓库根目录运行以下命令。将生成的整个目录复制到装有 .NET 10 Desktop Runtime 的 Windows x64 电脑上，双击“俄罗斯方块.exe”即可启动。

```powershell
dotnet publish Tetris.App/Tetris.App.csproj -c Release -r win-x64 --self-contained false -o artifacts/win-x64
```

## 软件架构

运行游戏需要三个项目。依赖从界面指向运行层和规则层，规则层不引用其他项目。

| 项目 | 负责的工作 | 主要入口 |
| --- | --- | --- |
| Tetris.Core | 棋盘碰撞、旋转、消行、攻击、AI 落点评估和高分归属 | [Match](Tetris.Core/Match.cs)、[HighScores](Tetris.Core/HighScores.cs) |
| Tetris.Runtime | 离线重力与 AI 调度、TCP 房间、XML 存档和异步保存 | [LocalSession](Tetris.Runtime/LocalSession.cs)、[LanSession](Tetris.Runtime/LanSession.cs)、[ScoreTracker](Tetris.Runtime/ScoreTracker.cs) |
| Tetris.App | 键鼠输入、WinForms 窗口、画面和声音 | [GameWindow](Tetris.App/GameWindow.cs) |

以硬降为例，窗口把按键转换成 `Move.Drop`，由 `LocalSession` 调用 `Match.Apply`。规则层结算后，窗口收到 `TurnResult`，播放落地音并显示消行反馈。联机则由房主推进规则，加入方从已确认的快照更新画面。

AI 在棋盘副本上搜索。受攻击或换局时，[AiTurn](Tetris.Runtime/AiTurn.cs) 会取消旧搜索并清空待执行动作。最高分由 `ScoreTracker` 合并和延迟保存，通过 `IScoreStore` 调用 [XML 存储实现](Tetris.Runtime/ScoreStore.cs)。关闭窗口时会等待已开始的保存并补写新记录。

## 代码导读

- [GameState.cs](Tetris.Core/GameState.cs) 处理移动、旋转、落地、消行和计分。
- [Match.cs](Tetris.Core/Match.cs) 管理双方棋盘、垃圾行和胜负判定。
- [AutoPlayer.cs](Tetris.Core/AutoPlayer.cs) 搜索可达落点，并预看下一块来选择动作。
- [LanSession.cs](Tetris.Runtime/LanSession.cs) 管理房间、同步对局并处理断线重连。
- [GameWindow.cs](Tetris.App/GameWindow.cs) 接收键盘输入，驱动游戏循环和界面更新。

## 许可

项目代码采用 [MIT 许可](LICENSE)。背景音乐《Korobeiniki》的独立编曲和录音采用 CC0 1.0，详见[第三方资源说明](THIRD_PARTY_NOTICES.md)。
