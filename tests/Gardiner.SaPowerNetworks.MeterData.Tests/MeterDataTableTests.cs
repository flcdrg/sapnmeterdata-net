namespace Gardiner.SaPowerNetworks.MeterData.Tests;

public class MeterDataTableTests
{
    private static MeterDataTable SingleChannel(string meter, string channel, params (DateTime, double?)[] values)
    {
        IReadOnlyList<(DateTime, double?)> points = values;
        return MeterDataTable.FromChannels([(new ChannelKey(meter, channel), points)]);
    }

    [Fact]
    public void Empty_HasNoChannelsAndNoRows()
    {
        var table = MeterDataTable.Empty;

        Assert.Equal(0, table.RowCount);
        Assert.Empty(table.Channels);
        Assert.True(table.IsEmpty);
    }

    [Fact]
    public void Merge_UnionsTimestampsAndChannels()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);
        var t1 = new DateTime(2025, 1, 1, 0, 30, 0);
        var t2 = new DateTime(2025, 1, 1, 1, 0, 0);

        var left = SingleChannel("A", "E1", (t0, 1.0), (t1, 2.0));
        var right = SingleChannel("B", "E1", (t1, 3.0), (t2, 4.0));

        var merged = left.Merge(right);
        
        Assert.Equal([t0, t1, t2], merged.Timestamps);
        Assert.Equal(2, merged.Channels.Count);

        var colA = new ChannelKey("A", "E1");
        var colB = new ChannelKey("B", "E1");
        Assert.Equal(1.0, merged[t0, colA]);
        Assert.Null(merged[t2, colA]);
        Assert.Null(merged[t0, colB]);
        Assert.Equal(4.0, merged[t2, colB]);
    }

    [Fact]
    public void RemoveEmptyChannels_RemovesFullyNullChannels()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);
        var t1 = new DateTime(2025, 1, 1, 0, 30, 0);

        var withValues = SingleChannel("A", "E1", (t0, 1.0), (t1, 2.0));
        var allNull = SingleChannel("A", "B1", (t0, null), (t1, null));

        var merged = withValues.Merge(allNull).RemoveEmptyChannels();

        var channel = Assert.Single(merged.Channels);
        Assert.Equal(new ChannelKey("A", "E1"), channel);
    }

    [Fact]
    public void Combine_MergesAndDropsEmptyChannels()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);

        var a = SingleChannel("A", "E1", (t0, 1.0));
        var b = SingleChannel("B", "E1", (t0, 2.0));

        var combined = MeterDataTable.Combine([a, b, MeterDataTable.Empty]);

        Assert.Equal(2, combined.Channels.Count);
        Assert.Equal(1.0, combined[t0, new ChannelKey("A", "E1")]);
        Assert.Equal(2.0, combined[t0, new ChannelKey("B", "E1")]);
    }

    [Fact]
    public void Combine_OfNothingReturnsEmpty()
    {
        Assert.True(MeterDataTable.Combine([]).IsEmpty);
    }

    [Fact]
    public void Rows_YieldsTimestampOrderedReadings()
    {
        var t0 = new DateTime(2025, 1, 1, 0, 0, 0);
        var t1 = new DateTime(2025, 1, 1, 0, 30, 0);

        var table = SingleChannel("A", "E1", (t1, 2.0), (t0, 1.0));

        var rows = table.Rows.ToList();
        Assert.Equal(t0, rows[0].Timestamp);
        Assert.Equal(1.0, rows[0].Readings[0]);
        Assert.Equal(t1, rows[1].Timestamp);
        Assert.Equal(2.0, rows[1].Readings[0]);
    }
}
