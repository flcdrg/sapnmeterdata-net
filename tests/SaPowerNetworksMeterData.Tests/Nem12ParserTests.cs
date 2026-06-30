using SaPowerNetworksMeterData;
using SaPowerNetworksMeterData.Nem12;

namespace SaPowerNetworksMeterData.Tests;

public class Nem12ParserTests
{
    private static string BuildSampleNem12(string nmi = "NEM1201009", int interval = 30)
    {
        var numIntervals = 1440 / interval;
        // Interval values 0..n-1 so they are easy to assert against.
        var values = string.Join(",", Enumerable.Range(0, numIntervals).Select(i => i.ToString()));
        return string.Join("\n",
            "100,NEM12,200506081149,UNITEDDP,NEMMCO",
            $"200,{nmi},E1E2,E1,E1,N1,01009,kWh,{interval},20050610",
            $"300,20050610,{values},A,,,20050612141001,",
            "900");
    }

    [Fact]
    public void Parse_ReadsNmiAndChannel()
    {
        var data = Nem12Parser.Parse(BuildSampleNem12());

        Assert.Equal(new[] { "NEM1201009" }, data.Nmis);
        Assert.Equal(new[] { "E1" }, data.ChannelsFor("NEM1201009"));
    }

    [Fact]
    public void Parse_Produces48ReadingsForThirtyMinuteIntervals()
    {
        var data = Nem12Parser.Parse(BuildSampleNem12(interval: 30));
        var readings = data.Readings["NEM1201009"]["E1"];

        Assert.Equal(48, readings.Count);
        Assert.Equal(new DateTime(2005, 6, 10, 0, 0, 0), readings[0].IntervalStart);
        Assert.Equal(new DateTime(2005, 6, 10, 0, 30, 0), readings[0].IntervalEnd);
        Assert.Equal(0d, readings[0].Value);
        Assert.Equal(47d, readings[47].Value);
        Assert.Equal(new DateTime(2005, 6, 10, 23, 30, 0), readings[47].IntervalStart);
    }

    [Fact]
    public void Parse_FiveMinuteIntervalsProduce288Readings()
    {
        var data = Nem12Parser.Parse(BuildSampleNem12(interval: 5));
        var readings = data.Readings["NEM1201009"]["E1"];
        Assert.Equal(288, readings.Count);
    }

    [Fact]
    public void Parse_EmptyReadingValueBecomesNull()
    {
        var sample = string.Join("\n",
            "100,NEM12,200506081149,UNITEDDP,NEMMCO",
            "200,NEM1201009,E1E2,E1,E1,N1,01009,kWh,30,",
            $"300,20050610,{string.Join(",", Enumerable.Repeat("", 48))},A,,,,",
            "900");

        var data = Nem12Parser.Parse(sample);
        Assert.All(data.Readings["NEM1201009"]["E1"], r => Assert.Null(r.Value));
    }

    [Fact]
    public void ToPerNmiTables_BuildsWideTableWithChannelColumn()
    {
        var data = Nem12Parser.Parse(BuildSampleNem12());
        var tables = Nem12Parser.ToPerNmiTables(data);

        var (nmi, table) = Assert.Single(tables);
        Assert.Equal("NEM1201009", nmi);
        Assert.Equal(48, table.RowCount);
        var channel = Assert.Single(table.Channels);
        Assert.Equal(new ChannelKey("NEM1201009", "E1"), channel);
        Assert.Equal(5d, table[new DateTime(2005, 6, 10, 2, 30, 0), channel]);
    }

    [Fact]
    public void Parse_HandlesMultipleChannels()
    {
        var values = string.Join(",", Enumerable.Repeat("1.5", 48));
        var sample = string.Join("\n",
            "100,NEM12,200506081149,UNITEDDP,NEMMCO",
            "200,NEM1201009,E1E2,E1,E1,N1,01009,kWh,30,",
            $"300,20050610,{values},A,,,,",
            "200,NEM1201009,E1E2,E2,E2,N2,01009,kWh,30,",
            $"300,20050610,{values},A,,,,",
            "900");

        var data = Nem12Parser.Parse(sample);
        Assert.Equal(new[] { "E1", "E2" }, data.ChannelsFor("NEM1201009"));

        var table = Nem12Parser.ToPerNmiTables(data)[0].Table;
        Assert.Equal(2, table.Channels.Count);
    }

    [Fact]
    public void Parse_MissingHeaderStillParses()
    {
        var values = string.Join(",", Enumerable.Repeat("2", 48));
        var sample = string.Join("\n",
            "200,NEM1201009,E1E2,E1,E1,N1,01009,kWh,30,",
            $"300,20050610,{values},A,,,,",
            "900");

        var data = Nem12Parser.Parse(sample);
        Assert.Equal(48, data.Readings["NEM1201009"]["E1"].Count);
    }

    [Theory]
    [InlineData("20050610", 2005, 6, 10, 0, 0, 0)]
    [InlineData("200506101430", 2005, 6, 10, 14, 30, 0)]
    [InlineData("20050610143025", 2005, 6, 10, 14, 30, 25)]
    public void ParseDateTime_HandlesNemFormats(string input, int y, int mo, int d, int h, int mi, int s)
    {
        var result = Nem12Parser.ParseDateTime(input);
        Assert.Equal(new DateTime(y, mo, d, h, mi, s), result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-date")]
    [InlineData("2025")]
    public void ParseDateTime_ReturnsNullForInvalid(string input)
    {
        Assert.Null(Nem12Parser.ParseDateTime(input));
    }
}
