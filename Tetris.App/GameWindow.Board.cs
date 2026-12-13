using Tetris.Core;

namespace Tetris.App;

// 绘制棋盘、预览、成绩及结算，读取状态而不在绘制过程中修改游戏规则。

public sealed partial class GameWindow
{
    private const int CellSize = 30;
    private const int BoardTop = 126;
    private static readonly Color Slate = Hex(0x251b44);
    private static readonly Color Frame = Hex(0x6f598c);

    // 按宽屏、紧凑或竖屏布局安排棋盘与统计区，再叠加暂停或结算面板。
    private void DrawGame(Graphics g,long now)
    {
        bool wide = viewWidth == 1280;
        bool watch = match.Mode == GameMode.Spectate;
        if (wide)
        {
            Label(g,"俄罗斯方块",36,44,31,Cream,true,false);
            Fill(g,215,33,2,25,Frame);
        }
        Label(g,Titles[(int)match.Mode],wide ? 236 : 22,45,21,Peach,true,false);
        if (stacked)
        {
            // 竖屏时每块棋盘与自己的统计面板占一行。
            DrawPairRow(0,0,Aqua);
            DrawPairRow(1,566,Pink);
        }
        else if (compact)
        {
            DrawBoard(g,0,32,Aqua,now);
            DrawBoard(g,1,452,Pink,now);
            DrawStrip(g,0,24,Aqua);
            DrawStrip(g,1,444,Pink);
        }
        else if (match.Count == 2)
        {
            DrawBoard(g,0,236,Aqua,now);
            DrawBoard(g,1,684,Pink,now);
            DrawStats(g,0,32,180,Aqua);
            DrawStats(g,1,1068,180,Pink);
            Panel(g,new Rectangle(608,319,64,55),Ink,Peach);
            Label(g,"VS",640,344,32,Peach,true,true,true);
        }
        else DrawSolo(g,now);

        if (match.Count == 2 && !watch && records.Warning is null)
            Label(g, "一次消除 2 / 3 / 4 行，给对方增加 1 / 2 / 3 行垃圾",
                viewWidth/2, viewHeight-26,17,Cream,true);
        if (match.IsPaused || match.IsOver)
        {
            var save = g.Save();
            g.ResetTransform();
            Fill(g,0,0,ClientSize.Width,ClientSize.Height,Color.FromArgb(175,12,8,32));
            g.Restore(save);
            save = g.Save();
            g.TranslateTransform(viewWidth/2-640,viewHeight/2-360);
            DrawDialog(g);
            g.Restore(save);
            return;
        }
        SmallButton(g,Command.Menu,viewWidth-354,24,100,"菜单  M");
        SmallButton(g,Command.Pause,viewWidth-244,24,90,"暂停  P");
        if (watch)
        {
            SmallButton(g,Command.Speed,viewWidth/2-84,viewHeight-51,168,$"倍速  ×{speed}   Tab");
        }

        void DrawPairRow(int side, int offset, Color color)
        {
            var save = g.Save();
            g.TranslateTransform(0,offset);
            DrawBoard(g,side,28,color,now);
            DrawStats(g,side,410,210,color);
            g.Restore(save);
        }
    }

    // 中等宽度窗口把预览和比分移到棋盘下方，给左右棋盘留出宽度。
    private void DrawStrip(Graphics g, int side, int x, Color color)
    {
        var state = match[side];
        long best = records.Scores.Best(match.Mode, side);
        Panel(g,new Rectangle(x,665,376,120),Slate,Frame);
        Label(g,"下一块",x+60,687,17,Lilac,true);
        var piece = new Piece(state.Next,0,0);
        int cols = state.Next switch { Shape.I => 4, Shape.O => 2, _ => 3 };
        for (int i=0;i<4;i++)
        {
            var (col,row) = piece.GetCell(i);
            Block(g,state.Next,x+60-cols*11+col*22,state.Next==Shape.I ? 721 : 710+row*22,22);
        }
        Label(g,$"得分  0x{state.Score:X}",x+125,690,22,color,true,false);
        Label(g,$"最高  0x{best:X}",x+125,724,18,Peach,false,false);
        Label(g,$"等级 {state.Level}   消行 {state.Lines}   送出 {match.Sent(side)}",x+125,757,17,Cream,true,false);
    }

    // 根据模式决定玩家名称。
    private string SideName(int side) => match.Mode == GameMode.Spectate
        ? (side == 0 ? "AI 1 · 稳健" : "AI 2 · 进攻")
        : match.IsCpu(side) ? "电脑 AI" : side == 0 ? "玩家 1" : "玩家 2";

