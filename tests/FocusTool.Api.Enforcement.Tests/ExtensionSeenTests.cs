using FocusTool.Api.Enforcement;

namespace FocusTool.Api.Enforcement.Tests;

public class ExtensionSeenTests
{
    private const string Edge =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36 Edg/141.0.0.0";

    private const string Chrome =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36";

    private const string Firefox = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:144.0) Gecko/20100101 Firefox/144.0";

    private static readonly DateTimeOffset Noon = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Edge, "edge")]
    [InlineData(Chrome, "chrome")]
    [InlineData(Firefox, null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TheBrowserIsToldFromTheUserAgentWithEdgeCheckedFirst(string? userAgent, string? browser) =>
        Assert.Equal(browser, ExtensionSeen.BrowserFrom(userAgent));

    [Fact]
    public void NothingIsSeenUntilAPlanIsFetched()
    {
        var (edge, chrome) = new ExtensionSeen().LastSeen();

        Assert.Null(edge);
        Assert.Null(chrome);
    }

    [Fact]
    public void EachBrowserKeepsItsOwnLatestFetch()
    {
        var seen = new ExtensionSeen();

        seen.Record(Edge, Noon);
        seen.Record(Chrome, Noon.AddMinutes(1));
        seen.Record(Edge, Noon.AddMinutes(2));

        var (edge, chrome) = seen.LastSeen();
        Assert.Equal(Noon.AddMinutes(2), edge);
        Assert.Equal(Noon.AddMinutes(1), chrome);
    }

    [Fact]
    public void AnotherBrowserChangesNothing()
    {
        var seen = new ExtensionSeen();
        seen.Record(Chrome, Noon);

        seen.Record(Firefox, Noon.AddMinutes(5));
        seen.Record(null, Noon.AddMinutes(5));

        var (edge, chrome) = seen.LastSeen();
        Assert.Null(edge);
        Assert.Equal(Noon, chrome);
    }
}
