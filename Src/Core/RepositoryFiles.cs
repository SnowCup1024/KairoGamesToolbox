namespace KairosoftGameToolbox.Core;

public static class RepositoryFiles
{
    private const string Repo = "SnowCup1024/KairoGamesToolbox";
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024
    };

    public static async Task<byte[]?> ReadAsync(string path, CancellationToken token, bool optional = false, bool refresh = false)
    {
        string query = refresh ? $"?t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" : "";
        try
        {
            return await Fetch($"https://raw.githubusercontent.com/{Repo}/main/{path}{query}", token).ConfigureAwait(false);
        }
        catch (HttpRequestException missing) when (optional && !refresh && missing.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException)
        {
            try
            {
                return await Fetch($"https://api.github.com/repos/{Repo}/contents/{path}?ref=main", token).ConfigureAwait(false);
            }
            catch (HttpRequestException missing) when (optional && missing.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }
        }
    }

    private static async Task<byte[]> Fetch(string url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("KairoGamesToolbox/2.0");
        request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
    }
}
