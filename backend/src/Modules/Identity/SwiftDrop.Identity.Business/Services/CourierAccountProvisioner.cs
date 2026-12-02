using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using SwiftDrop.Identity.Contracts;
using SwiftDrop.Identity.Data.Entities;
using SwiftDrop.Identity.Data.Repositories;
using SwiftDrop.SharedKernel.Authorization;

namespace SwiftDrop.Identity.Business.Services;

internal sealed class CourierAccountProvisioner(
    IUserRepository users,
    IPasswordHasher<User> hasher) : ICourierAccountProvisioner
{
    public async Task<CourierAccountProvisioningResult> CreateCourierAsync(string fullName, string email, CancellationToken ct)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        if (await users.FindByLoginAsync(normalizedEmail, ct) is not null)
            return new(null, null, EmailAlreadyExists: true);

        var role = await users.GetRoleAsync(Roles.Courier, ct)
            ?? throw new InvalidOperationException("The COURIER role is missing from the roles table.");
        var user = new User(fullName.Trim(), normalizedEmail, username: null, phoneNumber: null, role);
        var initialPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        user.SetPasswordHash(hasher.HashPassword(user, initialPassword));
        await users.AddAsync(user, ct);
        await users.SaveChangesAsync(ct);
        return new(user.Id, initialPassword, EmailAlreadyExists: false);
    }

    public async Task DeactivateCourierAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || !string.Equals(user.Role.Name, Roles.Courier, StringComparison.OrdinalIgnoreCase)) return;
        user.Deactivate();
        await users.SaveChangesAsync(ct);
    }
}
