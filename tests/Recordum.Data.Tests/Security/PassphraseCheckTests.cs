using FluentAssertions;
using Recordum.Core.Abstractions.Security;
using Recordum.Data.Security;
using Xunit;

namespace Recordum.Data.Tests.Security;

/// <summary>Il controllo della passphrase per il velo e il ripasso (piano onda 4, Task 11): Argon2id col salt della
/// cartella dati, confronto a tempo costante con la chiave già aperta; non apre il database e non tocca file.</summary>
public sealed class PassphraseCheckTests : IDisposable
{
    private const string Right = "correct horse battery staple";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "recordum-passcheck-" + Guid.NewGuid().ToString("N"));
    private readonly TestPaths _paths;

    public PassphraseCheckTests()
    {
        Directory.CreateDirectory(_dir);
        _paths = new TestPaths(
            Path.Combine(_dir, "recordum.db"),
            Path.Combine(_dir, "db.key"),
            Path.Combine(_dir, "db.salt"));
        File.WriteAllBytes(_paths.SaltFilePath, [.. Enumerable.Range(1, 16).Select(i => (byte)i)]);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private sealed record TestPaths(string DatabasePath, string KeyFilePath, string SaltFilePath) : IDbStoragePaths;

    private PassphraseCheck NewCheck() => new(_paths, new PassphraseKeyProvider(Right, _paths.SaltFilePath));

    private Dictionary<string, (long Length, DateTime Written)> Snapshot() =>
        Directory.GetFiles(_dir).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));

    [Fact]
    public async Task The_right_passphrase_matches_and_touches_no_file()
    {
        var before = Snapshot();

        (await NewCheck().MatchesAsync(Right)).Should().BeTrue();

        Snapshot().Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task A_wrong_passphrase_does_not_match_and_touches_no_file()
    {
        var before = Snapshot();

        (await NewCheck().MatchesAsync("correct horse battery stapler")).Should().BeFalse();

        Snapshot().Should().BeEquivalentTo(before);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short")]   // sotto la lunghezza minima: non può essere quella giusta, e il costruttore lancerebbe
    public async Task Empty_or_too_short_is_false_not_an_exception(string passphrase)
    {
        (await NewCheck().MatchesAsync(passphrase)).Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_salt_file_it_is_false()
    {
        // Windows con DPAPI non ha salt: la chiave non viene da una passphrase.
        var check = NewCheck();
        File.Delete(_paths.SaltFilePath);

        (await check.MatchesAsync(Right)).Should().BeFalse();
    }

    [Fact]
    public async Task Compares_against_the_key_actually_open()
    {
        // La chiave aperta è quella di un'altra passphrase (cambiata altrove): la vecchia non vale più.
        var check = new PassphraseCheck(_paths, new PassphraseKeyProvider("a different passphrase entirely", _paths.SaltFilePath));

        (await check.MatchesAsync(Right)).Should().BeFalse();
    }

    [Fact]
    public void Is_the_IPassphraseCheck_of_Core()
    {
        NewCheck().Should().BeAssignableTo<IPassphraseCheck>();
    }
}
