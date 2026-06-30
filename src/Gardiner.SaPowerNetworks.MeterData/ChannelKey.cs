namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// Identifies a single channel (column) in a <see cref="MeterDataTable"/> as a meter and channel
/// pair. The channel corresponds to a NEM12 NMI suffix (e.g. "E1").
/// </summary>
public readonly record struct ChannelKey(string Meter, string Channel)
{
    public override string ToString() => $"({Meter}, {Channel})";
}
