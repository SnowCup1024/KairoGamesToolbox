using System.Text;

namespace KairosoftGameToolbox.Core;

public static class BetaLog
{
    private static readonly Lock Gate = new();

    public static void Write(string stage, Exception? error = null)
    {
        if (!ProductVersion.IsBeta) return;
        try
        {
            var entry = new StringBuilder($"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{ProductVersion.Internal}] PID {Environment.ProcessId} {stage}");
            for (var cause = error; cause != null; cause = cause.InnerException)
            {
                entry.AppendLine().Append($"{cause.GetType().FullName} 0x{cause.HResult:X8}");
                // 文件和网络错误可能带有路径、账号或请求参数，只保留界面解析错误的原文。
                if (cause.GetType().Name == "XamlParseException") entry.Append(' ').Append(cause.Message);
                entry.AppendLine().Append(cause.StackTrace);
            }

            lock (Gate)
            {
                var root = Directory.CreateDirectory(AppPaths.Root);
                AppPaths.CheckDirectory(root.FullName);
                var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "Logs"));
                AppPaths.CheckDirectory(folder.FullName);
                var file = new FileInfo(Path.Combine(folder.FullName, "Beta.log"));
                if (file.Exists && file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                if (file.Exists && file.Length >= 1024 * 1024)
                    file.MoveTo(Path.Combine(folder.FullName, "Beta.previous.log"), true);
                File.AppendAllText(Path.Combine(folder.FullName, "Beta.log"), entry.AppendLine().ToString());
            }
        }
        catch (Exception) { /* 诊断失败不能掩盖原异常或阻止启动。 */ }
    }
}
