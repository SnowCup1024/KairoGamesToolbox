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
        var files = new DirectoryInfo(root).EnumerateFiles("*", new EnumerationOptions
        {
            RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false
        }).Where(f => !(f.DirectoryName == root && f.Name.StartsWith("legacy-", StringComparison.OrdinalIgnoreCase)
            && f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))).ToArray();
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
