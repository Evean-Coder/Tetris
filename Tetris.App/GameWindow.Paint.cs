using System.Drawing.Drawing2D;
using Tetris.Core;

namespace Tetris.App;

// 主窗口绘制与鼠标命令。布局、按钮检测和菜单共用同一套坐标变换。

public sealed partial class GameWindow
{
    private enum Command { Solo, Local, Cpu, Watch, Lan, Host, Join, Ip, Port, Code, Connect, Ready, Sound, Full, Menu, Pause, Again, Speed, Exit, Music, Audio }

    private static readonly Color Cream = Hex(0xfff6df);
    private static readonly Color Peach = Hex(0xffbc80);
    private static readonly Color Lilac = Hex(0xccc3ed);
    private static readonly Color Aqua = Hex(0x66f5dc);
    private static readonly Color Pink = Hex(0xff86b0);
    private static readonly Color Ink = Hex(0x24163e);
    private static readonly Color[] Pieces =
    [
        Hex(0x40d8f2), Hex(0xffc34f), Hex(0xb97aff), Hex(0x46e3af),
        Hex(0xff597c), Hex(0x668cff), Hex(0xff874f), Hex(0x8783a5)
    ];

    private Command? hover;
    private bool audioOpen;
    private readonly Dictionary<Command, Rectangle> buttons = new();

    private int viewWidth, viewHeight;
    private bool stacked, compact;

