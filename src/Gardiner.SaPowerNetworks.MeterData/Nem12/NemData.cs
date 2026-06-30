namespace Gardiner.SaPowerNetworks.MeterData.Nem12;

/// <summary>
/// Parsed NEM12 data: readings nested by NMI then channel (NMI suffix), preserving the order in
/// which NMIs and channels are first seen.
/// </summary>
public sealed class NemData
{
    private readonly List<string> _nmiOrder = [];
    private readonly Dictionary<string, List<string>> _channelOrder = [];

    /// <summary>Readings indexed by NMI then channel (NMI suffix).</summary>
    public Dictionary<string, Dictionary<string, List<Reading>>> Readings { get; } = [];

    /// <summary>NMIs in the order they were first encountered.</summary>
    public IReadOnlyList<string> Nmis => _nmiOrder;

    /// <summary>Channels (NMI suffixes) for an NMI, in the order first encountered.</summary>
    public IReadOnlyList<string> ChannelsFor(string nmi) =>
        _channelOrder.TryGetValue(nmi, out var channels) ? channels : [];

    internal void EnsureChannel(string nmi, string suffix)
    {
        if (!Readings.TryGetValue(nmi, out var channels))
        {
            channels = [];
            Readings[nmi] = channels;
            _nmiOrder.Add(nmi);
            _channelOrder[nmi] = [];
        }

        if (!channels.ContainsKey(suffix))
        {
            channels[suffix] = [];
            _channelOrder[nmi].Add(suffix);
        }
    }
}
