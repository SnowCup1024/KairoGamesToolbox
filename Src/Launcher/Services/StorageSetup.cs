using KairosoftGameToolbox.Core;
using Microsoft.Win32;

namespace KairosoftGameToolbox.Services;

internal static class StorageSetup
{
    // 标记独立于数据目录。清缓存、恢复默认设置和日常升版都不能触发再次清理。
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
                if (Environment.ProcessPath?.StartsWith(root + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase) == true)
                    throw new IOException("请将工具箱移到应用数据目录之外再启动。");
                ClearContents(new DirectoryInfo(root));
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

    private static void ClearContents(DirectoryInfo directory)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            // 只移除链接本身，绝不沿链接进入外部目录。
            if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                if (entry is DirectoryInfo child) ClearContents(child);
                if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
                    entry.Attributes &= ~FileAttributes.ReadOnly;
            }
            entry.Delete();
        }
    }
}
