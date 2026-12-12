using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Tetris.Core;

namespace Tetris.App;

// 联机界面与网络状态的衔接。处理地址输入、房间操作和同步后的画面反馈。

public sealed partial class GameWindow
{
    private LanSession? room;
    private bool joining;
    private string[] addresses = ["127.0.0.1"];
    private int addressIndex, field;
    private readonly string[] fields = ["", "8888", ""];
    private string lanNotice = "";
    private int shownRound;
    private LanPhase? shownPhase;
    private readonly int[] lastLines = new int[2], lastSent = new int[2], lastLocked = new int[2];
    private bool wasOver, wasPaused, pendingHardDrop;
    private bool Online => !menu && match.Mode == GameMode.Lan;
    private bool InLobby => Online && room?.Phase != LanPhase.Playing;

    // 枚举可用 IPv4 地址，并保留回环地址供同机双窗口演示。
    private void OpenLan()
    {
        joining = false;
        lanNotice = "";
        addressIndex = 0;
        field = 1;
        try
        {
            // 只绑定用户选中的本机地址。回环地址可用于同一台电脑开的两个窗口。
            addresses = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                .Select(a => a.Address.ToString()).Distinct().Append("127.0.0.1").ToArray();
        }
        catch (NetworkInformationException) { addresses = ["127.0.0.1"]; }
    }

    // 退出房间后清除网络与反馈缓存，防止下一次连接继承旧局数据。
    private void CloseRoom()
    {
        room?.Dispose();
        room = null;
        shownPhase = null;
        shownRound = 0;
        pendingHardDrop = wasPaused = wasOver = false;
        Array.Clear(lastLines);
        Array.Clear(lastSent);
        Array.Clear(lastLocked);
        held.Clear();
    }

    // 先校验地址、端口和房间码，建房失败时显示提示并保留输入。
    private void ConnectRoom()
    {
        if (room != null) return;
        if (!int.TryParse(fields[1], out int port) || port is < 1 or > 65535)
        {
            lanNotice = "端口范围为 1 至 65535";
            field = 1;
            return;
        }
        string ip = joining ? fields[0] : addresses[addressIndex];
        if (!IPAddress.TryParse(ip, out var address) || address.AddressFamily != AddressFamily.InterNetwork ||
            address.ToString() != ip || address.GetAddressBytes()[0] is 0 or >= 224)
        {
            lanNotice = "请输入完整的 IPv4 地址";
            field = 0;
            return;
        }
        if (joining && fields[2].Length != 6)
        {
            lanNotice = "请输入房主显示的 6 位房间码";
            field = 2;
            return;
        }
        try
        {
            room = joining ? LanSession.Join(new IPEndPoint(address, port), fields[2]) : LanSession.Host(address, port);
            lanNotice = "";
        }
        catch (SocketException) { lanNotice = "无法建房，请更换端口或本机地址"; }
    }

    // 处理房间表单输入；Enter 确认，Tab 切换，退出键返回主菜单。
    private void LobbyKey(Keys key)
    {
        if (key is Keys.Escape or Keys.M) { ReturnToMenu(); return; }
        if (key == Keys.Enter)
        {
            if (room == null) ConnectRoom();
            else room.Confirm();
            return;
        }
        if (room != null) return;
        if (key is Keys.Left or Keys.Right)
        {
            SetJoin(key == Keys.Right);
            return;
        }
        if (key is Keys.Tab or Keys.Down or Keys.Up)
        {
            field = joining ? (field + (key == Keys.Up ? 2 : 1)) % 3 : 1;
            return;
        }
        if (key == Keys.Back)
        {
            if (fields[field].Length > 0) fields[field] = fields[field][..^1];
            return;
        }
        if (key == Keys.Delete) { fields[field] = ""; return; }
        // 仅接收数字和 IP 分隔点，限制长度，避免非法输入影响布局或解析。
        if (fields[field].Length >= (field == 0 ? 15 : field == 1 ? 5 : 6)) return;
        if (key is >= Keys.D0 and <= Keys.D9) fields[field] += (key - Keys.D0).ToString();
        else if (key is >= Keys.NumPad0 and <= Keys.NumPad9) fields[field] += (key - Keys.NumPad0).ToString();
        else if (field == 0 && key is Keys.OemPeriod or Keys.Decimal) fields[field] += ".";
    }

    // 切换创建与加入页面，并把输入焦点移到所需字段。
    private void SetJoin(bool join)
    {
        joining = join;
        field = joining ? 0 : 1;
        lanNotice = "";
    }

