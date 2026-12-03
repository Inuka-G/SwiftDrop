using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using SwiftDrop.Dispatch.Contracts;
using SwiftDrop.Dispatch.Data.Entities;
using SwiftDrop.Dispatch.Data.Repositories;
using SwiftDrop.Parcels.Contracts;
using SwiftDrop.Identity.Contracts;

namespace SwiftDrop.Dispatch.Business.Services;

internal sealed class DispatchService(IDispatchRepository repository,
    ICourierEligibilityGateway couriers, IParcelAssignmentGateway parcels,
    IZoneLookup zones, IParcelDispatchDirectory parcelDirectory,
    ILogger<DispatchService> logger, ICourierAccountProvisioner accountProvisioner) : IDispatchService
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> CourierAssignmentGates = new();
    private static readonly TimeZoneInfo CourierBusinessTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Colombo");

    public async Task<UnassignedParcelPage> ListUnassignedAsync(Guid? zoneId, DateTimeOffset? from,
        DateTimeOffset? to, int page, int pageSize, CancellationToken ct)
    {
        await RefreshProjectionAsync(ct);
        var (items, total) = await repository.ListUnassignedAsync(zoneId, from, to, page, pageSize, ct);
        return new(items.Select(x => new UnassignedParcelDto(x.ParcelId, x.TrackingNumber, x.ZoneId, x.CreatedAt,
                x.WeightKg, x.SizeCategory)).ToList(),
            page, pageSize, total);
    }

    public async Task<DispatchParcelPage> ListParcelsAsync(string? status, string? trackingNumber,
        int page, int pageSize, string? assignmentState, CancellationToken ct)
    {
        await RefreshProjectionAsync(ct);
        var (assignments, total) = await repository.ListParcelsAsync(status, trackingNumber, page, pageSize, assignmentState, ct);
        var courierIds = assignments.Where(x => x.CourierId.HasValue).Select(x => x.CourierId!.Value).Distinct().ToArray();
        var names = courierIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await couriers.GetNamesAsync(courierIds, ct);
        var items = assignments.Select(x => new DispatchParcelDto(x.ParcelId, x.TrackingNumber,
            x.CurrentStatus, x.ZoneId, x.CourierId,
            x.CourierId.HasValue ? names.GetValueOrDefault(x.CourierId.Value, "Unknown courier") : null,
            x.State, x.CreatedAt, x.AssignedAt, x.WeightKg, x.SizeCategory)).ToArray();
        return new(items, page, pageSize, total);
    }

    public async Task<DispatchResult<AssignmentDto>> AssignAsync(Guid parcelId, Guid courierId,
        Guid assignedBy, CancellationToken ct)
    {
        var gate = CourierAssignmentGates.GetOrAdd(courierId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var assignment = await repository.GetAsync(parcelId, ct);
            if (assignment is null) return DispatchResult<AssignmentDto>.Fail(DispatchFailure.ParcelNotFound);
            if (assignment.State != AssignmentStates.Unassigned)
                return DispatchResult<AssignmentDto>.Fail(DispatchFailure.ParcelNotAssignable);
            if (!await couriers.IsEligibleAsync(courierId, ct))
                return DispatchResult<AssignmentDto>.Fail(DispatchFailure.CourierNotEligible);
            var courierProfile = await repository.GetCourierProfileAsync(courierId, ct);
            if (courierProfile is null || !courierProfile.IsAvailable)
                return DispatchResult<AssignmentDto>.Fail(DispatchFailure.CourierNotEligible);

            // Parcels is the authoritative source for assignment timestamps, including
            // deliveries already completed today. Count assignments, not active load.
            var now = DateTimeOffset.UtcNow;
            var localNow = TimeZoneInfo.ConvertTime(now, CourierBusinessTimeZone);
            var localDate = localNow.Date;
            var localStart = new DateTimeOffset(localDate, CourierBusinessTimeZone.GetUtcOffset(localDate));
            var dayStartUtc = localStart.ToUniversalTime();
            var nextDayStartUtc = localStart.AddDays(1).ToUniversalTime();
            var parcelSnapshot = await parcelDirectory.GetDispatchSnapshotAsync(ct);
            var assignedToday = (parcelSnapshot ?? Array.Empty<DispatchableParcelSnapshot>()).Count(x =>
                x.CourierId == courierId && x.AssignedAtUtc >= dayStartUtc && x.AssignedAtUtc < nextDayStartUtc);
            if (assignedToday >= DispatchLimits.DailyCourierParcelLimit)
                return DispatchResult<AssignmentDto>.Fail(DispatchFailure.CourierDailyAssignmentLimitReached);

            var parcelAssignment = await parcels.AssignAsync(parcelId, courierId, ct);
            if (parcelAssignment is null)
                return DispatchResult<AssignmentDto>.Fail(DispatchFailure.ParcelNotAssignable);

            await repository.RecordCourierAssignmentAsync(parcelId, courierId, assignedBy,
                parcelAssignment.AssignedAtUtc, ct);

            return DispatchResult<AssignmentDto>.Success(new(parcelId, courierId, assignedBy,
                parcelAssignment.AssignedAtUtc));
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<CourierProfileResult> RegisterCourierAsync(Guid courierId, Guid? zoneId,
        string? vehicleType, string? licensePlate, CancellationToken ct)
    {
        if (!await couriers.IsActiveCourierAsync(courierId, ct))
            return CourierProfileResult.Fail(DispatchFailure.CourierNotEligible);
        if (await repository.GetCourierProfileAsync(courierId, ct) is not null)
            return CourierProfileResult.Fail(DispatchFailure.CourierAlreadyRegistered);
        if (zoneId.HasValue && !await zones.ExistsAsync(zoneId.Value, ct))
            return CourierProfileResult.Fail(DispatchFailure.ZoneNotFound);
        var profile = new CourierProfile
        {
            CourierId = courierId,
            ZoneId = zoneId,
            IsAvailable = true,
            VehicleType = vehicleType?.Trim(),
            LicensePlate = licensePlate?.Trim(),
            Version = 0
        };
        try
        {
            await repository.AddCourierProfileAsync(profile, ct);
            await repository.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return CourierProfileResult.Fail(DispatchFailure.CourierAlreadyRegistered);
        }
        return await ToDtoAsync(profile, ct);
    }

    public async Task<CourierRegistrationResult> RegisterNewCourierAsync(string fullName, string email,
        string vehicleType, string licensePlate, CancellationToken ct)
    {
        var account = await accountProvisioner.CreateCourierAsync(fullName, email, ct);
        if (account.EmailAlreadyExists) return CourierRegistrationResult.Fail(DispatchFailure.CourierAccountAlreadyExists);
        if (!account.IsSuccess) throw new InvalidOperationException("Courier account provisioning returned an incomplete result.");

        try
        {
            var registration = await RegisterCourierAsync(account.UserId!.Value, null, vehicleType, licensePlate, ct);
            if (!registration.IsSuccess)
            {
                await accountProvisioner.DeactivateCourierAsync(account.UserId.Value, CancellationToken.None);
                return CourierRegistrationResult.Fail(registration.Failure!.Value);
            }
            return CourierRegistrationResult.Success(registration.Profile!, account.InitialPassword!);
        }
        catch
        {
            await accountProvisioner.DeactivateCourierAsync(account.UserId!.Value, CancellationToken.None);
            throw;
        }
    }

    public async Task<CourierProfileResult> UpdateCourierAsync(Guid courierId, Guid? zoneId, bool? isAvailable,
        string? vehicleType, string? licensePlate, CancellationToken ct)
    {
        var profile = await repository.GetCourierProfileAsync(courierId, ct);
        if (profile is null) return CourierProfileResult.Fail(DispatchFailure.CourierProfileNotFound);
        if (zoneId.HasValue)
        {
            if (!await zones.ExistsAsync(zoneId.Value, ct)) return CourierProfileResult.Fail(DispatchFailure.ZoneNotFound);
            profile.ZoneId = zoneId;
        }
        if (isAvailable.HasValue) profile.IsAvailable = isAvailable.Value;
        if (vehicleType is not null) profile.VehicleType = vehicleType.Trim();
        if (licensePlate is not null) profile.LicensePlate = licensePlate.Trim();
        profile.Version++;
        try { await repository.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return CourierProfileResult.Fail(DispatchFailure.ConcurrencyConflict); }
        return await ToDtoAsync(profile, ct);
    }

    public async Task<DispatchResult<bool>> DeleteCourierAsync(Guid courierId, CancellationToken ct)
    {
        var result = await repository.DeleteCourierProfileAsync(courierId, ct);
        return result switch
        {
            CourierProfileDeleteStatus.Deleted => DispatchResult<bool>.Success(true),
            CourierProfileDeleteStatus.NotFound => DispatchResult<bool>.Fail(DispatchFailure.CourierProfileNotFound),
            CourierProfileDeleteStatus.HasActiveDeliveries => DispatchResult<bool>.Fail(DispatchFailure.CourierHasActiveDeliveries),
            _ => DispatchResult<bool>.Fail(DispatchFailure.ConcurrencyConflict),
        };
    }

    public async Task<CourierProfilePage> ListCouriersAsync(Guid? zoneId, bool? isAvailable,
        int page, int pageSize, CancellationToken ct)
    {
        var (profiles, total) = await repository.ListCouriersAsync(zoneId, isAvailable, page, pageSize, ct);
        var ids = profiles.Select(p => p.CourierId).ToArray();
        var names = ids.Length == 0
            ? new Dictionary<Guid, string>()
            : await couriers.GetNamesAsync(ids, ct);
        var workloads = await repository.GetWorkloadsAsync(ids, ct);
        var eligibleIds = new HashSet<Guid>();
        foreach (var profile in profiles)
            if (await couriers.IsEligibleAsync(profile.CourierId, ct)) eligibleIds.Add(profile.CourierId);
        var items = profiles.Select(p => new CourierProfileDto(p.CourierId,
            names.GetValueOrDefault(p.CourierId, "Unknown courier"), p.ZoneId,
            p.IsAvailable && eligibleIds.Contains(p.CourierId), p.VehicleType, p.LicensePlate,
            workloads.GetValueOrDefault(p.CourierId))).ToList();
        return new(items, page, pageSize, total);
    }

    public async Task<CourierDashboardSummary> GetCourierSummaryAsync(CancellationToken ct)
    {
        var summary = await repository.GetCourierSummaryAsync(ct);
        return new(summary.Total, summary.Available, summary.Unavailable, summary.ActiveDeliveries);
    }

    public async Task<DispatchDashboardSummary> GetDashboardSummaryAsync(CancellationToken ct)
    {
        await RefreshProjectionAsync(ct);
        var summary = await repository.GetDashboardSummaryAsync(ct);
        return new(summary.Unassigned, summary.AvailableCouriers, summary.CouriersWithActiveDeliveries,
            summary.ActiveDeliveries, summary.TotalCouriers);
    }

    private async Task<CourierProfileResult> ToDtoAsync(CourierProfile profile, CancellationToken ct)
    {
        var names = await couriers.GetNamesAsync([profile.CourierId], ct);
        var workloads = await repository.GetWorkloadsAsync([profile.CourierId], ct);
        return CourierProfileResult.Success(new CourierProfileDto(profile.CourierId,
            names.GetValueOrDefault(profile.CourierId, "Unknown courier"), profile.ZoneId, profile.IsAvailable,
            profile.VehicleType, profile.LicensePlate, workloads.GetValueOrDefault(profile.CourierId)));
    }

    private async Task RefreshProjectionAsync(CancellationToken ct)
    {
        try
        {
            var currentParcels = await parcelDirectory.GetDispatchSnapshotAsync(ct);
            await repository.ReconcileParcelsAsync(currentParcels, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Dispatch owns a durable projection and parcel events keep it current.
            // A temporary Parcels read/reconciliation failure should not make both
            // Dispatch Board lists unavailable; serve the last synchronized state.
            logger.LogWarning(ex,
                "Could not refresh the Dispatch projection from Parcels. Serving the last synchronized Dispatch data.");
        }
    }
}
