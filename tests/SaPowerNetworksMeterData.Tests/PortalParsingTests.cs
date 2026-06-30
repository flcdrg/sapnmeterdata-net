using SaPowerNetworksMeterData;

namespace SaPowerNetworksMeterData.Tests;

public class PortalParsingTests
{
    [Fact]
    public void ExtractHiddenInputValue_ReturnsValueById()
    {
        const string html = """
            <form>
              <input type="hidden" id="com.salesforce.visualforce.ViewState" name="vs" value="i:ABC123" />
              <input type="hidden" id="com.salesforce.visualforce.ViewStateMAC" value="AGVxyz" />
            </form>
            """;

        Assert.Equal("i:ABC123", PortalParsing.ExtractHiddenInputValue(html, "com.salesforce.visualforce.ViewState"));
        Assert.Equal("AGVxyz", PortalParsing.ExtractHiddenInputValue(html, "com.salesforce.visualforce.ViewStateMAC"));
    }

    [Fact]
    public void ExtractHiddenInputValue_HandlesAttributeOrderAndExtraAttributes()
    {
        const string html =
            "<input value=\"i:9\" name=\"x\" id=\"com.salesforce.visualforce.ViewState\" type=\"hidden\">";

        Assert.Equal("i:9", PortalParsing.ExtractHiddenInputValue(html, "com.salesforce.visualforce.ViewState"));
    }

    [Fact]
    public void ExtractHiddenInputValue_ReturnsNullWhenMissing()
    {
        Assert.Null(PortalParsing.ExtractHiddenInputValue("<div></div>", "anything"));
    }

    [Fact]
    public void ExtractRedirectLink_ReturnsLinkBetweenMarkers()
    {
        const string body = "foo bar window.location.handleRedirect('https://example.com/landing?x=1'); } more";

        Assert.Equal("https://example.com/landing?x=1", PortalParsing.ExtractRedirectLink(body));
    }

    [Fact]
    public void ExtractRedirectLink_ReturnsNullWhenMarkerMissing()
    {
        Assert.Null(PortalParsing.ExtractRedirectLink("no redirect here"));
    }

    [Fact]
    public void ExtractVfJson_ReturnsJsonBlob()
    {
        const string response =
            "junk before $Component.handleData({\"vf\":{\"vid\":\"06632\"},\"service\":\"apexremote\"}));  trailing";

        var json = PortalParsing.ExtractVfJson(response);

        Assert.NotNull(json);
        Assert.StartsWith("{\"vf\":{\"vid\":\"06632\"}", json);
        Assert.EndsWith("}", json);
    }

    [Fact]
    public void ExtractVfJson_ReturnsNullWhenMissing()
    {
        Assert.Null(PortalParsing.ExtractVfJson("nothing to see"));
    }
}
