using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Services;

/// <summary>Rejects a new password that matches the current one or any of the last 5 (FR-AUTH-002).</summary>
public class PasswordHistoryValidator(AppDbContext db, IPasswordHasher<AppUser> hasher) : IPasswordValidator<AppUser>
{
    public const int Remember = 5;

    public async Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (string.IsNullOrEmpty(password)) return IdentityResult.Success;

        var hashes = await db.PasswordHistory
            .Where(h => h.UserId == user.Id)
            .OrderByDescending(h => h.CreatedAtUtc)
            .Take(Remember)
            .Select(h => h.PasswordHash)
            .ToListAsync();
        if (user.PasswordHash is not null) hashes.Add(user.PasswordHash);

        foreach (var hash in hashes)
        {
            if (hasher.VerifyHashedPassword(user, hash, password) != PasswordVerificationResult.Failed)
                return IdentityResult.Failed(new IdentityError
                {
                    Code = "PasswordReused",
                    Description = $"You cannot reuse your current password or any of your last {Remember} passwords.",
                });
        }
        return IdentityResult.Success;
    }

    /// <summary>Call after a successful password change, passing the hash the user had before it.</summary>
    public static void StorePrevious(AppDbContext db, Guid userId, string? previousHash)
    {
        if (previousHash is not null)
            db.PasswordHistory.Add(new PasswordHistory { UserId = userId, PasswordHash = previousHash });
    }
}
