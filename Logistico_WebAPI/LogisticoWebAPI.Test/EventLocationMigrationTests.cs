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
public class EventLocationMigrationTests
{
    [TestMethod]
    public void MigrationAddsOnlyNullableCoordinatesAndMatchesCurrentModelWithoutConnecting()
    {
        using var context = new DataContext(new DbContextOptionsBuilder<DataContext>()
            .UseSqlServer("Server=unused;Database=EventLocationScript;Integrated Security=true;TrustServerCertificate=true")
            .AddInterceptors(new NoDatabaseConnection()).Options);
        var migrations = context.GetService<IMigrationsAssembly>();
        const string previous = "20260720000000_AddWorkGroupCapacity";
        const string current = "20260721000000_AddEventCoordinates";
        Assert.IsTrue(migrations.Migrations.ContainsKey(current), "Coordinate migration must exist.");

        var migration = migrations.CreateMigration(migrations.Migrations[current], context.Database.ProviderName!);

        Assert.AreEqual(2, migration.UpOperations.Count);
        CollectionAssert.AreEquivalent(new[] { "Latitude", "Longitude" }, migration.UpOperations.Cast<AddColumnOperation>().Select(c => c.Name).ToArray());
        foreach (var column in migration.UpOperations.Cast<AddColumnOperation>())
        {
            Assert.AreEqual("Events", column.Table);
            Assert.AreEqual(typeof(double), column.ClrType);
            Assert.AreEqual("float", column.ColumnType);
            Assert.IsTrue(column.IsNullable);
            Assert.IsNull(column.DefaultValue);
            Assert.IsNull(column.DefaultValueSql);
        }
        Assert.AreEqual(2, migration.DownOperations.Count);
        CollectionAssert.AreEquivalent(new[] { "Latitude", "Longitude" }, migration.DownOperations.Cast<DropColumnOperation>().Select(c => c.Name).ToArray());
        Assert.IsTrue(migration.DownOperations.Cast<DropColumnOperation>().All(c => c.Table == "Events"));
        var initializer = context.GetService<IModelRuntimeInitializer>();
        var snapshot = initializer.Initialize(migrations.ModelSnapshot!.Model, designTime: true);
        var target = initializer.Initialize(migration.TargetModel, designTime: true);
        var actual = context.GetService<IDesignTimeModel>().Model;
        var differ = context.GetService<IMigrationsModelDiffer>();
        Assert.IsFalse(differ.HasDifferences(snapshot.GetRelationalModel(), actual.GetRelationalModel()), "Snapshot must match runtime design model.");
        Assert.IsFalse(differ.HasDifferences(target.GetRelationalModel(), actual.GetRelationalModel()), "Migration target must match runtime design model.");
        var priorMigration = migrations.CreateMigration(migrations.Migrations[previous], context.Database.ProviderName!);
        var prior = initializer.Initialize(priorMigration.TargetModel, designTime: true);
        var changes = differ.GetDifferences(prior.GetRelationalModel(), target.GetRelationalModel());
        Assert.AreEqual(2, changes.Count);
        Assert.IsTrue(changes.All(c => c is AddColumnOperation { Table: "Events", IsNullable: true }));
        Assert.IsTrue(target.FindEntityType("LogisticoWebAPI.Shared.Entities.WorkGroup")!.FindProperty("Capacity")!.IsNullable);
        var sql = context.GetService<IMigrator>().GenerateScript(previous, current);
        StringAssert.Contains(sql, "ALTER TABLE [Events] ADD [Latitude] float NULL;");
        StringAssert.Contains(sql, "ALTER TABLE [Events] ADD [Longitude] float NULL;");
        foreach (var forbidden in new[] { "DEFAULT", "UPDATE ", "DELETE ", "DROP ", "CREATE TABLE", "sp_rename", "ALTER TABLE [WorkGroups]" })
            Assert.IsFalse(sql.Contains(forbidden, StringComparison.OrdinalIgnoreCase), forbidden);
        Assert.AreEqual(ConnectionState.Closed, context.Database.GetDbConnection().State);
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
