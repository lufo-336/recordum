using FluentAssertions;
using Recordum.Core.Backup;
using Xunit;

namespace Recordum.Core.Tests.Backup;

public sealed class PreRestoreSnapshotsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"recordum-prerestore-{Guid.NewGuid():N}");

    public PreRestoreSnapshotsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Keeps_all_copies_within_thirty_days_even_more_than_two_and_deletes_expired_ones()
    {
        // TEL5-38: chi prova tre backup sbagliati di fila non deve perdere la prima copia (quella buona);
        // spariscono solo le copie con almeno 30 giorni.
        var now = new DateTime(2026, 12, 24, 20, 15, 0, DateTimeKind.Utc);
        var expired31 = Touch("pre-restore-20261123-201500.recbak");
        var exact30 = Touch("pre-restore-20261124-201500.recbak");
        var goodFirst = Touch("pre-restore-20261224-200500.recbak");
        var wrongSecond = Touch("pre-restore-20261224-200800.recbak");
        var wrongThird = Touch("pre-restore-20261224-201200.recbak");
        var manual = Touch("manual-20260101-000000.recbak");

        var kept = PreRestoreSnapshots.ListAndPrune(_dir, now);

        File.Exists(expired31).Should().BeFalse("ha 31 giorni");
        File.Exists(exact30).Should().BeFalse("a 30 giorni esatti è scaduta");
        File.Exists(manual).Should().BeTrue("i backup dell'utente non si toccano mai");
        kept.Select(s => s.Path).Should().Equal(wrongThird, wrongSecond, goodFirst);
        kept[0].CreatedAtUtc.Should().Be(new DateTime(2026, 12, 24, 20, 12, 0, DateTimeKind.Utc));
        kept[0].ExpiresAtUtc.Should().Be(new DateTime(2027, 1, 23, 20, 12, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void NextPath_never_overwrites_a_copy_from_the_same_second_and_sorts_newest_first()
    {
        var instant = new DateTimeOffset(2026, 12, 24, 20, 12, 0, TimeSpan.Zero);
        var first = PreRestoreSnapshots.NextPath(_dir, instant);
        File.WriteAllBytes(first, [1]);
        var second = PreRestoreSnapshots.NextPath(_dir, instant);
        File.WriteAllBytes(second, [2]);

        second.Should().NotBe(first);
        var listed = PreRestoreSnapshots.ListAndPrune(_dir, instant.UtcDateTime.AddMinutes(1));
        listed.Select(s => s.Path).Should().Equal(second, first);
    }

    private string Touch(string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }
}
