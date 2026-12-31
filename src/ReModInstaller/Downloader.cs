using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ReModInstaller;

public static class Downloader
{
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; ReModInstaller)");
        return client;
    }

    public static string ParseRebirthPage(string html)
    {
        var link = Regex.Match(html, "data-downloadurl=\"(https://classicrebirth\\.com/[^\"]+)\"");
        if (!link.Success) throw new InvalidDataException("Classic REbirth page layout not recognised.");
        return WebUtility.HtmlDecode(link.Groups[1].Value);
    }

    /// <summary>
    /// Finds a file the user downloaded in their browser, matched by the published MD5.
    /// ModDB puts a bot check in front of automated clients, so the app does not fetch from it.
    /// </summary>
    public static async Task<string?> FindAsync(Mod mod, string folder)
    {
        if (!Directory.Exists(folder)) return null;
        // Browsers and ModDB add suffixes such as " (1)" or ".4", so match on the start of the name.
        var pattern = Path.GetFileNameWithoutExtension(mod.File) + "*" + Path.GetExtension(mod.File);
        foreach (var path in Directory.EnumerateFiles(folder, pattern))
            if (await MatchesAsync(mod, path))
                return path;
        return null;
    }

    public static async Task<bool> MatchesAsync(Mod mod, string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await MD5.HashDataAsync(stream)).Equals(mod.Md5, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Downloads a Classic REbirth archive into the cache folder and returns its path.</summary>
    public static async Task<string> GetRebirthAsync(Mod mod, string cache, Action<string> log)
    {
        Directory.CreateDirectory(cache);
        log($"Downloading {mod.Game} {mod.Name}...");
        var url = ParseRebirthPage(await Http.GetStringAsync(mod.Page));
        using var request = new HttpRequestMessage(HttpMethod.Get, url) { Headers = { Referrer = new Uri(mod.Page) } };
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        // No published checksum, so it is fetched again on every install.
        var target = Path.Combine(cache, Guid.NewGuid() + ".archive");
        await using (var file = File.Create(target))
            await response.Content.CopyToAsync(file);
        return target;
    }
}
