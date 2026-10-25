using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>批量应用：列出父文件夹下的子文件夹（可选递归），勾选后统一换图标。</summary>
    internal sealed class BatchApplyForm : Form
    {
        private const int MaxFolders = 500;

        private readonly CheckedListBox _list = new CheckedListBox();
        private readonly Label _hint = new Label();
        private readonly Button _ok = new Button();
        private readonly Button _cancel = new Button();
        private readonly Button _all = new Button();
        private readonly Button _none = new Button();
        private readonly CheckBox _recursive = new CheckBox();
        private readonly List<string> _folders = new List<string>();
        private readonly string _parentFolder;

        public List<string> SelectedFolders { get; private set; }

        public BatchApplyForm(string parentFolder)
        {
            _parentFolder = parentFolder;

            Text = "批量应用图标";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(460, 420);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            _hint.SetBounds(14, 10, 432, 34);
            Controls.Add(_hint);

            _recursive.SetBounds(14, 48, 260, 22);
            _recursive.Text = "包含子文件夹（递归）";
            _recursive.CheckedChanged += delegate { LoadFolders(); };
            Controls.Add(_recursive);

            _list.SetBounds(14, 76, 432, 272);
            _list.CheckOnClick = true;
            Controls.Add(_list);

            _all.SetBounds(14, 360, 76, 26);
            _all.Text = "全选";
            _all.Click += delegate { SetAll(true); };
            Controls.Add(_all);

            _none.SetBounds(98, 360, 76, 26);
            _none.Text = "全不选";
            _none.Click += delegate { SetAll(false); };
            Controls.Add(_none);

            _ok.SetBounds(292, 360, 76, 26);
            _ok.Text = "开始";
            _ok.Click += delegate
            {
                SelectedFolders = new List<string>();
                for (int i = 0; i < _list.Items.Count && i < _folders.Count; i++)
                {
                    if (_list.GetItemChecked(i)) SelectedFolders.Add(_folders[i]);
                }
                if (SelectedFolders.Count == 0)
                {
                    MessageBox.Show(this, "至少勾选一个文件夹。", "批量应用图标", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    SelectedFolders = null;
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_ok);

            _cancel.SetBounds(376, 360, 76, 26);
            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(_cancel);

            AcceptButton = _ok;
            CancelButton = _cancel;

            LoadFolders();
        }

        /// <summary>枚举要批量的文件夹：默认只列直接子文件夹，recursive 时包含所有后代。</summary>
        internal static List<string> CollectFolders(string root, bool recursive, int max)
        {
            List<string> found = new List<string>();
            Stack<string> pending = new Stack<string>();

            string[] first = null;
            try { first = Directory.GetDirectories(root); }
            catch { }
            if (first != null)
            {
                foreach (string dir in first) pending.Push(dir);
            }

            while (pending.Count > 0 && found.Count < max)
            {
                string dir = pending.Pop();

                FileAttributes attributes;
                try { attributes = File.GetAttributes(dir); }
                catch { continue; }
                if ((attributes & FileAttributes.Hidden) != 0) continue;

                found.Add(dir);

                if (!recursive) continue;
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;

                try
                {
                    foreach (string sub in Directory.GetDirectories(dir)) pending.Push(sub);
                }
                catch
                {
                }
            }

            found.Sort(StringComparer.CurrentCultureIgnoreCase);
            return found;
        }

        private void LoadFolders()
        {
            _folders.Clear();
            _list.Items.Clear();

            List<string> found = CollectFolders(_parentFolder, _recursive.Checked, MaxFolders);
            foreach (string dir in found)
            {
                _folders.Add(dir);
                _list.Items.Add(DisplayName(dir), true);
            }

            if (_folders.Count == 0)
            {
                _hint.Text = "这个文件夹下面没有子文件夹：\r\n" + _parentFolder;
                _ok.Enabled = false;
            }
            else
            {
                _hint.Text = "把这些文件夹的图标换成同一个（显示名保持不动），共 " + _folders.Count + " 个：\r\n" + _parentFolder;
                _ok.Enabled = true;
            }
        }

        private string DisplayName(string dir)
        {
            string prefix = _parentFolder.TrimEnd('\\', '/') + "\\";
            if (dir.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return dir.Substring(prefix.Length);
            }
            return dir;
        }

        private void SetAll(bool value)
        {
            for (int i = 0; i < _list.Items.Count; i++) _list.SetItemChecked(i, value);
        }
    }
}
