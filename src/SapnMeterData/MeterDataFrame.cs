using System.Globalization;
using System.Text;

namespace SapnMeterData;

/// <summary>
/// A lightweight, time-indexed data frame that mirrors the subset of pandas behaviour used by the
/// original Python <c>sapnmeterdata</c> library: a sorted <see cref="DateTime"/> index and a set of
/// (meter, channel) columns of nullable <see cref="double"/> values.
/// </summary>
public sealed class MeterDataFrame
{
    private readonly List<DateTime> _index;
    private readonly List<ChannelKey> _columns;
    // column -> (timestamp -> value). Missing entries represent NaN/null.
    private readonly Dictionary<ChannelKey, Dictionary<DateTime, double?>> _data;

    private MeterDataFrame(
        List<DateTime> index,
        List<ChannelKey> columns,
        Dictionary<ChannelKey, Dictionary<DateTime, double?>> data)
    {
        _index = index;
        _columns = columns;
        _data = data;
    }

    /// <summary>The sorted row index (interval start timestamps).</summary>
    public IReadOnlyList<DateTime> Index => _index;

    /// <summary>The columns, ordered as inserted.</summary>
    public IReadOnlyList<ChannelKey> Columns => _columns;

    /// <summary>Number of rows.</summary>
    public int RowCount => _index.Count;

    /// <summary>Whether the frame has no columns and no rows.</summary>
    public bool IsEmpty => _columns.Count == 0 && _index.Count == 0;

    /// <summary>
    /// Get the value at the given timestamp and column, or <c>null</c> when missing.
    /// </summary>
    public double? GetValue(DateTime timestamp, ChannelKey column)
    {
        if (_data.TryGetValue(column, out var series) && series.TryGetValue(timestamp, out var value))
        {
            return value;
        }

        return null;
    }

    /// <summary>
    /// Create a frame from a single column's series of (timestamp, value) pairs.
    /// </summary>
    internal static MeterDataFrame FromSeries(ChannelKey column, IEnumerable<KeyValuePair<DateTime, double?>> series)
    {
        var dict = new Dictionary<DateTime, double?>();
        foreach (var kvp in series)
        {
            dict[kvp.Key] = kvp.Value;
        }

        var index = dict.Keys.ToList();
        index.Sort();

        var data = new Dictionary<ChannelKey, Dictionary<DateTime, double?>> { [column] = dict };
        return new MeterDataFrame(index, new List<ChannelKey> { column }, data);
    }

    /// <summary>
    /// Build a frame from per-column series. Each entry maps a column to its (timestamp, value) data.
    /// The resulting index is the sorted union of all timestamps.
    /// </summary>
    internal static MeterDataFrame FromColumns(IReadOnlyList<(ChannelKey Column, IReadOnlyList<(DateTime Timestamp, double? Value)> Values)> columns)
    {
        var data = new Dictionary<ChannelKey, Dictionary<DateTime, double?>>();
        var columnKeys = new List<ChannelKey>();
        var indexSet = new SortedSet<DateTime>();

        foreach (var (column, values) in columns)
        {
            columnKeys.Add(column);
            var series = new Dictionary<DateTime, double?>();
            foreach (var (timestamp, value) in values)
            {
                series[timestamp] = value;
                indexSet.Add(timestamp);
            }

            data[column] = series;
        }

        return new MeterDataFrame(indexSet.ToList(), columnKeys, data);
    }

    /// <summary>
    /// Create an empty placeholder frame with a single (meter, "None") column and no rows. This
    /// mirrors the empty MultiIndex DataFrame the Python library returns when a meter has no data.
    /// </summary>
    public static MeterDataFrame EmptyForMeter(string meter)
    {
        var column = new ChannelKey(meter, "None");
        return new MeterDataFrame(
            new List<DateTime>(),
            new List<ChannelKey> { column },
            new Dictionary<ChannelKey, Dictionary<DateTime, double?>> { [column] = new() });
    }

    /// <summary>
    /// Outer-join this frame with another on the time index (equivalent to
    /// <c>pd.merge(left, right, left_index=True, right_index=True, how='outer')</c>).
    /// </summary>
    public MeterDataFrame MergeOuter(MeterDataFrame other)
    {
        var indexSet = new SortedSet<DateTime>(_index);
        indexSet.UnionWith(other._index);

        var columns = new List<ChannelKey>(_columns);
        var data = new Dictionary<ChannelKey, Dictionary<DateTime, double?>>();
        foreach (var column in _columns)
        {
            data[column] = new Dictionary<DateTime, double?>(_data[column]);
        }

        foreach (var column in other._columns)
        {
            if (!data.ContainsKey(column))
            {
                columns.Add(column);
                data[column] = new Dictionary<DateTime, double?>();
            }

            foreach (var kvp in other._data[column])
            {
                data[column][kvp.Key] = kvp.Value;
            }
        }

        return new MeterDataFrame(indexSet.ToList(), columns, data);
    }

    /// <summary>
    /// Drop any column whose values are entirely null/missing (equivalent to
    /// <c>df.dropna(axis=1, how='all')</c>).
    /// </summary>
    public MeterDataFrame DropAllNullColumns()
    {
        var columns = new List<ChannelKey>();
        var data = new Dictionary<ChannelKey, Dictionary<DateTime, double?>>();

        foreach (var column in _columns)
        {
            var series = _data[column];
            var hasValue = series.Values.Any(static v => v.HasValue);
            if (hasValue)
            {
                columns.Add(column);
                data[column] = new Dictionary<DateTime, double?>(series);
            }
        }

        return new MeterDataFrame(new List<DateTime>(_index), columns, data);
    }

    /// <summary>
    /// Reduce a sequence of frames with an outer merge and drop all-null columns, mirroring the
    /// Python <c>getall</c> reduction.
    /// </summary>
    public static MeterDataFrame MergeAll(IEnumerable<MeterDataFrame> frames)
    {
        MeterDataFrame? merged = null;
        foreach (var frame in frames)
        {
            merged = merged is null ? frame : merged.MergeOuter(frame);
        }

        if (merged is null)
        {
            throw new InvalidOperationException("No frames to merge.");
        }

        return merged.DropAllNullColumns();
    }

    /// <summary>Render the frame as a simple CSV-style table for display/debugging.</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        sb.Append("t_start");
        foreach (var column in _columns)
        {
            sb.Append(',').Append(column.Meter).Append('_').Append(column.Channel);
        }

        sb.AppendLine();

        foreach (var timestamp in _index)
        {
            sb.Append(timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            foreach (var column in _columns)
            {
                sb.Append(',');
                var value = GetValue(timestamp, column);
                if (value.HasValue)
                {
                    sb.Append(value.Value.ToString(CultureInfo.InvariantCulture));
                }
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }
}
