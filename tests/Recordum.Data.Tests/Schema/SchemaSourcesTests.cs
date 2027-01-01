using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Schema;

/// <summary>L'app crea il database con le migrazioni, quasi tutte le prove col modello (<c>EnsureCreated</c>): se i due non danno lo stesso database, le prove
/// provano un archivio che nessuno ha.</summary>
public sealed class SchemaSourcesTests
{
    [Fact]
    public async Task The_migrations_and_the_model_give_the_same_database()
    {
        await using var migrated = new SqliteConnection("DataSource=:memory:");
        await migrated.OpenAsync();
        await using (var db = TestDbHelper.CreateFull(migrated)) await db.Database.MigrateAsync();
        await using var created = new SqliteConnection("DataSource=:memory:");
        await created.OpenAsync();
        await using (var db = TestDbHelper.CreateFull(created)) await db.Database.EnsureCreatedAsync();

        var (fromMigrations, fromModel) = (SchemaDump.Of(migrated), SchemaDump.Of(created));
        if (Environment.GetEnvironmentVariable("RECORDUM_SCHEMA_DUMP") is { Length: > 0 } path)
        {
            await File.WriteAllLinesAsync(path, fromMigrations);
            await File.WriteAllLinesAsync(path + ".model", fromModel);
        }

        fromMigrations.Should().HaveCountGreaterThan(300, "senza righe il confronto non dice niente");
        fromMigrations.Should().BeEquivalentTo(fromModel);
    }
}
