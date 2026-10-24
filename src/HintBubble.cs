using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KDDDWJ
{
    internal enum ArrowSide
    {
        Left,
        Right,
        Top,
        Bottom
    }

    /// <summary>
    /// 悬浮提示气泡：无边框、置顶、可点穿（不挡鼠标），用 Opacity 做渐显/渐隐。
    /// </summary>
    internal sealed class HintBubble : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TRANSPARENT = 0x00000020;

        private const int ArrowWidth = 8;
        private const double MaxOpacity = 0.97;

        private readonly string _text;
        private readonly ArrowSide _arrowSide;
        private readonly Timer _timer = new Timer();
        private bool _fadingIn;

        public HintBubble(string text, ArrowSide arrowSide)
        {
            _text = text;
            _arrowSide = arrowSide;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;

            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(240, 249, 255);
            Font = new Font("Microsoft YaHei UI", 9.5F);
            Opacity = 0;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);

            int textWidth = TextRenderer.MeasureText(text, Font).Width;
            if (arrowSide == ArrowSide.Top || arrowSide == ArrowSide.Bottom)
            {
                // 箭头在上下时，气泡高度多出箭头那一段
                Size = new Size(textWidth + 22, 30 + ArrowWidth);
            }
            else
            {
                Size = new Size(textWidth + 22 + ArrowWidth, 30);
            }

            _timer.Interval = 15;
            _timer.Tick += delegate { Tick(); };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public void FadeIn()
        {
            if (!Visible)
            {
                Opacity = 0;
                Show();
            }
            _fadingIn = true;
            _timer.Start();
        }

        public void FadeOut()
        {
            if (!Visible) return;
            _fadingIn = false;
            _timer.Start();
        }

        private void Tick()
        {
            if (_fadingIn)
            {
                double next = Opacity + 0.12;
                if (next >= MaxOpacity)
                {
                    Opacity = MaxOpacity;
                    _timer.Stop();
                }
                else
                {
                    Opacity = next;
                }
                return;
            }

            double fade = Opacity - 0.15;
            if (fade <= 0)
            {
                Opacity = 0;
                _timer.Stop();
                Hide();
            }
            else
            {
                Opacity = fade;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int bodyLeft = _arrowSide == ArrowSide.Left ? ArrowWidth : 0;
            int bodyTop = _arrowSide == ArrowSide.Top ? ArrowWidth : 0;
            int bodyRight = Width - (_arrowSide == ArrowSide.Right ? ArrowWidth : 0);
            int bodyBottom = Height - (_arrowSide == ArrowSide.Bottom ? ArrowWidth : 0);
            Rectangle body = new Rectangle(bodyLeft, bodyTop, bodyRight - bodyLeft - 1, bodyBottom - bodyTop - 1);

            using (SolidBrush brush = new SolidBrush(BackColor))
            {
                g.FillRectangle(brush, body);
            }
            using (Pen pen = new Pen(Color.FromArgb(147, 197, 253)))
            {
                g.DrawRectangle(pen, body);
            }

            int mid = Height / 2;
            Point[] arrow;
            if (_arrowSide == ArrowSide.Top)
            {
                int centerX = Width / 2;
                arrow = new[] { new Point(centerX - 6, bodyTop + 1), new Point(centerX + 6, bodyTop + 1), new Point(centerX, 1) };
            }
            else if (_arrowSide == ArrowSide.Bottom)
            {
                int centerX = Width / 2;
                int edge = bodyBottom - 1;
                arrow = new[] { new Point(centerX - 6, edge), new Point(centerX + 6, edge), new Point(centerX, Height - 1) };
            }
            else if (_arrowSide == ArrowSide.Left)
            {
                arrow = new[] { new Point(bodyLeft - 1, mid - 6), new Point(bodyLeft - 1, mid + 6), new Point(1, mid) };
            }
            else
            {
                arrow = new[] { new Point(bodyRight + 1, mid - 6), new Point(bodyRight + 1, mid + 6), new Point(Width - 1, mid) };
            }

            using (SolidBrush brush = new SolidBrush(Color.FromArgb(147, 197, 253)))
            {
                g.FillPolygon(brush, arrow);
            }

            Rectangle textRect = new Rectangle(bodyLeft + 8, bodyTop, body.Width - 10, body.Height);
            TextRenderer.DrawText(
                g,
                _text,
                Font,
                textRect,
                Color.FromArgb(30, 58, 138),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
