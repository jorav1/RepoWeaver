using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RepoWeaver.Data;

/// <summary>
/// Lets `dotnet ef` build the model for migrations without the app's DI container or a real database file.
/// The connection string is never opened during migration generation — only the schema model is read.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<RepoWeaverDbContext>
{
    public RepoWeaverDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseSqlite("Data Source=repeweaver.designtime.db")
            .Options);
}
