using System;
using System.IO;
using System.Runtime.InteropServices;

namespace KDDDWJ
{
    internal static class Native
    {
        public const int SHCNE_ASSOCCHANGED = 0x08000000;
        public const int SHCNE_UPDATEDIR = 0x00001000;
        public const int SHCNE_UPDATEITEM = 0x00002000;

        public const uint SHCNF_IDLIST = 0x0000;
        public const uint SHCNF_PATHW = 0x0005;
        public const uint SHCNF_FLUSHNOWAIT = 0x3000;

        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("shell32.dll", EntryPoint = "SHChangeNotify")]
        private static extern void SHChangeNotifyIdList(int eventId, uint flags, IntPtr item1, IntPtr item2);

        [DllImport("shell32.dll", EntryPoint = "SHChangeNotify", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotifyPath(int eventId, uint flags, string item1, IntPtr item2);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageText(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        /// <summary>给输入框设置灰色提示文字。</summary>
        public static void SetCueText(IntPtr hWnd, string text)
        {
            SendMessageText(hWnd, EM_SETCUEBANNER, (IntPtr)1, text);
        }

        /// <summary>通知资源管理器刷新指定文件夹的外观（图标 / 显示名）。</summary>
        /// <summary>安装 / 移除右键菜单后通知 Shell 重新读关联（只在设置里调用，不会每次应用都发）。</summary>
        public static void NotifyAssociations()
        {
            try
            {
                SHChangeNotifyIdList(SHCNE_ASSOCCHANGED, SHCNF_IDLIST | SHCNF_FLUSHNOWAIT, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
            }
        }

        public static void NotifyFolder(string folder)
        {
            try
            {
                if (!string.IsNullOrEmpty(folder))
                {
                    SHChangeNotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, folder, IntPtr.Zero);
                    SHChangeNotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, folder, IntPtr.Zero);

                    string parent = Path.GetDirectoryName(folder);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        SHChangeNotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, parent, IntPtr.Zero);
                    }
                }
            }
            catch
            {
            }
        }
    }

    /// <summary>向 Shell 查询某个路径“在资源管理器里实际显示的名字”，用于验证 desktop.ini 是否生效。</summary>
    internal static class ShellProbe
    {
        private const int SIGDN_NORMALDISPLAY = 0x00000000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

        [DllImport("shell32.dll")]
        private static extern int SHGetNameFromIDList(IntPtr pidl, int sigdnName, out IntPtr ppszName);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pv);

        [DllImport("shell32.dll")]
        private static extern void ILFree(IntPtr pidl);

        public static string GetDisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            IntPtr pidl = IntPtr.Zero;
            try
            {
                uint attributes;
                int hr = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attributes);
                if (hr != 0 || pidl == IntPtr.Zero) return null;

                IntPtr namePtr;
                hr = SHGetNameFromIDList(pidl, SIGDN_NORMALDISPLAY, out namePtr);
                if (hr != 0 || namePtr == IntPtr.Zero) return null;
                try
                {
                    return Marshal.PtrToStringUni(namePtr);
                }
                finally
                {
                    CoTaskMemFree(namePtr);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (pidl != IntPtr.Zero)
                {
                    try { ILFree(pidl); }
                    catch { }
                }
            }
        }
    }
}
