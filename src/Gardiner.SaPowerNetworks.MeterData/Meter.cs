using System.Globalization;
using System.Text.Json;
using Gardiner.SaPowerNetworks.MeterData.Nem12;

namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// A single NMI (metering point) tied to an authenticated <see cref="Login"/>. Downloads interval
/// data via the portal's energy-dashboard download flow.
/// </summary>
public sealed class Meter(string nmi, Login login)
{
    private const string GmtDateFormat = "ddd, dd MMM yyyy HH:mm:ss 'GMT'";

    // The portal splits a requested range into blocks of roughly this length, incrementing a block
    // index for each call. We mirror that to avoid server-side truncation of long ranges.
    private static readonly TimeSpan BlockLength = TimeSpan.FromDays(90);

    /// <summary>The NMI (National Metering Identifier).</summary>
    private string Nmi { get; } = nmi ?? throw new ArgumentNullException(nameof(nmi));

    /// <summary>The company / distributor the NMI belongs to. Defaults to "SAPN".</summary>
    private static string Company => "SAPN";

    /// <summary>The authenticated session used to fetch data.</summary>
    private Login Login { get; } = login ?? throw new ArgumentNullException(nameof(login));

    private string RequestPath => $"CADRequestMeterData?selNMI={Uri.EscapeDataString(Nmi)}";

    /// <summary>
    /// Downloads interval data for this meter between <paramref name="start"/> and
    /// <paramref name="end"/> and returns it as a wide, time-indexed table. Returns
    /// <see cref="MeterDataTable.Empty"/> when no data is available.
    /// </summary>
    public async Task<MeterDataTable> GetDataAsync(
        DateTime? start = null,
        DateTime? end = null,
        CancellationToken cancellationToken = default)
    {
        var startDate = start ?? DateTime.Today.AddDays(-2);
        var endDate = end ?? DateTime.Today;
        if (endDate < startDate)
        {
            (startDate, endDate) = (endDate, startDate);
        }

        var blocks = await DownloadDetailedCsvBlocksAsync(startDate, endDate, cancellationToken)
            .ConfigureAwait(false);

        MeterDataTable? combined = null;
        foreach (var csv in blocks)
        {
            var nemData = Nem12Parser.Parse(csv);
            var table = Nem12Parser.ToTable(nemData, Nmi);
            if (!table.IsEmpty)
            {
                combined = combined is null ? table : combined.Merge(table);
            }
        }

        return combined ?? MeterDataTable.Empty;
    }

    /// <summary>
    /// Downloads the raw SAPN "Detailed Report (CSV)" NEM12 payload for this meter and date range.
    /// Multiple server blocks are merged into a single NEM12 document.
    /// </summary>
    public async Task<string> DownloadDetailedCsvAsync(
        DateTime? start = null,
        DateTime? end = null,
        CancellationToken cancellationToken = default)
    {
        var startDate = start ?? DateTime.Today.AddDays(-2);
        var endDate = end ?? DateTime.Today;
        if (endDate < startDate)
        {
            (startDate, endDate) = (endDate, startDate);
        }

        var single = await DownloadDetailedCsvSingleRangeAsync(startDate, endDate, cancellationToken)
            .ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(single))
        {
            return single;
        }

        var blocks = await DownloadDetailedCsvBlocksAsync(startDate, endDate, cancellationToken)
            .ConfigureAwait(false);

