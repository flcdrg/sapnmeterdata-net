using System.Globalization;

namespace SapnMeterData.Nem12;

/// <summary>
/// Parser for the NEM12 meter data format. This is a focused .NET translation of the parts of the
/// Python <c>nemreader</c> library used by <c>sapnmeterdata</c> (interval data records, with the
/// per-NMI wide data frame output).
/// </summary>
public static class Nem12Parser
{
    private const int MinutesPerDay = 1440;

    private static readonly Dictionary<int, string> DateTimeFormats = new()
    {
        [8] = "yyyyMMdd",
        [12] = "yyyyMMddHHmm",
        [14] = "yyyyMMddHHmmss",
    };

    /// <summary>Parse NEM12 text content into structured readings.</summary>
    public static NemData Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        return ParseRows(lines.Select(SplitCsvRow));
    }

    /// <summary>Parse already-tokenised NEM12 rows into structured readings.</summary>
    public static NemData ParseRows(IEnumerable<string[]> rows)
    {
        var data = new NemData();
        NmiDetails? current = null;
        var rowNum = 0;

        foreach (var row in rows)
        {
            rowNum++;
            if (row.Length == 0 || (row.Length == 1 && row[0].Length == 0))
            {
                continue;
            }

            if (!int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var recordIndicator))
            {
                continue;
            }

            switch (recordIndicator)
            {
                case 100:
                case 900:
                    // Header / end-of-data: nothing to accumulate.
                    break;

                case 200:
                    current = Parse200Row(row);
                    data.EnsureChannel(current.Nmi, current.NmiSuffix);
                    break;

                case 300:
                    if (current is null)
                    {
                        throw new FormatException($"300 record before any 200 record on line {rowNum}.");
                    }

                    var numIntervals = MinutesPerDay / current.IntervalLength;
                    if (row.Length < numIntervals + 2)
                    {
                        // Not enough interval values; skip (mirrors nemreader leniency).
                        break;
                    }

                    var readings = Parse300Row(row, current);
                    data.Readings[current.Nmi][current.NmiSuffix].AddRange(readings);
                    break;

                case 400:
                    if (current is not null)
                    {
                        var list = data.Readings[current.Nmi][current.NmiSuffix];
                        ApplyEventRecord(list, row, current.IntervalLength);
                    }

                    break;

                default:
                    // 250/500/550 and any other records are not required for interval output.
                    break;
            }
        }

        return data;
    }

    /// <summary>
    /// Convert parsed readings into one wide data frame per NMI, with one column per channel
    /// (NMI suffix). Equivalent to <c>nemreader.output_as_data_frames(..., split_days=True)</c>
    /// followed by the column transforms in the Python <c>meter.getdata</c>.
    /// </summary>
    public static IReadOnlyList<(string Nmi, MeterDataFrame Frame)> ToPerNmiFrames(NemData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var result = new List<(string, MeterDataFrame)>();

        foreach (var nmi in data.Nmis)
        {
            var columns = new List<(ChannelKey, IReadOnlyList<(DateTime, double?)>)>();
            foreach (var suffix in data.ChannelsFor(nmi))
            {
                var values = data.Readings[nmi][suffix]
                    .Select(r => (r.TStart, r.Value))
                    .ToList();
                columns.Add((new ChannelKey(nmi, suffix), values));
            }

            result.Add((nmi, MeterDataFrame.FromColumns(columns)));
        }

        return result;
    }

    /// <summary>
    /// Convert parsed readings into a single wide frame whose columns are all relabelled to
    /// <paramref name="meterLabel"/> (the requested NMI). The portal's NEM12 200-row NMI can differ
    /// slightly from the requested one, so this forces a consistent meter label while preserving the
    /// channel (NMI suffix). Returns an empty placeholder frame when there are no readings.
    /// </summary>
    public static MeterDataFrame ToSingleFrame(NemData data, string meterLabel)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(meterLabel);

        // Group by channel (NMI suffix) across all NMIs, merging readings by timestamp.
        var byChannel = new Dictionary<string, Dictionary<DateTime, double?>>();
        var channelOrder = new List<string>();

        foreach (var nmi in data.Nmis)
        {
            foreach (var suffix in data.ChannelsFor(nmi))
            {
                if (!byChannel.TryGetValue(suffix, out var series))
                {
                    series = new Dictionary<DateTime, double?>();
                    byChannel[suffix] = series;
                    channelOrder.Add(suffix);
                }

                foreach (var reading in data.Readings[nmi][suffix])
                {
                    series[reading.TStart] = reading.Value;
                }
            }
        }

        if (channelOrder.Count == 0)
        {
            return MeterDataFrame.EmptyForMeter(meterLabel);
        }

        var columns = new List<(ChannelKey, IReadOnlyList<(DateTime, double?)>)>();
        foreach (var suffix in channelOrder)
        {
            var values = byChannel[suffix]
                .Select(kvp => (kvp.Key, kvp.Value))
                .ToList();
            columns.Add((new ChannelKey(meterLabel, suffix), values));
        }

        return MeterDataFrame.FromColumns(columns);
    }

    internal static NmiDetails Parse200Row(string[] row)
    {
        DateTime? nextRead = row.Length > 9 ? ParseDateTime(row[9]) : null;
        return new NmiDetails(
            Nmi: row[1],
            NmiConfiguration: row[2],
            RegisterId: row[3],
            NmiSuffix: row[4],
            MdmDataStreamIdentifier: row[5],
            MeterSerialNumber: row[6],
            Uom: row[7],
            IntervalLength: int.Parse(row[8], CultureInfo.InvariantCulture),
            NextScheduledReadDate: nextRead);
    }

    internal static List<Reading> Parse300Row(string[] row, NmiDetails nmi)
    {
        var numIntervals = MinutesPerDay / nmi.IntervalLength;
        var intervalDate = ParseDateTime(row[1])
            ?? throw new FormatException($"Invalid interval date '{row[1]}' in 300 record.");
        var lastInterval = 2 + numIntervals;

        const int numRequiredNonReadingFields = 6;
        if (row.Length < numIntervals + numRequiredNonReadingFields)
        {
            var numReadings = row.Length - numRequiredNonReadingFields;
            throw new FormatException(
                $"Unexpected number of values in 300 row: {numReadings} readings for {nmi.IntervalLength}min intervals.");
        }

        var qualityMethod = row[lastInterval];
        var reasonCode = Nth(row, lastInterval + 1, string.Empty);
        var reasonDesc = Nth(row, lastInterval + 2, string.Empty);

        var delta = TimeSpan.FromMinutes(nmi.IntervalLength);
        var readings = new List<Reading>(numIntervals);
        for (var i = 0; i < numIntervals; i++)
        {
            var start = intervalDate + (i * delta);
            readings.Add(new Reading(
                TStart: start,
                TEnd: start + delta,
                Value: ParseReading(row[2 + i]),
                Uom: nmi.Uom,
                MeterSerialNumber: nmi.MeterSerialNumber,
                QualityMethod: qualityMethod,
                EventCode: reasonCode,
                EventDescription: reasonDesc));
        }

        return readings;
    }

    private static void ApplyEventRecord(List<Reading> readings, string[] row, int intervalLength)
    {
        var numIntervals = MinutesPerDay / intervalLength;
        if (!int.TryParse(row[1], out var startInterval) || !int.TryParse(row[2], out var endInterval))
        {
            return;
        }

        if (endInterval < startInterval ||
            startInterval <= 0 || startInterval > numIntervals ||
            endInterval <= 0 || endInterval > numIntervals)
        {
            return;
        }

        var quality = Nth(row, 3, string.Empty);
        var reasonCode = Nth(row, 4, string.Empty);
        var reasonDesc = Nth(row, 5, string.Empty);

        // The event applies to the most recently appended 300 block (its last `numIntervals`).
        var blockStart = readings.Count - numIntervals;
        if (blockStart < 0)
        {
            return;
        }

        // Event intervals are 1-indexed.
        for (var i = startInterval - 1; i < endInterval; i++)
        {
            var idx = blockStart + i;
            readings[idx] = readings[idx] with
            {
                QualityMethod = quality,
                EventCode = reasonCode,
                EventDescription = reasonDesc,
            };
        }
    }

    internal static double? ParseReading(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
            ? result
            : null;
    }

    internal static DateTime? ParseDateTime(string? record)
    {
        if (string.IsNullOrWhiteSpace(record))
        {
            return null;
        }

        record = record.Trim();
        if (!DateTimeFormats.TryGetValue(record.Length, out var format))
        {
            return null;
        }

        return DateTime.TryParseExact(record, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt
            : null;
    }

    private static string Nth(string[] items, int n, string @default) =>
        n < items.Length ? items[n] : @default;

    internal static string[] SplitCsvRow(string line) => line.Split(',');
}
