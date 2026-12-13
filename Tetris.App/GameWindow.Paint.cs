using System.Drawing.Drawing2D;
using Tetris.Core;

namespace Tetris.App;

// 主窗口绘制与鼠标命令。布局、按钮检测和菜单共用同一套坐标变换。

public sealed partial class GameWindow
{
    private enum Command { Solo, Local, Cpu, Watch, Sound, Full, Menu, Home, Guide, Back, Pause, Again, Speed, Exit, Music, Audio }

    private static readonly Color Cream = Hex(0xfff6df);
    private static readonly Color Peach = Hex(0xffbc80);
    private static readonly Color Muted = Hex(0xbfc6d2);
    private static readonly Color Aqua = Hex(0x7ae2d1);
    private static readonly Color Pink = Hex(0xff9fb1);
    private static readonly Color Ink = Hex(0x141821);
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
        bool duel = !menu && match.Count == 2;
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
        int next = menu && hit is >= Command.Solo and <= Command.Watch ? (int)hit : -1;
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

    // 集中分派菜单及游戏命令，使键盘和鼠标共用相同行为。
    private void Run(Command command)
    {
        if (command is Command.Audio or Command.Music or Command.Full or Command.Speed)
            sounds.Play(Cue.Confirm);
        switch (command)
        {
            case Command.Audio: audioOpen = !audioOpen; selection = -1; break;
            case Command.Sound: sounds.Toggle(); break;
            case Command.Music: music.Toggle(); break;
            case Command.Full: FullScreen(); break;
            case Command.Exit: Close(); break;
            case Command.Home: ReturnToMenu(); break;
            case Command.Guide:
            case Command.Back:
                if (!match.IsPaused || menu) break;
                showingGuide = command == Command.Guide;
                buttons.Clear();
                hover = null;
                Cursor = Cursors.Default;
                sounds.Play(Cue.Confirm);
                break;
            case Command.Menu:
            case Command.Pause: Pause(); break;
            case Command.Again: Restart(); break;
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

    // 绘制主标题和四种模式入口，按钮区域同时用于鼠标检测。
    private void DrawMenu(Graphics g, long now)
    {
        // 标题与模式列表共用左边线，描边保证文字在明亮的天空上仍清晰。
        int x = viewWidth == 1280 ? 88 : 80;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var title = new GraphicsPath();
        using var family = new FontFamily("Microsoft YaHei UI");
        title.AddString("俄罗斯方块",family,(int)FontStyle.Bold,94,new Point(x,88),StringFormat.GenericTypographic);
        using var outline = new Pen(Ink,6) { LineJoin=LineJoin.Round };
        using var fill = new SolidBrush(Cream);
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
            int y = 224+i*96;
            var rect = new Rectangle(x,y,480,80);
            Register(g,(Command)i,rect);
            Color text = selected ? Ink : Cream;
            Color detail = selected ? Ink : Muted;
            Panel(g,rect,selected ? Peach : Slate,selected ? Peach : Frame);
            ModeIcon(g,i,x+24,y+24,text);
            Label(g,Titles[i],x+80,y+26,23,text,true,false);
            string description = i switch
            {
                0 => "消行升级，挑战个人纪录",
                1 => "两人共用键盘，同屏对战",
                2 => "与电脑一对一较量",
                _ => "观看两台电脑对战，可调倍速"
            };
            Label(g,description,x+80,y+55,16,detail,false,false);
            var key = new Rectangle(x+416,y+24,32,32);
            Panel(g,key,selected ? Peach : Ink,selected ? Ink : Frame,0);
            Label(g,(i+1).ToString(),x+432,y+40,18,text,true,true,true);
        }

        if (records.Warning is null)
            Label(g,"↑ ↓  选择模式       Enter  开始       1 – 4  快速开始",x+240,632,17,Cream,true);
        SmallButton(g,Command.Exit,36,24,84,"退出");
        Panel(g,new Rectangle(viewWidth-354,24,200,44),Hex(0x292e39),Hex(0x515967));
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
        // 在统一的 32 像素坐标系中绘制，避免依赖额外的图标字体。
        var saved = g.Save();
        g.TranslateTransform(x,y);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color,2) { LineJoin=LineJoin.Round, StartCap=LineCap.Round, EndCap=LineCap.Round };
        switch(mode)
        {
            case 0:
                g.DrawEllipse(pen,10,2,12,12);
                g.DrawArc(pen,4,18,24,22,180,180);
                break;
            case 1:
                g.DrawEllipse(pen,5,5,10,10);
                g.DrawArc(pen,1,19,18,16,180,180);
                g.DrawEllipse(pen,19,5,9,9);
                g.DrawArc(pen,14,18,17,17,260,100);
                break;
            case 2:
                g.DrawRectangle(pen,4,8,24,20);
                g.DrawLine(pen,16,2,16,8);
                g.DrawLine(pen,1,15,1,21);
                g.DrawLine(pen,31,15,31,21);
                g.DrawLine(pen,11,16,11,20);
                g.DrawLine(pen,21,16,21,20);
                break;
            default:
                g.DrawBezier(pen,1,16,9,2,23,2,31,16);
                g.DrawBezier(pen,1,16,9,30,23,30,31,16);
                g.DrawEllipse(pen,11,11,10,10);
                break;
        }
        g.Restore(saved);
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
        using var shade = new SolidBrush(Color.FromArgb(72,10,12,18));
        using var surface = new SolidBrush(face);
        using var pen = new Pen(border,1);
        var raised = bounds;
        raised.Offset(0,shadow);
        g.FillPolygon(shade,Corners(raised));
        var corners = Corners(bounds);
        g.FillPolygon(surface,corners);
        g.DrawPolygon(pen,corners);
    }

    // 集中设置字体及文字对齐方式，局部绘图资源在方法结束时释放。
    private static void Label(Graphics g,string text,int x,int y,float size,Color color,
                              bool bold=false,bool center=true,bool mono=false,bool right=false)
    {
        using var font = new Font(mono ? "Consolas" : "Microsoft YaHei UI",size,
            bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Alignment = right ? StringAlignment.Far : center ? StringAlignment.Center : StringAlignment.Near,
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
        Panel(g,icon,hot ? Peach : Hex(0x292e39),hot ? Cream : Muted);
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
        Panel(g,new Rectangle(left,78,228,120),Ink,Muted);
        Row(Command.Sound,90,"音效","F2",sounds.Enabled);
        Row(Command.Music,142,"音乐","F3",music.Enabled);

        void Row(Command id,int y,string title,string key,bool enabled)
        {
            var area = new Rectangle(left+12,y,204,44);
            Register(g,id,area);
            bool over = hover == id;
            Panel(g,area,over ? Hex(0x404858) : Hex(0x292e39),over ? Peach : Frame);
            Label(g,title,left+44,y+21,18,Cream,true);
            Label(g,key,left+92,y+21,15,Muted,true);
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
        Panel(g,bounds,hot ? Peach : Hex(0x292e39), hot ? Cream : Hex(0x515967));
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
