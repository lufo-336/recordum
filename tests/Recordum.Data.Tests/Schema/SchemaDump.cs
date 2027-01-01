using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Recordum.Data.Tests.Schema;

/// <summary>Un database detto in righe confrontabili: colonne, chiavi esterne, indici, CHECK e righe di partenza. Non il testo di <c>sqlite_master</c>, che cambia
/// secondo che una colonna sia nata con la tabella o dopo.</summary>
internal static partial class SchemaDump
{
    [GeneratedRegex(@"CONSTRAINT\s+""?(?<name>ck_\w+)""?\s+CHECK\s*(?<rule>\((?:[^()]|(?<open>\()|(?<-open>\)))*(?(open)(?!))\))", RegexOptions.IgnoreCase)]
    private static partial Regex Checks();

    public static IReadOnlyList<string> Of(SqliteConnection connection)
    {
        var lines = new List<string>();
        foreach (var table in Rows(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '\\_\\_EF%' ESCAPE '\\' ORDER BY name").Select(r => r[0]))
        {
            // Nome, tipo, obbligatoria, valore di partenza, posto nella chiave. Non l'ordine: una colonna aggiunta dopo sta in fondo.
            lines.AddRange(Rows(connection, $"SELECT name, type, \"notnull\", dflt_value, pk FROM pragma_table_xinfo('{table}') ORDER BY name").Select(r => $"{table} colonna {string.Join(" | ", r)}"));
            lines.AddRange(Rows(connection, $"SELECT \"from\", \"table\", \"to\", on_delete FROM pragma_foreign_key_list('{table}') ORDER BY \"from\"").Select(r => $"{table} verso {string.Join(" | ", r)}"));
            foreach (var index in Rows(connection, $"SELECT name, \"unique\", partial FROM pragma_index_list('{table}') WHERE origin = 'c' ORDER BY name"))
            {
                var columns = Rows(connection, $"SELECT name, \"desc\" FROM pragma_index_xinfo('{index[0]}') WHERE key = 1 ORDER BY seqno").Select(r => string.Join(" ", r));
                lines.Add($"{table} indice {string.Join(" | ", index)} ({string.Join(", ", columns)})");
            }

            var sql = Rows(connection, $"SELECT sql FROM sqlite_master WHERE type = 'table' AND name = '{table}'")[0][0];
            lines.AddRange(Checks().Matches(sql).Select(m => $"{table} controllo {m.Groups["name"].Value} {Regex.Replace(m.Groups["rule"].Value, @"\s+", " ")}").Order(StringComparer.Ordinal));

            var names = Rows(connection, $"SELECT name FROM pragma_table_info('{table}') ORDER BY name").Select(r => r[0]).ToList();
            lines.AddRange(Rows(connection, $"SELECT {string.Join(", ", names.Select(n => $"\"{n}\""))} FROM \"{table}\"")
                .Select(r => $"{table} riga {string.Join(" | ", names.Zip(r, (n, v) => $"{n}={v}"))}").Order(StringComparer.Ordinal));
        }

        return lines;
    }

    private static List<string[]> Rows(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // nomi letti dal database stesso
        command.CommandText = sql;
#pragma warning restore CA2100
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "∅" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!)]);
        return rows;
    }
}
