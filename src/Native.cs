using System;
using System.IO;
using System.Runtime.InteropServices;

namespace KDDDWJ
{
    internal static class Native
    {
        public const int SHCNE_UPDATEDIR = 0x00001000;
        public const int SHCNE_UPDATEITEM = 0x00002000;

        public const uint SHCNF_IDLIST = 0x0000;
        public const uint SHCNF_PATHW = 0x0005;
        public const uint SHCNF_FLUSHNOWAIT = 0x3000;

        private const int EM_SETCUEBANNER = 0x1501;
        private const uint FCS_FORCEWRITE = 0x2;
        private const uint FCSM_ICONFILE = 0x10;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct FolderCustomSettings
        {
            public uint Size;
            public uint Mask;
            public IntPtr ViewId;
            public IntPtr WebViewTemplate;
            public uint WebViewTemplateLength;
            public IntPtr WebViewTemplateVersion;
            public IntPtr InfoTip;
            public uint InfoTipLength;
            public IntPtr Clsid;
            public uint Flags;
            public IntPtr IconFile;
            public uint IconFileLength;
            public int IconIndex;
            public IntPtr Logo;
            public uint LogoLength;
        }

        [DllImport("shell32.dll", EntryPoint = "SHChangeNotify", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotifyPath(int eventId, uint flags, string item1, IntPtr item2);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetSetFolderCustomSettings(ref FolderCustomSettings settings, string path, uint readWrite);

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

        /// <summary>
        /// 让资源管理器重新读取刚写入的图标。只改 desktop.ini 时，它有时会继续用
        /// 旧的内容预览/图标缓存；经 Shell 的文件夹自定义接口再通知一次可使其失效。
        /// 该接口会清掉文件夹的“系统”属性，调用后由调用方恢复原属性。
        /// 刷新失败不影响已经写入的设置。
        /// </summary>
        public static void RefreshFolderIcon(string folder, string iconFileName)
        {
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(iconFileName)) return;
            try
            {
                IntPtr icon = Marshal.StringToHGlobalUni(iconFileName);
                try
                {
                    FolderCustomSettings settings = new FolderCustomSettings();
                    settings.Size = (uint)Marshal.SizeOf(typeof(FolderCustomSettings));
                    settings.Mask = FCSM_ICONFILE;
                    settings.IconFile = icon;
                    settings.IconFileLength = 0;
                    settings.IconIndex = 0;
                    SHGetSetFolderCustomSettings(ref settings, folder, FCS_FORCEWRITE);
                }
                finally
                {
                    Marshal.FreeHGlobal(icon);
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
