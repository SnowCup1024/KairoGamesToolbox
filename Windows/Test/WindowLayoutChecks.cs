using KairosoftGameToolbox.Services;

static class WindowLayoutChecks
{
    public static void Run(Action<string, bool> check)
    {
        check("正常工作区保留 1280×720 最小窗口", WindowLayout.MinimumSize(1920, 1040) == (1280, 720));
        check("低分辨率最小窗口不越过工作区", WindowLayout.MinimumSize(1024, 700) == (1024, 700));
        check("仅高度不足时保留最小宽度", WindowLayout.MinimumSize(1920, 680) == (1280, 680));
        foreach (var viewport in new[] { (1280d, 812d), (1280d, 672d), (800d, 552d), (640d, 432d), (400d, 797d), (1536d, 800d) })
        {
            var fit = WindowLayout.Fit(viewport.Item1, viewport.Item2);
            check($"布局适应可用空间且缩小不超过 10% {viewport}", fit.Scale >= 0.9 && fit.Scale <= 1
                && Math.Abs(fit.Width * fit.Scale - viewport.Item1) < 0.001
                && Math.Abs(fit.Height * fit.Scale - viewport.Item2) < 0.001);
        }
        check("窄长窗口减少布局宽度而不把文字缩成缩略图", WindowLayout.Fit(400, 797).Width < 500 && WindowLayout.Fit(400, 797).Scale == 0.9);
        check("正常分辨率不放大内容", WindowLayout.Fit(1280, 812).Scale == 1);
        check("无尺寸时不设置异常布局", WindowLayout.Fit(0, 0) == (0d, 0d, 1d) && WindowLayout.Fit(double.NaN, 700).Width == 0);
    }
}
