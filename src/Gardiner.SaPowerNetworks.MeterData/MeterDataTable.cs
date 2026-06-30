using System.Globalization;
using System.Text;

namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// An immutable, time-indexed table of interval meter readings. Rows are keyed by interval-start
/// timestamp and columns by <see cref="ChannelKey"/> (meter + channel). Cell values are nullable to
/// represent intervals with no reading.
/// </summary>
public sealed class MeterDataTable
{
    private readonly List<DateTime> _timestamps;
    private readonly List<ChannelKey> _channels;
    private readonly Dictionary<ChannelKey, Dictionary<DateTime, double?>> _values;

    private MeterDataTable(
        List<DateTime> timestamps,
        List<ChannelKey> channels,
        Dictionary<ChannelKey, Dictionary<DateTime, double?>> values)
    {
        _timestamps = timestamps;
        _channels = channels;
        _values = values;
    }

    /// <summary>An empty table with no channels and no rows.</summary>
    public static MeterDataTable Empty { get; } = new([], [], []);

    /// <summary>The sorted interval-start timestamps that make up the rows.</summary>
    public IReadOnlyList<DateTime> Timestamps => _timestamps;

    /// <summary>The channels (columns), in insertion order.</summary>
    public IReadOnlyList<ChannelKey> Channels => _channels;

    /// <summary>The number of rows.</summary>
    public int RowCount => _timestamps.Count;

    /// <summary>Whether the table has no channels.</summary>
    public bool IsEmpty => _channels.Count == 0;

    /// <summary>Gets the reading for a timestamp and channel, or <c>null</c> when absent.</summary>
    public double? this[DateTime timestamp, ChannelKey channel] =>
        _values.TryGetValue(channel, out var series) && series.TryGetValue(timestamp, out var value)
            ? value
            : null;

    /// <summary>Enumerates the rows in timestamp order.</summary>
    public IEnumerable<MeterDataRow> Rows
    {
        get
        {
            foreach (var timestamp in _timestamps)
            {
                var readings = new double?[_channels.Count];
                for (var i = 0; i < _channels.Count; i++)
                {
                    readings[i] = this[timestamp, _channels[i]];
                }

                yield return new MeterDataRow(timestamp, readings);
            }
        }
    }

    /// <summary>
    /// Returns a new table combining this table with <paramref name="other"/>, aligning rows on the
    /// union of their timestamps and appending any channels not already present.
    /// </summary>
    public MeterDataTable Merge(MeterDataTable other)
    {
        ArgumentNullException.ThrowIfNull(other);

        var timestamps = new SortedSet<DateTime>(_timestamps);
        timestamps.UnionWith(other._timestamps);

        var channels = new List<ChannelKey>(_channels);
        var values = new Dictionary<ChannelKey, Dictionary<DateTime, double?>>();
        foreach (var channel in _channels)
        {
            values[channel] = new Dictionary<DateTime, double?>(_values[channel]);
        }

        foreach (var channel in other._channels)
        {
            if (!values.TryGetValue(channel, out var series))
            {
                series = new Dictionary<DateTime, double?>();
                values[channel] = series;
                channels.Add(channel);
            }

            foreach (var (timestamp, value) in other._values[channel])
            {
                series[timestamp] = value;
            }
        }

        return new MeterDataTable([.. timestamps], channels, values);
    }

    /// <summary>Returns a new table with any channel whose values are all <c>null</c> removed.</summary>
    public MeterDataTable RemoveEmptyChannels()
    {
        var channels = new List<ChannelKey>();
        var values = new Dictionary<ChannelKey, Dictionary<DateTime, double?>>();

        foreach (var channel in _channels)
        {
            var series = _values[channel];
            if (series.Values.Any(static v => v.HasValue))
            {
                channels.Add(channel);
                values[channel] = new Dictionary<DateTime, double?>(series);
            }
        }

        return new MeterDataTable([.. _timestamps], channels, values);
    }

    /// <summary>
    /// Merges a sequence of tables into one, then removes channels with no readings. Returns
    /// <see cref="Empty"/> when the sequence is empty.
    /// </summary>
    public static MeterDataTable Combine(IEnumerable<MeterDataTable> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);

        MeterDataTable? combined = null;
        foreach (var table in tables)
        {
            combined = combined is null ? table : combined.Merge(table);
        }

        return combined is null ? Empty : combined.RemoveEmptyChannels();
    }

    /// <summary>Renders the table as a CSV-style block for display and debugging.</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        sb.Append("t_start");
        foreach (var channel in _channels)
        {
            sb.Append(',').Append(channel.Meter).Append('_').Append(channel.Channel);
        }

        sb.AppendLine();

        foreach (var row in Rows)
        {
            sb.Append(row.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            foreach (var value in row.Readings)
            {
                sb.Append(',');
                if (value.HasValue)
                {
                    sb.Append(value.Value.ToString(CultureInfo.InvariantCulture));
                }
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    internal static MeterDataTable FromChannels(
        IReadOnlyList<(ChannelKey Channel, IReadOnlyList<(DateTime Timestamp, double? Value)> Values)> channels)
    {
        var values = new Dictionary<ChannelKey, Dictionary<DateTime, double?>>();
        var channelKeys = new List<ChannelKey>();
        var timestamps = new SortedSet<DateTime>();

        foreach (var (channel, points) in channels)
        {
            if (!values.TryGetValue(channel, out var series))
            {
                series = new Dictionary<DateTime, double?>();
                values[channel] = series;
                channelKeys.Add(channel);
            }

            foreach (var (timestamp, value) in points)
            {
                series[timestamp] = value;
                timestamps.Add(timestamp);
            }
        }

        return new MeterDataTable([.. timestamps], channelKeys, values);
    }
}

/// <summary>A single row of a <see cref="MeterDataTable"/>: a timestamp and its per-channel readings.</summary>
public readonly record struct MeterDataRow(DateTime Timestamp, IReadOnlyList<double?> Readings);
