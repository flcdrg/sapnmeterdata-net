using System.Text.RegularExpressions;

namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// Pure string/HTML parsing helpers used by the SA Power Networks portal login flow. These are kept
/// separate from networking so the scraping logic can be unit tested in isolation.
/// </summary>
internal static partial class PortalParsing
{
    /// <summary>
    /// Extracts the <c>value</c> of a hidden <c>&lt;input&gt;</c> element with the given id.
    /// </summary>
    public static string? ExtractHiddenInputValue(string html, string id)
    {
        ArgumentNullException.ThrowIfNull(html);
        foreach (Match tag in InputTagRegex().Matches(html))
        {
            var tagText = tag.Value;
            if (GetAttribute(tagText, "id") != id)
            {
                continue;
            }

            if (!string.Equals(GetAttribute(tagText, "type"), "hidden", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return GetAttribute(tagText, "value");
        }

        return null;
    }

    /// <summary>
    /// Extracts the URL from the <c>.handleRedirect('...')</c> call in the login response body.
    /// </summary>
    public static string? ExtractRedirectLink(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        const string marker = ".handleRedirect('";
        var markerIndex = text.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            return null;
        }

        var start = markerIndex + marker.Length;
        var end = text.IndexOf("'); }", start, StringComparison.Ordinal);
        return end < 0 ? null : text[start..end];
    }

    /// <summary>
    /// Extracts the Visualforce remoting "data keys" JSON blob (beginning <c>{"vf":{"vid":"</c>)
    /// embedded in a portal page.
    /// </summary>
    public static string? ExtractVfJson(string responseText)
    {
        ArgumentNullException.ThrowIfNull(responseText);
        const string marker = "{\"vf\":{\"vid\":\"";
        var start = responseText.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var end = responseText.IndexOf("\"}));", start, StringComparison.Ordinal);
        if (end < 0)
        {
            return null;
        }

        return responseText[start..(end + 2)];
    }

    /// <summary>
    /// True if the portal has redirected to its "Change Password" interstitial instead of the
    /// requested page, meaning the account must have its password changed before the portal can
    /// be used.
    /// </summary>
    public static bool IsChangePasswordPage(string responseText)
    {
        ArgumentNullException.ThrowIfNull(responseText);
        return responseText.Contains("<title>Change Password</title>", StringComparison.OrdinalIgnoreCase)
            || responseText.Contains("id=\"changePassword\"", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetAttribute(string tagText, string name)
    {
        var match = Regex.Match(
            tagText,
            $"\\b{Regex.Escape(name)}\\s*=\\s*\"(?<value>[^\"]*)\"",
            RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["value"].Value : null;
    }

    [GeneratedRegex("<input\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InputTagRegex();
}
