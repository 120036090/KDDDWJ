using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace KDDDWJ
{
    internal sealed class MainForm : Form
    {
        private const string BackgroundResourceName = "KDDDWJ.Assets.background.jpg";
        private Image _background;
        private Image _backgroundScaled;

        private readonly TextBox _txtPath = new TextBox();
        private readonly Button _btnBrowse = new Button();
        private readonly PictureBox _picIcon = new PictureBox();
        private readonly Label _lblIcon = new Label();
        private readonly Button _btnPick = new Button();
        private readonly Button _btnBuiltIn = new Button();
        private readonly Button _btnClear = new Button();
        private readonly TextBox _txtName = new TextBox();
        private readonly Button _btnApply = new Button();
        private readonly Button _btnBatchApply = new Button();
        private readonly Button _btnRestoreAll = new Button();
        private readonly Button _btnRefresh = new Button();
        private readonly Button _btnRestoreName = new Button();
        private readonly Button _btnRestoreIcon = new Button();
        private readonly GroupBox _gbRestore = new GroupBox();
        private readonly Label _lblRestorePath = new Label();
        private readonly TextBox _txtRestorePath = new TextBox();
        private readonly Button _btnRestoreBrowse = new Button();
        private string _restoreFolder;
        private FolderImagePickerForm _imagePicker;
        private readonly Button _btnRestoreToggle = new Button();
        private bool _restoreExpanded;
        private readonly Label _lblList = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _btnRestoreSelected = new Button();
        private readonly Label _status = new Label();
        private readonly Label _lblVersion = new Label();
        private readonly Button _btnHelp = new Button();
        private readonly Button _btnMenu = new Button();
        private readonly ContextMenuStrip _settingsMenu = new ContextMenuStrip();
        private readonly ToolStripMenuItem _menuOpenData = new ToolStripMenuItem("打开数据目录");
        private readonly Label _lblTitle = new Label();
        private readonly Label _lblSubtitle = new Label();
        private HintBubble[] _hints;
        private readonly Timer _hintTimer = new Timer();
        private bool _helpVisible;

        private string _folder;
        private string _iconSourceFile;
        private int _iconSourceIndex = -1;
        private string _storedIconPath;
        private string _iconResource;
        private bool _iconCleared;
        private string _builtInIconKey;

        public MainForm(string initialFolder)
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Text = "看得懂的文件 v" + Program.VersionText;
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(760, 478);
            MinimumSize = new Size(776, 518);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            DoubleBuffered = true;
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildUi();
            WireEvents();
            LoadBackground();

            SetCue(_txtPath, "选择或拖入文件夹");
            SetCue(_txtName, "显示名称（留空则只改图标）");
            SetStatus("拖入文件夹，或点击「浏览…」");

            RefreshList();
            ActiveControl = _txtName;

            if (!string.IsNullOrEmpty(initialFolder) && Directory.Exists(initialFolder))
            {
                SetFolder(initialFolder);
            }
        }

        /// <summary>供自检核对界面右下角显示的版本号。</summary>
        internal string DisplayedVersionText
        {
            get { return _lblVersion.Text; }
        }

        /// <summary>把嵌入 exe 的背景图铺到窗口上（图片随 exe 走，不需要额外文件）。</summary>
        private void LoadBackground()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(BackgroundResourceName))
                {
                    if (stream == null) return;
                    _background = Image.FromStream(stream);
                }

                BackgroundImageLayout = ImageLayout.Stretch;

                // 星空背景偏暗，文字统一用浅色才看得清
                _lblTitle.ForeColor = Color.White;
                _lblSubtitle.ForeColor = Color.FromArgb(203, 220, 245);
                _lblIcon.ForeColor = Color.FromArgb(214, 228, 248);
                _lblList.ForeColor = Color.FromArgb(240, 246, 255);
                UpdateBackgroundBitmap();
                ResizeEnd += delegate { UpdateBackgroundBitmap(); };

                // 让文字浮在背景上，而不是把背景挡住
                foreach (Control control in Controls)
                {
                    if (control is Label) control.BackColor = Color.Transparent;
                }
            }
            catch
            {
                // 没有背景图时保持纯白，不影响使用
            }
        }

        /// <summary>
        /// 按窗口尺寸预先缩好一张背景图再交给窗口绘制。
        /// 直接用 Stretch 每次重绘都要缩放 1600×900 的图片，窗口会发卡、闪烁。
        /// </summary>
        private void UpdateBackgroundBitmap()
        {
            if (_background == null) return;
            Size size = ClientSize;
            if (size.Width < 100 || size.Height < 100) return;

            Image old = _backgroundScaled;
            Bitmap scaled = new Bitmap(size.Width, size.Height);
            using (Graphics g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(_background, new Rectangle(0, 0, size.Width, size.Height));
            }

            _backgroundScaled = scaled;
            BackgroundImage = scaled;
            if (old != null)
            {
                try { old.Dispose(); }
                catch { }
            }
        }

        /// <summary>创建五条悬浮提示（首次点击时生成）。</summary>
        private void EnsureHints()
        {
            if (_hints != null) return;

            _hints = new[]
            {
                new HintBubble("选要改的文件夹（可拖拽）", ArrowSide.Right),
                new HintBubble("图片、程序、文件夹都能拖进来", ArrowSide.Right),
                new HintBubble("填想显示的中文名，留空就只改图标", ArrowSide.Right),
                new HintBubble("点这里生效", ArrowSide.Right),
                new HintBubble("图标没变就点它", ArrowSide.Top),
                new HintBubble("全部还原：恢复原样", ArrowSide.Top),
                new HintBubble("还原选中的那一个", ArrowSide.Right),
                new HintBubble("再点一次收起", ArrowSide.Right),
                new HintBubble("换个文件夹", ArrowSide.Bottom),
                new HintBubble("选图片 / 程序", ArrowSide.Top),
                new HintBubble("去掉图标", ArrowSide.Top)
            };

            foreach (HintBubble hint in _hints)
            {
                hint.Owner = this;
            }
        }

        private void HideRestoreHints()
        {
            if (_hints == null) return;
            _hints[5].FadeOut();
        }

        private void PositionHints()
        {
            if (_hints == null) return;

            PositionHintOnLeft(_hints[0], _txtPath);
            PositionHintOnLeft(_hints[1], _picIcon);
            PositionHintOnLeft(_hints[2], _txtName);
            PositionHintOnLeft(_hints[3], _btnApply);
            PositionHintBelow(_hints[4], _btnRefresh);
            PositionHintBelow(_hints[5], _btnRestoreAll);
            PositionHintOnLeft(_hints[6], _btnRestoreSelected);
            PositionHintOnLeft(_hints[7], _btnHelp);
            PositionHintAbove(_hints[8], _btnBrowse);
            PositionHintBelow(_hints[9], _btnPick);
            PositionHintBelow(_hints[10], _btnClear);
        }

        private void PositionHintOnLeft(HintBubble hint, Control target)
        {
            Point point = target.PointToScreen(Point.Empty);
            Rectangle area = Screen.FromControl(this).WorkingArea;

            int x = point.X - hint.Width - 10;
            int y = point.Y + (target.Height - hint.Height) / 2;

            if (x < area.Left + 2) x = area.Left + 2;
            if (y < area.Top) y = area.Top;
            if (y + hint.Height > area.Bottom) y = area.Bottom - hint.Height;

            hint.Location = new Point(x, y);
        }

        private void PositionHintAbove(HintBubble hint, Control target)
        {
            Point point = target.PointToScreen(Point.Empty);
            Rectangle area = Screen.FromControl(this).WorkingArea;

            int x = point.X + (target.Width - hint.Width) / 2;
            int y = point.Y - hint.Height - 4;

            if (x < area.Left + 2) x = area.Left + 2;
            if (x + hint.Width > area.Right - 2) x = area.Right - 2 - hint.Width;
            if (y < area.Top) y = area.Top;

            hint.Location = new Point(x, y);
        }

        private void PositionHintBelow(HintBubble hint, Control target)
        {
            Point point = target.PointToScreen(Point.Empty);
            Rectangle area = Screen.FromControl(this).WorkingArea;

            int x = point.X + (target.Width - hint.Width) / 2;
            int y = point.Y + target.Height + 2;

            if (x < area.Left + 2) x = area.Left + 2;
            if (x + hint.Width > area.Right - 2) x = area.Right - 2 - hint.Width;
            if (y + hint.Height > area.Bottom) y = area.Bottom - hint.Height;

            hint.Location = new Point(x, y);
        }

        private void PositionHintOnRight(HintBubble hint, Control target)
        {
            Point point = target.PointToScreen(Point.Empty);
            Rectangle area = Screen.FromControl(this).WorkingArea;

            int x = point.X + target.Width + 10;
            int y = point.Y + (target.Height - hint.Height) / 2;

            if (x + hint.Width > area.Right - 2) x = area.Right - 2 - hint.Width;
            if (y < area.Top) y = area.Top;
            if (y + hint.Height > area.Bottom) y = area.Bottom - hint.Height;

            hint.Location = new Point(x, y);
        }

        /// <summary>点「不会用就点」：悬浮气泡渐显；再点一次渐隐收起。</summary>
        private void ToggleHelp()
        {
            _helpVisible = !_helpVisible;
            if (_helpVisible)
            {
                EnsureHints();
                PositionHints();
                foreach (HintBubble hint in _hints) hint.FadeIn();
                if (_restoreExpanded) _hints[6].FadeOut();
                else HideRestoreHints();

                _hintTimer.Start();

                _btnHelp.Text = "收起提示";
            }
            else
            {
                HideHints();
            }
        }

        private void HideHints()
        {
            if (_hints != null)
            {
                foreach (HintBubble hint in _hints) hint.FadeOut();

                _hintTimer.Stop();
            }
            _helpVisible = false;
            _btnHelp.Text = "不会用就点";
        }

        private void BuildUi()
        {
            SuspendLayout();

            _lblTitle.Text = "看得懂的文件 v" + Program.VersionText;
            _lblTitle.Font = new Font("Microsoft YaHei UI", 15.5F, FontStyle.Bold);
            _lblTitle.ForeColor = Color.FromArgb(23, 33, 45);
            _lblTitle.SetBounds(20, 10, 430, 32);
            Controls.Add(_lblTitle);

            _lblSubtitle.Text = "只改显示，不动文件";
            _lblSubtitle.ForeColor = Color.FromArgb(107, 114, 128);
            _lblSubtitle.SetBounds(20, 44, 430, 18);
            Controls.Add(_lblSubtitle);

            _btnMenu.SetBounds(458, 8, 80, 28);
            _btnMenu.Text = "设置";
            _btnMenu.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnMenu);

            _btnHelp.SetBounds(546, 8, 202, 28);
            _btnHelp.Text = "不会用就点";
            _btnHelp.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnHelp);



            _txtPath.SetBounds(20, 70, 620, 26);
            _txtPath.ReadOnly = true;
            _txtPath.BackColor = Color.White;
            _txtPath.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_txtPath);

            _btnBrowse.SetBounds(652, 70, 88, 26);
            _btnBrowse.Text = "浏览…";
            _btnBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnBrowse);

            _picIcon.SetBounds(20, 106, 52, 52);
            _picIcon.BackColor = Color.FromArgb(249, 250, 251);
            _picIcon.BorderStyle = BorderStyle.FixedSingle;
            _picIcon.SizeMode = PictureBoxSizeMode.Zoom;
            Controls.Add(_picIcon);

            _lblIcon.SetBounds(80, 108, 384, 46);
            _lblIcon.AutoEllipsis = true;
            _lblIcon.ForeColor = Color.FromArgb(107, 114, 128);
            _lblIcon.Text = "未设置图标 · 可把图片或程序拖到这里";
            Controls.Add(_lblIcon);

            _btnPick.SetBounds(472, 106, 84, 26);
            _btnPick.Text = "选择图标…";
            _btnPick.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnPick);

            _btnBuiltIn.SetBounds(564, 106, 84, 26);
            _btnBuiltIn.Text = "常用图标…";
            _btnBuiltIn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnBuiltIn);

            _btnClear.SetBounds(656, 106, 84, 26);
            _btnClear.Text = "清除";
            _btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnClear);

            _txtName.SetBounds(20, 166, 720, 26);
            _txtName.MaxLength = 100;
            _txtName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_txtName);

            _btnApply.SetBounds(20, 202, 110, 30);
            _btnApply.Text = "应用";
            _btnApply.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            Controls.Add(_btnApply);

            _btnRefresh.SetBounds(142, 202, 120, 30);
            _btnRefresh.Text = "刷新图标";
            Controls.Add(_btnRefresh);

            _btnBatchApply.SetBounds(274, 202, 110, 30);
            _btnBatchApply.Text = "批量应用…";
            Controls.Add(_btnBatchApply);

            // 还原单独放在一个框里，用自己的路径框，可以直接拖文件夹进来
            _gbRestore.SetBounds(20, 260, 720, 54);
            _gbRestore.Text = "还原（也可以把文件夹拖进来）";
            _gbRestore.ForeColor = Color.FromArgb(55, 65, 81);
            _gbRestore.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_gbRestore);


            _txtRestorePath.SetBounds(12, 20, 300, 24);
            _txtRestorePath.ReadOnly = true;
            _txtRestorePath.BackColor = Color.White;
            _gbRestore.Controls.Add(_txtRestorePath);

            _btnRestoreBrowse.SetBounds(386, 18, 58, 26);
            _btnRestoreBrowse.Text = "浏览…";
            _gbRestore.Controls.Add(_btnRestoreBrowse);

            _btnRestoreName.SetBounds(452, 18, 76, 26);
            _btnRestoreName.Text = "还原名字";
            _gbRestore.Controls.Add(_btnRestoreName);

            _btnRestoreIcon.SetBounds(536, 18, 76, 26);
            _btnRestoreIcon.Text = "还原图标";
            _gbRestore.Controls.Add(_btnRestoreIcon);

            _btnRestoreAll.SetBounds(620, 18, 88, 26);
            _btnRestoreAll.Text = "全部还原";
            _gbRestore.Controls.Add(_btnRestoreAll);

            _lblList.Text = "已应用的文件夹";
            _lblList.Font = new Font("Microsoft YaHei UI", 9.75F, FontStyle.Bold);
            _lblList.ForeColor = Color.FromArgb(23, 33, 45);
            _lblList.SetBounds(20, 312, 480, 22);
            Controls.Add(_lblList);

            _btnRestoreSelected.SetBounds(620, 308, 120, 26);
            _btnRestoreSelected.Text = "还原选中";
            _btnRestoreSelected.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_btnRestoreSelected);

            _list.SetBounds(20, 336, 720, 110);
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = true;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _list.Columns.Add("文件夹", 408);
            _list.Columns.Add("显示名称", 176);
            _list.Columns.Add("时间", 116);
            Controls.Add(_list);

            _status.SetBounds(20, 456, 720, 20);
            _status.ForeColor = Color.FromArgb(55, 65, 81);
            _status.AutoEllipsis = true;
            _status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(_status);

            _lblVersion.Text = "v" + Program.VersionText;
            _lblVersion.Font = new Font("Microsoft YaHei UI", 8.25F);
            _lblVersion.ForeColor = Color.FromArgb(71, 85, 105);
            _lblVersion.TextAlign = ContentAlignment.MiddleRight;
            _lblVersion.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(_lblVersion);

            _btnRestoreToggle.SetBounds(20, 236, 96, 22);
            _btnRestoreToggle.Text = "▶ 还原";
            _btnRestoreToggle.Font = new Font("Microsoft YaHei UI", 9F);
            Controls.Add(_btnRestoreToggle);

            ResumeLayout(false);
            PerformLayout();
            ApplyLayout();
        }

        /// <summary>还原区折叠/展开时重排下方控件；窗口缩放时也走这里。</summary>
        private void ApplyLayout()
        {
            _gbRestore.Visible = _restoreExpanded;
            _btnRestoreToggle.Text = _restoreExpanded ? "▼ 还原" : "▶ 还原";

            // 还原框里的按钮统一从右边往左排，窗口拉宽时不会和路径框挤在一起
            int width = Math.Max(320, ClientSize.Width - 40);
            _gbRestore.SetBounds(20, 260, width, 54);

            // 控件往下让出 GroupBox 标题的位置，别压住“还原（也可以把文件夹拖进来）”
            int right = width - 12;
            _btnRestoreAll.SetBounds(right - 88, 18, 88, 26);
            _btnRestoreIcon.SetBounds(right - 88 - 8 - 76, 18, 76, 26);
            _btnRestoreName.SetBounds(right - 88 - 8 - 76 - 8 - 76, 18, 76, 26);
            _btnRestoreBrowse.SetBounds(right - 88 - 8 - 76 - 8 - 76 - 8 - 58, 18, 58, 26);
            _txtRestorePath.SetBounds(12, 20, Math.Max(60, _btnRestoreBrowse.Left - 20), 24);

            int headerY = (_restoreExpanded ? _gbRestore.Bottom : _btnRestoreToggle.Bottom) + 6;
            _btnRestoreSelected.SetBounds(ClientSize.Width - 20 - 120, headerY - 4, 120, 26);
            _lblList.SetBounds(20, headerY, Math.Max(120, ClientSize.Width - 20 - 120 - 28), 22);

            int listTop = headerY + 24;
            int listHeight = ClientSize.Height - listTop - 32;
            if (listHeight < 60) listHeight = 60;
            _list.SetBounds(20, listTop, ClientSize.Width - 40, listHeight);
            int versionWidth = 92;
            int bottomY = ClientSize.Height - 24;
            _lblVersion.SetBounds(ClientSize.Width - 20 - versionWidth, bottomY, versionWidth, 20);
            _status.SetBounds(20, bottomY, Math.Max(80, ClientSize.Width - 40 - versionWidth - 8), 20);

            AdjustListColumns();
        }

        /// <summary>窗口变宽/变高时，让“文件夹”列占满剩余宽度，列表高度跟随窗口。</summary>
        private void AdjustListColumns()
        {
            if (_list.Columns.Count < 3) return;

            const int nameWidth = 176;
            const int timeWidth = 116;
            int available = _list.ClientSize.Width - 4;
            int folderWidth = Math.Max(160, available - nameWidth - timeWidth);

            _list.Columns[0].Width = folderWidth;
            _list.Columns[1].Width = nameWidth;
            _list.Columns[2].Width = timeWidth;
        }

        private void WireEvents()
        {
            _btnBrowse.Click += delegate { BrowseFolder(); };
            _btnPick.Click += delegate { PickIcon(); };
            _btnClear.Click += delegate { ClearIcon(); };
            _btnBuiltIn.Click += delegate { PickBuiltIn(); };
            _btnApply.Click += delegate { OnApply(); };
            _btnBatchApply.Click += delegate { OnBatchApply(); };
            _btnRestoreAll.Click += delegate { OnRestore(); };
            _btnRefresh.Click += delegate { OnRefreshIcons(); };
            _btnRestoreName.Click += delegate { OnRestoreName(); };
            _btnRestoreIcon.Click += delegate { OnRestoreIcon(); };
            _btnRestoreBrowse.Click += delegate { BrowseRestoreFolder(); };
            _btnRestoreToggle.Click += delegate
            {
                _restoreExpanded = !_restoreExpanded;
                ApplyLayout();
                if (_helpVisible)
                {
                    if (_restoreExpanded)
                    {
                        PositionHints();
                        _hints[6].FadeOut();
                    }
                    else
                    {
                        _hints[6].FadeIn();
                        HideRestoreHints();
                    }
                }
            };

            _txtRestorePath.AllowDrop = true;
            _txtRestorePath.DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = DragDropEffects.None;
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && Directory.Exists(files[0])) e.Effect = DragDropEffects.Copy;
            };
            _txtRestorePath.DragDrop += delegate(object sender, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) SetRestoreFolder(files[0], true);
            };
            _btnRestoreSelected.Click += delegate { OnRestoreSelected(); };
            _btnHelp.Click += delegate { ToggleHelp(); };

            _settingsMenu.Items.Add(_menuOpenData);
            _btnMenu.Click += delegate { _settingsMenu.Show(_btnMenu, new Point(0, _btnMenu.Height)); };
            _menuOpenData.Click += delegate { OpenDataFolder(); };
            _list.DoubleClick += delegate { OnListDoubleClick(); };
            Resize += delegate { ApplyLayout(); };
            HookIconDrop();

            DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = DragDropEffects.None;
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && Directory.Exists(files[0]))
                {
                    e.Effect = DragDropEffects.Copy;
                }
            };
            DragDrop += delegate(object sender, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) SetFolder(files[0]);
            };

            FormClosed += delegate
            {
                _settingsMenu.Dispose();
                if (_picIcon.Image != null) _picIcon.Image.Dispose();
                if (_hints != null)
                {
                    foreach (HintBubble hint in _hints) hint.Dispose();
                }
                if (_backgroundScaled != null) _backgroundScaled.Dispose();
                if (_background != null) _background.Dispose();
            };

            Move += delegate { if (_helpVisible) PositionHints(); };

            // 拖动窗口时 Windows 进入模态移动循环，Move 事件不一定及时，
            // 用定时器持续对齐，气泡才会和窗口同步移动。
            _hintTimer.Interval = 30;
            _hintTimer.Tick += delegate { if (_helpVisible) PositionHints(); };
            Deactivate += delegate { if (_helpVisible) HideHints(); };

            ToolTip tip = new ToolTip();
            tip.SetToolTip(_btnRefresh, "重启资源管理器，让已应用的图标立即生效（会关闭所有文件夹窗口）\r\n还是不出来：把那个文件夹改个名，过一会儿再改回来");
            tip.SetToolTip(_btnPick, "可以选图片，也可以直接选 .exe / .dll 从中提取图标");
            tip.SetToolTip(_btnHelp, "点一下显示使用提示，再点一下收起");

            // 列表滚动时减少闪烁
            try
            {
                PropertyInfo doubleBuffered = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (doubleBuffered != null) doubleBuffered.SetValue(_list, true, null);
            }
            catch
            {
            }
        }

        private void OpenDataFolder()
        {
            try
            {
                Process.Start("explorer.exe", "\"" + AppPaths.Root + "\"");
            }
            catch (Exception ex)
            {
                SetError("打开数据目录失败：" + ex.Message);
            }
        }

        private static void SetCue(TextBox box, string text)
        {
            try { Native.SetCueText(box.Handle, text); }
            catch { }
        }

        private void BrowseRestoreFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择要还原的文件夹";
                dialog.ShowNewFolderButton = false;
                if (!string.IsNullOrEmpty(_restoreFolder)) dialog.SelectedPath = _restoreFolder;
                if (dialog.ShowDialog(this) == DialogResult.OK) SetRestoreFolder(dialog.SelectedPath, true);
            }
        }

        private void SetRestoreFolder(string path, bool announce)
        {
            string folder = FolderCustomizer.NormalizeFolder(path);
            if (folder == null) { SetStatus("路径无效"); return; }
            if (!Directory.Exists(folder)) { SetStatus("文件夹不存在"); return; }
            if (FolderCustomizer.IsRootFolder(folder)) { SetStatus("不能选择磁盘根目录"); return; }
            if (folder.Length >= 260) { SetStatus("路径太长（超过 260 个字符），资源管理器本身也打不开，程序无法处理"); return; }

            _restoreFolder = folder;
            _txtRestorePath.Text = folder;
            UpdateButtons();
            if (announce) SetStatus("已选择要还原的文件夹");
        }

        private void BrowseFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择文件夹";
                dialog.ShowNewFolderButton = false;
                if (!string.IsNullOrEmpty(_folder)) dialog.SelectedPath = _folder;
                if (dialog.ShowDialog(this) == DialogResult.OK) SetFolder(dialog.SelectedPath);
            }
        }

        private void SetFolder(string path)
        {
            string folder = FolderCustomizer.NormalizeFolder(path);
            if (folder == null) { SetStatus("路径无效"); return; }
            if (!Directory.Exists(folder)) { SetStatus("文件夹不存在"); return; }
            if (FolderCustomizer.IsRootFolder(folder)) { SetStatus("不能选择磁盘根目录"); return; }
            if (folder.Length >= 260) { SetStatus("路径太长（超过 260 个字符），资源管理器本身也打不开，程序无法处理"); return; }

            _folder = folder;
            _txtPath.Text = folder;
            _iconSourceFile = null;
            _iconSourceIndex = -1;
            _storedIconPath = null;
            _iconResource = null;
            _iconCleared = false;
            _builtInIconKey = null;
            SetPreview(null);

            if (string.IsNullOrEmpty(_restoreFolder)) SetRestoreFolder(folder, false);

            FolderState state = FolderCustomizer.GetState(folder);

            // 图标资源必须一直记着：只改名字再点“应用”时，要靠它保住原来的图标
            _iconResource = state.IconResource;

            if (!string.IsNullOrEmpty(state.StoredIconPath) && File.Exists(state.StoredIconPath))
            {
                _storedIconPath = state.StoredIconPath;
                SetPreview(IconLibrary.LoadPreview(state.StoredIconPath, 56));
                _lblIcon.Text = "当前图标：" + Path.GetFileName(state.StoredIconPath);
            }
            else if (!string.IsNullOrEmpty(state.IconResource))
            {
                string file = FolderCustomizer.IconResourceToFile(state.IconResource, folder);
                if (file != null && File.Exists(file))
                {
                    SetPreview(IconLibrary.LoadPreview(file, 56));
                    _lblIcon.Text = "当前图标：" + Path.GetFileName(file);
                }
                else
                {
                    _lblIcon.Text = "图标文件已丢失，请重新选择";
                }
            }
            else
            {
                _lblIcon.Text = "未设置图标 · 可把图片或程序拖到这里";
            }

            _txtName.Text = state.DisplayName ?? string.Empty;
            UpdateButtons();
            SetStatus("已选择：" + folder);
        }

        private void PickIcon()
        {
            if (_folder == null) { SetStatus("请先选择文件夹，再挑图标"); return; }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择图标、图片或程序";
                dialog.Filter = "图标 / 图片 / 程序|*.ico;*.cur;*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.gif;*.tif;*.tiff;*.webp;*.heic;*.heif;*.avif;*.emf;*.wmf;*.exe;*.dll;*.ocx;*.cpl;*.scr;*.icl|图标或图片|*.ico;*.cur;*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.gif;*.tif;*.tiff;*.webp;*.heic;*.heif;*.avif;*.emf;*.wmf|程序或库文件|*.exe;*.dll;*.ocx;*.cpl;*.scr;*.icl|所有文件|*.*";
                dialog.CheckFileExists = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                LoadIconFile(dialog.FileName);
            }
        }

        /// <summary>从图片或程序文件里取出图标并显示到预览框（选择文件和拖拽共用）。</summary>
        /// <summary>直接用某个文件里的第 index 个图标（不再弹一次图标选择）。</summary>
        private void ApplyIconSource(string file, int index)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                SetStatus("找不到这个文件");
                return;
            }

            _builtInIconKey = null;
            Image extracted = IconLibrary.LoadPreview(file, 56, index);
            if (extracted == null)
            {
                SetStatus("无法提取这个图标");
                return;
            }

            SetPreview(extracted);
            _iconSourceFile = file;
            _iconSourceIndex = index;
            _iconCleared = false;
            _lblIcon.Text = "新图标：" + Path.GetFileName(file) + "（图标 " + index + "）";
            SetStatus("已选择图标");
        }

        private void LoadIconFile(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                SetStatus("找不到这个文件");
                return;
            }

            _builtInIconKey = null;

            Cursor previous = Cursor;
            try
            {
                Cursor = Cursors.WaitCursor;

                if (IconExtractor.CanExtract(file))
                {
                    int count = IconExtractor.CountIcons(file);
                    if (count <= 0)
                    {
                        SetStatus("这个文件里没有图标");
                        return;
                    }

                    int iconIndex = 0;
                    if (count > 1)
                    {
                        using (IconPickerForm picker = new IconPickerForm(file, Path.GetFileName(file)))
                        {
                            if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedIndex < 0)
                            {
                                SetStatus("已取消选择图标");
                                return;
                            }
                            iconIndex = picker.SelectedIndex;
                        }
                    }

                    Image extracted = IconLibrary.LoadPreview(file, 56, iconIndex);
                    if (extracted == null)
                    {
                        SetStatus("无法提取这个图标");
                        return;
                    }
                    SetPreview(extracted);
                    _iconSourceFile = file;
                    _iconSourceIndex = iconIndex;
                    _iconCleared = false;
                    _lblIcon.Text = "新图标：" + Path.GetFileName(file) + "（图标 " + iconIndex + "）";
                    SetStatus("已选择图标");
                    return;
                }

                Image preview = IconLibrary.LoadPreview(file, 56);
                if (preview == null)
                {
                    SetError(DescribeUnsupportedImage(file));
                    return;
                }
                SetPreview(preview);
                _iconSourceFile = file;
                _iconSourceIndex = -1;
                _iconCleared = false;
                _lblIcon.Text = "新图标：" + Path.GetFileName(file);
                SetStatus("已选择图标");
            }
            catch (Exception ex)
            {
                SetError("读取图标失败：" + ex.Message);
            }
            finally
            {
                Cursor = previous;
            }
        }

        /// <summary>允许把图片 / 程序直接拖到图标预览框和说明文字上。</summary>
        private void HookIconDrop()
        {
            HookDrop(_picIcon);
            HookDrop(_lblIcon);
        }

        private void HookDrop(Control target)
        {
            target.AllowDrop = true;
            target.DragEnter += delegate(object sender, DragEventArgs e)
            {
                bool accept = GetIconDropFile(e) != null || GetDropFolder(e) != null;
                e.Effect = accept ? DragDropEffects.Copy : DragDropEffects.None;
                if (accept) SetIconDropHighlight(true);
            };
            target.DragLeave += delegate { SetIconDropHighlight(false); };
            target.DragDrop += delegate(object sender, DragEventArgs e)
            {
                SetIconDropHighlight(false);

                string folder = GetDropFolder(e);
                if (folder != null)
                {
                    ScanFolderForIcons(folder);
                    return;
                }

                string file = GetIconDropFile(e);
                if (file != null) LoadIconFile(file);
            };
        }

        /// <summary>拖进来的是单个文件夹时返回它（会把里面的图片扫出来让用户挑）。</summary>
        private static string GetDropFolder(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length != 1) return null;
            return Directory.Exists(files[0]) ? files[0] : null;
        }

        /// <summary>扫描文件夹里的图片。选图窗口只开一个、常驻，换文件夹直接再拖一个进去。</summary>
        private void ScanFolderForIcons(string folder)
        {
            if (_imagePicker == null || _imagePicker.IsDisposed)
            {
                _imagePicker = new FolderImagePickerForm();
                _imagePicker.IconChosen += delegate
                {
                    if (_imagePicker != null && !string.IsNullOrEmpty(_imagePicker.SelectedFile))
                    {
                        if (_imagePicker.SelectedIndex >= 0)
                        {
                            ApplyIconSource(_imagePicker.SelectedFile, _imagePicker.SelectedIndex);
                        }
                        else
                        {
                            LoadIconFile(_imagePicker.SelectedFile);
                        }

                        // 双击即用：选好就直接写进文件夹，不用再回主窗口点一次“应用”
                        if (_iconSourceFile != null)
                        {
                            OnApply();
                        }
                    }
                };
                _imagePicker.FormClosed += delegate { _imagePicker = null; };
            }

            _imagePicker.LoadFolder(folder);

            if (!_imagePicker.Visible)
            {
                Rectangle screen = Screen.FromControl(this).WorkingArea;
                int x = Math.Min(Left + Width + 8, screen.Right - _imagePicker.Width - 8);
                int y = Math.Min(Top + 40, screen.Bottom - _imagePicker.Height - 8);
                _imagePicker.Location = new Point(Math.Max(screen.Left + 8, x), Math.Max(screen.Top + 8, y));
                _imagePicker.Show(this);
            }
            else
            {
                _imagePicker.BringToFront();
            }
        }
        /// <summary>从上拉的数据里找出第一个能当图标的文件（图片 / ico / exe / dll）。</summary>
        private static string GetIconDropFile(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return null;

            foreach (string file in files)
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) continue;

                string extension = (Path.GetExtension(file) ?? string.Empty).ToLowerInvariant();
                switch (extension)
                {
                    case ".ico":
                    case ".cur":
                    case ".png":
                    case ".jpg":
                    case ".jpeg":
                    case ".jpe":
                    case ".jfif":
                    case ".bmp":
                    case ".dib":
                    case ".gif":
                    case ".tif":
                    case ".tiff":
                    case ".webp":
                    case ".heic":
                    case ".heif":
                    case ".avif":
                    case ".emf":
                    case ".wmf":
                        return file;
                }
                if (IconExtractor.CanExtract(file)) return file;
                // 没有后缀或后缀很奇怪的图片：按文件头判断
                if (IconLibrary.LooksLikeImage(file)) return file;
            }
            return null;
        }

        /// <summary>读不出来时给出具体原因（不同格式需要的系统解码器不一样）。</summary>
        private static string DescribeUnsupportedImage(string file)
        {
            string extension = (Path.GetExtension(file) ?? string.Empty).ToLowerInvariant();
            switch (extension)
            {
                case ".webp":
                    return "无法读取 WebP：需要系统安装“WebP 图像扩展”，或先把图片另存为 PNG / JPG。";
                case ".heic":
                case ".heif":
                    return "无法读取 HEIC：需要系统安装“HEIF 图像扩展”，或先另存为 PNG / JPG。";
                case ".avif":
                    return "无法读取 AVIF：需要系统安装“AV1/AVIF 图像扩展”，或先另存为 PNG / JPG。";
                case ".svg":
                    return "不支持 SVG：请先把 SVG 导出成 PNG。";
                case ".ico":
                case ".cur":
                    return "这个图标文件读不出来，可能已经损坏；可以换成 PNG 图片，或重新导出一个 .ico。";
            }
            return "无法读取这张图片：格式暂不支持，可以先另存为 PNG / JPG / ICO。";
        }

        private void SetIconDropHighlight(bool on)
        {
            _picIcon.BackColor = on ? Color.FromArgb(219, 234, 254) : Color.FromArgb(249, 250, 251);
            _lblIcon.ForeColor = on ? Color.FromArgb(255, 226, 140) : Color.FromArgb(214, 228, 248);
        }

        private void ClearIcon()
        {
            if (_folder == null) { SetStatus("请先选择文件夹"); return; }
            _iconSourceFile = null;
            _iconSourceIndex = -1;
            _storedIconPath = null;
            _iconResource = null;
            _iconCleared = true;
            _builtInIconKey = null;
            SetPreview(null);
            _lblIcon.Text = "应用后恢复系统默认图标";
            SetStatus("已清除图标");
        }

        /// <summary>
        /// 写入图标/名称前检查文件夹完整性。发现低完整性时解释原因并询问；
        /// 只有用户明确选择“是”才恢复为 Medium，拒绝时不改标签也不写文件。
        /// </summary>
        private bool EnsureIntegrityForApply(string folder, out string error)
        {
            error = null;
            FolderIntegrityInfo info = FolderIntegrity.Inspect(folder);
            if (!info.IsLow) return true;

            string message = "检测到文件夹被 Windows 标记为“" + FolderIntegrity.LevelName(info.Level) + "”：\r\n"
                + folder + "\r\n\r\n"
                + "这通常来自沙箱或低权限程序。Windows 不信任低完整性文件夹里的 desktop.ini，"
                + "因此中文名称和自定义图标会被忽略，只显示真实文件夹名和默认图标。\r\n\r\n"
                + "是否将它恢复为正常的“中等完整性（Medium）”并继续应用？\r\n\r\n"
                + "选择“是”只会修改这个文件夹的完整性标签（以后新建的内容继承），不会删除或移动里面的文件，"
                + "但会解除低完整性隔离限制。\r\n"
                + "选择“否”则什么都不改，也不会写入图标或名称。";
            DialogResult answer = MessageBox.Show(
                this, message, "发现低完整性文件夹",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                error = "已取消：文件夹仍保持低完整性，没有写入或修改任何图标、名称或安全标签。";
                return false;
            }

            string repairError;
            if (!FolderIntegrity.TryRestoreToMedium(folder, out repairError))
            {
                error = "修复文件夹完整性失败：" + (repairError ?? "未知错误")
                    + "。没有写入或修改任何图标、名称。";
                return false;
            }
            SetStatus("已将文件夹恢复为中等完整性，继续应用…");
            return true;
        }

        private void OnApply()
        {
            if (_folder == null) { SetStatus("请先选择文件夹"); return; }

            string integrityError;
            if (!EnsureIntegrityForApply(_folder, out integrityError))
            {
                SetError(integrityError);
                return;
            }

            if (_builtInIconKey != null)
            {
                BuiltInIcon builtIn = BuiltInIcons.Find(_builtInIconKey);
                if (builtIn == null)
                {
                    SetError("内置图标不存在，请重新选择");
                    return;
                }
                try
                {
                    string generatedResource;
                    using (Bitmap bitmap = BuiltInIcons.Render(builtIn, 256))
                    {
                        _storedIconPath = IconLibrary.ImportGenerated(bitmap, _folder, out generatedResource);
                    }
                    _iconResource = generatedResource;
                    _iconCleared = false;
                    _builtInIconKey = null;
                }
                catch (Exception ex)
                {
                    SetError("图标处理失败：" + ex.Message);
                    return;
                }
            }
            else if (_iconSourceFile != null)
            {
                try
                {
                    string iconResource;
                    _storedIconPath = IconLibrary.ImportIco(_iconSourceFile, _folder, _iconSourceIndex, out iconResource);
                    _iconResource = iconResource;
                    _iconSourceFile = null;
                    _iconSourceIndex = -1;
                    _iconCleared = false;
                }
                catch (Exception ex)
                {
                    SetError("图标处理失败：" + ex.Message);
                    return;
                }
            }

            string resource = _iconCleared ? null : _iconResource;

            OpResult result = FolderCustomizer.Apply(_folder, resource, _txtName.Text);
            if (!result.Ok)
            {
                SetError(result.Message);
                return;
            }

            _iconResource = resource;
            _iconCleared = false;

            RefreshList();
            SetStatus("已应用");
            OfferRefreshIfNeeded("已应用。", _folder);
        }

        /// <summary>挑一个程序现画的常用图标，套到当前文件夹。</summary>
        private void PickBuiltIn()
        {
            if (_folder == null) { SetStatus("请先选择文件夹"); return; }

            using (BuiltInIconPickerForm picker = new BuiltInIconPickerForm())
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                BuiltInIcon icon = BuiltInIcons.Find(picker.SelectedKey);
                if (icon == null) return;

                _builtInIconKey = icon.Key;
                _iconSourceFile = null;
                _iconSourceIndex = -1;
                _iconCleared = false;
                SetPreview(BuiltInIcons.Render(icon, 56));
                _lblIcon.Text = "新图标：常用图标 · " + icon.Text;
                SetStatus("已选择图标");
            }
        }

        /// <summary>把当前选的图标批量套到子文件夹：只换图标，各文件夹自己的显示名不动。</summary>
        private void OnBatchApply()
        {
            if (_folder == null) { SetStatus("请先选择文件夹"); return; }

            BuiltInIcon builtIn = null;
            string sourceFile = null;
            int sourceIndex = -1;

            if (_builtInIconKey != null)
            {
                builtIn = BuiltInIcons.Find(_builtInIconKey);
            }
            else if (_iconSourceFile != null && File.Exists(_iconSourceFile))
            {
                sourceFile = _iconSourceFile;
                sourceIndex = _iconSourceIndex;
            }
            else if (!string.IsNullOrEmpty(_iconResource))
            {
                string resolved = FolderCustomizer.IconResourceToFile(_iconResource, _folder);
                if (resolved != null && File.Exists(resolved)) sourceFile = resolved;
            }

            if (builtIn == null && sourceFile == null)
            {
                SetError("先选一个图标（常用图标、图片或程序），再批量应用");
                return;
            }

            using (BatchApplyForm dialog = new BatchApplyForm(_folder))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedFolders == null) return;

                List<string> targets = dialog.SelectedFolders;
                int ok = 0;
                int fail = 0;
                string firstError = null;

                Cursor previous = Cursor;
                _btnApply.Enabled = false;
                _btnBatchApply.Enabled = false;
                try
                {
                    Cursor = Cursors.WaitCursor;
                    for (int i = 0; i < targets.Count; i++)
                    {
                        string target = targets[i];
                        SetStatus("批量应用中… " + (i + 1) + "/" + targets.Count + "：" + Path.GetFileName(target));
                        _status.Refresh();
                        Application.DoEvents();

                        string resource;
                        string stored = null;
                        try
                        {
                            string integrityError;
                            if (!EnsureIntegrityForApply(target, out integrityError))
                            {
                                fail++;
                                if (firstError == null) firstError = integrityError;
                                continue;
                            }

                            if (builtIn != null)
                            {
                                using (Bitmap bitmap = BuiltInIcons.Render(builtIn, 256))
                                {
                                    stored = IconLibrary.ImportGenerated(bitmap, target, out resource);
                                }
                            }
                            else
                            {
                                stored = IconLibrary.ImportIco(sourceFile, target, sourceIndex, out resource);
                            }

                            OpResult result = FolderCustomizer.ApplyIconOnly(target, resource);
                            if (result.Ok)
                            {
                                ok++;
                                continue;
                            }

                            fail++;
                            if (firstError == null) firstError = result.Message;
                        }
                        catch (Exception ex)
                        {
                            fail++;
                            if (firstError == null) firstError = ex.Message;
                        }

                        if (stored != null) FolderCustomizer.TryDeleteFile(stored);
                    }
                }
                finally
                {
                    Cursor = previous;
                    UpdateButtons();
                }

                RefreshList();
                if (fail == 0)
                {
                    SetStatus("批量应用完成：" + ok + " 个文件夹");
                }
                else
                {
                    SetError("批量应用完成：成功 " + ok + " 个，失败 " + fail + " 个；第一个错误：" + firstError);
                }
            }
        }

        /// <summary>只把显示名恢复成真实文件夹名，图标不动。</summary>
        private void OnRestoreName()
        {
            if (_restoreFolder == null) { SetStatus("请先在还原框里选择文件夹"); return; }

            OpResult result = FolderCustomizer.RestoreDisplayNameOnly(_restoreFolder);
            if (!result.Ok)
            {
                SetError(result.Message);
                return;
            }

            RefreshList();
            SetStatus("已还原名字，图标没动");
            OfferRefreshIfNeeded("已还原名字。", _restoreFolder);
        }

        /// <summary>只把图标恢复成默认，显示名不动。</summary>
        private void OnRestoreIcon()
        {
            if (_restoreFolder == null) { SetStatus("请先在还原框里选择文件夹"); return; }

            OpResult result = FolderCustomizer.RestoreIconOnly(_restoreFolder);
            if (!result.Ok)
            {
                SetError(result.Message);
                return;
            }

            RefreshList();
            SetStatus("已还原图标，显示名没动");
            OfferRefreshIfNeeded("已还原图标。", _restoreFolder);
        }

        /// <summary>U 盘（exFAT / FAT）的图标缓存很顽固，主动问一句要不要刷新。</summary>
        private void OfferRefreshIfNeeded(string prefix, string folder)
        {
            if (!IsFatDrive(folder)) return;

            DialogResult answer = MessageBox.Show(
                this,
                prefix + "\r\n\r\nU 盘（exFAT / FAT）上的图标缓存比较顽固，需要重启一次资源管理器才会显示。\r\n现在刷新吗？（会关闭所有文件夹窗口，几秒后自动恢复）",
                "刷新图标",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button1);
            if (answer == DialogResult.Yes) RestartExplorer();
        }

        /// <summary>目标是否在 FAT / exFAT 盘上（这类盘的文件夹时间戳不随内容变化，最容易卡缓存）。</summary>
        private static bool IsFatDrive(string folder)
        {
            try
            {
                string rootPath = Path.GetPathRoot(folder);
                if (string.IsNullOrEmpty(rootPath)) return false;
                string format = new DriveInfo(rootPath).DriveFormat;
                return string.Equals(format, "exFAT", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(format, "FAT32", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(format, "FAT", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void OnRestore()
        {
            if (_restoreFolder == null) { SetStatus("请先在还原框里选择文件夹"); return; }

            OpResult result = FolderCustomizer.Restore(_restoreFolder);
            if (!result.Ok)
            {
                SetError(result.Message);
                return;
            }

            RefreshList();
            SetStatus("已全部还原");
            OfferRefreshIfNeeded("已全部还原。", _restoreFolder);
        }

        /// <summary>重启资源管理器，让 Windows 重新读取文件夹图标（会关闭所有资源管理器窗口）。</summary>
        private void OnRefreshIcons()
        {
            DialogResult confirm = MessageBox.Show(
                this,
                "将重启资源管理器来刷新图标，已打开的文件夹窗口都会被关闭。\r\n\r\n继续吗？",
                "刷新图标",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.OK) return;

            RestartExplorer();
        }

        /// <summary>重启资源管理器，让 Windows 重新读取文件夹图标（会关闭所有文件夹窗口）。</summary>
        private void RestartExplorer()
        {
            SetStatus("正在刷新图标…");
            try
            {
                Native.NotifyFolder(_folder);

                int found = 0;
                int killed = 0;
                foreach (Process explorer in Process.GetProcessesByName("explorer"))
                {
                    found++;
                    try { explorer.Kill(); killed++; }
                    catch { }
                }
                if (found > 0 && killed == 0)
                {
                    SetError("刷新失败：没有权限结束资源管理器进程，可以试试以管理员身份运行");
                    return;
                }

                bool restarted = false;
                for (int i = 0; i < 24; i++)
                {
                    System.Threading.Thread.Sleep(250);
                    if (Process.GetProcessesByName("explorer").Length > 0)
                    {
                        restarted = true;
                        break;
                    }
                }
                if (!restarted)
                {
                    Process.Start("explorer.exe");
                    System.Threading.Thread.Sleep(800);
                }

                SetStatus("图标已刷新");
            }
            catch (Exception ex)
            {
                SetError("刷新失败：" + ex.Message);
            }
        }

        private void OnRestoreSelected()
        {
            if (_list.SelectedItems.Count == 0) { SetStatus("请先在列表中选择一个文件夹"); return; }

            List<string> folders = new List<string>();
            foreach (ListViewItem item in _list.SelectedItems)
            {
                string folder = item.Tag as string;
                if (!string.IsNullOrEmpty(folder)) folders.Add(folder);
            }
            if (folders.Count == 0) return;

            int ok = 0;
            int fail = 0;
            string firstError = null;
            bool currentRestored = false;

            Cursor previous = Cursor;
            try
            {
                Cursor = Cursors.WaitCursor;
                foreach (string folder in folders)
                {
                    OpResult result = FolderCustomizer.Restore(folder);
                    if (result.Ok)
                    {
                        ok++;
                        if (string.Equals(folder, _folder, StringComparison.OrdinalIgnoreCase)) currentRestored = true;
                    }
                    else
                    {
                        fail++;
                        if (firstError == null) firstError = result.Message;
                    }
                }
            }
            finally
            {
                Cursor = previous;
            }

            if (currentRestored) SetFolder(_folder);
            RefreshList();
            if (fail == 0) SetStatus("已还原 " + ok + " 个文件夹");
            else SetError("还原完成：成功 " + ok + " 个，失败 " + fail + " 个；第一个错误：" + firstError);
        }

        private void OnListDoubleClick()
        {
            if (_list.SelectedItems.Count == 0) return;
            string folder = _list.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            SetFolder(folder);
        }

        private void RefreshList()
        {
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                List<FolderRecord> records = FolderRecord.LoadAll();
                foreach (FolderRecord record in records)
                {
                    ListViewItem item = new ListViewItem(record.Folder);
                    item.SubItems.Add(string.IsNullOrEmpty(record.DisplayName) ? "(仅图标)" : record.DisplayName);
                    item.SubItems.Add(record.AppliedAt == DateTime.MinValue ? string.Empty : record.AppliedAt.ToString("MM-dd HH:mm"));
                    item.Tag = record.Folder;
                    _list.Items.Add(item);
                }
                _lblList.Text = "已应用的文件夹（" + records.Count + "）";
            }
            catch
            {
            }
            finally
            {
                _list.EndUpdate();
            }
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool hasFolder = _folder != null;
            bool hasRestoreFolder = _restoreFolder != null;
            _btnApply.Enabled = hasFolder;
            _btnPick.Enabled = true;
            _btnClear.Enabled = hasFolder;
            _btnRestoreAll.Enabled = hasRestoreFolder;
            _btnRestoreName.Enabled = hasRestoreFolder;
            _btnRestoreIcon.Enabled = hasRestoreFolder;
            _btnRestoreSelected.Enabled = _list.Items.Count > 0;
            _btnBatchApply.Enabled = hasFolder;
        }

        private void SetPreview(Image image)
        {
            Image old = _picIcon.Image;
            _picIcon.Image = image;
            if (old != null && !ReferenceEquals(old, image)) old.Dispose();
        }

        private void SetStatus(string text)
        {
            _status.ForeColor = Color.FromArgb(55, 65, 81);
            _status.Text = text;
        }

        private void SetError(string text)
        {
            _status.ForeColor = Color.FromArgb(185, 28, 28);
            _status.Text = text;
        }

    }
}