    // 依次绘制固定格、落点投影、活动块和反馈特效，不修改棋盘状态。
    private void DrawBoard(Graphics g,int side,int x,Color accent,long now)
    {
        var state = match[side];
        bool hit = now < hitUntil[side];
        var color = hit ? Hex(0xff506e) : accent;
        if (match.Count == 2) Label(g,SideName(side),x+180,96,22,color,true);
        Panel(g,new Rectangle(x-8,BoardTop-8,376,496),Hex(0x171330),color,7);
        for(int row=0;row<Board.Height;row++)
            for(int col=0;col<Board.Width;col++)
            {
                int left=x+col*CellSize, top=BoardTop+row*CellSize;
                Fill(g,left,top,CellSize-1,CellSize-1,Hex(0x221d3b));
                if (state.Board[col,row] is { } shape) Block(g,shape,left,top,CellSize);
            }

        if (!state.IsOver)
        {
            Piece landing = GameState.Landing(state.Board,state.Active);
            using var ghost = new Pen(Color.FromArgb(170,Pieces[(int)state.Active.Shape]),2);
            for(int i=0;i<4;i++)
            {
                var position = landing.GetCell(i);
                g.DrawRectangle(ghost,x+position.X*CellSize+3,BoardTop+position.Y*CellSize+3,23,23);
            }
            for(int i=0;i<4;i++)
            {
                var position = state.Active.GetCell(i);
                Block(g,state.Active.Shape,x+position.X*CellSize,BoardTop+position.Y*CellSize,CellSize);
            }
        }

        if (hit || flashUntil[side]>now)
        {
            long remaining = (hit ? hitUntil[side] : flashUntil[side])-now;
            int y=405-(int)((760-remaining)/17);
            string label = hit ? "垃圾行上升" : $"+0x{100*justCleared[side]:X}   消除 {justCleared[side]} 行";
            // 消行碎片沿两侧散开，给中央的方块和投影留出空间。
            double progress = 1 - Math.Clamp(remaining/760.0,0,1);
            for (int i=0; i<26; i++)
            {
                double angle = i*2.4;
                double distance = 30+progress*(30+i*2);
                int px = (int)(x+180+Math.Cos(angle)*distance*1.45);
                int py = (int)(y+20+Math.Sin(angle)*distance+progress*progress*32);
                Fill(g,px,py,4+i%4,4,Color.FromArgb((int)(220*(1-progress)),i%2==0 ? color : Cream));
            }
            Panel(g,new Rectangle(x+67,y,226,46),Ink,color);
            Label(g,label,x+180,y+22,20,color,true);
        }
        if (stacked) return;
        if (match.Count == 2)
        {
            string keys = match.Mode == GameMode.Spectate ? $"已落块 {state.PiecesLocked}   ·   送出 {match.Sent(side)} 行" : match.IsCpu(side) ? "AI 自动操作" : side == 0 && match.Mode == GameMode.Local
                ? "A D 移动   W 旋转   S 软降   空格 硬降"
                : "← → 移动   ↑ 旋转   ↓ 软降   Enter 硬降";
            Label(g,keys,x+180,646,17,Cream,true);
        }

    }

    // 展示下一块、十六进制成绩、等级、消行数和本级进度。
    private void DrawStats(Graphics g,int side,int x,int width,Color accent)
    {
        var game=match[side];
        int cx=x+width/2;
        Panel(g,new Rectangle(x,118,width,151),Slate,Frame);
        Label(g,"下一块",cx,146,17,Lilac,true);
        var preview = new Piece(game.Next,0,0);
        int cols = game.Next switch { Shape.I => 4, Shape.O => 2, _ => 3 };
        for(int i=0;i<4;i++)
        {
            var (col,row) = preview.GetCell(i);
            Block(g,game.Next,cx-cols*14+col*28,game.Next==Shape.I ? 191 : 177+row*28,28);
        }

        Panel(g,new Rectangle(x,287,width,327),Slate,Frame);
        Label(g,"得分",cx,315,17,Lilac,true);
        Label(g,$"0x{game.Score:X}",cx,352,game.Score>0xffffff ? 23 : 33,accent,true,true,true);
        long best = records.Scores.Best(match.Mode, side);
        Label(g,$"最高  0x{best:X}",cx,389,16,Peach);
        Fill(g,x+20,418,width-40,1,Frame);
        Row("等级",game.Level,450);
        Row("消行",game.Lines,493);
        Row(match.Count==2 ? "送出" : "落块",match.Count==2 ? match.Sent(side) : game.PiecesLocked,536);
        if (match.Count == 1)
            Label(g,$"再消 {10-game.Lines%10} 行升级",cx,581,15,Lilac);
        int span=(width-38)/10;
        for(int k=0;k<10;k++)
            Fill(g,cx-span*5+k*span,match.Count == 1 ? 555 : 575,span-3,9,k<game.Lines%10 ? accent : Frame);

        void Row(string title,int number,int y)
        {
            Label(g,title,x+24,y,17,Lilac,false,false);
            Label(g,number.ToString(),x+width-48,y,22,Cream,true,true,true);
        }
    }

    // 单人模式以棋盘和信息栏为一个整体居中。只变换游戏区，工具栏和弹窗保持原尺寸。
    private void DrawSolo(Graphics g, long now)
    {
        const int boardWidth = Board.Width * CellSize + 16;
        bool wide = viewWidth == 1280;
        int gap = wide ? 28 : 16;
        int statsWidth = wide ? 240 : 208;
        int width = boardWidth + gap + statsWidth;
        float scale = wide ? (records.Warning == null ? 1.15f : 1.13f) : 1f;
        float top = wide ? 96 : 128;
        var saved = g.Save();
        g.TranslateTransform((viewWidth - width * scale) / 2, top);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(0, -(BoardTop - 8));
        DrawBoard(g, 0, 8, Aqua, now);
        DrawStats(g, 0, boardWidth + gap, statsWidth, Aqua);
        g.Restore(saved);
    }

