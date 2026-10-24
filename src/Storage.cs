using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace KDDDWJ
{
    /// <summary>
    /// 数据目录：
    ///   便携模式（exe 在可移动磁盘上，或 exe 旁边有 portable.txt）→ &lt;exe 目录&gt;\KDDDWJ-data
    ///   普通模式 → %LOCALAPPDATA%\FolderIconStudio（沿用改名前的路径，避免破坏已应用的文件夹）
    ///   环境变量 FOLDER_ICON_STUDIO_HOME 可强制指定（自检时使用）。
    /// </summary>
    internal static class AppPaths
    {
        private const string PortableMarker = "portable.txt";
        private const string PortableDataDirName = "KDDDWJ-data";

        private static string _root;
        private static string _exeDir;
        private static bool? _portable;

        public static string ExeDirectory
        {
            get
            {
                if (_exeDir == null)
                {
                    try
                    {
                        string path = System.Reflection.Assembly.GetEntryAssembly().Location;
                        if (string.IsNullOrEmpty(path))
                        {
                            path = Process.GetCurrentProcess().MainModule.FileName;
                        }
                        _exeDir = Path.GetDirectoryName(path);
                    }
                    catch
                    {
                        _exeDir = AppDomain.CurrentDomain.BaseDirectory;
                    }
                    if (string.IsNullOrEmpty(_exeDir))
                    {
                        _exeDir = AppDomain.CurrentDomain.BaseDirectory;
                    }
                }
                return _exeDir;
            }
        }

        /// <summary>便携模式：exe 旁边有 portable.txt，或者 exe 位于可移动磁盘。</summary>
        public static bool IsPortable
        {
            get
            {
                if (_portable == null)
                {
                    _portable = DetectPortable();
                }
                return _portable.Value;
            }
        }

        private static bool DetectPortable()
        {
            try
            {
                string dir = ExeDirectory;
                if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, PortableMarker)))
                {
                    return true;
                }

                string root = Path.GetPathRoot(dir);
                if (!string.IsNullOrEmpty(root))
                {
                    DriveInfo drive = new DriveInfo(root);
                    if (drive.DriveType == DriveType.Removable)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static string Root
        {
            get
            {
                if (_root == null)
                {
                    string custom = Environment.GetEnvironmentVariable("FOLDER_ICON_STUDIO_HOME");
                    if (!string.IsNullOrEmpty(custom))
                    {
                        _root = Path.GetFullPath(custom);
                    }
                    else if (IsPortable)
                    {
                        string portable = Path.Combine(ExeDirectory, PortableDataDirName);
                        try
                        {
                            Directory.CreateDirectory(portable);
                            _root = portable;
                        }
                        catch
                        {
                            // U 盘只读之类的情况，退回本机数据目录
                            _root = NormalDataDir();
                        }
                    }
                    else
                    {
                        _root = NormalDataDir();
                    }
                }
                return _root;
            }
        }

        private static string NormalDataDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FolderIconStudio");
        }

        public static string IconsDir { get { return EnsureDir(Path.Combine(Root, "icons")); } }
        public static string MetaDir { get { return EnsureDir(Path.Combine(Root, "meta")); } }
        public static string BackupsDir { get { return EnsureDir(Path.Combine(Root, "backups")); } }
        public static string OperationLog { get { return Path.Combine(Root, "operations.log"); } }

        private static string EnsureDir(string path)
        {
            Directory.CreateDirectory(path);
            return path;
        }

        public static string KeyFor(string folderPath)
        {
            string normalized = (folderPath ?? string.Empty).TrimEnd('\\', '/').ToLowerInvariant();
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }

    /// <summary>记录对某个文件夹做过的修改，用于“还原”和“已应用列表”。</summary>
    internal sealed class FolderRecord
    {
        public string Folder;
        public string IconStoredPath;
        public string DisplayName;
        public bool IniExisted;
        public int FolderOriginalAttributes = -1;
        public int IniOriginalAttributes = -1;
        public string BackupIniPath;
        public DateTime AppliedAt = DateTime.MinValue;

        public static string MetaFile(string folder)
        {
            return Path.Combine(AppPaths.MetaDir, AppPaths.KeyFor(folder) + ".txt");
        }

        public static string BackupDir(string folder)
        {
            return Path.Combine(AppPaths.BackupsDir, AppPaths.KeyFor(folder));
        }

        public static FolderRecord Load(string folder)
        {
            try
            {
                string file = MetaFile(folder);
                if (!File.Exists(file)) return null;

                FolderRecord record = new FolderRecord();
                record.Folder = folder;
                foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq);
                    string value = Unescape(raw.Substring(eq + 1));
                    switch (key)
                    {
                        case "Folder": record.Folder = value; break;
                        case "IconStoredPath": record.IconStoredPath = value; break;
                        case "DisplayName": record.DisplayName = value; break;
                        case "IniExisted": record.IniExisted = value == "1"; break;
                        case "FolderOriginalAttributes": record.FolderOriginalAttributes = ToInt(value, -1); break;
                        case "IniOriginalAttributes": record.IniOriginalAttributes = ToInt(value, -1); break;
                        case "BackupIniPath": record.BackupIniPath = value; break;
                        case "AppliedAt":
                            DateTime parsed;
                            if (DateTime.TryParse(value, out parsed)) record.AppliedAt = parsed;
                            break;
                    }
                }
                return record;
            }
            catch
            {
                return null;
            }
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Folder=").Append(Escape(Folder)).Append("\r\n");
            sb.Append("IconStoredPath=").Append(Escape(IconStoredPath)).Append("\r\n");
            sb.Append("DisplayName=").Append(Escape(DisplayName)).Append("\r\n");
            sb.Append("IniExisted=").Append(IniExisted ? "1" : "0").Append("\r\n");
            sb.Append("FolderOriginalAttributes=").Append(FolderOriginalAttributes).Append("\r\n");
            sb.Append("IniOriginalAttributes=").Append(IniOriginalAttributes).Append("\r\n");
            sb.Append("BackupIniPath=").Append(Escape(BackupIniPath)).Append("\r\n");
            sb.Append("AppliedAt=").Append(AppliedAt == DateTime.MinValue ? "" : AppliedAt.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
            File.WriteAllText(MetaFile(Folder), sb.ToString(), new UTF8Encoding(false));
        }

        public void Delete()
        {
            try { File.Delete(MetaFile(Folder)); }
            catch { }
        }

        public static List<FolderRecord> LoadAll()
        {
            List<FolderRecord> list = new List<FolderRecord>();
            try
            {
                foreach (string file in Directory.GetFiles(AppPaths.MetaDir, "*.txt"))
                {
                    try
                    {
                        string folder = null;
                        foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                        {
                            if (raw.StartsWith("Folder=", StringComparison.Ordinal))
                            {
                                folder = Unescape(raw.Substring(7));
                                break;
                            }
                        }
                        if (!string.IsNullOrEmpty(folder))
                        {
                            FolderRecord record = Load(folder);
                            if (record != null) list.Add(record);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            list.Sort(delegate(FolderRecord a, FolderRecord b) { return b.AppliedAt.CompareTo(a.AppliedAt); });
            return list;
        }

        private static int ToInt(string value, int fallback)
        {
            int result;
            if (int.TryParse(value, out result)) return result;
            return fallback;
        }

        private static string Escape(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unescape(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\' && i + 1 < value.Length)
                {
                    char next = value[++i];
                    if (next == 'n') sb.Append('\n');
                    else if (next == 'r') sb.Append('\r');
                    else sb.Append(next);
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
