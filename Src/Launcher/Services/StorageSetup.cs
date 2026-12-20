using KairosoftGameToolbox.Core;
using Microsoft.Win32;
using System.IO.Compression;

namespace KairosoftGameToolbox.Services;

internal static class StorageSetup
{
    // 标记独立于数据目录。清缓存、恢复默认设置和日常升版都不能触发再次归档。
    public static void Initialize()
    {
        using var gate = new Mutex(false, @"Local\KairoGamesToolbox.StorageSetup");
        try { gate.WaitOne(); }
        catch (AbandonedMutexException) { /* 上次初始化中断，重新检查完成标记。 */ }
        try
        {
            using var state = Registry.CurrentUser.CreateSubKey(@"Software\KairoGamesToolbox");
            var root = AppPaths.Root;
            Directory.CreateDirectory(root);
            AppPaths.CheckDirectory(root);
            if (state.GetValue("StorageInitialized") is not 1)
            {
                ArchiveLegacy(root);
                // 仅首次初始化清理可再下载的图片，拒绝通过链接删除目录外的文件。
                var covers = AppPaths.Covers;
                if (Directory.Exists(covers))
                {
                    AppPaths.CheckDirectory(Path.Combine(root, "Cache"));
                    AppPaths.CheckDirectory(covers);
                    try { Directory.Delete(covers, recursive: true); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        BetaLog.Write("首次初始化未能完全清除图片缓存", error);
                    }
                }
                state.SetValue("StorageInitialized", 1);
            }
            foreach (var name in new[] { "Settings", "Cache", @"Cache\Catalog", @"Cache\Covers" })
            {
                var path = Path.Combine(root, name);
                Directory.CreateDirectory(path);
                AppPaths.CheckDirectory(path);
            }
        }
        finally { gate.ReleaseMutex(); }
    }

    private static void ArchiveLegacy(string root)
    {
        // 保留原文件；旧归档不再嵌套，跳过指向其他目录的链接。
        var covers = AppPaths.Covers;
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        IEnumerable<FileInfo> Enumerate(DirectoryInfo directory)
        {
            foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
            {
                if (entry is DirectoryInfo child)
                {
                    if (child.FullName.Equals(covers, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var nested in Enumerate(child)) yield return nested;
                }
                else if (entry is FileInfo file && !(directory.FullName == root
                    && file.Name.StartsWith("legacy-", StringComparison.OrdinalIgnoreCase)
                    && file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)))
                    yield return file;
            }
        }
        var files = Enumerate(new DirectoryInfo(root)).ToArray();
        if (files.Length == 0) return;
        var target = Path.Combine(root, $"legacy-{DateTime.Now:yyyyMMddHHmmss}.zip");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                foreach (var file in files)
                    zip.CreateEntryFromFile(file.FullName, Path.GetRelativePath(root, file.FullName), CompressionLevel.Fastest);
            File.Move(temp, target);
        }
        finally { File.Delete(temp); }
    }
}
