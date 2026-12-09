using Helm.Core.Desktop;

namespace Helm.Tests;

public sealed class BrowserSiteDomainTests
{
    [Theory]
    [InlineData("https://www.facebook.com/me", "facebook.com")]
    [InlineData("https://m.facebook.com/x", "facebook.com")]
    [InlineData("https://www.bilibili.com/video/BV1", "bilibili.com")]
    [InlineData("bilibili.com", "bilibili.com")]
    [InlineData("https://accounts.google.com/signin", "google.com")]
    [InlineData("https://news.bbc.co.uk/sport", "bbc.co.uk")]
    [InlineData("https://shop.example.com.vn/cart", "example.com.vn")]
    [InlineData("https://example.com.vn/cart", "example.com.vn")]
    [InlineData("http://sub.deep.example.com/", "example.com")]
    public void The_registrable_domain_is_what_a_site_is_remembered_by(string url, string domain) =>
        Assert.Equal(domain, Helm.Core.Desktop.BrowserSites.RegistrableDomain(url));

    [Theory]
    [InlineData("edge://settings")]
    [InlineData("chrome://newtab")]
    [InlineData("about:blank")]
    [InlineData("file:///C:/notes.html")]
    [InlineData("http://localhost:3000/")]
    [InlineData("http://192.168.1.1/admin")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_page_with_no_site_of_its_own_gives_nothing(string url) =>
        Assert.Null(Helm.Core.Desktop.BrowserSites.RegistrableDomain(url));
}
