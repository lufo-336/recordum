using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Errors;

namespace Recordum.Data.Security;

/// <summary>Decide come si apre il database e lo apre davvero prima dell'avvio.
/// <list type="bullet">
/// <item><b>Windows</b>: DPAPI, nessuna interazione — identico a WPF, stessa cartella, stesso DB.</item>
/// <item><b>Dove esiste <c>db.salt</c> o non c'è DPAPI</b>: passphrase (Argon2id), dietro un
/// <see cref="CachingKeyProvider"/>. Il primo avvio la crea (salt casuale da 16 byte, permessi 600
/// su Unix), i successivi la chiedono.</item>
/// <item>Un database con <c>db.key</c> e senza <c>db.salt</c> dove DPAPI non c'è è
/// <see cref="DbUnlockState.Unsupported"/>: la chiave è un blob DPAPI che questo sistema non sa
/// aprire. Il ponte è il ripristino di un <c>.recbak</c>.</item>
/// </list>
/// <para><b>Passphrase errata</b> si riconosce con una <i>lettura esplicita</i>
/// (<c>SELECT count(*) FROM sqlite_master</c>, <c>SqliteException</c> codice 26 "file is not a
/// database"), non con l'apertura: <c>PRAGMA key</c> non verifica nulla (misurato — l'apertura riesce
/// con una chiave casuale, e il commento in <c>ApplicationInitializer</c> che dice il contrario è
/// falso). E <c>ClearAllPools()</c> fra i tentativi: una connessione già chiavata che il pool
/// restituisce ignora una chiave sbagliata successiva, e la lettura "riuscirebbe".</para></summary>
public sealed partial class DbUnlockService : IDbUnlockService
{
    private const int SaltLengthBytes = 16;
    private const int SqliteNotADatabase = 26;

    private readonly IDbStoragePaths _paths;
    private readonly Func<IDbKeyProvider>? _platformKey;
    private readonly ISecretStore _secrets;
    private readonly TimeSpan _keyringCap;

    /// <summary>Tetto sulle scritture e cancellazioni del portachiavi durante lo sblocco (come la lettura all'avvio).</summary>
    public static readonly TimeSpan DefaultKeyringCap = TimeSpan.FromSeconds(10);
    private readonly ILogger<DbUnlockService> _logger;

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Unlock failed in state {State}")]
    private partial void LogUnlockFailed(Exception exception, DbUnlockState state);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Database missing: {Old}, left by an interrupted restore, is back in place")]
    private partial void LogRecovered(string old);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Salt without a database moved aside to {Aside}")]
    private partial void LogSaltSetAside(string aside);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "The system keyring failed ({Operation}); the key is not remembered")]
    private partial void LogSecretStoreFailed(Exception exception, string operation);

    [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "The system keyring did not answer in time ({Operation}); unlock continues")]
    private partial void LogSecretStoreTimeout(string operation);

    [LoggerMessage(EventId = 6, Level = LogLevel.Warning, Message = "The remembered key was rejected and removed from the keyring")]
    private partial void LogStoredKeyRejected();

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Unlock refused in state {State}: {Reason}")]
    private partial void LogUnlockRefused(DbUnlockState state, string reason);

    /// <summary>Un rifiuto senza eccezione: il risultato e' <c>Failed</c> e la finestra mostra il messaggio generico,
    /// quindi la ragione resta nel log (stato e motivo, mai la passphrase ne' la chiave).</summary>
    private UnlockResult Refused(DbUnlockState state, string reason)
    {
        LogUnlockRefused(state, reason);
        return new UnlockResult(UnlockOutcome.Failed, null);
    }

    /// <summary>Con la chiave di piattaforma del sistema: DPAPI su Windows, nessuna altrove.</summary>
    public DbUnlockService(IDbStoragePaths paths, ISecretStore secrets, ILogger<DbUnlockService>? logger = null)
        : this(paths, DefaultPlatformKey(paths), secrets, logger)
    {
    }

    /// <param name="platformKeyFactory">La chiave che custodisce il sistema, o <c>null</c> se questo
    /// sistema non ne ha. Esplicita perché così i test la fingono su Linux (e provano il ramo Windows).</param>
    public DbUnlockService(IDbStoragePaths paths, Func<IDbKeyProvider>? platformKeyFactory, ISecretStore secrets, ILogger<DbUnlockService>? logger = null, TimeSpan? keyringCap = null)
    {
        _keyringCap = keyringCap ?? DefaultKeyringCap;
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(secrets);
        _secrets = secrets;
        _paths = paths;
        _platformKey = platformKeyFactory;
        _logger = logger ?? NullLogger<DbUnlockService>.Instance;
    }

    private static Func<IDbKeyProvider>? DefaultPlatformKey(IDbStoragePaths paths)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var keyFile = paths.KeyFilePath;
        return () => CreateDpapi(keyFile);
    }

    // La guardia sta QUI e non nel lambda che la chiama: l'analizzatore CA1416 non porta una guardia
    // attraverso il confine di un lambda, ma la riconosce dentro il metodo che costruisce il provider.
