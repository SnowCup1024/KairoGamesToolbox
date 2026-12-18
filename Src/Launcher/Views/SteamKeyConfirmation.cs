using System.Security.Cryptography;
using System.Text;
using KairosoftGameToolbox.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace KairosoftGameToolbox.Views;

internal static class SteamKeyConfirmation
{
    private static bool KeyPage(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.GetLeftPart(UriPartial.Authority) == "https://steamcommunity.com"
        && uri.AbsolutePath.TrimEnd('/') == "/dev/apikey";

    public static async Task<bool> ShowAsync(XamlRoot root, ulong id, string key)
    {
        var browser = new WebView2 { Height = Math.Clamp(root.Size.Height - 230, 240, 540), HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 340 };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "核对 Steam 密钥归属",
            PrimaryButtonText = "核对", CloseButtonText = "取消", IsPrimaryButtonEnabled = false,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = $"请在 Steam 官方页面登录 {id}。点击核对时，仅在页面内比对账号和密钥。", TextWrapping = TextWrapping.Wrap },
                    browser
                }
            }
        };
        Exception? failure = null;
        bool confirmed = false;
        dialog.Opened += async (_, _) =>
        {
            try { await InitializeAsync(); }
            catch (Exception error)
            {
                failure = error;
                dialog.Hide();
            }
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try { confirmed = await CompareAsync(browser.CoreWebView2); }
            catch (Exception error) { failure = error; }
            finally { deferral.Complete(); }
        };
        try
        {
            var choice = await dialog.ShowAsync();
            if (failure != null) throw new InvalidOperationException("Steam 页面核对失败", failure);
            if (choice != ContentDialogResult.Primary) throw new OperationCanceledException();
            return confirmed;
        }
        finally { browser.Close(); }

        async Task InitializeAsync()
        {
            var env = await CoreWebView2Environment.CreateWithOptionsAsync(null, Path.Combine(AppPaths.Root, "Cache", "SteamVerification"), null);
            if (!browser.IsLoaded) return;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await browser.EnsureCoreWebView2Async(env, options);
            if (!browser.IsLoaded) return;
            var web = browser.CoreWebView2;
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.Settings.IsGeneralAutofillEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.NavigationStarting += (_, e) =>
            {
                dialog.IsPrimaryButtonEnabled = false;
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) || target.Scheme != "https" ||
                    !(target.Host is "steamcommunity.com" or "steampowered.com" ||
                      target.Host.EndsWith(".steampowered.com", StringComparison.Ordinal)))
                    e.Cancel = true;
            };
            web.NavigationCompleted += (_, e) => dialog.IsPrimaryButtonEnabled = e.IsSuccess && KeyPage(web.Source);
            web.Navigate("https://steamcommunity.com/dev/apikey");
        }

        async Task<bool> CompareAsync(CoreWebView2 web)
        {
            if (!KeyPage(web.Source)) return false;

            // 不将输入的密钥传给网页，也不向应用返回页面上的密钥、Cookie 或登录凭据。
            var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(key.ToUpperInvariant())));
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            web.WebMessageReceived += (_, e) =>
            {
                if (KeyPage(e.Source)) result.TrySetResult(e.WebMessageAsJson == "true");
            };
            await web.ExecuteScriptAsync($$"""
                (async () => {
                    if (location.origin !== 'https://steamcommunity.com' || !/^\/dev\/apikey\/?$/.test(location.pathname)) return;
                    const send = value => chrome.webview.postMessage(value);
                    const user = document.querySelector('#application_config')?.dataset.userinfo;
                    const account = window.g_steamID || (user && JSON.parse(user).steamid);
                    const line = document.querySelector('#bodyContents_ex p')?.textContent || '';
                    const match = line.match(/\b[a-f0-9]{32}\b/i);
                    if (account !== '{{id}}' || !match) return send(false);
                    const data = new TextEncoder().encode(match[0].toUpperCase());
                    const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', data));
                    send(Array.from(hash, n => n.toString(16).padStart(2,'0')).join('') === '{{digest}}');
                })();
                """);
            return await result.Task.WaitAsync(TimeSpan.FromSeconds(4));
        }
    }
}
