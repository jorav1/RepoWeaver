using System;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

public sealed class SecretFieldProtector : ISecretFieldProtector
{
    private const string Prefix = "v1:";

    private readonly IDataProtector _protector;

    public bool HasDecryptFailure { get; private set; }

    public event Action? DecryptFailed;

    public SecretFieldProtector(IDataProtector protector) => _protector = protector;

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return "";
        var cipher = _protector.Protect(Encoding.UTF8.GetBytes(plaintext));
        return Prefix + Convert.ToBase64String(cipher);
    }

    public string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return stored;   // legacy plaintext — used as-is, re-encrypted on next save

        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(Convert.FromBase64String(stored[Prefix.Length..])));
        }
        catch
        {
            // Keys lost or ciphertext corrupted: surface the failure once, hand back an empty value, never crash the load.
            HasDecryptFailure = true;
            DecryptFailed?.Invoke();
            return "";
        }
    }
}
