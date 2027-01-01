#pragma warning disable EF1001 // l'elenco delle migrazioni di EF è interno, e non c'è altro modo di allungarlo senza scrivere migrazioni finte nell'app
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;

namespace Recordum.TestKit;

/// <summary>L'app di domani: le migrazioni di oggi più due finte. Un database di oggi, per lei, è da aggiornare. Serve perché la 3.0 ha una migrazione sola, e
/// senza un «dopo» gli aggiornamenti non si potrebbero provare.</summary>
public static class MigrationAhead
{
    /// <summary>La tabella che nasce col primo passo, e quella del secondo. Chi crea prima la seconda fa fallire l'aggiornamento a metà.</summary>
    public const string FirstTable = "step_ahead_one";
    public const string SecondTable = "step_ahead_two";

    /// <summary>Il primo passo riscrive una riga che viaggia con «Unisci»: il modello dell'acqua prende questo nome.</summary>
    public const string RenamedTemplate = "Water, one step ahead";

    public static DbContextOptionsBuilder UseMigrationsAhead(this DbContextOptionsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ReplaceService<IMigrationsAssembly, WithStepsAhead>();
    }

    private sealed class WithStepsAhead(
        ICurrentDbContext context, IDbContextOptions options, IMigrationsIdGenerator ids, IDiagnosticsLogger<DbLoggerCategory.Migrations> logger)
        : MigrationsAssembly(context, options, ids, logger)
    {
        private Dictionary<string, TypeInfo>? _all;

        public override IReadOnlyDictionary<string, TypeInfo> Migrations => _all ??= new(base.Migrations)
        {
            [FirstId] = typeof(StepOne).GetTypeInfo(),
            [SecondId] = typeof(StepTwo).GetTypeInfo(),
        };
    }

    private const string FirstId = "29990101000000_StepAheadOne";
    private const string SecondId = "29990102000000_StepAheadTwo";

    [Migration(FirstId)]
    private sealed class StepOne : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"CREATE TABLE {FirstTable} (x INTEGER);");
            migrationBuilder.Sql($"UPDATE habit_templates SET name = '{RenamedTemplate}' WHERE name = 'Water intake';");
        }
    }

    [Migration(SecondId)]
    private sealed class StepTwo : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($"CREATE TABLE {SecondTable} (x INTEGER);");
    }
}
