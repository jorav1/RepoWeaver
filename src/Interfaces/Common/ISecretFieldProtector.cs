using System;

namespace RepoWeaver.Interfaces;

/// <summary>
/// Encrypts secret fields at rest with a per-install DataProtection keyring.
/// Stored values carry a versioned prefix ("v1:"); anything else is legacy plaintext and passes through unchanged.
/// </summary>
public interface ISecretFieldProtector
{
    /// <summary>Sticky flag: at least one stored secret failed to decrypt this run (keys missing or ciphertext corrupted).</summary>
    bool HasDecryptFailure { get; }

    /// <summary>Raised the first time a decrypt fails, so views can tell the user to re-enter the value.</summary>
    event Action? DecryptFailed;

    string Protect(string plaintext);

    string Unprotect(string stored);
}
