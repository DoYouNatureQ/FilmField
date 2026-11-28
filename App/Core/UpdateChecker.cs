using System.Net.Http;
using System.Text.Json;

namespace FilmField.Services;

internal static class UpdateChecker
{
    private const string ApiUrl = "https://api.github.com/repos/DoYouNatureQ/FilmField/releases/latest";

    private static readonly TimeSpan Throttle = TimeSpan.FromHours(24);

    private static int _busy;

    private static readonly HttpClient Http = CreateClient();

    public static string? LatestVersion { get; private set; }

    public static bool HasUpdate => LatestVersion != null && Compare(LatestVersion, AppInfo.Version) > 0;

    public static event Action? Changed;

    public static void StartBackgroundCheck(int delayMs = 30_000, bool bypassThrottle = false)
    {
        var settings = SettingsService.Current;

        if (settings.LatestReleaseVersion is { } cached && Compare(cached, AppInfo.Version) > 0)
        {
            LatestVersion = cached;
            Changed?.Invoke();
        }

        if (!settings.CheckForUpdates)
        {
            return;
        }
        if (!bypassThrottle && settings.LastUpdateCheckAt is { } at && DateTime.UtcNow - at < Throttle)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            if (delayMs > 0)
            {
                await Task.Delay(delayMs);
            }
            await CheckAsync().ConfigureAwait(false);
        });
    }

    public static async Task CheckAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            return;
        }

        try
        {
            using var resp = await Http.GetAsync(ApiUrl).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return;
            }

            using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream).ConfigureAwait(false);
            if (!doc.RootElement.TryGetProperty("tag_name", out var tag) ||
                tag.ValueKind != JsonValueKind.String)
            {
                return;
            }

            string? version = NormalizeVersion(tag.GetString());
            if (string.IsNullOrEmpty(version))
            {
                return;
            }

            var settings = SettingsService.Current;
            settings.LastUpdateCheckAt = DateTime.UtcNow;
            settings.LatestReleaseVersion = Compare(version, AppInfo.Version) > 0 ? version : null;
            SettingsService.Save();

            if (Compare(version, AppInfo.Version) <= 0)
            {
                return;
            }

            LatestVersion = version;
            Changed?.Invoke();
        }
        catch
        {
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.TryParseAdd($"FilmField/{AppInfo.Version}");
        http.DefaultRequestHeaders.Accept.TryParseAdd("application/vnd.github+json");
        return http;
    }

    private static string? NormalizeVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        return value.Trim().TrimStart('v', 'V');
    }

    public static int Compare(string? a, string? b)
    {
        var pa = ParseParts(a);
        var pb = ParseParts(b);
        for (int i = 0; i < pa.Length; i++)
        {
            int c = pa[i].CompareTo(pb[i]);
            if (c != 0)
            {
                return c;
            }
        }
        return 0;
    }

    private static int[] ParseParts(string? value)
    {
        var parts = new int[4];
        if (string.IsNullOrWhiteSpace(value))
        {
            return parts;
        }

        var segments = value.Trim().TrimStart('v', 'V').Split('.');
        for (int i = 0; i < segments.Length && i < parts.Length; i++)
        {
            int.TryParse(segments[i].AsSpan().Trim(), out parts[i]);
        }

        return parts;
    }
}
