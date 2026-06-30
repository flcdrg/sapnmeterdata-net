using System.Text.Json;
using System.Text.Json.Nodes;
using SaPowerNetworksMeterData;

namespace SaPowerNetworksMeterData.Tests;

public class SalesforceDataKeysTests
{
    private const string SampleJson = """
        {
          "vf": { "vid": "066AB0000001" },
          "service": "apexremote",
          "actions": {
            "CADAccountPageController": {
              "ms": [
                {
                  "name": "getNMIAssignments",
                  "len": 1,
                  "ns": "",
                  "ver": 47,
                  "csrf": "CSRF_TOKEN_VALUE",
                  "authorization": "AUTH_TOKEN_VALUE"
                }
              ]
            }
          }
        }
        """;

    [Fact]
    public void ResolveMethod_ExtractsContext()
    {
        var ctx = SalesforceDataKeys.ResolveMethod(SampleJson, "getNMIAssignments");

        Assert.Equal("CADAccountPageController", ctx.Action);
        Assert.Equal("apexremote", ctx.Service);
        Assert.Equal("066AB0000001", ctx.Vid);
        Assert.Equal("CSRF_TOKEN_VALUE", ctx.Csrf);
        Assert.Equal("AUTH_TOKEN_VALUE", ctx.Authorization);
        Assert.Equal("", ctx.Ns);
        Assert.Equal("47", ctx.Ver);
    }

    [Fact]
    public void ResolveMethod_ThrowsWhenMethodMissing()
    {
        Assert.Throws<AuthException>(() => SalesforceDataKeys.ResolveMethod(SampleJson, "doesNotExist"));
    }

    [Fact]
    public void ResolveMethod_WhenMethodInMultipleActions_PicksLastAction()
    {
        // The portal exposes the same method under multiple controllers; the last action key
        // carries the correct account context, so resolution must pick it.
        const string json =
            "{\"vf\":{\"vid\":\"v\"},\"actions\":{" +
            "\"CADLandingPageController\":{\"ms\":[{\"name\":\"getNMIAssignments\",\"ver\":35.0,\"csrf\":\"L\",\"authorization\":\"LA\",\"ns\":\"\"}]}," +
            "\"CADAccountPageController\":{\"ms\":[{\"name\":\"getNMIAssignments\",\"ver\":35.0,\"csrf\":\"A\",\"authorization\":\"AA\",\"ns\":\"\"}]}" +
            "},\"service\":\"apexremote\"}";

        var ctx = SalesforceDataKeys.ResolveMethod(json, "getNMIAssignments");

        Assert.Equal("CADAccountPageController", ctx.Action);
        Assert.Equal("A", ctx.Csrf);
        Assert.Equal("AA", ctx.Authorization);
    }

    [Fact]
    public void BuildRpcBody_WithNullData_ProducesExpectedShape()
    {
        var ctx = SalesforceDataKeys.ResolveMethod(SampleJson, "getNMIAssignments");

        var body = Login.BuildRpcBody(ctx, "getNMIAssignments", null);

        Assert.Equal("CADAccountPageController", (string?)body["action"]);
        Assert.Equal("getNMIAssignments", (string?)body["method"]);
        Assert.Equal("rpc", (string?)body["type"]);
        Assert.Equal(1, (int)body["tid"]!);
        Assert.Null(body["data"]);

        var ctxNode = body["ctx"]!.AsObject();
        Assert.Equal("CSRF_TOKEN_VALUE", (string?)ctxNode["csrf"]);
        Assert.Equal("066AB0000001", (string?)ctxNode["vid"]);
        Assert.Equal(47, (int)ctxNode["ver"]!);
        Assert.Equal("AUTH_TOKEN_VALUE", (string?)ctxNode["authorization"]);
    }

    [Fact]
    public void BuildRpcBody_WithData_SerialisesArray()
    {
        var ctx = SalesforceDataKeys.ResolveMethod(SampleJson, "getNMIAssignments");
        var data = new object?[] { 1234567890L, "SAPN", 0 };

        var body = Login.BuildRpcBody(ctx, "downloadNMIData", data);
        var array = body["data"]!.AsArray();

        Assert.Equal(3, array.Count);
        Assert.Equal(1234567890L, (long)array[0]!);
        Assert.Equal("SAPN", (string?)array[1]);
        Assert.Equal(0, (int)array[2]!);
    }

    [Fact]
    public void BuildRpcBody_DecimalVer_IsEmittedAsNumberNotString()
    {
        // The portal sometimes provides 'ver' as a decimal (e.g. 47.0). Salesforce rejects it
        // unless sent as a numeric (BigDecimal) value.
        const string json =
            "{\"vf\":{\"vid\":\"v\"},\"actions\":{\"Ctrl\":{\"ms\":[" +
            "{\"name\":\"m\",\"ns\":\"\",\"ver\":47.0,\"csrf\":\"C\",\"authorization\":\"A\"}]}}," +
            "\"service\":\"apexremote\"}";
        var ctx = SalesforceDataKeys.ResolveMethod(json, "m");

        var body = Login.BuildRpcBody(ctx, "m", null);
        var ver = body["ctx"]!["ver"]!;

        Assert.Equal(System.Text.Json.JsonValueKind.Number, ver.GetValueKind());
        // A whole-number decimal (47.0) is emitted as an integer (47), matching the browser.
        Assert.Equal(47, ver.GetValue<int>());
    }
}
