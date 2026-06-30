namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// Helpers to fetch and merge interval data across multiple meters.
/// </summary>
public static class MeterData
{
    /// <summary>
    /// Fetches and merges data for an explicit set of <see cref="Meter"/> instances.
    /// </summary>
    private static async Task<MeterDataTable> GetAllAsync(
        IEnumerable<Meter> meters,
        DateTime start,
        DateTime end,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meters);

        var tables = new List<MeterDataTable>();
        foreach (var meter in meters)
        {
            tables.Add(await meter.GetDataAsync(start, end, cancellationToken).ConfigureAwait(false));
        }

        if (tables.Count == 0)
        {
            throw new ArgumentException("At least one meter is required.", nameof(meters));
        }

        return MeterDataTable.Combine(tables);
    }

    /// <summary>
    /// Fetches and merges data for a set of NMIs using the supplied authenticated <see cref="Login"/>.
    /// </summary>
    public static Task<MeterDataTable> GetAllAsync(
        IEnumerable<string> nmis,
        DateTime start,
        DateTime end,
        Login login,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nmis);
        ArgumentNullException.ThrowIfNull(login);

        var meters = nmis.Select(nmi => new Meter(nmi, login));
        return GetAllAsync(meters, start, end, cancellationToken);
    }
}
