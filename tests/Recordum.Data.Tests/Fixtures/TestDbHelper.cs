using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Data;

namespace Recordum.Data.Tests.Fixtures;

/// <summary>
/// The whole current model on a connection the test holds: no interceptors, no key.
/// </summary>
public static class TestDbHelper
{
    /// <summary>
    /// Creates a <see cref="RecordumDbContext"/> backed by the given connection
    /// with the full current model.
    /// </summary>
    public static RecordumDbContext CreateFull(SqliteConnection connection)
    {
        var opts = new DbContextOptionsBuilder<RecordumDbContext>()
            .UseSqlite(connection)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new RecordumDbContext(opts);
    }
}
