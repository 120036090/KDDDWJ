using System;
using System.IO;
using System.Text;

namespace KDDDWJ
{
    internal sealed class OpResult
    {
        public bool Ok;
        public string Message;

        public static OpResult Success(string message)
        {
            OpResult result = new OpResult();
            result.Ok = true;
            result.Message = message;
            return result;
        }

        public static OpResult Fail(string message)
        {
            OpResult result = new OpResult();
            result.Ok = false;
            result.Message = message;
            return result;
        }
    }

    internal sealed class FolderState
    {
        public string Folder;
        public string RealName;
        public string IconResource;
        public string DisplayName;
        public string StoredIconPath;
        public bool HasRecord;
        public bool IniExists;
    }

    /// <summary>
    /// 通过 Windows 自带的“文件夹自定义”机制设置图标与显示名称：
    ///   desktop.ini  [.ShellClassInfo] IconResource / LocalizedResourceName
    ///   desktop.ini  文件属性：隐藏 + 系统
    ///   文件夹属性：系统（资源管理器据此决定是否读取 desktop.ini）
    /// 全程不移动、不重命名、不改动任何文件内容与权限。
    /// </summary>
    internal static class FolderCustomizer
    {
        public const string ShellSection = ".ShellClassInfo";

        public static string NormalizeFolder(string input)
        {
            if (input == null) return null;
            string path = input.Trim().Trim('"');
            if (path.Length == 0) return null;
            try
            {
                path = Path.GetFullPath(path);
            }
            catch
            {
                return null;
            }
            while (path.Length > 1)
            {
                char last = path[path.Length - 1];
                if (last != '\\' && last != '/') break;
                if (path.Length <= 3) break;
                path = path.Substring(0, path.Length - 1);
            }
            return path;
        }

