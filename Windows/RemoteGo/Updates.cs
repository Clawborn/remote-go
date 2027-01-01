using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace RemoteGo;

/// Looks for a published release that includes a Windows download. Releases can be macOS only.
internal static class Updates
{
    internal const string ReleasesPage = "https://github.com/Clawborn/remote-go/releases";
    private const string Endpoint = "https://api.github.com/repos/Clawborn/remote-go/releases?per_page=20";
    internal sealed record Release(string Tag, string Page, string Notes);

    internal static Version Current => Normalize(typeof(Updates).Assembly.GetName().Version ?? new(0, 0, 0));

    internal static async Task<Release?> Latest()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Remote-Go");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync(Endpoint);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new HttpRequestException("GitHub 暂时限制了请求，请稍后再试。");
        response.EnsureSuccessStatusCode();
        var architecture = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        return Pick(await response.Content.ReadAsStringAsync(), architecture);
    }

    internal static Release? Pick(string json, string architecture)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray()
            .Where(item => !item.GetProperty("draft").GetBoolean() && !item.GetProperty("prerelease").GetBoolean())
            .Where(item => item.GetProperty("assets").EnumerateArray().Any(asset =>
                asset.GetProperty("name").GetString() is { } name && name.Contains("win-" + architecture, StringComparison.OrdinalIgnoreCase)))
            .Select(item => new Release(item.GetProperty("tag_name").GetString() ?? "", item.GetProperty("html_url").GetString() ?? "",
                item.TryGetProperty("body", out var body) ? body.GetString() ?? "" : ""))
            .Where(item => Parse(item.Tag) != null && item.Page == $"{ReleasesPage}/tag/{item.Tag}")
            .MaxBy(item => Parse(item.Tag));
    }

    internal static Version? Parse(string tag)
    {
        var text = tag.StartsWith('v') ? tag[1..] : tag;
        return text.Split('.').Length == 3 && text.All(c => char.IsAsciiDigit(c) || c == '.') && Version.TryParse(text, out var version)
            ? version : null;
    }

    internal static bool IsNewer(string? tag) => tag != null && Parse(tag) is { } version && version > Current;
    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));
}
