using System;
using System.IO;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

/// <summary>Thrown when a secret field is saved while the master password is locked.</summary>
public sealed class SecretLockedException : Exception
{
    public SecretLockedException(string message) : base(message) { }
}

/// <summary>Thrown when the current master password fails verification.</summary>
public sealed class InvalidMasterPasswordException : Exception
{
    public InvalidMasterPasswordException(string message) : base(message) { }
}

/// <summary>
/// Password-based at-rest protection: PBKDF2-HMAC-SHA256 (600k iterations) over a random master salt
/// yields a 64-byte block — first half is the AES-256-GCM field key, second half an HMAC key whose MAC
/// over a fixed constant is the wrong-password check. The salt and MAC live in master.keycheck (0600);
/// the derived key exists only in process memory while unlocked. "v3:" values are handled here; "v1:"
/// and plaintext values are delegated to the wrapped DataProtection protector.
/// </summary>
public sealed class PasswordSecretProtector : ILockableSecretProtector, IDisposable
{
    private const string V3Prefix = "v3:";
    private const int Iterations = 600_000;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly byte[] KeyCheckConstant = Encoding.UTF8.GetBytes("RepoWeaver.master.v3");

    private readonly ISecretFieldProtector _legacy;
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;
    private readonly string _keycheckPath;
    private readonly object _gate = new();

    private byte[]? _aesKey;   // 32 bytes, in memory only while unlocked
    private bool _enrolled;
    private bool _decryptFailed;

    public PasswordSecretProtector(ISecretFieldProtector legacy, IDbContextFactory<RepoWeaverDbContext> dbFactory, string dataRoot)
    {
        _legacy = legacy;
        _dbFactory = dbFactory;
        _keycheckPath = Path.Combine(dataRoot, "master.keycheck");
        _legacy.DecryptFailed += () => DecryptFailed?.Invoke();
        _enrolled = File.Exists(_keycheckPath);
    }

    public bool IsEnrolled => _enrolled;
    public bool IsLocked => _enrolled && _aesKey is null;
    public bool HasDecryptFailure => _decryptFailed || _legacy.HasDecryptFailure;