    // 在统一的虚拟坐标中绘制弹窗，横屏和竖屏共用按钮命中区域。
    private void DrawDialog(Graphics g)
    {
        buttons.Clear();
        if (match.IsPaused)
        {
            if (showingGuide) DrawInstructions(g);
            else DrawPauseMenu(g);
            return;
        }

        Panel(g,new Rectangle(373,180,534,358),Slate,Peach,9);
        string title = match.Winner is int winner ? SideName(winner)+" 获胜" : "游戏结束";
        Label(g,title,640,251,41,Cream,true);
        for(int i=0;i<match.Count;i++)
        {
            var board=match[i];
            Label(g,$"{SideName(i)}     0x{board.Score:X}     消行 {board.Lines}     等级 {board.Level}",
                640,326+i*40,21,i==0 ? Aqua : Pink,true);
        }
        SmallButton(g,Command.Again,423,418,211,"再来一局   R");
        SmallButton(g,Command.Home,646,418,211,"返回主界面   M");
        Label(g,"按 Esc 返回主界面",640,499,16,Lilac);
    }

    private void DrawPauseMenu(Graphics g)
    {
        Panel(g,new Rectangle(419,121,442,478),Slate,Peach,8);
        Label(g,"游戏菜单",640,170,34,Cream,true);
        Label(g,Titles[(int)match.Mode]+"   ·   已暂停",640,214,17,Lilac,true);
        Item(Command.Pause,244,"继续游戏",Aqua);
        Item(Command.Guide,314,"游戏说明",Lilac);
        Item(Command.Home,384,"返回主界面",Peach);
        Item(Command.Exit,454,"退出游戏",Pink);
        Label(g,"Esc  继续游戏      R  重新开局",640,554,16,Lilac);

        void Item(Command id,int y,string text,Color accent)
        {
            var rect = new Rectangle(465,y,350,54);
            Register(g,id,rect);
            bool active = hover == id || (hover == null && id == Command.Pause);
            Panel(g,rect,active ? accent : Hex(0x30224f),active ? Cream : accent,4);
            Label(g,text,640,y+26,21,active ? Ink : accent,true);
        }
    }

    // 说明与当前模式共用暂停状态，返回菜单时不推进重力和 AI。
    private void DrawInstructions(Graphics g)
    {
        Panel(g,new Rectangle(354,110,572,500),Slate,Peach,8);
        Label(g,"游戏说明",640,156,32,Cream,true);
        Label(g,Titles[(int)match.Mode],640,202,19,Aqua,true);
        string[] controls = match.Mode switch
        {
            GameMode.Local => ["玩家 1    A / D 移动，W 旋转，S 软降，空格硬降",
                               "玩家 2    ← → 移动，↑ 旋转，↓ 软降，Enter 硬降"],
            GameMode.Spectate => ["两名 AI 自动对战，观战时无需操作方块。", "按 Tab 切换 1 倍、2 倍和 4 倍速。"],
            _ => ["← → 或 A / D 移动，↑ 或 W 顺时针旋转", "↓ 或 S 软降，空格或 Enter 直接落到底部"]
        };
        Label(g,controls[0],640,246,18,Cream);
        Label(g,controls[1],640,282,18,Cream);
        Fill(g,400,315,480,2,Frame);
        Label(g,"填满一行即可消除，每行 100 分，分数以十六进制显示。",640,352,17,Cream);
        Label(g,"每消除 10 行升一级，新方块无法放入时游戏结束。",640,388,17,Cream);
        Label(g,match.Count == 2 ? "一次消除 2 / 3 / 4 行，给对方增加 1 / 2 / 3 行垃圾。"
                                  : "空心方块标出落点，利用下一块预览提前规划。",640,424,17,Peach);
        Label(g,"F2 音效      F3 音乐      F11 全屏",640,478,17,Lilac);
        SmallButton(g,Command.Back,518,525,244,"返回菜单    Esc");
    }

    // 以高光和暗边绘制单格，灰色垃圾格增加中心标记以区别普通方块。
    private static void Block(Graphics g,Shape shape,int x,int y,int size)
    {
        Color color = Pieces[(int)shape];
        Fill(g,x+1,y+1,size-2,size-2,color);
        Fill(g,x+1,y+1,size-2,4,Color.FromArgb(102,Color.White));
        Fill(g,x+1,y+5,3,size-9,Color.FromArgb(50,Color.White));
        Fill(g,x+size-5,y+5,4,size-6,Color.FromArgb(48,Ink));
        Fill(g,x+1,y+size-5,size-2,4,Color.FromArgb(88,Ink));
        if (shape==Shape.Garbage)
            Fill(g,x+size/2-3,y+size/2-3,6,6,Ink);
        else
            Fill(g,x+5,y+5,size/4,2,Color.FromArgb(128,Color.White));
    }
}
