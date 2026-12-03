namespace SwiftDrop.Identity.Contracts;

public sealed record CourierAccountProvisioningResult(Guid? UserId, string? InitialPassword, bool EmailAlreadyExists)
{
    public bool IsSuccess => UserId.HasValue && InitialPassword is not null;
}

/// <summary>Creates a new local courier identity for Dispatch. The generated password is returned once.</summary>
public interface ICourierAccountProvisioner
{
    Task<CourierAccountProvisioningResult> CreateCourierAsync(string fullName, string email, CancellationToken ct);
    Task DeactivateCourierAsync(Guid userId, CancellationToken ct);
}
