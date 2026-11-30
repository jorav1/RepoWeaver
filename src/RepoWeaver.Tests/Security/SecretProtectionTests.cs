using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

/// <summary>
/// At-rest secret protection: round-trip encryption, legacy-plaintext migration, and key-loss behavior.
/// Uses ephemeral in-memory keyrings — never touches the real ~/.repoweaver/keys/.
/// </summary>
public sealed class SecretProtectionTests : IDisposable
{
    private readonly string _dbPath;

    public SecretProtectionTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"rw-secret-test-{Guid.NewGuid():N}.db");
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    private static ISecretFieldProtector NewEphemeralProtector()
    {
        var services = new ServiceCollection();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();   // in-memory keyring — never touches disk
        var provider = services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>();
        return new SecretFieldProtector(provider.CreateProtector("RepoWeaver.Secrets.v1"));
    }

    private RepoWeaverDbContext NewContext(ISecretFieldProtector protector)
    {
        var options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseSqlite($"Data Source={_dbPath}")
            .ReplaceService<IModelCacheKeyFactory, UniqueModelCacheKeyFactory>()
            .Options;
        var ctx = new RepoWeaverDbContext(options, protector);
        ctx.Database.EnsureCreated();
        return ctx;
    }

    private static string ReadRawToken(string dbPath, Guid projectId)
    {
        using var conn = new SqliteConnection($"Data Source={dbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT LlmAuthToken FROM Projects WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", projectId.ToString().ToUpperInvariant());   // Sqlite stores Guids uppercase
        return (string)cmd.ExecuteScalar()!;
    }

    [Fact]
    public async Task Token_IsStoredEncrypted_AndDecryptsOnLoad()
    {
        var protector = NewEphemeralProtector();
        var project = new ProjectEntity { Name = "t", ProjectFolder = "/tmp/x", LlmAuthToken = "sk-super-secret" };

        await using (var ctx = NewContext(protector))
        {
            ctx.Projects.Add(project);
            await ctx.SaveChangesAsync();
        }

        var raw = ReadRawToken(_dbPath, project.Id);
        Assert.StartsWith("v1:", raw);
        Assert.DoesNotContain("sk-super-secret", raw);

        await using (var ctx2 = NewContext(protector))
        {
            var loaded = await ctx2.Projects.FirstAsync(p => p.Id == project.Id);
            Assert.Equal("sk-super-secret", loaded.LlmAuthToken);
        }
    }

    [Fact]
    public async Task LegacyPlaintext_PassesThrough_AndIsReencryptedOnSave()
    {
        var protector = NewEphemeralProtector();
        var project = new ProjectEntity { Name = "t", ProjectFolder = "/tmp/x" };

        await using (var ctx = NewContext(protector))
        {
            ctx.Projects.Add(project);
            await ctx.SaveChangesAsync();
        }

        // Simulate a pre-protection database: raw UPDATE bypasses the converter.
        await using (var conn = new SqliteConnection($"Data Source={_dbPath}"))
        {
            conn.Open();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Projects SET LlmAuthToken = 'plain-token' WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", project.Id.ToString().ToUpperInvariant());
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var ctx2 = NewContext(protector))
        {
            var loaded = await ctx2.Projects.FirstAsync(p => p.Id == project.Id);
            Assert.Equal("plain-token", loaded.LlmAuthToken);   // legacy value readable as-is
            Assert.False(protector.HasDecryptFailure);

            // EF only writes changed properties: an untouched legacy value stays plaintext until it is next changed.
            loaded.LlmAuthToken = "rotated-token";
            await ctx2.SaveChangesAsync();
        }

        var raw = ReadRawToken(_dbPath, project.Id);
        Assert.StartsWith("v1:", raw);
        Assert.DoesNotContain("plain-token", raw);
    }

    [Fact]
    public void LostKeys_DecryptFailsSoftly_WithSignal()
    {
        var cipher = NewEphemeralProtector().Protect("secret");
        var otherMachine = NewEphemeralProtector();   // fresh keyring = keys lost
        var failed = false;
        otherMachine.DecryptFailed += () => failed = true;

        var result = otherMachine.Unprotect(cipher);

        Assert.Equal("", result);
        Assert.True(otherMachine.HasDecryptFailure);
        Assert.True(failed);
    }
}
