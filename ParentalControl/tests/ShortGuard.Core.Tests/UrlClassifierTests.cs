using ShortGuard.Core.Detection;

namespace ShortGuard.Core.Tests;

public class UrlClassifierTests
{
    [Theory]
    // YouTube Shorts: with and without https://, www., mobile site
    [InlineData("youtube.com/shorts/abc123", Platform.YouTubeShorts)]
    [InlineData("https://www.youtube.com/shorts/abc123", Platform.YouTubeShorts)]
    [InlineData("https://m.youtube.com/shorts/abc123?feature=share", Platform.YouTubeShorts)]
    [InlineData("https://www.youtube.com/shorts", Platform.YouTubeShorts)]
    // Instagram Reels
    [InlineData("instagram.com/reels/C1abc/", Platform.InstagramReels)]
    [InlineData("https://www.instagram.com/reel/C1abc/", Platform.InstagramReels)]
    [InlineData("https://www.instagram.com/reels/", Platform.InstagramReels)]
    // TikTok: any page
    [InlineData("tiktok.com", Platform.TikTok)]
    [InlineData("https://www.tiktok.com/@someone/video/123", Platform.TikTok)]
    [InlineData("https://www.tiktok.com/foryou", Platform.TikTok)]
    // Dailymotion video pages
    [InlineData("https://www.dailymotion.com/video/x8abc", Platform.Dailymotion)]
    [InlineData("dailymotion.com/video/x8abc", Platform.Dailymotion)]
    public void Detects_short_video_pages(string url, Platform expected)
    {
        Assert.Equal(expected, UrlClassifier.Classify(url));
    }

    [Theory]
    // Normal browsing on the same sites must NOT be counted
    [InlineData("https://www.youtube.com/")]
    [InlineData("https://www.youtube.com/watch?v=abc123")]
    [InlineData("https://www.youtube.com/results?search_query=shorts")]
    [InlineData("https://www.youtube.com/@channel/shorts-and-more")] // not under /shorts
    [InlineData("https://www.instagram.com/")]
    [InlineData("https://www.instagram.com/someuser/")]
    [InlineData("https://www.instagram.com/p/C1abc/")]
    [InlineData("https://www.dailymotion.com/")]
    [InlineData("https://www.dailymotion.com/search/cats")]
    // Look-alike domains must NOT match
    [InlineData("https://notyoutube.com/shorts/abc")]
    [InlineData("https://youtube.com.evil.example/shorts/abc")]
    [InlineData("https://mytiktok.com/")]
    // Not URLs
    [InlineData("")]
    [InlineData(null)]
    [InlineData("youtube shorts funny")]
    [InlineData("edge://settings")]
    [InlineData("about:blank")]
    public void Ignores_normal_pages(string? url)
    {
        Assert.Equal(Platform.None, UrlClassifier.Classify(url));
    }

    [Theory]
    [InlineData(Platform.YouTubeShorts)]
    [InlineData(Platform.InstagramReels)]
    [InlineData(Platform.TikTok)]
    [InlineData(Platform.Dailymotion)]
    public void Home_page_is_never_itself_a_short_video_page(Platform platform)
    {
        // Otherwise the redirect would loop forever.
        Assert.Equal(Platform.None, UrlClassifier.Classify(UrlClassifier.HomeUrl(platform)));
    }
}
