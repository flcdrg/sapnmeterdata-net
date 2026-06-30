using System.Text.Json;

namespace SapnMeterData;

/// <summary>Resolved Salesforce remoting context for a single action/method.</summary>
internal sealed record SalesforceMethod(
    string Action,
    string Service,
    string Vid,
    string Csrf,
    string Ns,
    string Ver,
    string Authorization);

/// <summary>
/// Parses the Visualforce "data keys" JSON blob embedded in portal pages into the per-method
/// remoting context (csrf, authorization, etc). Faithful translation of the dict-walking logic in
/// the Python <c>login._updateMethods</c> / <c>_datafromMethod</c>.
/// </summary>
internal static class SalesforceDataKeys
{
    public static SalesforceMethod ResolveMethod(string json, string methodName)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var service = root.GetProperty("service").GetString()
            ?? throw new AuthException("Missing 'service' in data keys.");
        var vid = root.GetProperty("vf").GetProperty("vid").GetString()
            ?? throw new AuthException("Missing 'vf.vid' in data keys.");

        if (!root.TryGetProperty("actions", out var actions))
        {
            throw new AuthException("Missing 'actions' in data keys.");
        }

        // The Python library iterates all actions and uses the LAST action key in the data-keys
        // object, looking the method up within it. Some portal pages expose the same method name
        // (e.g. getNMIAssignments) under several controllers (landing vs account), and only the
        // later one carries the right account context. Mirror that "last-wins" behaviour by
        // selecting the method from the last action that contains it.
        SalesforceMethod? resolved = null;
        foreach (var action in actions.EnumerateObject())
        {
            if (!action.Value.TryGetProperty("ms", out var methods))
            {
                continue;
            }

            foreach (var method in methods.EnumerateArray())
            {
                if (!method.TryGetProperty("name", out var nameElement) ||
                    nameElement.GetString() != methodName)
                {
                    continue;
                }

                resolved = new SalesforceMethod(
                    Action: action.Name,
                    Service: service,
                    Vid: vid,
                    Csrf: GetRaw(method, "csrf"),
                    Ns: GetRaw(method, "ns"),
                    Ver: GetRaw(method, "ver"),
                    Authorization: GetRaw(method, "authorization"));
            }
        }

        if (resolved is not null)
        {
            return resolved;
        }

        throw new AuthException($"Method '{methodName}' not found in data keys.");
    }

    private static string GetRaw(JsonElement method, string property)
    {
        if (!method.TryGetProperty(property, out var value))
        {
            return string.Empty;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Null => string.Empty,
            _ => value.GetRawText(),
        };
    }
}
