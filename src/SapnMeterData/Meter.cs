using System.Globalization;
using System.Text.Json;
using SapnMeterData.Nem12;

namespace SapnMeterData;

/// <summary>
/// A single NMI (metering point) tied to an authenticated <see cref="Login"/>. Translation of the
/// Python <c>meter</c> class, reworked to match the real portal's energy-dashboard download flow.
/// </summary>
public sealed class Meter
{
    private const string GmtDateFormat = "ddd, dd MMM yyyy HH:mm:ss 'GMT'";

    // The portal splits a requested range into blocks of roughly this length, incrementing a block
    // index for each call. We mirror that to avoid server-side truncation of long ranges.
    private static readonly TimeSpan BlockLength = TimeSpan.FromDays(90);

    public Meter(string nmi, Login login)
    {
        Nmi = nmi ?? throw new ArgumentNullException(nameof(nmi));
        Login = login ?? throw new ArgumentNullException(nameof(login));
    }

    /// <summary>The NMI (National Metering Identifier).</summary>
    public string Nmi { get; }

    /// <summary>The company / distributor the NMI belongs to. Defaults to "SAPN".</summary>
    public string Company { get; init; } = "SAPN";

    /// <summary>The authenticated session used to fetch data.</summary>
    public Login Login { get; }

    private string RequestPath => $"CADRequestMeterData?selNMI={Uri.EscapeDataString(Nmi)}";

    /// <summary>
    /// Download interval data for this meter between <paramref name="start"/> and
    /// <paramref name="end"/> and return it as a wide, time-indexed data frame. When no data is
    /// available an empty placeholder frame (with a single (nmi, "None") column) is returned.
    /// </summary>
    public async Task<MeterDataFrame> GetDataAsync(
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

        // Resolve the remoting context once from the hosting page, then reuse it for every block.
        var ctx = await Login.ResolveAsync(RequestPath, "downloadNMIData", cancellationToken)
            .ConfigureAwait(false);

        MeterDataFrame? merged = null;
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
                var nemData = Nem12Parser.Parse(csv);
                var frame = Nem12Parser.ToSingleFrame(nemData, Nmi);
                if (!frame.IsEmpty)
                {
                    merged = merged is null ? frame : merged.MergeOuter(frame);
                }
            }

            blockIndex++;
            blockStart = blockEnd;
        }

        return merged ?? MeterDataFrame.EmptyForMeter(Nmi);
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
