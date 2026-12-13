using System.Drawing.Drawing2D;

namespace Tetris.App;

// 生成静态像素场景。画面资源由代码绘制，动态花瓣和浮块由窗口另行叠加。

// 以半分辨率逐层画出海湾。静态景物只生成一次，窗口缩放时使用最近邻采样。
internal static class Sunset
{
    /// <summary>使用固定随机种子生成静态海湾背景。调用方持有返回的位图并负责释放，动态元素由窗口逐帧叠加。</summary>
    public static Bitmap Paint()
    {
        var scene = new Bitmap(640, 360);
        using var g = Graphics.FromImage(scene);
        var random = new Random(127);
        Color C(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
        void Box(int x, int y, int w, int h, int rgb)
        {
            using var brush = new SolidBrush(C(rgb));
            g.FillRectangle(brush, x, y, w, h);
        }
        void Band(int from, int to, int a, int b)
        {
            using var brush = new LinearGradientBrush(new Rectangle(0, from, 640, to-from), C(a), C(b), 90f);
            g.FillRectangle(brush, 0, from, 640, to-from);
        }
        Band(0, 68, 0x241849, 0x684493);
        Band(68, 140, 0x684493, 0xe5759e);
        Band(140, 210, 0xe5759e, 0xffb57e);
        for (int i = 0; i < 235; i++)
        {
            int x = random.Next(640), y = random.Next(125);
            Box(x, y, 1, 1, i % 3 == 0 ? 0xffc1cf : 0xb495e1);
            if (i % 19 == 0)
            {
                Box(x-2,y,5,1,0xffdcd8);
                Box(x,y-2,1,5,0xfff4c2);
            }
        }

        // 日晕、圆盘与横向云带。
        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(310, 8, 296, 296);
            using var brush = new PathGradientBrush(glow)
            {
                CenterColor = Color.FromArgb(224, 255, 184, 102),
                SurroundColors = [Color.Transparent]
            };
            g.FillPath(brush, glow);
        }
        for (int dy = -62; dy <= 62; dy++)
        {
            int span = (int)Math.Sqrt(62*62 - dy*dy);
            int color = dy < -10 ? 0xfff6cf : dy < 22 ? 0xffe8ab : 0xffcc89;
            if (dy is 28 or 37 or 38 or 47 or 48 or 49) continue;
            Box(458-span, 146+dy, span*2, 1, color);
        }
        void Cloud(int x, int y, int width, int body, int light)
        {
            for (int i = 0; i < 18; i++)
            {
                int offset = random.Next(width);
                int h = random.Next(1, 5) + (int)(Math.Sin(offset * Math.PI / width)*6);
                Box(x+offset, y-h, random.Next(8, 36), h, body);
            }
            Box(x-10, y, width+32, 1, light);
            Box(x+25, y+3, width/2, 1, light);
        }
        Cloud(234, 83, 104, 0x895099, 0xe88bab);
        Cloud(330, 122, 64, 0xd76c99, 0xffb58a);
        Cloud(504, 109, 113, 0xb75e97, 0xffac9e);
        Cloud(545, 139, 65, 0xe47b94, 0xffc180);
        Cloud(254, 155, 122, 0xeb8393, 0xffcb9d);
        for (int i = 0; i < 40; i++)
            Box(random.Next(270, 640), random.Next(142, 195), random.Next(3, 40), 1, 0xffac88);

        for (int layer = 0; layer < 3; layer++)
        {
            int tint = new[] { 0xc56791, 0x95528b, 0x673e78 }[layer];
            for (int x = 0; x < 640; x++)
            {
                double ridge = 13*Math.Sin(x*.031+layer) + 6*Math.Sin(x*.074+layer*4) + 3*Math.Sin(.18*x+layer);
                int y = 171 + layer*14 + (int)(ridge + 22*Math.Exp(-Math.Pow((x-462)/47.0, 2)));
                Box(x,y,1,Math.Max(1,211-y),tint);
            }
        }

        // 港口天际线与窗灯。
        for (int x = 0; x < 640;)
        {
            int w = random.Next(4, 16);
            int h = random.Next(5, 19) + (int)(Math.Min(1,Math.Abs(x-455)/110.0)*random.Next(4,38));
            int y = 212 - h;
            int wall = random.Next(2)==0 ? 0x493265 : 0x553974;
            Box(x, y, w, h, wall);
            Box(x+2, y-3, w/2, 3, wall);
            if (x%3==0) Box(x+2, y-10, 1, 10, wall);
            for (int wy=y+3; wy<210; wy+=4)
                for (int wx=x+1; wx<x+w-2; wx+=3)
                    if (random.Next(4)==0) Box(wx,wy,2,1,random.Next(2)==0 ? 0xffb277 : 0xee779d);
            x += w+random.Next(3);
        }
        // 远处的观景塔。
        for (int i = 0; i < 51; i++)
        {
            int w = 1 + i*i/320;
            Box(554-w, 143+i, 2*w, 1, 0x43295b);
            if (w>3) Box(555-w,143+i,2*w-3,1,0x9c5184);
        }
        Box(553,117,2,32,0x43295b);
        Box(550,139,9,5,0x43295b);
        Box(546,149,17,6,0x43295b);
        Box(548,150,13,1,0xffb489);
        Box(553,117,2,2,0xffedad);

        Band(211, 284, 0xbf679b, 0x4a3679);
        Band(284, 360, 0x4a3679, 0x1d183f);
        for (int i=0; i<1550; i++)
        {
            int y=random.Next(212,323), x=random.Next(640);
            bool sun = Math.Abs(x-458)<random.Next(5,50) && y<278;
            Box(x,y,random.Next(2,17),1,sun ? (i%2==0 ? 0xffc290 : 0xff8d87) : (i%2==0 ? 0x995a99 : 0x764786));
        }
        for (int i=0; i<122; i++)
        {
            int y=random.Next(211,266);
            Box(456+random.Next(-23,23),y,random.Next(3,20),1, y<242 ? 0xffce93 : 0xf7929b);
        }
        // 前景围栏、台阶和沿海灯火。
        for (int x = 0; x < 640; x += 39)
            Box(x,273,3,45,0x251c48);
        Box(0,272,640,3,0x251c48);
        Box(0,272,640,1,0xec789d);
        Box(0,289,640,2,0x251c48);
        Box(0,310,640,50,0x181433);
        Box(0,310,640,3,0x9e5386);
        Box(0,314,640,3,0x412758);
        for (int i=0; i<80; i++)
            Box(random.Next(640),random.Next(317,356),random.Next(4,26),1,0x2b1c48);

        // 海边的猫和围巾用原始像素阵列绘制。
        string[] cat =
        [
            "..p........p..", "..pp......pp..", "..prpppppprp..",
            "..pbbbbbbbbp..", ".pbbbbbbbbbbp.", ".pbbbybbbybbp.",
            ".pbbbbyyybbbp.", "..pbbbbbbbbp..", "...rrrrrrrr...",
            "...yrrrrrry...", "...pbbbbbbp...", "..pbbbbbbbbp..",
            "..pbbbbbbbbp..", ".pbbbbbbbbbbp.", ".pbbbbbbbbbbp.",
            ".pppppppppppp."
        ];
        for(int y=0; y<cat.Length; y++)
            for(int x=0; x<cat[y].Length; x++)
                if(cat[y][x]!='.')
                    Box(492+x*3,262+y*3,3,3,cat[y][x] switch
                    {
                        'p'=>0x160f32,'r'=>0xff626f,'y'=>0xffdb97,_=>0x32204d
                    });
        Box(525,287,13,5,0xf64972);
        Box(537,284,10,5,0xff7878);
        Box(547,286,4,4,0xf64972);
        Box(528,305,16,5,0x160f32);
        Box(541,300,8,7,0x160f32);
        Box(545,295,6,7,0x160f32);

        // 两侧樱树。将每簇花按深、中、亮三层叠放。
        void Branch(int x, int y, int dx, int dy, int width)
        {
            using var pen = new Pen(C(0x211538),width);
            g.DrawLine(pen,x,y,x+dx,y+dy);
        }
        Branch(647,210,-26,-138,24);
        Branch(627,99,-65,-52,14);
        Branch(564,48,-70,-23,7);
        Branch(601,77,-64,1,6);
        Branch(626,129,23,-48,12);
        for(int i=0; i<195; i++)
        {
            int x=random.Next(445,671), y=random.Next(-13,105);
            if(y>(x-445)*.40+random.Next(-17,18) && y>18) continue;
            int w=random.Next(7,25),h=random.Next(4,14);
            Box(x,y,w,h,0x391947);
            Box(x+2,y-3,w-3,h,0x77295f);
            Box(x+3,y-4,w/2,4,0xc04178);
            if(i%3==0) Box(x+5,y-4,5,2,0xff8a9b);
        }
        for(int i=0; i<240; i++)
        {
            int x=random.Next(534,675), y=random.Next(236,368);
            if (y<353-(x-534)*.93+random.Next(-9,9)) continue;
            Box(x,y,random.Next(5,18),12,0x321746);
            Box(x,y,random.Next(3,12),4,0x752657);
            Box(x+2,y-1,random.Next(1,6),2,0xdd5083);
        }
        // 菜单底色向海面渐隐，保留天空的颜色与纵深。
        using var veil = new LinearGradientBrush(new Rectangle(0,0,387,360),
            Color.FromArgb(234,22,15,52), Color.FromArgb(0,34,21,60),0f);
        veil.Blend = new Blend { Positions = [0,.55f,1], Factors = [0,.18f,1] };
        g.FillRectangle(veil,0,0,386,360);
        return scene;
    }
}
