namespace SapnMeterData;

/// <summary>
/// Helpers to fetch and merge interval data across multiple meters. Translation of the Python
/// <c>getall</c> function and its overloads.
/// </summary>
public static class MeterData
{
    /// <summary>
    /// Fetch and merge data for an explicit set of <see cref="Meter"/> instances.
    /// </summary>
    public static async Task<MeterDataFrame> GetAllAsync(
        IEnumerable<Meter> meters,
        DateTime start,
        DateTime end,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meters);

        var frames = new List<MeterDataFrame>();
        foreach (var meter in meters)
        {
            frames.Add(await meter.GetDataAsync(start, end, cancellationToken).ConfigureAwait(false));
        }

        if (frames.Count == 0)
        {
            throw new ArgumentException("meterlist must not be empty", nameof(meters));
        }

        return MeterDataFrame.MergeAll(frames);
    }

    /// <summary>
    /// Fetch and merge data for a set of NMIs using the supplied authenticated <see cref="Login"/>.
    /// </summary>
    public static Task<MeterDataFrame> GetAllAsync(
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
