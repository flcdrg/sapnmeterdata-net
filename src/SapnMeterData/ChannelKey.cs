namespace SapnMeterData;

/// <summary>
/// Identifies a single data column in a <see cref="MeterDataFrame"/> as a (meter, channel) pair.
/// Equivalent to the pandas MultiIndex column level names ('meter', 'channel') used by the
/// original Python library.
/// </summary>
public readonly record struct ChannelKey(string Meter, string Channel)
{
    public override string ToString() => $"({Meter}, {Channel})";
}
