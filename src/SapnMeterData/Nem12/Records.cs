namespace SapnMeterData.Nem12;

/// <summary>Represents a single interval meter reading (NEM12 300 record interval value).</summary>
public sealed record Reading(
    DateTime TStart,
    DateTime TEnd,
    double? Value,
    string Uom,
    string MeterSerialNumber,
    string? QualityMethod,
    string? EventCode,
    string? EventDescription);

/// <summary>NMI data details record (NEM12 200 record).</summary>
public sealed record NmiDetails(
    string Nmi,
    string NmiConfiguration,
    string RegisterId,
    string NmiSuffix,
    string MdmDataStreamIdentifier,
    string MeterSerialNumber,
    string Uom,
    int IntervalLength,
    DateTime? NextScheduledReadDate);
