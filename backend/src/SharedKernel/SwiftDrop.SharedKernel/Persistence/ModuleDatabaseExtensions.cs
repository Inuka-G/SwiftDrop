using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace SwiftDrop.SharedKernel.Persistence;

public static class ModuleDatabaseExtensions
{
    /// <summary>
    /// Creates a module's tables if they are missing.
    /// SQLite (dev): one file per module, so plain EnsureCreated is fine.
    /// PostgreSQL (Docker/Kubernetes): every module shares ONE database, and EnsureCreated
    /// does nothing once any other module has created tables. So we check for this
    /// module's own first table instead, and create the tables when it is not there.
    /// </summary>
    public static async Task EnsureModuleCreatedAsync(this DbContext db, CancellationToken ct = default)
    {
        if (!db.Database.IsNpgsql())
        {
            await db.Database.EnsureCreatedAsync(ct);
            return;
        }

        var creator = db.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(ct))
            await creator.CreateAsync(ct);

        var entity = db.Model.GetEntityTypes().First(e => e.GetTableName() is not null);
        var table = entity.GetTableName()!;
        var schema = entity.GetSchema() ?? "public";

        var exists = await db.Database
            .SqlQuery<int>($"""
                SELECT 1 AS "Value" FROM information_schema.tables
                WHERE table_schema = {schema} AND table_name = {table}
                """)
            .AnyAsync(ct);

        if (!exists)
            await creator.CreateTablesAsync(ct);
    }
}
