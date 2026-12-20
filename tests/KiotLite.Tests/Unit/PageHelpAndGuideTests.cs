using System.Text;
using System.Text.RegularExpressions;
using KiotLite.Web.Components.Layout;
using KiotLite.Web.Components.Shared;
using KiotLite.Web.Services;

namespace KiotLite.Tests.Unit;

public sealed class PageHelpAndGuideTests
{
    private static readonly Regex BannedTechTermsRegex = new(
        @"\b(BR-\d+|MH-\d+|OPEN-\d+|SKU|COGS|FIFO|UOM|On-hand|Reserved)\b|A/R|A/P|P&L",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Theory]
    [InlineData("/", "dashboard")]
    [InlineData("/dashboard", "dashboard")]
    [InlineData("/menu", "menu")]
    [InlineData("/pos", "pos")]
    [InlineData("/pos/12", "pos")]
    [InlineData("/orders", "orders")]
    [InlineData("/products", "products")]
    [InlineData("/products/create", "product-form")]
    [InlineData("/products/9", "product-form")]
    [InlineData("/inventory/stock-takes", "stock-takes")]
    [InlineData("/purchases", "purchases")]
    [InlineData("/customers", "customers")]
    [InlineData("/suppliers", "suppliers")]
    [InlineData("/cashbook", "cashbook")]
    [InlineData("/reports/pnl", "reports-pnl")]
    [InlineData("/reports/other", "reports-other")]
    [InlineData("/notifications", "notifications")]
    [InlineData("/alerts", "notifications")]
    [InlineData("/settings", "settings")]
    [InlineData("/settings/guide", "settings-guide")]
    [InlineData("/guide", "settings-guide")]
    public void Resolve_MapsAllRoutesToExpectedHelpInfo(string route, string expectedKey)
    {
        var info = PageHelpData.Resolve(route);

        Assert.Equal(expectedKey, info.Key);
        Assert.False(string.IsNullOrWhiteSpace(info.Title));
        Assert.False(string.IsNullOrWhiteSpace(info.Purpose));
        Assert.True(info.Features.Count >= 2, $"Expected at least 2 features for {expectedKey}.");
        Assert.Contains(UserGuideData.Sections, s => s.Id == info.GuideSectionId);
    }

    [Fact]
    public void Resolve_SettingsTabGuideQuery_ReturnsGuideHelp()
    {
        var info = PageHelpData.Resolve("/settings", "?tab=guide");
        Assert.Equal("settings-guide", info.Key);
    }

    [Fact]
    public void NavMenuData_AllMenuHrefsResolveToDedicatedHelp()
    {
        var hrefs = NavMenuData.Groups
            .SelectMany(g => g.Children is null ? [g.Href!] : g.Children.Select(c => c.Href))
            .ToList();

        Assert.NotEmpty(hrefs);
        foreach (var href in hrefs)
        {
            var info = PageHelpData.Resolve(href);
            Assert.NotNull(info);
            Assert.False(string.IsNullOrWhiteSpace(info.Purpose));
        }
    }

    [Fact]
    public void NavMenuData_GuideAndMenuRoutesResolveExpectedActiveState()
    {
        Assert.Equal(("settings", ""), NavMenuData.ResolveActive("settings/guide"));
        Assert.Equal(("settings", ""), NavMenuData.ResolveActive("guide"));
        Assert.Equal(("menu", ""), NavMenuData.ResolveActive("menu"));
    }

