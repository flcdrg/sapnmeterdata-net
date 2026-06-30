namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>
/// An NMI assigned to the logged-in account, as returned by the portal's
/// <c>CADEnergyDashboardController.getNmiAssignments</c> remoting call.
/// </summary>
public sealed record NmiAssignment(
    string Nmi,
    string Company,
    string? MeterSerialNumber,
    string? MeterTypeDescription,
    string? Description,
    string? FullName,
    string? SupplyStreet,
    string? SupplySuburb,
    string? SupplyPostcode,
    bool IsDefault,
    DateTimeOffset? StartDate);
