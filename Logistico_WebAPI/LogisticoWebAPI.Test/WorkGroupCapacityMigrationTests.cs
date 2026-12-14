using System.Data;
using System.Data.Common;
using LogisticoWebAPI.Backend.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LogisticoWebAPI.Test;

[TestClass]
public class WorkGroupCapacityMigrationTests
{
    [TestMethod]
    public void MigrationSqlIsAdditiveNullableAndMetadataMatchesWithoutOpeningDatabase()
    {
        using var context = new DataContext(new DbContextOptionsBuilder<DataContext>()
            .UseSqlServer("Server=unused;Database=CapacityScript;Integrated Security=true;TrustServerCertificate=true")
            .AddInterceptors(new NoDatabaseConnection()).Options);
        var migrations = context.GetService<IMigrationsAssembly>();
        const string previous = "20251213213830_AddWorkGroupsAndWorkGroupsMenberEntity";
        const string current = "20260720000000_AddWorkGroupCapacity";
        var migration = migrations.CreateMigration(migrations.Migrations[current], context.Database.ProviderName!);
        Assert.AreEqual(1, migration.UpOperations.Count);
        var column = (AddColumnOperation)migration.UpOperations.Single();
        Assert.AreEqual("WorkGroups", column.Table);
        Assert.AreEqual("Capacity", column.Name);
        Assert.AreEqual("int", column.ColumnType);
        Assert.IsTrue(column.IsNullable);
        Assert.IsNull(column.DefaultValue);
        Assert.IsNull(column.DefaultValueSql);
        Assert.AreEqual(1, migration.DownOperations.Count);
        var down = (DropColumnOperation)migration.DownOperations.Single();
        Assert.AreEqual("Capacity", down.Name);
        Assert.AreEqual("WorkGroups", down.Table);

        var initializer = context.GetService<IModelRuntimeInitializer>();
        var snapshot = initializer.Initialize(migrations.ModelSnapshot!.Model, designTime: true);
        var target = initializer.Initialize(migration.TargetModel, designTime: true);
        var actual = context.GetService<IDesignTimeModel>().Model;
        var differ = context.GetService<IMigrationsModelDiffer>();
        Assert.IsFalse(differ.HasDifferences(snapshot.GetRelationalModel(), actual.GetRelationalModel()), "Snapshot must match the runtime design model.");
        Assert.IsFalse(differ.HasDifferences(target.GetRelationalModel(), actual.GetRelationalModel()), "Migration metadata must match the runtime design model.");
        var sql = context.GetService<IMigrator>().GenerateScript(previous, current);
        StringAssert.Contains(sql, "ALTER TABLE [WorkGroups] ADD [Capacity] int NULL;");
        foreach (var forbidden in new[] { "DEFAULT", "UPDATE ", "DELETE ", "DROP ", "CREATE TABLE", "sp_rename" })
            Assert.IsFalse(sql.Contains(forbidden, StringComparison.OrdinalIgnoreCase), forbidden);
        Assert.AreEqual(ConnectionState.Closed, context.Database.GetDbConnection().State);
        Console.WriteLine("CAPACITY_SQL_BEGIN\n" + sql + "CAPACITY_SQL_END");
    }

    private sealed class NoDatabaseConnection : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
            => throw new AssertFailedException("Migration validation must not connect to a database.");
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default)
            => throw new AssertFailedException("Migration validation must not connect to a database.");
    }
}