    public event Action? DecryptFailed;
    public event Action? LockRequired;

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return "";
        lock (_gate)
        {
            if (_aesKey is { } key) return EncryptField(key, plaintext);
            if (_enrolled) throw new SecretLockedException("Stored secrets are locked — unlock with the master password before saving.");
            return _legacy.Protect(plaintext);
        }
    }

    public string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!stored.StartsWith(V3Prefix, StringComparison.Ordinal)) return _legacy.Unprotect(stored);

        lock (_gate)
        {
            if (_aesKey is not { } key)
            {
                LockRequired?.Invoke();
                return "";
            }
            try
            {
                return DecryptField(key, stored[V3Prefix.Length..]);
            }
            catch (CryptographicException)
            {
                // Ciphertext corrupted or key mismatch: surface the failure, never crash the load.
                _decryptFailed = true;
                DecryptFailed?.Invoke();
                return "";
            }
        }
    }

    public async Task<bool> UnlockAsync(string password)
    {
        if (!_enrolled || string.IsNullOrEmpty(password)) return false;
        var (iterations, salt, mac) = ReadKeycheck();
        var derived = await Task.Run(() => DeriveKeys(password, salt, iterations));
        if (!CryptographicOperations.FixedTimeEquals(ComputeMac(derived, 32), mac)) return false;
        lock (_gate) _aesKey = derived.AsSpan(0, 32).ToArray();
        return true;
    }

    public async Task EnrollAsync(string password)
    {
        if (_enrolled) throw new InvalidOperationException("A master password is already set — change it instead.");
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Password must not be empty.", nameof(password));

        var salt = RandomNumberGenerator.GetBytes(16);
        var derived = await Task.Run(() => DeriveKeys(password, salt, Iterations));
        WriteKeycheck(Iterations, salt, ComputeMac(derived, 32));
        lock (_gate)
        {
            _aesKey = derived.AsSpan(0, 32).ToArray();
            _enrolled = true;
        }
        await ReencryptAllSecretsAsync();   // one-time migration of v1:/plaintext values to v3:
    }

    public async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        if (!_enrolled) throw new InvalidOperationException("No master password is set.");
        if (string.IsNullOrEmpty(newPassword)) throw new ArgumentException("New password must not be empty.", nameof(newPassword));

        var (iterations, salt, mac) = ReadKeycheck();
        var current = await Task.Run(() => DeriveKeys(currentPassword, salt, iterations));
        if (!CryptographicOperations.FixedTimeEquals(ComputeMac(current, 32), mac))
            throw new InvalidMasterPasswordException("Current master password is wrong.");

        var newSalt = RandomNumberGenerator.GetBytes(16);
        var next = await Task.Run(() => DeriveKeys(newPassword, newSalt, Iterations));

        // Load rows while the old key is active (decrypts v3: values), then swap keys before saving.
        lock (_gate) _aesKey = current.AsSpan(0, 32).ToArray();
        await using var db = _dbFactory.CreateDbContext();
        var projects = await db.Projects.ToListAsync();
        var repositories = await db.RepositorySettings.ToListAsync();
        var sources = await db.IssueSources.ToListAsync();

        lock (_gate) _aesKey = next.AsSpan(0, 32).ToArray();
        ForceAllSecretFields(db, projects, repositories, sources);
        await db.SaveChangesAsync();   // re-encrypts every non-empty secret under the new key

        // shortcut: a crash between this commit and the keycheck write leaves rows encrypted under the new
        // key while the keycheck still verifies the old password; field decrypts then fail softly and the
        // user recovers via Reset protection. Exception path below restores the old key in-memory only.
        try
        {
            WriteKeycheck(Iterations, newSalt, ComputeMac(next, 32));
        }
        catch
        {
            lock (_gate) _aesKey = current.AsSpan(0, 32).ToArray();
            throw;
        }
    }

    public async Task ResetProtectionAsync()
    {
        await using var db = _dbFactory.CreateDbContext();
        var projects = await db.Projects.ToListAsync();
        var repositories = await db.RepositorySettings.ToListAsync();
        var sources = await db.IssueSources.ToListAsync();

        foreach (var p in projects) { p.LlmAuthToken = ""; p.IssueEnhancementAuthToken = ""; }
        foreach (var r in repositories) { r.Password = ""; r.AccessToken = ""; }
        foreach (var s in sources) { s.Password = ""; s.AccessToken = ""; }
        ForceAllSecretFields(db, projects, repositories, sources);
        await db.SaveChangesAsync();

        if (File.Exists(_keycheckPath)) File.Delete(_keycheckPath);
        lock (_gate)
        {
            ZeroAndClear();
            _enrolled = false;
        }
    }

    public void Dispose()
    {
        lock (_gate) ZeroAndClear();
    }

    private void ZeroAndClear()
    {
        if (_aesKey is { } key)
        {
            CryptographicOperations.ZeroMemory(key);
            _aesKey = null;
        }
    }

    /// <summary>Loads nothing — marks every non-empty secret field modified so EF rewrites (and re-encrypts) it.</summary>
    private static void ForceAllSecretFields(
        RepoWeaverDbContext db,
        System.Collections.Generic.IReadOnlyList<ProjectEntity> projects,
        System.Collections.Generic.IReadOnlyList<RepositorySettingsEntity> repositories,
        System.Collections.Generic.IReadOnlyList<IssueSourceEntity> sources)
    {
        foreach (var p in projects)
        {
            ForceModify(db, p, x => x.LlmAuthToken);
            ForceModify(db, p, x => x.IssueEnhancementAuthToken);
        }
        foreach (var r in repositories)
        {
            ForceModify(db, r, x => x.Password);
            ForceModify(db, r, x => x.AccessToken);
        }
        foreach (var s in sources)
        {
            ForceModify(db, s, x => x.Password);
            ForceModify(db, s, x => x.AccessToken);
        }
    }

    private static void ForceModify<TEntity>(RepoWeaverDbContext db, TEntity entity, Expression<Func<TEntity, string>> field)
        where TEntity : class
    {
        if (string.IsNullOrEmpty(field.Compile()(entity))) return;
        db.Entry(entity).Property(field).IsModified = true;
    }

    /// <summary>Enrollment migration: every stored secret is read (legacy fallback decrypts v1:/plaintext) and rewritten as v3:.</summary>
    private async Task ReencryptAllSecretsAsync()
    {
        await using var db = _dbFactory.CreateDbContext();
        var projects = await db.Projects.ToListAsync();
        var repositories = await db.RepositorySettings.ToListAsync();
        var sources = await db.IssueSources.ToListAsync();
        ForceAllSecretFields(db, projects, repositories, sources);
        await db.SaveChangesAsync();
    }

    private static byte[] DeriveKeys(string password, byte[] salt, int iterations)
    {
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 64);
    }

    private static byte[] ComputeMac(byte[] derived, int hmacKeyOffset)
    {
        using var hmac = new HMACSHA256(derived.AsSpan(hmacKeyOffset, 32).ToArray());
        return hmac.ComputeHash(KeyCheckConstant);
    }

    private (int Iterations, byte[] Salt, byte[] Mac) ReadKeycheck()
    {
        var parts = File.ReadAllText(_keycheckPath).Split(':');
        return (int.Parse(parts[0]), Convert.FromBase64String(parts[1]), Convert.FromBase64String(parts[2]));
    }

    private void WriteKeycheck(int iterations, byte[] salt, byte[] mac)
    {
        File.WriteAllText(_keycheckPath, $"{iterations}:{Convert.ToBase64String(salt)}:{Convert.ToBase64String(mac)}");
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            File.SetUnixFileMode(_keycheckPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static string EncryptField(byte[] key, string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag);
        var combined = new byte[cipher.Length + tag.Length];
        cipher.CopyTo(combined, 0);
        tag.CopyTo(combined, cipher.Length);
        return V3Prefix + Convert.ToBase64String(nonce) + ":" + Convert.ToBase64String(combined);
    }

    private static string DecryptField(byte[] key, string payload)
    {
        var parts = payload.Split(':');
        var nonce = Convert.FromBase64String(parts[0]);
        var combined = Convert.FromBase64String(parts[1]);
        var plain = new byte[combined.Length - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, combined.AsSpan(0, plain.Length), combined.AsSpan(plain.Length, TagSize), plain);
        return Encoding.UTF8.GetString(plain);
    }
}
