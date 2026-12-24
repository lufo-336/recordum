using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Recordum.Core.Abstractions.Security;
using Recordum.Data.Security;

namespace Recordum.Data.Tests.Security;

/// <summary>Le due copie che cambiano la cifratura del database: aprono, hanno gli stessi dati, e se falliscono non dicono la chiave.</summary>
[Collection(SqlCipherPoolCollection.Name)]
public sealed class DatabaseCopyTests : IDisposable
{
    private const string Diary = "Oggi ho dormito male, è stata una giornata lunga.";
    private readonly string _root = Directory.CreateTempSubdirectory("recordum-copia-").FullName;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(KeyMaterial.LengthBytes);

    private KeyMaterial Key() => new((byte[])_key.Clone());

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("semplice")]
    [InlineData("con spazi")]
    [InlineData("100%")]
    [InlineData("cento%20per")]
    [InlineData("canc#elletto")]
    [InlineData("apo'strofo")]
    [InlineData("e&key=")]
    [InlineData("più+più")]
    [InlineData("àèìòù ß 日本")]
    public async Task A_copy_goes_out_in_the_clear_and_back_under_the_key_wherever_the_folder_is(string folder)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, folder)).FullName;
        var (live, plain, back) = (Path.Combine(dir, "vivo.db"), Path.Combine(dir, "chiaro.db"), Path.Combine(dir, "di-nuovo.db"));
        await CreateAsync(live);

        using (var key = Key()) await DatabaseCopy.DecryptAsync(live, key, plain, CancellationToken.None);

        (await File.ReadAllBytesAsync(plain)).AsSpan(0, 16).SequenceEqual("SQLite format 3\0"u8).Should().BeTrue("la copia per il backup è in chiaro");
        await using (var open = await OpenAsync(plain))
        {
            (await ReadAsync(open)).Should().Be($"{Diary}|7|99|ok");
            using var key = Key();
            await DatabaseCopy.EncryptAsync(open, back, key, CancellationToken.None);
        }

        var bytes = await File.ReadAllBytesAsync(back);
        bytes.AsSpan(0, 16).SequenceEqual("SQLite format 3\0"u8).Should().BeFalse();
        bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Diary)).Should().Be(-1, "nella copia cifrata non si legge niente");
        using (var key = Key())
        using (var asTheApp = SqlCipherConnectionFactory.Open(back, key))   // come la apre l'app
            (await ReadAsync(asTheApp)).Should().Be($"{Diary}|7|99|ok");
        Directory.EnumerateFiles(dir).Select(Path.GetFileName).Should().BeEquivalentTo("vivo.db", "chiaro.db", "di-nuovo.db");
    }

    [Theory]
    [InlineData("missing folder")]
    [InlineData("not a database")]
    public async Task A_copy_that_fails_never_says_the_key(string how)
    {
        // Provato: «unable to open database: file:///…?key=x'…'». Finirebbe nel log e nella finestra d'errore.
        var plain = Path.Combine(_root, "chiaro.db");
        await using var open = await OpenAsync(plain);
        await FillAsync(open);
        var target = Path.Combine(_root, how == "missing folder" ? Path.Combine("manca", "x.db") : "x.db");
        if (how == "not a database") await File.WriteAllTextAsync(target, new string('x', 5000));

        using var key = Key();
        var act = () => DatabaseCopy.EncryptAsync(open, target, key, CancellationToken.None);

        var error = (await act.Should().ThrowAsync<SqliteException>()).Which;
        error.ToString().Should().NotContainEquivalentOf(Convert.ToHexString(_key));
        error.InnerException.Should().BeNull();
        error.SqliteErrorCode.Should().Be(how == "missing folder" ? 14 : 26, "chi chiama riconosce i guasti dal codice");
        error.Message.Should().Contain(how == "missing folder" ? "unable to open database file" : "not a database");
    }

    [Fact]
    public async Task A_copy_in_another_format_or_under_another_key_is_not_good_enough_to_replace_the_data()
    {
        var plain = Path.Combine(_root, "chiaro.db");
        await using (var open = await OpenAsync(plain))
        {
            await FillAsync(open);
            await using var vacuum = open.CreateCommand();
            vacuum.CommandText = "VACUUM INTO @target";
            // Il cifrario di serie del motore, non il nostro: SQLite non dice niente.
            vacuum.Parameters.AddWithValue("@target", new Uri(Path.Combine(_root, "altro.db")).AbsoluteUri + $"?key=x'{Convert.ToHexString(_key)}'");
            await vacuum.ExecuteNonQueryAsync();
        }
        var live = Path.Combine(_root, "vivo.db");
        await CreateAsync(live);
        using var key = Key();
        using var other = new KeyMaterial(RandomNumberGenerator.GetBytes(KeyMaterial.LengthBytes));

        FluentActions.Invoking(() => DatabaseCopy.EnsureOpens(live, key)).Should().NotThrow();
        FluentActions.Invoking(() => DatabaseCopy.EnsureOpens(Path.Combine(_root, "altro.db"), key)).Should().Throw<SqliteException>().Which.SqliteErrorCode.Should().Be(26);
        FluentActions.Invoking(() => DatabaseCopy.EnsureOpens(live, other)).Should().Throw<SqliteException>().Which.SqliteErrorCode.Should().Be(26);
        FluentActions.Invoking(() => DatabaseCopy.EnsureOpens(plain, key)).Should().Throw<SqliteException>();
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(8192)]
    public async Task A_copy_the_app_could_not_open_is_refused_before_it_replaces_the_data(int pageSize)
    {
        // Un backup scritto da un altro programma può avere pagine di un'altra misura: SQLite lo copia senza dire niente, e quello che
        // ne esce, con la nostra chiave, non si apre.
        await using var open = await OpenAsync(Path.Combine(_root, "altre-pagine.db"));
        await using (var size = open.CreateCommand())
        {
#pragma warning disable CA2100 // un numero delle prove
            size.CommandText = $"PRAGMA page_size = {pageSize};";
#pragma warning restore CA2100
            await size.ExecuteNonQueryAsync();
        }
        await FillAsync(open);
        using var key = Key();

        var act = () => DatabaseCopy.EncryptAsync(open, Path.Combine(_root, "x.db"), key, CancellationToken.None);

        (await act.Should().ThrowAsync<SqliteException>()).Which.SqliteErrorCode.Should().Be(26);
    }

    private async Task CreateAsync(string path)
    {
        using var key = Key();
        using var connection = SqlCipherConnectionFactory.Open(path, key);
        await FillAsync(connection);
    }

    // Un trigger che chiama una funzione che qui non c'è, come quelli dell'unione: copiare non deve farlo scattare.
    private static async Task FillAsync(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE note(testo TEXT NOT NULL UNIQUE);
            INSERT INTO note VALUES (@diary);
            CREATE TRIGGER t AFTER INSERT ON note BEGIN SELECT funzione_che_non_esiste(); END;
            PRAGMA user_version = 7;
            PRAGMA application_id = 99;
            """;
        command.Parameters.AddWithValue("@diary", Diary);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<SqliteConnection> OpenAsync(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<string> ReadAsync(SqliteConnection connection)
    {
        var parts = new List<object?>();
        foreach (var sql in new[] { "SELECT testo FROM note", "PRAGMA user_version", "PRAGMA application_id", "PRAGMA integrity_check" })
        {
            await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // testo fisso
            command.CommandText = sql;
#pragma warning restore CA2100
            parts.Add(await command.ExecuteScalarAsync());
        }
        return string.Join('|', parts);
    }
}
