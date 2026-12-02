namespace SwiftDrop.Parcels.Contracts;

/// Minimal, PII-free parcel view used by Reporting to reconcile its read model
/// when asynchronous status events are delayed or unavailable.
public interface IParcelReportingDirectory
{
    Task<IReadOnlyList<ParcelReportingSnapshot>> GetReportingSnapshotAsync(CancellationToken ct);
}

public sealed record ParcelReportingSnapshot(
    Guid ParcelId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string CurrentStatus);
