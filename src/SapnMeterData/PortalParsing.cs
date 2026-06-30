using System.Text.RegularExpressions;

namespace SapnMeterData;

/// <summary>
/// Pure string/HTML parsing helpers used by the SA Power Networks portal login flow. These are kept
/// separate from networking so the brittle scraping logic can be unit tested. They are faithful
/// translations of the BeautifulSoup / string-slicing logic in the Python library.
/// </summary>
internal static partial class PortalParsing
{
    /// <summary>
    /// Extract the <c>value</c> of a hidden <c>&lt;input&gt;</c> with the given id. Equivalent to
    /// <c>soup.find('input', {'type': 'hidden', 'id': id})['value']</c>.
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
    /// Extract the redirect link from the login response body, mirroring the Python slice:
    /// <c>text[text.find(".handleRedirect('")+17 : text.find("'); }", start)]</c>.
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
        if (end < 0)
        {
            return null;
        }

        return text[start..end];
    }

    /// <summary>
    /// Extract the Visualforce data-keys JSON blob, mirroring the Python slice:
    /// <c>data[data.find('{"vf":{"vid":"') : data.find('"}));', start)+2]</c>.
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
