using System;
using System.Threading.Tasks;

namespace RepoWeaver.Interfaces;

/// <summary>
/// A secret protector that can be enrolled with a user master password and locked/unlocked at runtime.
/// Values protected while unlocked carry the "v3:" prefix (PBKDF2 → AES-256-GCM); "v1:" (DataProtection)
/// and plaintext values are delegated to the wrapped legacy protector.
/// </summary>
public interface ILockableSecretProtector : ISecretFieldProtector
{
    bool IsEnrolled { get; }
    bool IsLocked { get; }

    /// <summary>Raised when a v3: value is read while locked, so views can prompt for unlock.</summary>
    event Action? LockRequired;

    Task<bool> UnlockAsync(string password);
    Task EnrollAsync(string password);
    Task ChangePasswordAsync(string currentPassword, string newPassword);
    Task ResetProtectionAsync();
}