    [Fact]
    public void UserGuideData_QuickLookupsPointToValidSectionsAndScreenshotsExistOnDisk()
    {
        var sectionIds = UserGuideData.Sections.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(UserGuideData.Sections.Count, sectionIds.Count);

        foreach (var lookup in UserGuideData.QuickLookups)
        {
            Assert.Contains(lookup.SectionId, sectionIds);
            Assert.StartsWith("/", lookup.Href, StringComparison.Ordinal);
        }

        var webRoot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "src", "KiotLite.Web", "wwwroot"));

        Assert.True(Directory.Exists(webRoot), $"Expected wwwroot at {webRoot}");

        var allShots = UserGuideData.Sections.SelectMany(s => s.Screenshots).ToList();
        Assert.Equal(15, allShots.Count);
        foreach (var shot in allShots)
        {
            var rel = shot.ImageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var filePath = Path.Combine(webRoot, rel);
            Assert.True(File.Exists(filePath), $"Missing guide screenshot: {filePath}");
            Assert.True(new FileInfo(filePath).Length > 10_000, $"Screenshot file seems empty: {filePath}");
        }

        foreach (var sec in UserGuideData.Sections)
        {
            var stepNums = sec.Steps.Select(s => s.Number).ToHashSet();
            var spotNums = sec.Screenshots.SelectMany(sh => sh.Spots).Select(sp => sp.StepNumber).ToHashSet();
            Assert.Equal(stepNums, spotNums);
        }
    }

    [Fact]
    public void UserGuideData_UnaccentedVietnameseSearchMatchesExpectedSections()
    {
        Assert.Contains(UserGuideData.Sections, s => s.Id == "nhap-hang" && UserGuideData.MatchesQuery(s, UserGuideData.NormalizeForSearch("nhap hang")));
        Assert.Contains(UserGuideData.Sections, s => s.Id == "kiem-kho" && UserGuideData.MatchesQuery(s, UserGuideData.NormalizeForSearch("kiem kho")));
        Assert.Contains(UserGuideData.Sections, s => s.Id == "ban-hang" && UserGuideData.MatchesQuery(s, UserGuideData.NormalizeForSearch("zalo")));
        Assert.Contains(UserGuideData.QuickLookups, q => UserGuideData.MatchesQuery(q, UserGuideData.NormalizeForSearch("tra no")));
    }

    [Fact]
    public void UserFacingHelpAndGuideText_ContainsNoBannedTechnicalJargon()
    {
        foreach (var page in PageHelpData.AllPages)
        {
            AssertNoBannedTerms(page.Title);
            AssertNoBannedTerms(page.Purpose);
            foreach (var f in page.Features)
            {
                AssertNoBannedTerms(f.Name);
                AssertNoBannedTerms(f.Description);
            }
            foreach (var t in page.Tips)
            {
                AssertNoBannedTerms(t);
            }
        }

        foreach (var lookup in UserGuideData.QuickLookups)
        {
            AssertNoBannedTerms(lookup.Need);
            AssertNoBannedTerms(lookup.MenuPath);
        }

        foreach (var sec in UserGuideData.Sections)
        {
            AssertNoBannedTerms(sec.NavTitle);
            AssertNoBannedTerms(sec.Title);
            AssertNoBannedTerms(sec.WhereToGo);
            AssertNoBannedTerms(sec.Summary);
            foreach (var step in sec.Steps)
            {
                AssertNoBannedTerms(step.Action);
                AssertNoBannedTerms(step.Detail);
            }
            AssertNoBannedTerms(sec.Example);
            AssertNoBannedTerms(sec.Tip);
        }
    }

    [Fact]
    public void BuildUserGuidePdfBytes_GeneratesValidPdfWithScreenshots()
    {
        var webRoot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "src", "KiotLite.Web", "wwwroot"));
        var contentRoot = Path.GetFullPath(Path.Combine(webRoot, ".."));

        var pdfBytes = PrintExportService.BuildUserGuidePdfBytes(webRoot, contentRoot);

        Assert.True(pdfBytes.Length > 200_000, $"Expected guide PDF with screenshots, got {pdfBytes.Length} bytes.");
        var header = Encoding.ASCII.GetString(pdfBytes, 0, 5);
        Assert.Equal("%PDF-", header);
    }

    private static void AssertNoBannedTerms(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var match = BannedTechTermsRegex.Match(text);
        Assert.False(match.Success, $"Found banned technical term '{match.Value}' in user-facing text: {text}");
    }
}
