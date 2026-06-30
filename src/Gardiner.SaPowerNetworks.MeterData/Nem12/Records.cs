namespace Gardiner.SaPowerNetworks.MeterData.Nem12;

/// <summary>A single interval meter reading (an interval value from a NEM12 300 record).</summary>
public sealed record Reading(
    DateTime IntervalStart,
    DateTime IntervalEnd,
    double? Value,
    string UnitOfMeasure,
    string MeterSerialNumber,
    string? QualityMethod,
    string? EventCode,
    string? EventDescription);

/// <summary>The metering point details from a NEM12 200 record.</summary>
public sealed record NmiDetails(
    string Nmi,
    string NmiConfiguration,
    string RegisterId,
    string NmiSuffix,
    string MdmDataStreamIdentifier,
    string MeterSerialNumber,
    string UnitOfMeasure,
    int IntervalLength,
    DateTime? NextScheduledReadDate);
