using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// An authenticated session against the SA Power Networks customer portal. Use
/// <see cref="CreateAsync"/> to perform the login handshake.
/// </summary>
public sealed class Login : IDisposable
{
    private const string BaseUrl = "https://customer.portal.sapowernetworks.com.au";
    private const string CadSiteLoginUrl = BaseUrl + "/meterdata/CADSiteLogin";

    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    private Login(string email, HttpClient client, bool ownsClient)
    {
        Email = email;
        _client = client;
        _ownsClient = ownsClient;
    }

    /// <summary>The email address used to authenticate.</summary>
    private string Email { get; }

    /// <summary>
    /// Optional diagnostic hook. When set, raw request/response bodies from the portal RPC calls are
    /// passed to this callback. Useful for debugging the brittle portal scraping/RPC flow.
    /// </summary>
    private Action<string>? DebugLog { get; init; }

    /// <summary>The raw text of the most recent RPC response (for diagnostics).</summary>
    private string? LastRawResponse { get; set; }

    /// <summary>
    /// Perform the portal login handshake and return an authenticated <see cref="Login"/>.
    /// </summary>
    /// <param name="email">Portal account email.</param>
    /// <param name="password">Portal account password.</param>
    /// <param name="handler">Optional message handler (e.g. for testing). A cookie-aware handler is
    ///     created when none is supplied.</param>
    /// <param name="debugLog">Optional diagnostic callback for raw request/response bodies.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task<Login> CreateAsync(string email,
        string password,
        HttpMessageHandler? handler = null,
        Action<string>? debugLog = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(email);
        ArgumentNullException.ThrowIfNull(password);

