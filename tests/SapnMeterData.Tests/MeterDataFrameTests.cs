using SapnMeterData;

namespace SapnMeterData.Tests;

public class MeterDataFrameTests
{
    private static MeterDataFrame SingleColumn(string meter, string channel, params (DateTime, double?)[] values)
    {
        var series = values.Select(v => new KeyValuePair<DateTime, double?>(v.Item1, v.Item2));
        return MeterDataFrame.FromSeries(new ChannelKey(meter, channel), series);
    }

    [Fact]
    public void EmptyForMeter_HasSinglePlaceholderColumnAndNoRows()
    {
        var frame = MeterDataFrame.EmptyForMeter("1234");

        Assert.Equal(0, frame.RowCount);
        var column = Assert.Single(frame.Columns);
        Assert.Equal(new ChannelKey("1234", "None"), column);
    }

    [Fact]
    public void MergeOuter_UnionsIndexAndColumns()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);
        var t1 = new DateTime(2025, 1, 1, 0, 30, 0);
        var t2 = new DateTime(2025, 1, 1, 1, 0, 0);

        var left = SingleColumn("A", "E1", (t0, 1.0), (t1, 2.0));
        var right = SingleColumn("B", "E1", (t1, 3.0), (t2, 4.0));

        var merged = left.MergeOuter(right);

        Assert.Equal(new[] { t0, t1, t2 }, merged.Index);
        Assert.Equal(2, merged.Columns.Count);

        var colA = new ChannelKey("A", "E1");
        var colB = new ChannelKey("B", "E1");
        Assert.Equal(1.0, merged.GetValue(t0, colA));
        Assert.Null(merged.GetValue(t2, colA));
        Assert.Null(merged.GetValue(t0, colB));
        Assert.Equal(4.0, merged.GetValue(t2, colB));
    }

    [Fact]
    public void DropAllNullColumns_RemovesFullyNullColumns()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);
        var t1 = new DateTime(2025, 1, 1, 0, 30, 0);

        var withValues = SingleColumn("A", "E1", (t0, 1.0), (t1, 2.0));
        var allNull = SingleColumn("A", "B1", (t0, null), (t1, null));

        var merged = withValues.MergeOuter(allNull).DropAllNullColumns();

        var column = Assert.Single(merged.Columns);
        Assert.Equal(new ChannelKey("A", "E1"), column);
    }

    [Fact]
    public void MergeAll_ReducesAndDropsAllNullColumns()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);

        var a = SingleColumn("A", "E1", (t0, 1.0));
        var b = SingleColumn("B", "E1", (t0, 2.0));
        var emptyMeter = MeterDataFrame.EmptyForMeter("C");

        var merged = MeterDataFrame.MergeAll(new[] { a, b, emptyMeter });

        // The (C, None) placeholder column is all-null and should be dropped.
        Assert.Equal(2, merged.Columns.Count);
        Assert.DoesNotContain(new ChannelKey("C", "None"), merged.Columns);
        Assert.Equal(1.0, merged.GetValue(t0, new ChannelKey("A", "E1")));
        Assert.Equal(2.0, merged.GetValue(t0, new ChannelKey("B", "E1")));
    }
}