    // 推进网络会话，收到新状态后更新棋盘、输入锁定、特效和本机高分。
    private void TickLan(long now)
    {
        if (room == null) return;
        room.Tick(now);
        if (room.Phase == LanPhase.Ended)
        {
            lanNotice = room.Error;
            CloseRoom();
            return;
        }
        match = room.Game;
        if (shownPhase != room.Phase || wasPaused != match.IsPaused || wasOver != match.IsOver)
        {
            ResetInput();
            if (shownPhase == LanPhase.Playing && room.Phase == LanPhase.Playing &&
                wasPaused != match.IsPaused && !match.IsOver)
                sounds.Play(match.IsPaused ? Cue.Pause : Cue.Resume);
            shownPhase = room.Phase;
            wasPaused = match.IsPaused;
            wasOver = match.IsOver;
            if (wasOver) sounds.Play(Cue.End);
        }
        if (shownRound != room.Round)
        {
            shownRound = room.Round;
            pendingHardDrop = false;
            Array.Clear(flashUntil);
            Array.Clear(hitUntil);
            Array.Clear(lastLines);
            Array.Clear(lastSent);
            Array.Clear(lastLocked);
            sounds.Play(Cue.Start);
        }
        // 两端共用同一套画面反馈。只将本机玩家的成绩写入本机存档。
        for (int side = 0; side < 2; side++)
        {
            var board = match[side];
            if (match.Sent(side) > lastSent[side]) hitUntil[1-side] = now + 760;
            if (board.Lines > lastLines[side])
            {
                justCleared[side] = board.Lines - lastLines[side];
                flashUntil[side] = now + 720;
                sounds.Clear(lastLines[side], board.Lines, match.Sent(side) > lastSent[side]);
                if (side == 0) UpdateBest(new HighScores(board.Score, 0), now);
            }
            // 硬降和自然落地共用一次锁定反馈，消行时优先播放消行旋律。
            if (side == 0 && board.PiecesLocked > lastLocked[side])
            {
                if (board.Lines == lastLines[side]) sounds.Play(pendingHardDrop ? Cue.HardDrop : Cue.Land);
                pendingHardDrop = false;
            }
            lastLines[side] = board.Lines;
            lastSent[side] = match.Sent(side);
            lastLocked[side] = board.PiecesLocked;
        }
    }

    // 按连接阶段绘制表单、准备状态或重连倒计时，复用游戏面板样式。
    private void DrawLobby(Graphics g)
    {
        int x = viewWidth/2 - 284;
        Panel(g,new Rectangle(x,84,568,552),Slate,Frame,9);
        Label(g,"局域网对战",x+284,135,34,Cream,true);
        if (room == null)
        {
            Tab(Command.Host,0,"创建房间",!joining);
            Tab(Command.Join,1,"加入房间",joining);
            if (joining) Entry(0,Command.Ip,"房主 IP",fields[0],"输入 IPv4 地址");
            else Entry(0,Command.Ip,"本机 IP",addresses[addressIndex]+"   ›","切换网卡");
            Entry(1,Command.Port,"端口",fields[1],"8888");
            if (joining) Entry(2,Command.Code,"房间码",fields[2],"6 位数字");
            else Label(g,addresses[addressIndex]=="127.0.0.1" ? "本机双开专用，点击 IP 可切换网卡" : "点击本机 IP 切换网卡，创建后生成房间码",
                x+284,430,18,Lilac);
            Label(g,lanNotice.Length > 0 ? lanNotice : "Tab 切换输入框    Delete 清空    Enter 确认",
                x+284,493,17,lanNotice.Length > 0 ? Pink : Lilac,true);
            SmallButton(g,Command.Connect,x+36,546,235,joining ? "连接房主   Enter" : "创建房间   Enter");
        }
        else
        {
            string title = room.Phase switch
            {
                LanPhase.Waiting => "等待对手加入",
                LanPhase.Connecting => "正在连接房主",
                LanPhase.Lobby => room.Ready ? "等待对方准备" : "连接成功",
                LanPhase.Reconnecting => $"连接中断 · 正在重连   {room.Seconds} 秒",
                _ => $"即将开始   {room.Seconds}"
            };
            Label(g,title,x+284,211,25,Aqua,true);
            Label(g,"房主地址",x+284,264,17,Lilac);
            Label(g,room.Endpoint.ToString(),x+284,303,27,Cream,true,true,true);
            Label(g,"房间码",x+284,355,17,Lilac);
            Label(g,room.Code,x+284,403,43,Peach,true,true,true);
            Label(g,room.Phase switch
            {
                LanPhase.Lobby => (room.Ready ? "我方已准备" : "我方未准备")+"     /     "+(room.RivalReady ? "对方已准备" : "对方未准备"),
                LanPhase.Waiting => "请将地址、端口和房间码告诉对方",
                LanPhase.Reconnecting => "对局已冻结，恢复连接后继续",
                LanPhase.Connecting => "请确认双方连接同一局域网",
                _ => "青色为我方，方向键移动和旋转，空格硬降"
            },x+284,486,18,Lilac,true);
            if (room.Phase == LanPhase.Lobby && !room.Ready)
                SmallButton(g,Command.Ready,x+36,546,235,"准备   Enter");
            else Label(g,room.IsHost ? "房主" : "加入方",x+154,567,18,Aqua,true);
        }
        SmallButton(g,Command.Menu,x+297,546,235,"返回主菜单   Esc");

        void Tab(Command command,int index,string title,bool active)
        {
            var bounds = new Rectangle(x+36+index*254,177,242,48);
            Register(g,command,bounds);
            Panel(g,bounds,active ? Aqua : Ink,hover==command ? Cream : Frame);
            Label(g,title,bounds.X+121,200,20,active ? Ink : Cream,true);
        }

        void Entry(int index,Command command,string title,string value,string placeholder)
        {
            int y=257+index*74;
            Label(g,title,x+43,y+24,19,Lilac,true,false);
            var bounds = new Rectangle(x+151,y,380,50);
            Register(g,command,bounds);
            bool active = field==index;
            Panel(g,bounds,Ink,active || hover==command ? Aqua : Frame);
            Label(g,value.Length==0 ? placeholder : value,x+171,y+24,21,value.Length==0 ? Frame : Cream,true,false);
            if (active && clock.ElapsedMilliseconds%1000<500) Fill(g,x+509,y+13,2,24,Aqua);
        }
    }
}
