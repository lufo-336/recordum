using Recordum.Core.Abstractions.Security;
using Recordum.Data.Security;

namespace Recordum.Data.Tests.Security;

[Collection(SqlCipherPoolCollection.Name)]
public sealed class DbUnlockServiceDeclinedTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "recordum-declined-" + Guid.NewGuid().ToString("N"));
    private readonly TestPaths _paths;

    public DbUnlockServiceDeclinedTests()
    {
        Directory.CreateDirectory(_dir);
        _paths = new TestPaths(
            Path.Combine(_dir, "recordum.db"),
            Path.Combine(_dir, "db.key"),
            Path.Combine(_dir, "db.salt"));
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private sealed record TestPaths(string DatabasePath, string KeyFilePath, string SaltFilePath) : IDbStoragePaths;

    private sealed class DecliningSecretStore(SecretDeclineReason? reason) : ISecretStore
    {
        public int ReadCalls { get; private set; }
        public int DeleteCalls { get; private set; }

        public bool IsAvailable => true;

        public string? TryRead(SecretKind kind)
        {
            ReadCalls++;
            throw new SecretStoreUnavailableException("declined", reason);
        }

        public void Write(SecretKind kind, string value) => throw new NotSupportedException();

        public void Delete(SecretKind kind) => DeleteCalls++;
    }

    [Theory]
    [InlineData(SecretDeclineReason.Cancelled)]
    [InlineData(SecretDeclineReason.KeyInvalidated)]
    [InlineData(SecretDeclineReason.TooManyAttempts)]
    [InlineData(SecretDeclineReason.Unavailable)]
    public async Task A_declined_secret_store_maps_to_StoredKeyOutcome_Declined_with_the_same_reason(SecretDeclineReason reason)
    {
        var salt = new byte[16];
        Array.Fill(salt, (byte)0x5A);
        await File.WriteAllBytesAsync(_paths.DatabasePath, [1, 2, 3]);
        await File.WriteAllBytesAsync(_paths.SaltFilePath, salt);

        var store = new DecliningSecretStore(reason);
        var sut = new DbUnlockService(_paths, platformKeyFactory: null, store);

        var result = await sut.TryUnlockWithStoredKeyAsync();

        Assert.Equal(StoredKeyOutcome.Declined, result.Outcome);
        Assert.Equal(reason, result.Declined);
        Assert.Null(result.Provider);
        Assert.Equal(1, store.ReadCalls);
        Assert.Equal(0, store.DeleteCalls);
        Assert.Equal(salt, await File.ReadAllBytesAsync(_paths.SaltFilePath));
    }

    [Fact]
    public async Task KeyInvalidated_never_deletes_the_salt()
    {
        var salt = new byte[16];
        Array.Fill(salt, (byte)0xA5);
        await File.WriteAllBytesAsync(_paths.DatabasePath, [1, 2, 3]);
        await File.WriteAllBytesAsync(_paths.SaltFilePath, salt);

        var sut = new DbUnlockService(_paths, platformKeyFactory: null, new DecliningSecretStore(SecretDeclineReason.KeyInvalidated));

        var result = await sut.TryUnlockWithStoredKeyAsync();

        Assert.Equal(StoredKeyOutcome.Declined, result.Outcome);
        Assert.True(File.Exists(_paths.SaltFilePath));
        Assert.Equal(salt, await File.ReadAllBytesAsync(_paths.SaltFilePath));
    }

    [Fact]
    public async Task An_exception_without_a_decline_reason_is_still_StoreUnavailable()
    {
        await File.WriteAllBytesAsync(_paths.DatabasePath, [1, 2, 3]);
        await File.WriteAllBytesAsync(_paths.SaltFilePath, new byte[16]);

        var sut = new DbUnlockService(_paths, platformKeyFactory: null, new DecliningSecretStore(reason: null));

        var result = await sut.TryUnlockWithStoredKeyAsync();

        Assert.Equal(StoredKeyOutcome.StoreUnavailable, result.Outcome);
        Assert.Null(result.Declined);
        Assert.Null(result.Provider);
    }
}
