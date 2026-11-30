using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.Security;

/// <summary>
/// Password-based at-rest protection (v3: PBKDF2 → AES-256-GCM): enrollment, unlock, locked-state
/// semantics, legacy migration, password change, and reset. Uses ephemeral DP keyrings and temp
/// dataRoot/DB files — never touches the real ~/.repoweaver.
/// </summary>
public sealed class PasswordProtectionTests : IDisposable
{
    private readonly string _dataRoot;
    private readonly string _dbPath;

    public PasswordProtectionTests()
    {
        _dataRoot = Path.Combine(Path.GetTempPath(), $"rw-pw-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dataRoot);
        _dbPath = Path.Combine(_dataRoot, "test.db");
    }

    public void Dispose() => Directory.Delete(_dataRoot, recursive: true);

    private static ISecretFieldProtector NewEphemeralDpProtector()
    {
        var services = new ServiceCollection();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        var provider = services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>();
        return new SecretFieldProtector(provider.CreateProtector("RepoWeaver.Secrets.v1"));
    }

    /// <summary>Factory whose contexts use whatever protector is assigned — must be the password
    /// protector once enrolled, or v3: values would not decrypt (and migration would re-encrypt as v1:).</summary>
    private sealed class TestFactory : IDbContextFactory<RepoWeaverDbContext>
    {
        private readonly string _dbPath;
        public ISecretFieldProtector Protector { get; set; }
        public TestFactory(string dbPath) => _dbPath = dbPath;
        public RepoWeaverDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
                .UseSqlite($"Data Source={_dbPath}")
                .ReplaceService<IModelCacheKeyFactory, UniqueModelCacheKeyFactory>()
                .Options;
            var ctx = new RepoWeaverDbContext(options, Protector);
            ctx.Database.EnsureCreated();
            return ctx;
        }
    }

    /// <summary>Creates the password protector and wires its factory to use it for all context work.</summary>
    private PasswordSecretProtector NewPasswordProtector(ISecretFieldProtector legacy)
    {
        var factory = new TestFactory(_dbPath);
        var protector = new PasswordSecretProtector(legacy, factory, _dataRoot);
        factory.Protector = protector;
        return protector;
    }

    [Fact]
    public async Task Unenrolled_PassesThroughToLegacy()
    {
        var dp = NewEphemeralDpProtector();
        var protector = new PasswordSecretProtector(dp, new TestFactory(_dbPath) { Protector = dp }, _dataRoot);

        Assert.False(protector.IsEnrolled);
        var stored = protector.Protect("legacy-secret");
        Assert.StartsWith("v1:", stored);
        Assert.Equal("legacy-secret", protector.Unprotect(stored));
    }

    [Fact]
    public async Task Enroll_ThenRoundTrip_UsesV3Format()
    {
        var dp = NewEphemeralDpProtector();
        var protector = NewPasswordProtector(dp);
        await protector.EnrollAsync("correct horse battery staple");

        Assert.True(protector.IsEnrolled);
        Assert.False(protector.IsLocked);
        Assert.True(File.Exists(Path.Combine(_dataRoot, "master.keycheck")));

        var stored = protector.Protect("top-secret-token");
        Assert.StartsWith("v3:", stored);
        Assert.DoesNotContain("top-secret-token", stored);
        Assert.Equal("top-secret-token", protector.Unprotect(stored));
    }

    [Fact]
    public async Task WrongPassword_FailsCleanly_RightPasswordUnlocks()
    {
        var dp = NewEphemeralDpProtector();
        await NewPasswordProtector(dp).EnrollAsync("right-password");

        // A fresh instance over the same keycheck starts locked — simulates app restart.
        var restarted = NewPasswordProtector(dp);
        Assert.True(restarted.IsLocked);

        Assert.False(await restarted.UnlockAsync("wrong-password"));
        Assert.True(restarted.IsLocked);
        Assert.True(await restarted.UnlockAsync("right-password"));
        Assert.False(restarted.IsLocked);
    }

    [Fact]
    public async Task Locked_UnprotectSignalsAndProtectThrows()
    {
        var dp = NewEphemeralDpProtector();
        var first = NewPasswordProtector(dp);
        await first.EnrollAsync("pw");
        var v3 = first.Protect("locked-away");

        var restarted = NewPasswordProtector(dp);
        var lockSignalled = false;
        restarted.LockRequired += () => lockSignalled = true;

        Assert.Equal("", restarted.Unprotect(v3));
        Assert.True(lockSignalled);
        Assert.Throws<SecretLockedException>(() => restarted.Protect("new-secret"));
    }