    // 先选能放大棋盘的布局，再统一缩放。背景单独铺满，格子始终是正方形。
    private void SetLayout(Graphics g)
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        float ratio = (float)w / h;
        bool duel = !menu && !InLobby && match.Count == 2;
        stacked = duel && ratio < .68f;
        compact = duel && !stacked && ratio < 1.52f;
        int width = stacked ? 640 : compact ? 844 : !duel && ratio < 1.37f ? 640 : 1280;
        int height = stacked ? 1240 : compact ? 840 : 720;
        float scale = Math.Min((float)w / width, (float)h / height);
        viewWidth = width;
        viewHeight = height;
        g.TranslateTransform((w-width*scale)/2, (h-height*scale)/2);
        g.ScaleTransform(scale,scale);
    }

    // 按钮按实际绘制位置登记，嵌套平移或缩放后仍可准确点击。
    private void Register(Graphics g, Command command, Rectangle bounds)
    {
        PointF[] ends = [bounds.Location, new PointF(bounds.Right,bounds.Bottom)];
        using var transform = g.Transform;
        transform.TransformPoints(ends);
        buttons[command] = Rectangle.Round(RectangleF.FromLTRB(ends[0].X, ends[0].Y, ends[1].X, ends[1].Y));
    }

    // 用鼠标的实际像素坐标匹配已登记按钮，不依赖固定窗口大小。
    private Command? Hit(Point point)
    {
        // 弹层展开时只允许点击喇叭和两行设置，防止误触下方游戏按钮。
        if (audioOpen)
        {
            foreach (var id in new[] { Command.Audio, Command.Music, Command.Sound })
                if (buttons.TryGetValue(id, out var area) && area.Contains(point)) return id;
            return null;
        }
        foreach (var (command, rect) in buttons)
            if (command is not (Command.Music or Command.Sound) && rect.Contains(point)) return command;
        return null;
    }

    // 更新按钮悬停效果，菜单上移动鼠标时同步切换当前选择。
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = Hit(e.Location);
        // 鼠标移到空白处或工具按钮时清除模式选择，包括键盘留下的高亮。
        int next = menu && hit is >= Command.Solo and <= Command.Lan ? (int)hit : -1;
        if (hover == hit && selection == next) return;
        selection = next;
        hover = hit;
        Cursor = hit.HasValue ? Cursors.Hand : Cursors.Default;
        if (selection >= 0)
        {

            sounds.Play(Cue.Select);
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        selection = -1;
        hover = null;
        Cursor = Cursors.Default;
        Invalidate();
    }

    // 只响应鼠标左键，并将按钮统一转换为游戏命令。
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (closeRequested || e.Button != MouseButtons.Left) return;
        if (Hit(e.Location) is { } command)
            Run(command);
        else if (audioOpen) Run(Command.Audio);
    }

    // 集中分派菜单、房间及游戏命令，使键盘和鼠标共用相同行为。
    private void Run(Command command)
    {
        if (command is Command.Audio or Command.Music or Command.Full or Command.Host or
            Command.Join or Command.Connect or Command.Ready or Command.Speed)
            sounds.Play(Cue.Confirm);
        switch (command)
        {
            case Command.Audio: audioOpen = !audioOpen; selection = -1; break;
            case Command.Sound: sounds.Toggle(); break;
            case Command.Music: music.Toggle(); break;
            case Command.Full: FullScreen(); break;
            case Command.Exit: Close(); break;
            case Command.Menu: ReturnToMenu(); break;
            case Command.Pause: Pause(); break;
            case Command.Again: Restart(); break;
            case Command.Host: SetJoin(false); break;
            case Command.Join: SetJoin(true); break;
            case Command.Ip:
                if (joining) field = 0;
                else addressIndex = (addressIndex + 1) % addresses.Length;
                break;
            case Command.Code: field = 2; break;
            case Command.Port: field = 1; break;
            case Command.Connect: ConnectRoom(); break;
            case Command.Ready: room?.Confirm(); break;
            case Command.Speed: speed = speed == 4 ? 1 : speed * 2; break;
            default: StartGame((GameMode)command); break;
        }
        Invalidate();
    }

    // 先按窗口铺背景，再建立布局坐标，最后绘制菜单、棋盘和全局按钮。
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        buttons.Clear();
        int w = ClientSize.Width, h = ClientSize.Height;
        if (w <= 0 || h <= 0) return;
        float cover = Math.Max(w/1280f, h/720f);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(sunset, new RectangleF((w-1280*cover)/2,(h-720*cover)/2,1280*cover,720*cover));
        if (!menu) Fill(g,0,0,w,h,Color.FromArgb(153,17,10,40));
        SetLayout(g);
        g.PixelOffsetMode = PixelOffsetMode.Default;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        long now = clock.ElapsedMilliseconds;
        if (viewWidth == 1280) Petals(g,now);
        if (menu) DrawMenu(g,now);
        else if (InLobby) DrawLobby(g);
        else DrawGame(g,now);
        DrawAudio(g);
        SmallButton(g, Command.Full, viewWidth-84, 24, 48, FormBorderStyle == FormBorderStyle.None ? "缩" : "全");
        if (records.Warning is not null)
        {
            Panel(g,new Rectangle(viewWidth/2-278,viewHeight-52,556,41),Hex(0x391e43),Peach);
            Label(g,records.Warning,viewWidth/2,viewHeight-33,17,Peach);
        }
    }

    // 用经过的时间计算花瓣位置，画面刷新次数变化不会改变飘落速度。
    private static void Petals(Graphics g, long now)
    {
        for (int i=0; i<35; i++)
        {
            double t = now/1000.0;
            int y = (int)((i*193 + t*(9+i%13))%780)-30;
            int x = (int)(1320 - (i*107 + t*(20+i%12) + 14*Math.Sin(t+i))%1410);
            int w = 2+(int)(3*Math.Abs(Math.Cos(i+t)));
            Fill(g,x,y,w+2,3,Color.FromArgb(186,255,177,198));
            Fill(g,x+w,y-2,3,3,Color.FromArgb(180,255,224,211));
        }
    }

    // 绘制主标题和五种模式入口，按钮区域同时用于鼠标检测。
    private void DrawMenu(Graphics g, long now)
    {
        // 用分层字形与高光形成有厚度的标题，分辨率变化时边缘仍然清晰。
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var title = new GraphicsPath();
        using var family = new FontFamily("Microsoft YaHei UI");
        title.AddString("俄罗斯方块",family,(int)FontStyle.Bold,94,new Point(83,76),StringFormat.GenericTypographic);
        using var skew = new Matrix(1,0,-.09f,1,16,0);
        title.Transform(skew);
        using var outline = new Pen(Ink,10) { LineJoin=LineJoin.Round };
        using var edge = new Pen(Hex(0xff907c),4) { LineJoin=LineJoin.Round };
        using var fill = new LinearGradientBrush(new Rectangle(0,90,1,100),Hex(0xfffdf6),Hex(0xffda96),90f);
        var saved = g.Save();
        g.TranslateTransform(0,8);
        g.DrawPath(outline,title);
        g.DrawPath(edge,title);
        g.FillPath(edge.Brush,title);
        g.Restore(saved);
        g.DrawPath(outline,title);
        g.FillPath(fill,title);
        g.SmoothingMode = SmoothingMode.None;

        // 天际线上的三块透明浮空方块，缓慢上下浮动。
        if (viewWidth == 1280)
        {
            FloatPiece(g,Shape.T,748,149,24,now);
            FloatPiece(g,Shape.L,1018,258,21,now+1800);
            FloatPiece(g,Shape.O,699,353,17,now+3400);
        }
        for (int i=0; i<Titles.Length; i++)
        {
            bool selected = selection == i;
            // 保持按钮位置固定，避免悬停时边缘反复进出命中区。
            int x = 88, y=221+i*78;
            var rect = new Rectangle(x,y,413,67);
            Register(g,(Command)i,rect);
            Color accent = new[] { Peach, Aqua, Pink, Hex(0xc3a3ff), Hex(0x86d6ff) }[i];
            var face = selected ? accent : Hex(0x2d204e);
            var text = selected ? Ink : Cream;
            Panel(g,rect,face,selected ? Cream : Hex(0x705285),6);
            Fill(g,x+12,y+14,4,39,selected ? Color.FromArgb(75,Ink) : accent);
            ModeIcon(g,i,x+40,y+17,selected ? Ink : accent);
            Label(g,Titles[i],x+105,y+31,26,text,true,false);
            Label(g,(i+1).ToString(),x+339,y+32,18,selected ? Ink : Lilac,true,true,true);
            Arrow(g,x+378,y+27,selected ? Ink : Lilac);
        }

        Label(g,"↑ ↓ 选择模式    Enter 开始    F2 音效    F3 音乐    F11 全屏",88,645,17,Lilac,false,false);
        SmallButton(g,Command.Exit,36,24,84,"退出");
        Panel(g,new Rectangle(viewWidth-354,24,200,44),Hex(0x2b1d49),Hex(0x72527f));
        Label(g,"最高分",viewWidth-313,45,16,Peach,true);
        Label(g,$"0x{records.Scores.Manual:X}",viewWidth-221,45,21,Cream,true,true,true);
    }

    // 暂存绘图变换，为装饰方块单独平移和旋转，完成后恢复坐标系。
    private static void FloatPiece(Graphics g,Shape shape,int x,int y,int size,long time)
    {
        var save = g.Save();
        g.TranslateTransform(x,y+(float)Math.Sin(time/1100.0)*8);
        g.RotateTransform(shape == Shape.L ? 14 : -12);
        var piece = new Piece(shape,0,0);
        for(int i=0;i<4;i++)
        {
            var cell=piece.GetCell(i);
            Block(g,shape,cell.X*size,cell.Y*size,size);
        }
        g.Restore(save);
    }

    // 从字符像素图绘制模式图标，避免外部图片依赖。
    private static void ModeIcon(Graphics g,int mode,int x,int y,Color color)
    {
        // 手绘模式图标共用 12 × 10 像素的小网格。
        string[] pixels = mode switch
        {
            0 => ["....####....","...######...","...######...","...######...","....####....",
                  "............","..########..",".##########.",".##########.",".##########."],
            1 => ["#..........#","###......###",".###....###.","..###..###..","...######...",
                  "....####....","..######.#..",".###....###.","..##....##..","##........##"],
            2 => [".....##.....",".....##.....","..########..",".##########.","##........##",
                  "##..#..#..##","##........##",".##########.","...######...","...##..##..."],
            4 => ["...######...","...#....#...","...######...",".....##.....",".....##.....",
                  "..########..","..#......#..","#####..#####","#...#..#...#","#####..#####"],
            _ => ["............","....####....","..########..",".###....###.","###..##..###",
                  "###..##..###",".###....###.","..########..","....####....","............"]
        };
        for(int row=0;row<pixels.Length;row++)
            for(int col=0;col<pixels[row].Length;col++)
                if(pixels[row][col]=='#') Fill(g,x+col*3,y+row*3,3,3,color);
    }

    private static void Arrow(Graphics g,int x,int y,Color color)
    {
        for(int i=0;i<4;i++) Fill(g,x+i*3,y+i*2,3,14-i*4,color);
    }

    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    private static void Fill(Graphics g,int x,int y,int w,int h,Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush,x,y,w,h);
    }

    // 统一绘制切角、边框和阴影，菜单与对局面板保持一致样式。
    private static void Panel(Graphics g,Rectangle bounds,Color face,Color border,int shadow=3)
    {
        static Point[] Corners(Rectangle r)
        {
            const int cut=7;
            return [new(r.Left+cut,r.Top),new(r.Right-cut,r.Top),new(r.Right,r.Top+cut),
                new(r.Right,r.Bottom-cut),new(r.Right-cut,r.Bottom),new(r.Left+cut,r.Bottom),
                new(r.Left,r.Bottom-cut),new(r.Left,r.Top+cut)];
        }
        using var shade = new SolidBrush(Color.FromArgb(175,17,11,36));
        using var surface = new SolidBrush(face);
        using var pen = new Pen(border,2);
        var raised = bounds;
        raised.Offset(0,shadow);
        g.FillPolygon(shade,Corners(raised));
        var corners = Corners(bounds);
        g.FillPolygon(surface,corners);
        g.DrawPolygon(pen,corners);
    }

    // 集中设置字体及文字对齐方式，局部绘图资源在方法结束时释放。
    private static void Label(Graphics g,string text,int x,int y,float size,Color color,
                              bool bold=false,bool center=true,bool mono=false)
    {
        using var font = new Font(mono ? "Consolas" : "Microsoft YaHei UI",size,
            bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Alignment = center ? StringAlignment.Center : StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };
        g.DrawString(text,font,brush,x,y,format);
    }

    // 喇叭表示两路声音的总体状态，只有两路都关闭时才显示静音。
    private void DrawAudio(Graphics g)
    {
        int x = viewWidth - 144;
        var icon = new Rectangle(x,24,48,44);
        Register(g,Command.Audio,icon);
        bool hot = hover == Command.Audio || audioOpen;
        var color = hot ? Ink : Cream;
        Panel(g,icon,hot ? Peach : Hex(0x2b1d49),hot ? Cream : Lilac);
        Fill(g,x+10,42,6,9,color);
        for (int i=0;i<4;i++) Fill(g,x+15+2*i,41-i*2,2,11+i*4,color);
        using var pen = new Pen(color,2.5f);
        if (music.Enabled || sounds.Enabled)
        {
            g.DrawArc(pen,x+17,38,13,17,-55,110);
            g.DrawArc(pen,x+15,34,21,25,-52,104);
        }
        else
        {
            g.DrawLine(pen,x+28,42,x+36,50);
            g.DrawLine(pen,x+28,50,x+36,42);
        }
        if (!audioOpen) return;
        int left = viewWidth - 264;
        Panel(g,new Rectangle(left,78,228,120),Ink,Lilac);
        Row(Command.Sound,90,"音效","F2",sounds.Enabled);
        Row(Command.Music,142,"音乐","F3",music.Enabled);

        void Row(Command id,int y,string title,string key,bool enabled)
        {
            var area = new Rectangle(left+12,y,204,44);
            Register(g,id,area);
            bool over = hover == id;
            Panel(g,area,over ? Hex(0x50366e) : Hex(0x30224f),over ? Peach : Frame);
            Label(g,title,left+44,y+21,18,Cream,true);
            Label(g,key,left+92,y+21,15,Lilac,true);
            string state = id == Command.Music && !music.Available ? "不可用" : enabled ? "已开" : "已关";
            Label(g,state,left+174,y+21,17,enabled ? Aqua : Cream,true);
        }
    }

    // 绘制通用按钮，同时登记经过布局变换后的实际点击范围。
    private void SmallButton(Graphics g,Command id,int x,int y,int width,string text)
    {
        var bounds = new Rectangle(x,y,width,44);
        Register(g,id,bounds);
        bool hot = hover == id;
        Panel(g,bounds,hot ? Peach : Hex(0x2b1d49), hot ? Cream : Hex(0x856399));
        if (id != Command.Full)
        {
            Label(g,text,x+width/2,y+21,17,hot ? Ink : Cream,true);
            return;
        }
        var color = hot ? Ink : Cream;
        for (int i=0;i<4;i++)
        {
            int dx=i%2, dy=i/2;
            Fill(g,x+13+dx*14,y+11+dy*19,9,3,color);
            Fill(g,x+13+dx*20,y+11+dy*13,3,9,color);
        }
    }
}
