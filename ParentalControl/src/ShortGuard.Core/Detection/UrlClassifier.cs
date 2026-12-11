namespace ShortGuard.Core.Detection;

/// <summary>The short-video platforms ShortGuard tracks.</summary>
/// <remarks>The numbers are saved in the database: never change or reuse them.</remarks>
public enum Platform
{
    None = 0,
    YouTubeShorts = 1,
    InstagramReels = 2,
    TikTok = 3,
    Dailymotion = 4,
}

/// <summary>
/// Decides whether a web address is a short-video page.
/// Pure logic with no Windows dependencies, so it is fully covered by unit tests.
/// </summary>
public static class UrlClassifier
{
    /// <summary>Classifies the text shown in a browser address bar.</summary>
    /// <param name="addressBarText">
    /// Text as shown by the browser, e.g. "youtube.com/shorts/abc" (Chrome hides "https://")
    /// or "https://www.youtube.com/shorts/abc".
    /// </param>
    public static Platform Classify(string? addressBarText)
    {
        if (!TryParse(addressBarText, out var uri))
            return Platform.None;

        var host = uri.Host.ToLowerInvariant();
        var path = uri.AbsolutePath.ToLowerInvariant();

        if (IsDomain(host, "youtube.com") && path.StartsWith("/shorts"))
            return Platform.YouTubeShorts;

        if (IsDomain(host, "instagram.com") &&
            (path.StartsWith("/reels") || path.StartsWith("/reel/")))
            return Platform.InstagramReels;

        // TikTok is a short-video site throughout, so every page counts.
        if (IsDomain(host, "tiktok.com"))
            return Platform.TikTok;

        if (IsDomain(host, "dailymotion.com") && path.StartsWith("/video/"))
            return Platform.Dailymotion;

        return Platform.None;
    }

    /// <summary>Where the browser is sent when a limit is reached.</summary>
    public static string HomeUrl(Platform platform) => platform switch
    {
        Platform.YouTubeShorts => "https://www.youtube.com/",
        Platform.InstagramReels => "https://www.instagram.com/",
        // TikTok has no "safe" area, so the user is sent to a neutral page.
        Platform.TikTok => "https://www.google.com/",
        Platform.Dailymotion => "https://www.dailymotion.com/",
        _ => throw new ArgumentOutOfRangeException(nameof(platform)),
    };

    public static string DisplayName(Platform platform) => platform switch
    {
        Platform.YouTubeShorts => "YouTube Shorts",
        Platform.InstagramReels => "Instagram Reels",
        Platform.TikTok => "TikTok",
        Platform.Dailymotion => "Dailymotion video",
        _ => "Normal browsing",
    };

    /// <summary>True for the domain itself and any subdomain (www., m., etc.).</summary>
    private static bool IsDomain(string host, string domain) =>
        host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);

    private static bool TryParse(string? text, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        text = text.Trim();

        // Search terms typed into the address bar contain spaces; they are not URLs.
        if (text.Contains(' '))
            return false;

        if (!text.Contains("://"))
            text = "https://" + text;

        return Uri.TryCreate(text, UriKind.Absolute, out uri!)
               && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
               && uri.Host.Contains('.');
    }
}
