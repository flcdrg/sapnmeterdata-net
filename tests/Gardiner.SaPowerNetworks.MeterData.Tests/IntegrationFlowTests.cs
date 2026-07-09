using System.Net;
using System.Text.Json;

namespace Gardiner.SaPowerNetworks.MeterData.Tests;

public class IntegrationFlowTests
{
    [Fact]
    public async Task FullFlow_LoginGetNmisAndFetchData()
    {
        using var handler = new MockPortalHandler();
        var ct = TestContext.Current.CancellationToken;
        using var login = await Login.CreateAsync("user@example.com", "secret", handler, cancellationToken: ct);

        var nmis = await login.GetNmisAsync(ct);
        Assert.Equal(["1234567890"], nmis);

        var table = await login.GetAllDataAsync(new DateTime(2025, 6, 10), new DateTime(2025, 6, 12), ct);

        var channel = Assert.Single(table.Channels);
        Assert.Equal(new ChannelKey("1234567890", "E1"), channel);
        Assert.Equal(48, table.RowCount);
        Assert.Equal(2.5, table[new DateTime(2025, 6, 10, 0, 0, 0), channel]);
    }

    [Fact]
    public async Task Login_ThrowsWhenViewStateInvalid()
    {
        using var handler = new MockPortalHandler { ReturnInvalidViewState = true };

        await Assert.ThrowsAsync<LoginException>(
            () => Login.CreateAsync("user@example.com", "secret", handler, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Meter_DownloadDetailedCsv_ReturnsRawNem12Shape()
    {
        using var handler = new MockPortalHandler();
        var ct = TestContext.Current.CancellationToken;
        using var login = await Login.CreateAsync("user@example.com", "secret", handler, cancellationToken: ct);

        var meter = new Meter("1234567890", login);
        var csv = await meter.DownloadDetailedCsvAsync(new DateTime(2025, 6, 10), new DateTime(2025, 6, 12), ct);

        var lines = csv.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.True(lines[0].StartsWith("100,") || lines[0].StartsWith("200,"));
        Assert.Contains(lines, static l => l.StartsWith("200,"));
        Assert.Contains(lines, static l => l.StartsWith("300,"));
        Assert.Equal("900", lines[^1]);
    }

    private sealed class MockPortalHandler : HttpMessageHandler
    {
        public bool ReturnInvalidViewState { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return url switch
            {
                _ when url.Contains("/meterdata/CADSiteLogin") && request.Method == HttpMethod.Get
                    => Ok(LoginPage()),
                _ when url.Contains("/meterdata/CADSiteLogin")
                    => Ok("var x = window.location.handleRedirect('https://customer.portal.sapowernetworks.com.au/landing'); } done"),
                _ when url.EndsWith("/landing")
                    => Ok("ok"),
                _ when url.Contains("/meterdata/apex/cadenergydashboard")
                    => Ok(DataKeysPage()),
                _ when url.Contains("/meterdata/CADRequestMeterData")
                    => Ok(DataKeysPage()),
                _ when url.EndsWith("/apexremote")
                    => Ok(RpcResponse(body!)),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        private string LoginPage()
        {
            var viewState = ReturnInvalidViewState ? "BAD" : "i:1234";
            return $"""
                <html><body><form>
                <input type="hidden" id="com.salesforce.visualforce.ViewState" value="{viewState}" />
                <input type="hidden" id="com.salesforce.visualforce.ViewStateMAC" value="AGV9999" />
                </form></body></html>
                """;
        }

        private static string DataKeysPage()
        {
            // Note: root JSON property order places "service" last so the page text ends in `"}));`,
            // matching the slicing logic the portal relies on.
            const string json =
                "{\"vf\":{\"vid\":\"06632\"}," +
                "\"actions\":{\"Ctrl\":{\"ms\":[" +
                "{\"name\":\"getNmiAssignments\",\"len\":1,\"ns\":\"\",\"ver\":47,\"csrf\":\"C\",\"authorization\":\"A\"}," +
                "{\"name\":\"downloadNMIData\",\"len\":7,\"ns\":\"\",\"ver\":47,\"csrf\":\"C\",\"authorization\":\"A\"}" +
                "]}}," +
                "\"service\":\"apexremote\"}";
            return $"<html><script>Manager.add(new RemotingProviderImpl({json}));</script></html>";
        }

        private static string RpcResponse(string requestBody)
        {
            using var doc = JsonDocument.Parse(requestBody);
            var method = doc.RootElement.GetProperty("method").GetString();

            if (method == "getNmiAssignments")
            {
                return "[{\"result\":[{\"NMI__c\":\"1234567890\",\"Company__c\":\"SAPN\"}]}]";
            }

            var values = string.Join(",", Enumerable.Repeat("2.5", 48));
            var csv = string.Join("\\n",
                "100,NEM12,202506121149,SAPN,NEMMCO",
                "200,1234567890,E1E2,E1,E1,N1,METER01,kWh,30,",
                $"300,20250610,{values},A,,,,",
                "900");
            return $"[{{\"result\":{{\"results\":\"{csv}\"}}}}]";
        }

        private static HttpResponseMessage Ok(string content) =>
            new(HttpStatusCode.OK) { Content = new StringContent(content) };
    }
}
