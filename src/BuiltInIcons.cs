using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace KDDDWJ
{
    internal sealed class BuiltInIcon
    {
        public string Key;
        public string Text;
        public Color Color;
        public int Symbol;
    }

    /// <summary>
    /// 常用图标：不依赖外部图片，直接用 GDI+ 画一个文件夹加符号，
    /// 再交给 IcoWriter 生成多尺寸 .ico。这样单 exe 里不用塞图标资源。
    /// </summary>
    internal static class BuiltInIcons
    {
        public static readonly BuiltInIcon[] All = new BuiltInIcon[]
        {
            new BuiltInIcon { Key = "folder", Text = "普通文件夹", Color = Color.FromArgb(255, 196, 69), Symbol = 0 },
            new BuiltInIcon { Key = "download", Text = "下载", Color = Color.FromArgb(66, 133, 244), Symbol = 1 },
            new BuiltInIcon { Key = "photo", Text = "照片", Color = Color.FromArgb(0, 150, 136), Symbol = 2 },
            new BuiltInIcon { Key = "code", Text = "代码", Color = Color.FromArgb(55, 71, 90), Symbol = 3 },
            new BuiltInIcon { Key = "music", Text = "音乐", Color = Color.FromArgb(156, 39, 176), Symbol = 4 },
            new BuiltInIcon { Key = "video", Text = "视频", Color = Color.FromArgb(229, 57, 53), Symbol = 5 },
            new BuiltInIcon { Key = "backup", Text = "备份", Color = Color.FromArgb(96, 125, 139), Symbol = 6 },
            new BuiltInIcon { Key = "doc", Text = "文档", Color = Color.FromArgb(251, 140, 0), Symbol = 7 },
            new BuiltInIcon { Key = "star", Text = "收藏", Color = Color.FromArgb(255, 179, 0), Symbol = 8 },
            new BuiltInIcon { Key = "cloud", Text = "网盘", Color = Color.FromArgb(3, 169, 244), Symbol = 9 },
            new BuiltInIcon { Key = "game", Text = "游戏", Color = Color.FromArgb(121, 85, 72), Symbol = 10 },
            new BuiltInIcon { Key = "lock", Text = "私人", Color = Color.FromArgb(84, 110, 122), Symbol = 11 }
        };

        public static BuiltInIcon Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (BuiltInIcon icon in All)
            {
                if (string.Equals(icon.Key, key, StringComparison.OrdinalIgnoreCase)) return icon;
            }
            return null;
        }

        public static Bitmap Render(BuiltInIcon icon, int size)
        {
            if (icon == null) return null;
            if (size < 8) size = 8;
            if (size > 256) size = 256;

            Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float scale = size / 256f;
                graphics.ScaleTransform(scale, scale);

                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
                using (GraphicsPath shadowPath = FolderPath(3, 7))
                {
                    graphics.FillPath(shadow, shadowPath);
                }

                using (SolidBrush brush = new SolidBrush(icon.Color))
                using (GraphicsPath path = FolderPath(0, 0))
                {
                    graphics.FillPath(brush, path);
                }

                using (Pen pen = new Pen(Color.FromArgb(70, 0, 0, 0), 3f))
                using (GraphicsPath path = FolderPath(0, 0))
                {
                    graphics.DrawPath(pen, path);
                }

                DrawSymbol(graphics, icon.Symbol);
            }
            return bitmap;
        }

        private static GraphicsPath FolderPath(float dx, float dy)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddPolygon(new PointF[]
            {
                new PointF(42 + dx, 70 + dy),
                new PointF(92 + dx, 70 + dy),
                new PointF(104 + dx, 50 + dy),
                new PointF(42 + dx, 50 + dy)
            });
            AddRoundedRect(path, 40 + dx, 70 + dy, 176, 140, 18);
            return path;
        }

        private static void AddRoundedRect(GraphicsPath path, float x, float y, float width, float height, float radius)
        {
            float d = radius * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddLine(x + radius, y, x + width - radius, y);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddLine(x + width, y + radius, x + width, y + height - radius);
            path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
            path.AddLine(x + width - radius, y + height, x + radius, y + height);
            path.AddArc(x, y + height - d, d, d, 90, 90);
            path.AddLine(x, y + height - radius, x, y + radius);
            path.CloseFigure();
        }

        private static void DrawSymbol(Graphics graphics, int symbol)
        {
            if (symbol <= 0) return;

            using (Pen pen = new Pen(Color.White, 7f))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (symbol)
                {
                    case 1:
                    {
                        graphics.DrawLine(pen, 128, 108, 128, 158);
                        graphics.DrawLines(pen, new PointF[] { new PointF(104, 138), new PointF(128, 162), new PointF(152, 138) });
                        graphics.DrawLine(pen, 98, 178, 158, 178);
                        break;
                    }
                    case 2:
                    {
                        graphics.FillEllipse(brush, 100, 108, 26, 26);
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddPolygon(new PointF[]
                            {
                                new PointF(76, 182), new PointF(116, 130), new PointF(146, 172),
                                new PointF(162, 148), new PointF(188, 182)
                            });
                            graphics.FillPath(brush, path);
                        }
                        break;
                    }
                    case 3:
                    {
                        graphics.DrawLines(pen, new PointF[] { new PointF(98, 122), new PointF(72, 145), new PointF(98, 168) });
                        graphics.DrawLines(pen, new PointF[] { new PointF(158, 122), new PointF(184, 145), new PointF(158, 168) });
                        graphics.DrawLine(pen, 142, 112, 114, 180);
                        break;
                    }
                    case 4:
                    {
                        graphics.FillEllipse(brush, 92, 166, 30, 22);
                        graphics.FillEllipse(brush, 154, 154, 30, 22);
                        graphics.DrawLine(pen, 118, 176, 118, 114);
                        graphics.DrawLine(pen, 180, 164, 180, 102);
                        graphics.DrawLine(pen, 118, 114, 180, 102);
                        graphics.DrawLine(pen, 118, 128, 180, 116);
                        break;
                    }
                    case 5:
                    {
                        using (GraphicsPath circle = new GraphicsPath())
                        {
                            circle.AddEllipse(82, 100, 92, 92);
                            graphics.DrawPath(pen, circle);
                        }
                        using (GraphicsPath triangle = new GraphicsPath())
                        {
                            triangle.AddPolygon(new PointF[] { new PointF(114, 126), new PointF(160, 146), new PointF(114, 166) });
                            graphics.FillPath(brush, triangle);
                        }
                        break;
                    }
                    case 6:
                    {
                        using (GraphicsPath circle = new GraphicsPath())
                        {
                            circle.AddEllipse(88, 106, 80, 80);
                            graphics.DrawPath(pen, circle);
                        }
                        graphics.DrawLine(pen, 128, 146, 128, 118);
                        graphics.DrawLine(pen, 128, 146, 152, 160);
                        break;
                    }
                    case 7:
                    {
                        using (GraphicsPath page = new GraphicsPath())
                        {
                            AddRoundedRect(page, 92, 104, 72, 88, 8);
                            graphics.DrawPath(pen, page);
                        }
                        graphics.DrawLine(pen, 106, 126, 150, 126);
                        graphics.DrawLine(pen, 106, 144, 150, 144);
                        graphics.DrawLine(pen, 106, 162, 136, 162);
                        break;
                    }
                    case 8:
                    {
                        using (GraphicsPath star = new GraphicsPath())
                        {
                            star.AddPolygon(StarPoints(128, 142, 46, 20));
                            graphics.FillPath(brush, star);
                        }
                        break;
                    }
                    case 9:
                    {
                        graphics.FillEllipse(brush, 82, 138, 44, 44);
                        graphics.FillEllipse(brush, 120, 122, 54, 54);
                        graphics.FillEllipse(brush, 156, 142, 34, 34);
                        graphics.FillRectangle(brush, 92, 152, 92, 20);
                        break;
                    }
                    case 10:
                    {
                        using (GraphicsPath pad = new GraphicsPath())
                        {
                            AddRoundedRect(pad, 82, 116, 92, 56, 14);
                            graphics.DrawPath(pen, pad);
                        }
                        graphics.DrawLine(pen, 106, 132, 106, 156);
                        graphics.DrawLine(pen, 94, 144, 118, 144);
                        graphics.FillEllipse(brush, 142, 136, 10, 10);
                        graphics.FillEllipse(brush, 158, 152, 10, 10);
                        break;
                    }
                    case 11:
                    {
                        using (GraphicsPath body = new GraphicsPath())
                        {
                            AddRoundedRect(body, 98, 142, 60, 46, 8);
                            graphics.FillPath(brush, body);
                        }
                        using (GraphicsPath shackle = new GraphicsPath())
                        {
                            shackle.AddArc(106, 114, 44, 52, 180, 180);
                            graphics.DrawPath(pen, shackle);
                        }
                        using (SolidBrush dark = new SolidBrush(Color.FromArgb(84, 110, 122)))
                        {
                            graphics.FillEllipse(dark, 123, 154, 10, 10);
                        }
                        break;
                    }
                }
            }
        }

        private static PointF[] StarPoints(float centerX, float centerY, float outer, float inner)
        {
            PointF[] points = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double angle = -Math.PI / 2 + i * Math.PI / 5;
                float radius = (i % 2 == 0) ? outer : inner;
                points[i] = new PointF(
                    (float)(centerX + Math.Cos(angle) * radius),
                    (float)(centerY + Math.Sin(angle) * radius));
            }
            return points;
        }
    }
}
