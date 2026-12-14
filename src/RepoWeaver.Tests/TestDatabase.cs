using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;

namespace RepoWeaver.Tests;

/// <summary>
/// Provides a disposable in-memory SQLite DbContext for unit tests.
/// Each instance creates its own isolated database with all tables pre-created and seeded.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    private readonly DbContextOptions<RepoWeaverDbContext> _options;

    public IDbContextFactory<RepoWeaverDbContext> DbFactory { get; }

    public TestDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseSqlite(_connection)
            .EnableDetailedErrors()
            .EnableSensitiveDataLogging()
            .Options;

        // Create schema
        using (var db = new RepoWeaverDbContext(_options))
        {
            db.Database.Migrate(); // migrate (not EnsureCreated) so tests exercise the real migration pipeline
        }

        DbFactory = new SimpleDbContextFactory(_options);
    }

    /// <summary>
    /// Creates a fresh DbContext for tests.
    /// Mirrors production usage.
    /// </summary>
    public RepoWeaverDbContext CreateContext()
    {
        return DbFactory.CreateDbContext();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }
    /// <summary>Plain factory — the pooled variant requires a single (options) constructor.</summary>
    private sealed class SimpleDbContextFactory : IDbContextFactory<RepoWeaverDbContext>
    {
        private readonly DbContextOptions<RepoWeaverDbContext> _options;
        public SimpleDbContextFactory(DbContextOptions<RepoWeaverDbContext> options) => _options = options;
        public RepoWeaverDbContext CreateDbContext() => new(_options);
    }
}
/// <summary>
/// EF caches the model per context type, ignoring converter state captured in OnModelCreating.
/// Tests that run multiple ISecretFieldProtector instances in one process need a per-context model,
/// so this key factory makes every context instance its own cache entry.
/// </summary>
public sealed class UniqueModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => new Key(context.GetType(), designTime, context);

    private sealed class Key
    {
        private readonly Type _type;
        private readonly bool _designTime;
        private readonly DbContext _context;
        public Key(Type type, bool designTime, DbContext context) { _type = type; _designTime = designTime; _context = context; }
        public override bool Equals(object? obj) => obj is Key k && _type == k._type && _designTime == k._designTime && ReferenceEquals(_context, k._context);
        public override int GetHashCode() => HashCode.Combine(_type, _designTime, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_context));
    }
}