        var ownsClient = handler is null;
        handler ??= new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            AllowAutoRedirect = true
        };

        var client = new HttpClient(handler, disposeHandler: ownsClient);
        var login = new Login(email, client, ownsClient) { DebugLog = debugLog };
        try
        {
            await login.PerformLoginAsync(password, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            login.Dispose();
            throw;
        }

        return login;
    }

    private async Task PerformLoginAsync(string password, CancellationToken cancellationToken)
    {
        // The portal's login page is served by a GET; the POST then needs a refURL pointing back at it.
        var loginPageUrl = $"{CadSiteLoginUrl}?refURL={Uri.EscapeDataString(CadSiteLoginUrl)}";

        var initialResponse = await _client.GetAsync(CadSiteLoginUrl, cancellationToken).ConfigureAwait(false);
        if (initialResponse.StatusCode != HttpStatusCode.OK)
        {
            throw new LoginException("failed to access login page");
        }

        var loginPage = await initialResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var viewState = PortalParsing.ExtractHiddenInputValue(loginPage, "com.salesforce.visualforce.ViewState");
        var viewStateVersion = PortalParsing.ExtractHiddenInputValue(loginPage, "com.salesforce.visualforce.ViewStateVersion");
        var viewStateMac = PortalParsing.ExtractHiddenInputValue(loginPage, "com.salesforce.visualforce.ViewStateMAC");

        if (viewState is null || viewStateMac is null ||
            !viewState.StartsWith("i:", StringComparison.Ordinal) ||
            !viewStateMac.StartsWith("AGV", StringComparison.Ordinal))
        {
            throw new LoginException("failed to retrieve ViewState or ViewStateMAC");
        }

        const string formPrefix = "loginPage:SiteTemplate:siteLogin:loginComponent:loginForm";
        var form = new Dictionary<string, string>
        {
            [formPrefix] = formPrefix,
            [$"{formPrefix}:username"] = Email,
            [$"{formPrefix}:password"] = password,
            [$"{formPrefix}:loginButton"] = "Login",
            ["com.salesforce.visualforce.ViewState"] = viewState,
            ["com.salesforce.visualforce.ViewStateMAC"] = viewStateMac
        };
        if (viewStateVersion is not null)
        {
            form["com.salesforce.visualforce.ViewStateVersion"] = viewStateVersion;
        }

        using var loginRequest = new HttpRequestMessage(HttpMethod.Post, loginPageUrl);
        loginRequest.Content = new FormUrlEncodedContent(form);
        loginRequest.Headers.TryAddWithoutValidation("Referer", CadSiteLoginUrl);
        loginRequest.Headers.TryAddWithoutValidation("Origin", BaseUrl);

        var loginResponse = await _client.SendAsync(loginRequest, cancellationToken).ConfigureAwait(false);
        if (loginResponse.StatusCode != HttpStatusCode.OK)
        {
            throw new LoginException("failed to login");
        }

        var body = await loginResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var redirect = PortalParsing.ExtractRedirectLink(body);
        DebugLog?.Invoke($"Login POST -> {(int)loginResponse.StatusCode}, final URL: {loginResponse.RequestMessage?.RequestUri}; redirect link: {(redirect is null ? "<none>" : Truncate(redirect, 120))}");
        if (string.IsNullOrEmpty(redirect))
        {
            throw new LoginException(
                "Login did not return a session redirect. Check the email/password are correct.");
        }

        // Following the frontdoor.jsp redirect (with its sid) establishes the full Salesforce app
        // session required to load apex pages such as the energy dashboard.
        using var redirectResponse = await _client.GetAsync(redirect, cancellationToken).ConfigureAwait(false);
        DebugLog?.Invoke($"Followed redirect -> {(int)redirectResponse.StatusCode}, final URL: {redirectResponse.RequestMessage?.RequestUri}");
    }

    private async Task<string> UpdateMethodsRawAsync(string path, CancellationToken cancellationToken)
    {
        var url = $"{BaseUrl}/meterdata/{path}";
        string responseText;
        Uri? finalUri;
        try
        {
            var response = await _client.GetAsync(url, cancellationToken).ConfigureAwait(false);
            finalUri = response.RequestMessage?.RequestUri;
            responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not AuthException)
        {
            throw new AuthException("Failed to retrieve csrf and or authorization");
        }

        if (DebugLog is not null)
        {
            var controllers = System.Text.RegularExpressions.Regex
                .Matches(responseText, "\"name\":\"(?<c>[A-Za-z0-9_]+Controller)\\.")
                .Select(m => m.Groups["c"].Value)
                .Distinct()
                .ToList();
            DebugLog($"GET {url} -> final URL: {finalUri} (len={responseText.Length}); " +
                     $"controllers seen: {(controllers.Count == 0 ? "<none>" : string.Join(", ", controllers))}");
        }

        if (PortalParsing.IsChangePasswordPage(responseText))
        {
            throw new PasswordChangeRequiredException(
                "The SA Power Networks portal requires you to change your password before it can be " +
                "used. Log in at https://customer.portal.sapowernetworks.com.au, complete the password " +
                "change, then try again.");
        }

        var json = PortalParsing.ExtractVfJson(responseText)
            ?? throw new AuthException("Failed to retrieve csrf and or authorization");
        return json;
    }

    private async Task<JsonElement> DataFromMethodAsync(
        string path,
        string method,
        IReadOnlyList<object?>? data,
        CancellationToken cancellationToken)
    {
        var json = await UpdateMethodsRawAsync(path, cancellationToken).ConfigureAwait(false);
        var ctx = SalesforceDataKeys.ResolveMethod(json, method);
        return await InvokeRpcAsync(path, ctx, method, data, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<JsonElement> InvokeRpcAsync(
        string path,
        SalesforceMethod ctx,
        string method,
        IReadOnlyList<object?>? data,
        CancellationToken cancellationToken)
    {
        DebugLog?.Invoke($"Resolved ctx for {method}: action={ctx.Action} ver='{ctx.Ver}' ns='{ctx.Ns}' service={ctx.Service}");

        var body = BuildRpcBody(ctx, method, data);
        var url = $"{BaseUrl}/{ctx.Service}";
        var referer = $"{BaseUrl}/meterdata/{path}";

        var bodyJson = body.ToJsonString();
        DebugLog?.Invoke($"POST {url} ({method}) request body:\n{bodyJson}");

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(bodyJson, System.Text.Encoding.UTF8, "application/json");
        // Headers required by the Salesforce Visualforce remoting endpoint.
        request.Headers.TryAddWithoutValidation("X-User-Agent", "Visualforce-Remoting");
        request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        request.Headers.TryAddWithoutValidation("Origin", BaseUrl);
        request.Headers.TryAddWithoutValidation("Referer", referer);

        var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        LastRawResponse = responseText;
        DebugLog?.Invoke($"POST {url} ({method}) -> {(int)response.StatusCode}\n{Truncate(responseText, 400)}");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(responseText);
        }
        catch (JsonException)
        {
            throw new FetchException(
                $"Portal returned a non-JSON response for '{method}' (HTTP {(int)response.StatusCode}). " +
                $"This usually means the session was not authorized. Body starts: " +
                $"{Truncate(responseText, 200)}");
        }

        try
        {
            return doc.RootElement.Clone();
        }
        finally
        {
            doc.Dispose();
        }
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "…";

    internal static JsonObject BuildRpcBody(SalesforceMethod ctx, string method, IReadOnlyList<object?>? data)
    {
        JsonNode? dataNode = data is null
            ? null
            : new JsonArray(data.Select(ToJsonNode).ToArray());

        return new JsonObject
        {
            ["action"] = ctx.Action,
            ["method"] = method,
            ["type"] = "rpc",
            ["tid"] = 1,
            ["data"] = dataNode,
            ["ctx"] = new JsonObject
            {
                ["csrf"] = ctx.Csrf,
                ["vid"] = ctx.Vid,
                ["ns"] = ctx.Ns,
                ["ver"] = ParseVer(ctx.Ver),
                ["authorization"] = ctx.Authorization
            }
        };
    }

    private static JsonNode ParseVer(string ver)
    {
        // The portal data-keys expose 'ver' as a decimal (e.g. 35.0) but Salesforce remoting expects
        // a numeric (BigDecimal). Emit a whole number as an integer (matching the browser, e.g. 35),
        // otherwise a decimal. A non-numeric value is sent as-is (string) as a last resort.
        if (decimal.TryParse(ver, NumberStyles.Float, CultureInfo.InvariantCulture, out var asDecimal))
        {
            if (asDecimal == Math.Truncate(asDecimal) &&
                asDecimal is >= int.MinValue and <= int.MaxValue)
            {
                return JsonValue.Create((int)asDecimal);
            }

            return JsonValue.Create(asDecimal);
        }

        return JsonValue.Create(ver);
    }

    /// <summary>Fetch a page's data-keys and resolve the remoting context for a single method.</summary>
    internal async Task<SalesforceMethod> ResolveAsync(string path, string method, CancellationToken cancellationToken)
    {
        var json = await UpdateMethodsRawAsync(path, cancellationToken).ConfigureAwait(false);
        return SalesforceDataKeys.ResolveMethod(json, method);
    }

    private static JsonNode? ToJsonNode(object? value) => value switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        int i => JsonValue.Create(i),
        long l => JsonValue.Create(l),
        double d => JsonValue.Create(d),
        _ => JsonValue.Create(value.ToString())
    };

    /// <summary>The portal page that hosts the energy dashboard remoting controller.</summary>
    private const string DashboardPath = "apex/cadenergydashboard";

    /// <summary>
    /// Retrieve the NMIs assigned to this account, with their associated metadata. Uses the
    /// energy dashboard's <c>CADEnergyDashboardController.getNmiAssignments</c> remoting call.
    /// </summary>
    public async Task<IReadOnlyList<NmiAssignment>> GetNmiAssignmentsAsync(CancellationToken cancellationToken = default)
    {
        var data = await DataFromMethodAsync(DashboardPath, "getNmiAssignments", null, cancellationToken)
            .ConfigureAwait(false);

        var first = data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0
            ? data[0]
            : throw new FetchException(
                $"Unexpected response for getNmiAssignments: {Truncate(LastRawResponse ?? data.GetRawText(), 300)}");

        ThrowIfSalesforceError(first);

        if (!first.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array)
        {
            throw new FetchException(
                $"No 'result' array in getNmiAssignments response: {Truncate(LastRawResponse ?? data.GetRawText(), 300)}");
        }

        var assignments = new List<NmiAssignment>();
        foreach (var item in result.EnumerateArray())
        {
            var nmi = GetString(item, "NMI__c");
            if (string.IsNullOrEmpty(nmi))
            {
                continue;
            }

            assignments.Add(new NmiAssignment(
                Nmi: nmi,
                Company: GetString(item, "Company__c") ?? "SAPN",
                MeterSerialNumber: GetString(item, "Meter_Serial_Number__c"),
                MeterTypeDescription: GetString(item, "Meter_Type_Desc__c"),
                Description: GetString(item, "NMI_Description__c"),
                FullName: GetString(item, "Full_Name__c"),
                SupplyStreet: GetString(item, "Supply_Street__c"),
                SupplySuburb: GetString(item, "Supply_Suburb__c"),
                SupplyPostcode: GetString(item, "Supply_Postcode__c"),
                IsDefault: item.TryGetProperty("Default__c", out var def) && def.ValueKind == JsonValueKind.True,
                StartDate: ParseEpochMs(item, "Start_Date__c")));
        }

        return assignments;
    }

    /// <summary>Retrieve just the NMI identifiers assigned to this account.</summary>
    public async Task<IReadOnlyList<string>> GetNmisAsync(CancellationToken cancellationToken = default)
    {
        var assignments = await GetNmiAssignmentsAsync(cancellationToken).ConfigureAwait(false);
        return assignments.Select(a => a.Nmi).ToList();
    }

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static DateTimeOffset? ParseEpochMs(JsonElement element, string property)
    {
        if (element.TryGetProperty(property, out var value) &&
            value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt64(out var ms))
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(ms);
        }

        return null;
    }

    /// <summary>
    /// Salesforce remoting errors are returned as a 200 response whose array element has
    /// <c>"type":"exception"</c> with a <c>message</c>. Surface these as an <see cref="AuthException"/>.
    /// </summary>
    private static void ThrowIfSalesforceError(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (element.TryGetProperty("type", out var type) &&
            type.ValueKind == JsonValueKind.String &&
            string.Equals(type.GetString(), "exception", StringComparison.OrdinalIgnoreCase))
        {
            var message = element.TryGetProperty("message", out var msg) ? msg.GetString() : null;
            throw new AuthException($"Portal RPC returned an exception: {message ?? element.GetRawText()}");
        }
    }

    /// <summary>Retrieves and merges interval data for all assigned NMIs over the given window.</summary>
    public async Task<MeterDataTable> GetAllDataAsync(
        DateTime start,
        DateTime end,
        CancellationToken cancellationToken = default)
    {
        var nmis = await GetNmisAsync(cancellationToken).ConfigureAwait(false);
        return await MeterData.GetAllAsync(nmis, start, end, this, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }
}