        public static bool IsRootFolder(string folder)
        {
            try
            {
                string root = Path.GetPathRoot(folder);
                if (string.IsNullOrEmpty(root)) return true;
                return string.Equals(
                    root.TrimEnd('\\', '/'),
                    folder.TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static FolderState GetState(string folderPath)
        {
            FolderState state = new FolderState();
            state.Folder = NormalizeFolder(folderPath);
            if (state.Folder == null) return state;

            state.RealName = Path.GetFileName(state.Folder.TrimEnd('\\'));
            if (string.IsNullOrEmpty(state.RealName)) state.RealName = state.Folder;

            string iniFile = Path.Combine(state.Folder, "desktop.ini");
            state.IniExists = File.Exists(iniFile);
            try
            {
                if (state.IniExists)
                {
                    IniDocument document = IniDocument.Load(iniFile);
                    state.IconResource = document.Get(ShellSection, "IconResource");
                    string name = document.Get(ShellSection, "LocalizedResourceName");
                    if (!string.IsNullOrEmpty(name) && !name.StartsWith("@", StringComparison.Ordinal))
                    {
                        state.DisplayName = name;
                    }
                }
            }
            catch
            {
            }

            FolderRecord record = FolderRecord.Load(state.Folder);
            if (record != null)
            {
                state.HasRecord = true;
                if (string.IsNullOrEmpty(state.StoredIconPath)) state.StoredIconPath = record.IconStoredPath;
            }

            if (string.IsNullOrEmpty(state.StoredIconPath) && !string.IsNullOrEmpty(state.IconResource))
            {
                string file = IconResourceToFile(state.IconResource, state.Folder);
                if (file != null && (IsInsideIconsDir(file) || IsPortableIconFile(state.Folder, file)))
                {
                    state.StoredIconPath = file;
                }
            }
            return state;
        }

        /// <summary>应用图标 / 显示名称。iconResource 为 desktop.ini 中 IconResource 的完整值，null 表示清除图标。</summary>
        public static OpResult Apply(string folderPath, string iconResource, string displayName)
        {
            return ApplyCore(folderPath, iconResource, displayName, true);
        }

        /// <summary>只换图标，保留 desktop.ini 里已有的显示名和其它内容（批量应用图标时用）。</summary>
        public static OpResult ApplyIconOnly(string folderPath, string iconResource)
        {
            if (string.IsNullOrEmpty(iconResource)) return OpResult.Fail("没有可用的图标。");
            return ApplyCore(folderPath, iconResource, null, false);
        }

        private static OpResult ApplyCore(string folderPath, string iconResource, string displayName, bool updateDisplayName)
        {
            string folder = NormalizeFolder(folderPath);
            if (folder == null) return OpResult.Fail("请先选择文件夹。");
            if (!Directory.Exists(folder)) return OpResult.Fail("文件夹不存在：" + folder);
            if (IsRootFolder(folder)) return OpResult.Fail("不能对磁盘根目录设置，请选择根目录下的具体文件夹。");

            // 低完整性目录里的 desktop.ini 会被 Windows 当作不可信配置忽略。
            // 程序不能在用户不知情时改动安全标签；界面负责先说明原因并征得同意，
            // 这里是最后一道保护：绕过界面直接调用时也绝不静默写入。
            FolderIntegrityInfo integrity = FolderIntegrity.Inspect(folder);
            if (integrity.IsLow)
            {
                return OpResult.Fail("这个文件夹被 Windows 标记为“" + FolderIntegrity.LevelName(integrity.Level)
                    + "”。低完整性限制会让 Windows 忽略 desktop.ini，中文名称和自定义图标将无法显示。"
                    + "程序没有修改它的安全标签，也没有写入任何图标或名称。请回到主界面点击“应用”，"
                    + "在提示中明确选择是否恢复为中等完整性。");
            }

            displayName = updateDisplayName ? CleanText(displayName, 100) : null;
            iconResource = string.IsNullOrEmpty(iconResource) ? null : iconResource.Trim();

            if (updateDisplayName && !string.IsNullOrEmpty(displayName) && displayName.StartsWith("@", StringComparison.Ordinal))
            {
                return OpResult.Fail("显示名称不能以 @ 开头：Windows 会把它当成资源引用，名字不会显示出来。");
            }

            if (string.IsNullOrEmpty(iconResource) && string.IsNullOrEmpty(displayName))
            {
                return OpResult.Fail("图标和显示名称都为空，没有可写入的内容。");
            }

            string iniFile = Path.Combine(folder, "desktop.ini");
            FolderRecord record = FolderRecord.Load(folder);
            bool isNewRecord = record == null;
            FolderRecord previousRecord = isNewRecord ? null : CloneRecord(record);
            string oldIcon = isNewRecord ? null : record.IconStoredPath;

            try
            {
                if (isNewRecord)
                {
                    record = new FolderRecord();
                    record.Folder = folder;
                    record.FolderOriginalAttributes = (int)File.GetAttributes(folder);

                    if (File.Exists(iniFile))
                    {
                        record.IniExisted = true;
                        record.IniOriginalAttributes = (int)File.GetAttributes(iniFile);
                        string backupDir = FolderRecord.BackupDir(folder);
                        Directory.CreateDirectory(backupDir);
                        string backupFile = Path.Combine(backupDir, "desktop.ini.bak");
                        IniDocument.WriteAllBytes(backupFile, File.ReadAllBytes(iniFile));
                        record.BackupIniPath = backupFile;
                    }
                }

                record.IconStoredPath = StoredIconFromResource(iconResource, folder);
                record.DisplayName = updateDisplayName
                    ? displayName
                    : (previousRecord != null ? previousRecord.DisplayName : ReadDisplayName(iniFile));
                record.AppliedAt = DateTime.Now;

                // 记录先落盘：数据目录写不进去（U 盘只读、目录被占用）时，
                // 目标文件夹一个字节都不动，也不会出现“改了却还原不回来”的半成品。
                try
                {
                    record.Save();
                }
                catch (Exception ex)
                {
                    if (isNewRecord)
                    {
                        try { Directory.Delete(FolderRecord.BackupDir(folder), true); } catch { }
                    }
                    return OpResult.Fail("无法写入数据目录（" + SafeDataDir() + "）：" + ex.Message);
                }

                try
                {
                    IniDocument document = IniDocument.Load(iniFile);
                    if (!string.IsNullOrEmpty(iconResource)) document.Set(ShellSection, "IconResource", iconResource);
                    else document.Remove(ShellSection, "IconResource");
                    if (updateDisplayName)
                    {
                        if (!string.IsNullOrEmpty(displayName)) document.Set(ShellSection, "LocalizedResourceName", displayName);
                        else document.Remove(ShellSection, "LocalizedResourceName");
                    }

                    ClearReadOnly(iniFile);
                    document.Save(iniFile);
                    File.SetAttributes(iniFile, FileAttributes.Hidden | FileAttributes.System);
                }
                catch (Exception ex)
                {
                    // 写 desktop.ini 失败：把文件夹恢复成应用前的样子，再报真正的原因
                    RollbackApply(folder, iniFile, record, isNewRecord, previousRecord);
                    return OpResult.Fail(DescribeWriteError(ex));
                }

                // exFAT / FAT 磁盘上，往文件夹里写文件不会更新文件夹自身的“修改时间”；
                // 而资源管理器是按「路径 + 修改时间」缓存文件夹图标的，时间不变就一直用旧图标。
                // 这里手动把文件夹时间改成当前时间，强制它重新读取 desktop.ini。
                try { Directory.SetLastWriteTime(folder, DateTime.Now); }
                catch { }

                int attributes = (int)File.GetAttributes(folder);
                bool folderAttributeSet = (attributes & (int)FileAttributes.System) != 0;
                if (!folderAttributeSet)
                {
                    try
                    {
                        File.SetAttributes(
                            folder,
                            (FileAttributes)((attributes & ~(int)FileAttributes.Directory) | (int)FileAttributes.System));
                        folderAttributeSet = true;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // 没有权限改文件夹属性：desktop.ini 已经写入，但资源管理器可能不会识别。
                    }
                }

                // 资源管理器会缓存文件夹的内容预览；只发 SHChangeNotify 有时仍显示旧图标。
                // 对 portable 模式的相对图标名，用 Shell 自己的设置接口强制它重读一次。
                // 该调用会清掉文件夹的“系统”位，所以必须把调用前的属性原样恢复。
                if (!string.IsNullOrEmpty(iconResource))
                {
                    string iconFile = iconResource;
                    int comma = iconFile.LastIndexOf(',');
                    if (comma > 0) iconFile = iconFile.Substring(0, comma).Trim();
                    if (!string.IsNullOrEmpty(iconFile)
                        && iconFile.IndexOfAny(new char[] { '\\', '/', ':' }) < 0)
                    {
                        FileAttributes beforeRefresh = File.GetAttributes(folder);
                        Native.RefreshFolderIcon(folder, iconFile);
                        try
                        {
                            if (File.GetAttributes(folder) != beforeRefresh)
                                File.SetAttributes(folder, beforeRefresh);
                        }
                        catch
                        {
                        }
                    }
                }

                if (!string.IsNullOrEmpty(oldIcon)
                    && !string.Equals(oldIcon, record.IconStoredPath, StringComparison.OrdinalIgnoreCase)
                    && (IsInsideIconsDir(oldIcon) || IsPortableIconFile(folder, oldIcon)))
                {
                    TryDeleteFile(oldIcon);
                }
                CleanupPortableIcons(folder, record.IconStoredPath);

                Native.NotifyFolder(folder);
                Audit("应用", folder, "名称=" + (displayName ?? "(无)") + " 图标=" + (iconResource ?? "(无)"));

                string message = folderAttributeSet
                    ? "已写入 desktop.ini 并设置文件夹的“系统”属性。"
                    : "已写入 desktop.ini，但当前账户没有权限设置文件夹的“系统”属性，图标 / 名称可能不会立即生效，"
                        + "可尝试以管理员身份运行本程序后再应用一次。";
                if (isNewRecord && record.IniExisted)
                {
                    message += " 原有的 desktop.ini 已备份，可随时一键还原。";
                }
                return OpResult.Success(message);
            }
            catch (UnauthorizedAccessException)
            {
                RollbackApply(folder, iniFile, record, isNewRecord, previousRecord);
                return OpResult.Fail("没有权限修改该文件夹。它可能被系统保护或位于只读位置，可尝试以管理员身份运行本程序。");
            }
            catch (IOException ex)
            {
                RollbackApply(folder, iniFile, record, isNewRecord, previousRecord);
                return OpResult.Fail("写入失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                RollbackApply(folder, iniFile, record, isNewRecord, previousRecord);
                return OpResult.Fail("操作失败：" + ex.Message);
            }
        }

        private static FolderRecord CloneRecord(FolderRecord source)
        {
            FolderRecord copy = new FolderRecord();
            copy.Folder = source.Folder;
            copy.IconStoredPath = source.IconStoredPath;
            copy.DisplayName = source.DisplayName;
            copy.IniExisted = source.IniExisted;
            copy.FolderOriginalAttributes = source.FolderOriginalAttributes;
            copy.IniOriginalAttributes = source.IniOriginalAttributes;
            copy.BackupIniPath = source.BackupIniPath;
            copy.AppliedAt = source.AppliedAt;
            return copy;
        }

        /// <summary>应用中途失败时尽量把文件夹、desktop.ini 和记录恢复成操作前的样子。</summary>
        private static void RollbackApply(string folder, string iniFile, FolderRecord record, bool isNewRecord, FolderRecord previousRecord)
        {
            try
            {
                if (record != null && record.IniExisted
                    && !string.IsNullOrEmpty(record.BackupIniPath) && File.Exists(record.BackupIniPath))
                {
                    ClearReadOnly(iniFile);
                    IniDocument.WriteAllBytes(iniFile, File.ReadAllBytes(record.BackupIniPath));
                    if (record.IniOriginalAttributes >= 0)
                    {
                        File.SetAttributes(iniFile, (FileAttributes)record.IniOriginalAttributes);
                    }
                }
                else if (isNewRecord && File.Exists(iniFile))
                {
                    File.Delete(iniFile);
                }

                if (isNewRecord && record != null && record.FolderOriginalAttributes >= 0)
                {
                    int current = (int)File.GetAttributes(folder);
                    int wanted = (current & ~(int)FileAttributes.System)
                        | (record.FolderOriginalAttributes & (int)FileAttributes.System);
                    File.SetAttributes(folder, (FileAttributes)wanted);
                }

                try { Directory.SetLastWriteTime(folder, DateTime.Now); }
                catch { }
            }
            catch
            {
            }

            try
            {
                if (isNewRecord)
                {
                    if (record != null)
                    {
                        record.Delete();
                        try { Directory.Delete(FolderRecord.BackupDir(folder), true); } catch { }
                    }
                }
                else if (previousRecord != null)
                {
                    previousRecord.Save();
                }
            }
            catch
            {
            }
        }

        private static string SafeDataDir()
        {
            try { return AppPaths.Root; }
            catch { return "(未知)"; }
        }

        private static string ReadDisplayName(string iniFile)
        {
            try
            {
                if (!File.Exists(iniFile)) return null;
                string name = IniDocument.Load(iniFile).Get(ShellSection, "LocalizedResourceName");
                if (string.IsNullOrEmpty(name) || name.StartsWith("@", StringComparison.Ordinal)) return null;
                return name;
            }
            catch
            {
                return null;
            }
        }

        private static string DescribeWriteError(Exception ex)
        {
            if (ex is UnauthorizedAccessException)
            {
                return "没有权限写入 desktop.ini，文件夹可能被系统保护或被其它程序占用；可尝试以管理员身份运行本程序。";
            }
            return "写入 desktop.ini 失败：" + ex.Message;
        }

        /// <summary>只把图标恢复成默认、显示名恢复成真实文件夹名；desktop.ini 里的其它内容不动。</summary>
        public static OpResult RestoreAppearance(string folderPath)
        {
            string folder = NormalizeFolder(folderPath);
            if (folder == null) return OpResult.Fail("请先选择文件夹。");
            if (!Directory.Exists(folder)) return OpResult.Fail("文件夹不存在：" + folder);

            string iniFile = Path.Combine(folder, "desktop.ini");
            FolderRecord record = FolderRecord.Load(folder);

            try
            {
                if (File.Exists(iniFile))
                {
                    IniDocument document = IniDocument.Load(iniFile);
                    document.Remove(ShellSection, "IconResource");
                    document.Remove(ShellSection, "LocalizedResourceName");
                    document.RemoveSectionIfEmpty(ShellSection);

                    if (document.HasContent())
                    {
                        ClearReadOnly(iniFile);
                        document.Save(iniFile);
                        File.SetAttributes(iniFile, FileAttributes.Hidden | FileAttributes.System);
                    }
                    else
                    {
                        File.Delete(iniFile);
                        if (record != null && record.FolderOriginalAttributes >= 0
                            && (record.FolderOriginalAttributes & (int)FileAttributes.System) == 0)
                        {
                            int attributes = (int)File.GetAttributes(folder);
                            File.SetAttributes(
                                folder,
                                (FileAttributes)((attributes & ~(int)FileAttributes.System) | (int)FileAttributes.Directory));
                        }
                    }
                }

                CleanupPortableIcons(folder, null);
                if (record != null && !string.IsNullOrEmpty(record.IconStoredPath) && IsInsideIconsDir(record.IconStoredPath))
                {
                    TryDeleteFile(record.IconStoredPath);
                }

                if (record != null)
                {
                    string backupDir = FolderRecord.BackupDir(folder);
                    try
                    {
                        if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);
                    }
                    catch
                    {
                    }
                    record.Delete();
                }

                try { Directory.SetLastWriteTime(folder, DateTime.Now); }
                catch { }

                Native.NotifyFolder(folder);
                Audit("还原外观", folder, "已恢复默认图标和真实显示名");
                return OpResult.Success("已恢复默认图标和真实名称。");
            }
            catch (UnauthorizedAccessException)
            {
                return OpResult.Fail("没有权限修改该文件夹。它可能被系统保护或位于只读位置。");
            }
            catch (IOException ex)
            {
                return OpResult.Fail("还原失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return OpResult.Fail("还原失败：" + ex.Message);
            }
        }

        /// <summary>只把显示名恢复成真实文件夹名，图标和其它内容不动。</summary>
        public static OpResult RestoreDisplayNameOnly(string folderPath)
        {
            string folder = NormalizeFolder(folderPath);
            if (folder == null) return OpResult.Fail("请先选择文件夹。");
            if (!Directory.Exists(folder)) return OpResult.Fail("文件夹不存在：" + folder);

            string iniFile = Path.Combine(folder, "desktop.ini");
            FolderRecord record = FolderRecord.Load(folder);

            try
            {
                if (File.Exists(iniFile))
                {
                    IniDocument document = IniDocument.Load(iniFile);
                    document.Remove(ShellSection, "LocalizedResourceName");
                    document.RemoveSectionIfEmpty(ShellSection);

                    if (document.HasContent())
                    {
                        ClearReadOnly(iniFile);
                        document.Save(iniFile);
                        File.SetAttributes(iniFile, FileAttributes.Hidden | FileAttributes.System);
                    }
                    else
                    {
                        File.Delete(iniFile);
                        if (record != null && record.FolderOriginalAttributes >= 0
                            && (record.FolderOriginalAttributes & (int)FileAttributes.System) == 0)
                        {
                            int attributes = (int)File.GetAttributes(folder);
                            File.SetAttributes(
                                folder,
                                (FileAttributes)((attributes & ~(int)FileAttributes.System) | (int)FileAttributes.Directory));
                        }
                    }
                }

                if (record != null)
                {
                    record.DisplayName = null;
                    record.Save();
                }

                try { Directory.SetLastWriteTime(folder, DateTime.Now); }
                catch { }

                Native.NotifyFolder(folder);
                Audit("还原名字", folder, "显示名恢复成真实名");
                return OpResult.Success("已把显示名恢复成真实文件夹名，图标没动。");
            }
            catch (UnauthorizedAccessException)
            {
                return OpResult.Fail("没有权限修改该文件夹。");
            }
            catch (Exception ex)
            {
                return OpResult.Fail("还原名字失败：" + ex.Message);
            }
        }

        /// <summary>只把图标恢复成默认，显示名和其它内容不动。</summary>
        public static OpResult RestoreIconOnly(string folderPath)
        {
            string folder = NormalizeFolder(folderPath);
            if (folder == null) return OpResult.Fail("请先选择文件夹。");
            if (!Directory.Exists(folder)) return OpResult.Fail("文件夹不存在：" + folder);

            string iniFile = Path.Combine(folder, "desktop.ini");
            FolderRecord record = FolderRecord.Load(folder);

            try
            {
                if (File.Exists(iniFile))
                {
                    IniDocument document = IniDocument.Load(iniFile);
                    document.Remove(ShellSection, "IconResource");
                    document.RemoveSectionIfEmpty(ShellSection);

                    if (document.HasContent())
                    {
                        ClearReadOnly(iniFile);
                        document.Save(iniFile);
                        File.SetAttributes(iniFile, FileAttributes.Hidden | FileAttributes.System);
                    }
                    else
                    {
                        File.Delete(iniFile);
                        if (record != null && record.FolderOriginalAttributes >= 0
                            && (record.FolderOriginalAttributes & (int)FileAttributes.System) == 0)
                        {
                            int attributes = (int)File.GetAttributes(folder);
                            File.SetAttributes(
                                folder,
                                (FileAttributes)((attributes & ~(int)FileAttributes.System) | (int)FileAttributes.Directory));
                        }
                    }
                }

                if (record != null && !string.IsNullOrEmpty(record.IconStoredPath)
                    && (IsInsideIconsDir(record.IconStoredPath) || IsPortableIconFile(folder, record.IconStoredPath)))
                {
                    TryDeleteFile(record.IconStoredPath);
                }
                CleanupPortableIcons(folder, null);

                if (record != null)
                {
                    record.IconStoredPath = null;
                    record.Save();
                }

                try { Directory.SetLastWriteTime(folder, DateTime.Now); }
                catch { }

                Native.NotifyFolder(folder);
                Audit("还原图标", folder, "图标恢复成默认");
                return OpResult.Success("已把图标恢复成默认，显示名没动。");
            }
            catch (UnauthorizedAccessException)
            {
                return OpResult.Fail("没有权限修改该文件夹。");
            }
            catch (Exception ex)
            {
                return OpResult.Fail("还原图标失败：" + ex.Message);
            }
        }

        /// <summary>还原到应用前的状态：恢复备份的 desktop.ini（或删除本工具创建的），并清除本工具设置的文件夹属性。</summary>
        public static OpResult Restore(string folderPath)
        {
            string folder = NormalizeFolder(folderPath);
            if (folder == null) return OpResult.Fail("请先选择文件夹。");
            if (!Directory.Exists(folder)) return OpResult.Fail("文件夹不存在：" + folder);

            string iniFile = Path.Combine(folder, "desktop.ini");
            FolderRecord record = FolderRecord.Load(folder);
            bool hadRecord = record != null;

            try
            {
                bool restoredFromBackup = false;
                bool iniDeleted = false;
                if (hadRecord
                    && record.IniExisted
                    && !string.IsNullOrEmpty(record.BackupIniPath)
                    && File.Exists(record.BackupIniPath))
                {
                    ClearReadOnly(iniFile);
                    IniDocument.WriteAllBytes(iniFile, File.ReadAllBytes(record.BackupIniPath));
                    if (record.IniOriginalAttributes >= 0)
                    {
                        File.SetAttributes(iniFile, (FileAttributes)record.IniOriginalAttributes);
                    }
                    restoredFromBackup = true;
                }
                else if (File.Exists(iniFile))
                {
                    IniDocument document = IniDocument.Load(iniFile);
                    document.Remove(ShellSection, "IconResource");
                    document.Remove(ShellSection, "LocalizedResourceName");
                    document.RemoveSectionIfEmpty(ShellSection);

                    ClearReadOnly(iniFile);
                    if (document.HasContent())
                    {
                        document.Save(iniFile);
                        File.SetAttributes(iniFile, FileAttributes.Hidden | FileAttributes.System);
                    }
                    else
                    {
                        File.Delete(iniFile);
                        iniDeleted = true;
                    }
                }

                if (hadRecord && record.FolderOriginalAttributes >= 0)
                {
                    int currentAttributes = (int)File.GetAttributes(folder);
                    if ((record.FolderOriginalAttributes & (int)FileAttributes.System) == 0
                        && (currentAttributes & (int)FileAttributes.System) != 0)
                    {
                        File.SetAttributes(
                            folder,
                            (FileAttributes)((currentAttributes & ~(int)FileAttributes.Directory) & ~(int)FileAttributes.System));
                    }
                }

                if (hadRecord)
                {
                    string storedIcon = record.IconStoredPath;
                    string backupDir = FolderRecord.BackupDir(folder);
                    if (!string.IsNullOrEmpty(storedIcon)
                        && (IsInsideIconsDir(storedIcon) || IsPortableIconFile(folder, storedIcon)))
                    {
                        TryDeleteFile(storedIcon);
                    }
                    CleanupPortableIcons(folder, null);
                    try
                    {
                        if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);
                    }
                    catch
                    {
                    }
                    record.Delete();
                }
                else if (iniDeleted)
                {
                    // 没有记录（换电脑 / 数据目录丢过）时，desktop.ini 是本工具写的，文件夹的“系统”属性也一起清掉
                    int attributes = (int)File.GetAttributes(folder);
                    if ((attributes & (int)FileAttributes.System) != 0)
                    {
                        File.SetAttributes(
                            folder,
                            (FileAttributes)((attributes & ~(int)FileAttributes.System) | (int)FileAttributes.Directory));
                    }
                }

                // 不管有没有记录，都清掉便携模式留在文件夹里的隐藏图标
                CleanupPortableIcons(folder, null);

                try { Directory.SetLastWriteTime(folder, DateTime.Now); }
                catch { }

                Native.NotifyFolder(folder);
                Audit("还原", folder, restoredFromBackup ? "已恢复原始 desktop.ini" : "已清除本工具写入的自定义项");

                if (!hadRecord)
                {
                    return OpResult.Success("未找到本工具的应用记录，已清除 desktop.ini 中的图标 / 名称项。文件夹原有的“系统 / 只读”属性未被改动。");
                }
                return OpResult.Success(restoredFromBackup
                    ? "已还原：desktop.ini 已恢复为应用前的原始内容，并清除了本工具设置的文件夹属性。"
                    : "已还原：已删除本工具写入 desktop.ini 的自定义项，并清除了本工具设置的文件夹属性。");
            }
            catch (UnauthorizedAccessException)
            {
                return OpResult.Fail("没有权限修改该文件夹，还原失败。可尝试以管理员身份运行。");
            }
            catch (Exception ex)
            {
                return OpResult.Fail("还原失败：" + ex.Message);
            }
        }

        /// <summary>把 IconResource 的值解析成图标文件路径（相对路径按 desktop.ini 所在文件夹解析）。</summary>
        public static string IconResourceToFile(string resource, string folder)
        {
            if (string.IsNullOrEmpty(resource)) return null;
            string value = resource.Trim();
            int comma = value.LastIndexOf(',');
            if (comma > 0)
            {
                int index;
                if (int.TryParse(value.Substring(comma + 1).Trim(), out index))
                {
                    value = value.Substring(0, comma);
                }
            }
            value = value.Trim().Trim('"');
            try
            {
                value = Environment.ExpandEnvironmentVariables(value);
            }
            catch
            {
            }
            if (!string.IsNullOrEmpty(folder) && value.Length > 0 && !Path.IsPathRooted(value))
            {
                value = Path.GetFullPath(Path.Combine(folder, value));
            }
            return value;
        }

        public static bool IsInsideIconsDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string dir = AppPaths.IconsDir.TrimEnd('\\') + "\\";
                return path.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>是否是便携模式放在目标文件夹里的图标文件。</summary>
        public static bool IsPortableIconFile(string folder, string path)
        {
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(path)) return false;
            try
            {
                string full = Path.GetFullPath(path);
                string dir = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
                string parent = Path.GetDirectoryName(full);
                if (parent == null || !string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar), dir, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                return IconLibrary.IsPortableIconName(Path.GetFileName(full));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>删掉文件夹里旧的 .kdddwj*.ico，只保留当前正在使用的那一个。</summary>
        public static void CleanupPortableIcons(string folder, string keep)
        {
            try
            {
                foreach (string file in Directory.GetFiles(folder, IconLibrary.PortableIconSearchPattern))
                {
                    if (!string.Equals(file, keep, StringComparison.OrdinalIgnoreCase)) TryDeleteFile(file);
                }
            }
            catch
            {
            }
        }

        public static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        private static string StoredIconFromResource(string resource, string folder)
        {
            string file = IconResourceToFile(resource, folder);
            if (file == null) return null;
            if (IsInsideIconsDir(file) || IsPortableIconFile(folder, file)) return file;
            return null;
        }

        private static void ClearReadOnly(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                }
            }
            catch
            {
            }
        }

        private static string CleanText(string value, int maxLength)
        {
            if (value == null) return null;
            StringBuilder sb = new StringBuilder(value.Length);
            foreach (char c in value)
            {
                sb.Append(c < 32 ? ' ' : c);
            }
            string text = sb.ToString().Trim();
            if (text.Length == 0) return null;
            if (text.Length > maxLength)
            {
                text = text.Substring(0, maxLength);
                if (text.Length > 0 && char.IsHighSurrogate(text[text.Length - 1]))
                {
                    text = text.Substring(0, text.Length - 1);
                }
                text = text.Trim();
            }
            return text;
        }

        private static void Audit(string action, string folder, string detail)
        {
            try
            {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    + "\t" + action
                    + "\t" + folder
                    + "\t" + detail
                    + "\r\n";
                File.AppendAllText(AppPaths.OperationLog, line, new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }
}