#pragma warning disable CA1859 // il tipo di ritorno resta l'interfaccia: DpapiKeyProvider è annotato windows-only
    private static IDbKeyProvider CreateDpapi(string keyFile)
#pragma warning restore CA1859
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DPAPI esiste solo su Windows.");
        return new DpapiKeyProvider(keyFile);
    }

    public OrphanReconciliation ReconcileOrphans()
    {
        DatabaseFilePermissions.Realign(_paths.DatabasePath);   // F1-SEC1: prima di ogni apertura
        if (HasDatabase()) return OrphanReconciliation.None;

        // Fino al 2026-12-24 un ripristino spostava di lato il database vecchio, con questo nome, prima di mettere quello nuovo: se il
        // processo è morto in mezzo, il database dell'utente è questo, e la chiave presente (il salt, o quella del sistema) è la sua.
        var old = _paths.DatabasePath + ".old";
        if (File.Exists(old))
        {
            File.Move(old, _paths.DatabasePath, overwrite: true);   // al più sovrascrive un file vuoto (HasDatabase è false)
            LogRecovered(old);
            return OrphanReconciliation.RecoveredInterruptedRestore;
        }
        if (!File.Exists(_paths.SaltFilePath)) return OrphanReconciliation.None;

        // Il timbro è quello del salt stesso: dice quando era nato, senza chiedere l'ora a nessuno.
        var stamp = File.GetLastWriteTimeUtc(_paths.SaltFilePath).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var aside = $"{_paths.SaltFilePath}.orphan-{stamp}";
        if (File.Exists(aside)) aside += "-" + Guid.NewGuid().ToString("N")[..8];
        File.Move(_paths.SaltFilePath, aside);
        LogSaltSetAside(aside);
        return OrphanReconciliation.SaltSetAside;
    }

    public DbUnlockState DetectState()
    {
        var hasSalt = File.Exists(_paths.SaltFilePath);
        var hasPlatform = _platformKey is not null;

        if (HasDatabase())
        {
            if (hasSalt) return DbUnlockState.NeedsPassphrase;
            // Un database senza salt è cifrato con una chiave di piattaforma (db.key) — o con una che
            // non c'è più. Dove il sistema la custodisce, la si usa; altrove non c'è nulla da fare.
            return hasPlatform ? DbUnlockState.UsePlatformKey : DbUnlockState.Unsupported;
        }

        // Nessun database (un file da 0 byte non lo è). Un salt orfano è una creazione interrotta:
        // nessun dato dipende da lui, si rifà.
        if (hasSalt) return DbUnlockState.NeedsCreation;
        return hasPlatform ? DbUnlockState.UsePlatformKey : DbUnlockState.NeedsCreation;
    }

    public async Task<UnlockResult> UnlockAsync(DbUnlockState state, string passphrase, RememberChoice remember, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(passphrase);
        try
        {
            return state switch
            {
                DbUnlockState.UsePlatformKey => await UnlockWithPlatformKeyAsync(ct).ConfigureAwait(false),
                DbUnlockState.NeedsCreation => await CreateAsync(passphrase, remember, ct).ConfigureAwait(false),
                DbUnlockState.NeedsPassphrase => await EnterAsync(passphrase, remember, ct).ConfigureAwait(false),
                _ => Refused(state, "no unlock path for this state"),
            };
        }
        catch (Exception ex) when (ex is KeyUnavailableException or IOException or UnauthorizedAccessException
                                       or SqliteException or CryptographicException)
        {
            // Tutto ciò che un disco, un permesso o un salt rovinato possono dare: "non riuscito", non
            // "passphrase errata". Dirlo all'utente sbagliato lo manderebbe a riprovare all'infinito.
            // La causa vera, che l'utente non vede, resta nel log.
            LogUnlockFailed(ex, state);
            SqliteConnection.ClearAllPools();
            return new UnlockResult(UnlockOutcome.Failed, null);
        }
        catch (Exception ex) when (LogUnexpected(ex, state))
        {
            // Mai raggiunto: il filtro registra e ritorna false, cosi' l'eccezione risale invariata.
            throw;
        }
    }

    /// <summary>Filtro d'eccezione che non cattura: registra ogni guasto che il <c>when</c> sopra non
    /// riconosce (libreria nativa SQLCipher che non si carica, memoria per Argon2, un bug) e lo lascia
    /// risalire. Senza questo l'unica traccia sarebbe il messaggio generico della finestra, e la causa
    /// vera andrebbe persa. Registra lo stato e l'eccezione, mai la passphrase ne' la chiave.</summary>
    private bool LogUnexpected(Exception ex, DbUnlockState state)
    {
        if (ex is not OperationCanceledException) LogUnlockFailed(ex, state);
        return false;
    }

    private async Task<UnlockResult> UnlockWithPlatformKeyAsync(CancellationToken ct)
    {
        if (_platformKey is null) return Refused(DbUnlockState.UsePlatformKey, "this system has no platform key");
        var provider = _platformKey();
        using var key = await provider.GetKeyAsync(ct).ConfigureAwait(false);
        // Una chiave di piattaforma che non legge il DB non è "passphrase errata": non c'è nessuna
        // passphrase da correggere.
        if (HasDatabase() && !CanRead(key)) return Refused(DbUnlockState.UsePlatformKey, "the platform key cannot read the existing database");
        return new UnlockResult(UnlockOutcome.Unlocked, provider);
    }

    private async Task<UnlockResult> CreateAsync(string passphrase, RememberChoice remember, CancellationToken ct)
    {
        if (IsTooShort(passphrase)) return new UnlockResult(UnlockOutcome.PassphraseTooShort, null);
        // Riscrivere il salt di un database vero lo renderebbe illeggibile per sempre.
        if (HasDatabase()) return Refused(DbUnlockState.NeedsCreation, "a database already exists, its salt is not rewritten");

        WriteSalt(_paths.SaltFilePath, RandomNumberGenerator.GetBytes(SaltLengthBytes));
        DatabaseFilePermissions.CreatePrivate(_paths.DatabasePath);   // F1-SEC1: il database nasce 0600
        var provider = new CachingKeyProvider(new PassphraseKeyProvider(passphrase, _paths.SaltFilePath));
        // Deriva ora: il costo di Argon2id si paga qui, una volta, e la cache arriva già calda.
        using (await provider.GetKeyAsync(ct).ConfigureAwait(false)) { }
        // La chiave e' deterministica da passphrase+salt e il file e' ancora vuoto: nessuna lettura da attendere.
        // Alla creazione ogni DbKey di questa data_dir e' per costruzione vecchia: si cancella (o si sovrascrive).
        await ApplyRememberAsync(remember == RememberChoice.Remember ? RememberChoice.Remember : RememberChoice.Forget, provider, ct).ConfigureAwait(false);
        return new UnlockResult(UnlockOutcome.Unlocked, provider);
    }

    private async Task<UnlockResult> EnterAsync(string passphrase, RememberChoice remember, CancellationToken ct)
    {
        if (IsTooShort(passphrase)) return new UnlockResult(UnlockOutcome.PassphraseTooShort, null);
        // Open è ReadWriteCreate: con un NeedsPassphrase stantio (il file è sparito) creerebbe un database
        // vuoto e qualunque passphrase di 12+ caratteri "sbloccherebbe". Come CreateAsync, non lo si fa.
        if (!HasDatabase()) return Refused(DbUnlockState.NeedsPassphrase, "a passphrase was entered but the database is missing");

        SqliteConnection.ClearAllPools();   // v. la nota di classe: il pool ignorerebbe la chiave sbagliata
        var provider = new CachingKeyProvider(new PassphraseKeyProvider(passphrase, _paths.SaltFilePath));
        try
        {
            using var key = await provider.GetKeyAsync(ct).ConfigureAwait(false);
            if (CanRead(key))
            {
                await ApplyRememberAsync(remember, provider, ct).ConfigureAwait(false);   // solo dopo che CanRead ha confermato
                return new UnlockResult(UnlockOutcome.Unlocked, provider);
            }
        }
        catch
        {
            provider.Dispose();
            throw;
        }
        provider.Dispose();                 // azzera la chiave sbagliata che la cache si era tenuta
        return new UnlockResult(UnlockOutcome.WrongPassphrase, null);
    }

    public bool CanRememberOnDevice => _secrets.IsAvailable;

    /// <summary>Scrive o cancella la chiave nel portachiavi, fuori dal thread chiamante e con un tetto: libsecret e'
    /// sincrono e un portachiavi bloccato aspetta un prompt senza limite, e lo sblocco (gia' riuscito) non deve restare
    /// appeso. Guasto o tetto superato si registrano (mai il valore) e non cambiano l'esito; una chiamata tardiva scrive
    /// la chiave giusta o cancella quella che l'utente voleva dimenticare, quindi e' innocua.</summary>
    private async Task ApplyRememberAsync(RememberChoice choice, CachingKeyProvider provider, CancellationToken ct)
    {
        if (choice == RememberChoice.LeaveAsIs) return;
        try
        {
            Task call;
            if (choice == RememberChoice.Remember)
            {
                using var key = await provider.GetKeyAsync(ct).ConfigureAwait(false);
                var encoded = Convert.ToBase64String(key.RawKey);
                call = Task.Run(() => _secrets.Write(SecretKind.DbKey, encoded), CancellationToken.None);
            }
            else
            {
                call = Task.Run(() => _secrets.Delete(SecretKind.DbKey), CancellationToken.None);
            }
            _ = call.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);   // un guasto tardivo non resta non osservato
            await call.WaitAsync(_keyringCap, CancellationToken.None).ConfigureAwait(false);
        }
        catch (SecretStoreUnavailableException ex)
        {
            LogSecretStoreFailed(ex, choice == RememberChoice.Remember ? "write" : "delete");
        }
        catch (TimeoutException)
        {
            LogSecretStoreTimeout(choice == RememberChoice.Remember ? "write" : "delete");
        }
    }

    public async Task<StoredKeyResult> TryUnlockWithStoredKeyAsync(CancellationToken ct = default)
    {
        if (DetectState() != DbUnlockState.NeedsPassphrase) return new StoredKeyResult(StoredKeyOutcome.NoStoredKey, null);

        string? encoded;
        try
        {
            encoded = _secrets.TryRead(SecretKind.DbKey);
        }
        catch (SecretStoreUnavailableException ex) when (ex.Declined is { } reason)
        {
            LogSecretStoreFailed(ex, "read");
            return new StoredKeyResult(StoredKeyOutcome.Declined, null, reason);
        }
        catch (SecretStoreUnavailableException ex)
        {
            LogSecretStoreFailed(ex, "read");
            return new StoredKeyResult(StoredKeyOutcome.StoreUnavailable, null);
        }
        if (encoded is null) return new StoredKeyResult(StoredKeyOutcome.NoStoredKey, null);
        // Il tetto e' scaduto mentre il portachiavi pensava: la shell chiede gia' la passphrase. Da qui in poi niente
        // ClearAllPools/CanRead (corrono contro EnterAsync sullo stesso pool) e niente Delete.
        if (ct.IsCancellationRequested) return new StoredKeyResult(StoredKeyOutcome.NoStoredKey, null);

        var raw = new byte[KeyMaterial.LengthBytes + 1];   // un byte in piu': una chiave troppo lunga non entra e non "quasi" combacia
        try
        {
            if (!Convert.TryFromBase64String(encoded, raw, out var written) || written != KeyMaterial.LengthBytes)
                return Rejected();

            SqliteConnection.ClearAllPools();
            using var stored = new StoredKeyProvider(raw.AsSpan(0, KeyMaterial.LengthBytes));
            var provider = new CachingKeyProvider(stored);
            try
            {
                using var key = await provider.GetKeyAsync(ct).ConfigureAwait(false);   // riempie la cache: `stored` si azzera subito dopo
                if (CanRead(key)) return new StoredKeyResult(StoredKeyOutcome.Unlocked, provider);
            }
            catch
            {
                provider.Dispose();
                throw;
            }
            provider.Dispose();
            return Rejected();
        }
        catch (Exception ex) when (ex is IOException or SqliteException)
        {
            // Non e' la chiave: il disco. Non si cancella il segreto, si chiede la passphrase.
            LogUnlockFailed(ex, DbUnlockState.NeedsPassphrase);
            SqliteConnection.ClearAllPools();
            return new StoredKeyResult(StoredKeyOutcome.NoStoredKey, null);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(raw);
        }
    }

    private StoredKeyResult Rejected()
    {
        LogStoredKeyRejected();
        try { _secrets.Delete(SecretKind.DbKey); }
        catch (SecretStoreUnavailableException ex) { LogSecretStoreFailed(ex, "delete"); }
        return new StoredKeyResult(StoredKeyOutcome.StoredKeyRejected, null);
    }

    private static bool IsTooShort(string passphrase) =>
        string.IsNullOrWhiteSpace(passphrase) || passphrase.Length < PassphraseKeyProvider.MinPassphraseLength;

    private bool HasDatabase() =>
        File.Exists(_paths.DatabasePath) && new FileInfo(_paths.DatabasePath).Length > 0;

    /// <summary>La lettura esplicita che dice se la chiave apre il file. <c>false</c> = codice 26
    /// ("file is not a database"); ogni altro errore SQLite risale al chiamante.</summary>
    private bool CanRead(KeyMaterial key)
    {
        try
        {
            using var conn = SqlCipherConnectionFactory.Open(_paths.DatabasePath, key);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master";
            cmd.ExecuteScalar();
            return true;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SqliteNotADatabase)
        {
            return false;
        }
        finally
        {
            // Sempre: toglie dal pool la connessione chiavata (giusta o sbagliata) e rilascia il file.
            SqliteConnection.ClearAllPools();
        }
    }

    private static void WriteSalt(string path, byte[] salt)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // CreateNew, mai Create: un salt che esiste già appartiene a un database (anche a uno che sta nascendo
        // in un'altra istanza), e troncarlo lo renderebbe illeggibile per sempre. Gli orfani li ha già spostati
        // ReconcileOrphans; se qui ne compare uno, l'IOException diventa Failed in UnlockAsync.
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        // Il file nasce già 600: chmod DOPO la scrittura lascerebbe una finestra in cui è leggibile
        // col umask di default.
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var fs = new FileStream(path, options);
        fs.Write(salt);
        // SQLite sincronizza ogni commit del database che da questo salt dipende: il salt non può restare in cache.
        fs.Flush(flushToDisk: true);
    }
}
