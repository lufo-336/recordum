using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Services;

/// <summary>Il testo di un'eccezione è in inglese e parla di codice: di un salvataggio non riuscito si dice la causa, quando si può
/// fare qualcosa.</summary>
public sealed class SaveFailureTests
{
    public static TheoryData<Exception, string?> Causes => new()
    {
        { new DbUpdateException("An error occurred while saving.", new SqliteException("SQLite Error 13: 'database or disk is full'.", 13)), Strings.Save_Error_DiskFull },
        { new IOException("No space left on device", 28), Strings.Save_Error_DiskFull },
        { new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)), Strings.Save_Error_DiskFull },
        { new DbUpdateException("An error occurred while saving.", new SqliteException("SQLite Error 5: 'database is locked'.", 5)), Strings.Backup_Errors_DbBusy },
        { new IOException("raw internal text"), null },
        { new InvalidOperationException("raw internal text"), null },
    };

    [Theory]
    [MemberData(nameof(Causes))]
    public void It_says_what_one_can_do_something_about(Exception failure, string? words) =>
        SaveFailure.Cause(failure).Should().Be(words);
}