        return MergeNem12Blocks(blocks);
    }

    private async Task<string?> DownloadDetailedCsvSingleRangeAsync(
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken)
    {
        var ctx = await Login.ResolveAsync(RequestPath, "downloadNMIData", cancellationToken)
            .ConfigureAwait(false);

        var data = new object?[]
        {
            Nmi,
            Company,
            startDate.ToString(GmtDateFormat, CultureInfo.InvariantCulture),
            endDate.ToString(GmtDateFormat, CultureInfo.InvariantCulture),
            "Customer Access NEM12",
            "Detailed Report (CSV)",
            0,
        };

        var response = await Login.InvokeRpcAsync(RequestPath, ctx, "downloadNMIData", data, cancellationToken)
            .ConfigureAwait(false);

        return ExtractResults(response);
    }

    private async Task<List<string>> DownloadDetailedCsvBlocksAsync(
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken)
    {
        // Resolve the remoting context once from the hosting page, then reuse it for every block.
        var ctx = await Login.ResolveAsync(RequestPath, "downloadNMIData", cancellationToken)
            .ConfigureAwait(false);

        var blocks = new List<string>();
        var blockIndex = 0;
        var blockStart = startDate;

        while (blockStart < endDate)
        {
            var blockEnd = blockStart + BlockLength;
            if (blockEnd > endDate)
            {
                blockEnd = endDate;
            }

            var data = new object?[]
            {
                Nmi,
                Company,
                blockStart.ToString(GmtDateFormat, CultureInfo.InvariantCulture),
                blockEnd.ToString(GmtDateFormat, CultureInfo.InvariantCulture),
                "Customer Access NEM12",
                "Detailed Report (CSV)",
                blockIndex,
            };

            var response = await Login.InvokeRpcAsync(RequestPath, ctx, "downloadNMIData", data, cancellationToken)
                .ConfigureAwait(false);

            var csv = ExtractResults(response);
            if (!string.IsNullOrWhiteSpace(csv))
            {
                blocks.Add(csv);
            }

            blockIndex++;
            blockStart = blockEnd;
        }

        return blocks;
    }

    private static string MergeNem12Blocks(IReadOnlyList<string> blocks)
    {
        if (blocks.Count == 0)
        {
            return string.Empty;
        }

        var merged = new List<string>();
        var seen200 = new HashSet<string>(StringComparer.Ordinal);
        var seen100 = new HashSet<string>(StringComparer.Ordinal);
        var seen300 = new HashSet<string>(StringComparer.Ordinal);
        var seen400 = new HashSet<string>(StringComparer.Ordinal);
        string? current200 = null;

        foreach (var block in blocks)
        {
            var lines = block.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var rawLine in lines)
            {
                var line = rawLine.TrimEnd();
                if (line.Length == 0)
                {
                    continue;
                }

                var comma = line.IndexOf(',');
                var prefix = comma >= 0 ? line[..comma] : line;
                if (!int.TryParse(prefix, NumberStyles.Integer, CultureInfo.InvariantCulture, out var indicator))
                {
                    continue;
                }

                if (indicator == 100)
                {
                    if (seen100.Add(line))
                    {
                        merged.Add(line);
                    }

                    continue;
                }

                if (indicator == 900)
                {
                    continue;
                }

                if (indicator == 200)
                {
                    current200 = line;
                    if (seen200.Add(line))
                    {
                        merged.Add(line);
                    }

                    continue;
                }

                if (indicator == 300)
                {
                    var key = $"{current200}|{line}";
                    if (seen300.Add(key))
                    {
                        merged.Add(line);
                    }

                    continue;
                }

                if (indicator == 400)
                {
                    var key = $"{current200}|{line}";
                    if (seen400.Add(key))
                    {
                        merged.Add(line);
                    }

                    continue;
                }

                merged.Add(line);
            }
        }

        merged.Add("900");
        return string.Join("\n", merged);
    }

    private static string? ExtractResults(JsonElement response)
    {
        try
        {
            if (response.ValueKind != JsonValueKind.Array || response.GetArrayLength() == 0)
            {
                return null;
            }

            var first = response[0];

            // Surface Salesforce remoting exceptions (returned as HTTP 200 with type=exception).
            if (first.TryGetProperty("type", out var type) &&
                type.ValueKind == JsonValueKind.String &&
                string.Equals(type.GetString(), "exception", StringComparison.OrdinalIgnoreCase))
            {
                var message = first.TryGetProperty("message", out var msg) ? msg.GetString() : null;
                throw new FetchException($"Portal RPC returned an exception: {message ?? first.GetRawText()}");
            }

            if (!first.TryGetProperty("result", out var result) ||
                !result.TryGetProperty("results", out var results))
            {
                return null;
            }

            return results.ValueKind == JsonValueKind.String ? results.GetString() : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}