    [Fact]
    public async Task Enrollment_MigratesLegacyValuesToV3()
    {
        var dp = NewEphemeralDpProtector();

        // Seed a pre-enrollment database: secrets stored as v1: by the DP protector.
        var seedFactory = new TestFactory(_dbPath) { Protector = dp };
        await using (var db = seedFactory.CreateDbContext())
        {
            var seedProject = new ProjectEntity { Id = Guid.NewGuid(), Name = "t", ProjectFolder = "/tmp/x", LlmAuthToken = "dp-token" };
            var seedRepo = new RepositorySettingsEntity { Password = "git-pass", ProjectId = seedProject.Id };
            db.Projects.Add(seedProject);
            db.RepositorySettings.Add(seedRepo);
            await db.SaveChangesAsync();
        }

        var protector = NewPasswordProtector(dp);
        await protector.EnrollAsync("master-pw");

        // Every secret column now decrypts to the original plaintext through the new key.
        await using var check = new TestFactory(_dbPath) { Protector = protector }.CreateDbContext();
        Assert.Equal("dp-token", (await check.Projects.FirstAsync()).LlmAuthToken);
        Assert.Equal("git-pass", (await check.RepositorySettings.FirstAsync()).Password);

        // Prove storage format changed: a locked protector sees v3: values and signals lock (v1: would not).
        var locked = NewPasswordProtector(dp);
        var lockSignalled = false;
        locked.LockRequired += () => lockSignalled = true;
        var raw = await RawRead(_dbPath, "SELECT LlmAuthToken FROM Projects");
        locked.Unprotect(raw);
        Assert.True(lockSignalled);
    }

    [Fact]
    public async Task ChangePassword_RotatesAllFields()
    {
        var dp = NewEphemeralDpProtector();
        var protector = NewPasswordProtector(dp);
        await protector.EnrollAsync("old-password");

        await using (var db = new TestFactory(_dbPath) { Protector = protector }.CreateDbContext())
        {
            db.Projects.Add(new ProjectEntity { Id = Guid.NewGuid(), Name = "t", ProjectFolder = "/tmp/x", LlmAuthToken = "rotate-me" });
            await db.SaveChangesAsync();
        }

        await protector.ChangePasswordAsync("old-password", "new-password");

        // Old password no longer verifies; new one does and the field is readable.
        var restarted = NewPasswordProtector(dp);
        Assert.False(await restarted.UnlockAsync("old-password"));
        Assert.True(await restarted.UnlockAsync("new-password"));

        await using var check = new TestFactory(_dbPath) { Protector = restarted }.CreateDbContext();
        Assert.Equal("rotate-me", (await check.Projects.FirstAsync()).LlmAuthToken);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_ThrowsAndKeepsOldKey()
    {
        var dp = NewEphemeralDpProtector();
        var protector = NewPasswordProtector(dp);
        await protector.EnrollAsync("old-password");
        var v3 = protector.Protect("still-there");

        await Assert.ThrowsAsync<InvalidMasterPasswordException>(
            () => protector.ChangePasswordAsync("wrong", "new-password"));

        // Protector still works under the old password.
        Assert.Equal("still-there", protector.Unprotect(v3));
    }

    [Fact]
    public async Task Reset_WipesSecretsAndDisenrolls()
    {
        var dp = NewEphemeralDpProtector();
        var protector = NewPasswordProtector(dp);
        await protector.EnrollAsync("pw");
        await using (var db = new TestFactory(_dbPath) { Protector = protector }.CreateDbContext())
        {
            db.Projects.Add(new ProjectEntity { Id = Guid.NewGuid(), Name = "t", ProjectFolder = "/tmp/x", LlmAuthToken = "wipe-me" });
            await db.SaveChangesAsync();
        }

        await protector.ResetProtectionAsync();

        Assert.False(protector.IsEnrolled);
        Assert.False(File.Exists(Path.Combine(_dataRoot, "master.keycheck")));
        await using var check = new TestFactory(_dbPath) { Protector = protector }.CreateDbContext();
        Assert.Equal("", (await check.Projects.FirstAsync()).LlmAuthToken);
        // Protection falls back to the legacy DP scheme.
        Assert.StartsWith("v1:", protector.Protect("again"));
    }

    private static async Task<string> RawRead(string dbPath, string sql)
    {
        await using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return (string)(await cmd.ExecuteScalarAsync()!)!;
    }
}
