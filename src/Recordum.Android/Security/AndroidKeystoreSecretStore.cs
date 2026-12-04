using System.Security.Cryptography;
using System.Text;
using Android.Security.Keystore;
using Java.Security;
using Java.Security.Spec;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Services;

namespace Recordum.Android.Security;

/// <summary>Portachiavi su Android Keystore: tre chiavi (<c>recordum.bio</c>, <c>recordum.lock</c>,
/// <c>recordum.plain</c>) e file cifrati sotto <c>keystore/</c> nella cartella dati dell'app.
/// <c>DbKey</c> segue il modo attivo (<c>dbkey.bio|lock|plain</c>); <c>AutoBackup</c> usa sempre
/// <c>recordum.plain</c> (<c>autobackup.plain</c>).</summary>
public sealed class AndroidKeystoreSecretStore : ISecretStore
{
    private const string KeystoreProvider = "AndroidKeyStore";
    private const string RsaTransformation = "RSA/ECB/OAEPWithSHA-256AndMGF1Padding";
    private const string AesTransformation = "AES/GCM/NoPadding";
    private const int GcmTagBits = 128;

    internal const string BioAlias = "recordum.bio";
    internal const string LockAlias = "recordum.lock";
    internal const string PlainAlias = "recordum.plain";

    internal const string BioFileName = "dbkey.bio";
    internal const string LockFileName = "dbkey.lock";
    internal const string PlainFileName = "dbkey.plain";
    internal const string AutoBackupFileName = "autobackup.plain";

    /// <summary>Segno (vuoto, non segreto) della scelta esplicita "Passphrase ogni volta": spegne la casella "Ricorda"
    /// preselezionata agli sblocchi successivi; lo toglie la prossima chiave salvata.</summary>
    internal const string PassphraseChosenFileName = "dbkey.none";

    private const UnixFileMode OwnerDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    // VERIFICARE-API: KeyGenParameterSpec.Builder.SetUserAuthenticationParameters(int, int) su .NET for Android
    private const int AuthBiometricStrong = 1 << 1;      // KeyProperties.AUTH_BIOMETRIC_STRONG (2)
    private const int AuthDeviceCredential = 1 << 0;     // KeyProperties.AUTH_DEVICE_CREDENTIAL (1)

    private readonly string _keystoreDir;
    private readonly Func<DeviceUnlockMode?> _proposeMode;
    private readonly object _dbKeyGate = new();
    private readonly object _autoBackupGate = new();
    private readonly object _aliasGate = new();

    private DeviceUnlockMode? _lastAttemptedDbKeyMode;

    public AndroidKeystoreSecretStore(string dataDirectory, Func<DeviceUnlockMode?> proposeMode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        _proposeMode = proposeMode ?? throw new ArgumentNullException(nameof(proposeMode));
        _keystoreDir = Path.Combine(dataDirectory, "keystore");
    }

    public bool IsAvailable => true;

    internal DeviceUnlockMode? LastAttemptedDbKeyMode => _lastAttemptedDbKeyMode;

    /// <summary>Vero se l'utente ha scelto "Passphrase ogni volta" e da allora non ha salvato la chiave.</summary>
    public bool PassphraseChosen => File.Exists(Path.Combine(_keystoreDir, PassphraseChosenFileName));

    /// <summary>"Passphrase ogni volta" scelta dall'utente: toglie la chiave salvata e lascia il segno della scelta.</summary>
    public void ChoosePassphraseEachTime()
    {
        lock (_dbKeyGate)
        {
            try
            {
                DeleteDbKeyFiles();
                WriteAtomic(Path.Combine(_keystoreDir, PassphraseChosenFileName), []);
            }
#pragma warning disable CA1031 // ogni errore IO esce come SecretStoreUnavailableException (contratto ISecretStore)
            catch (Exception ex) when (ex is not SecretStoreUnavailableException)
#pragma warning restore CA1031
            {
                throw new SecretStoreUnavailableException("Unable to record the passphrase-each-time choice.", ex);
            }
        }
    }

    internal static string GetDbKeyFileName(DeviceUnlockMode mode) => mode switch
    {
        DeviceUnlockMode.Biometric => BioFileName,
        DeviceUnlockMode.ScreenLock => LockFileName,
        DeviceUnlockMode.Remembered => PlainFileName,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Mode has no key file."),
    };

    internal static string GetKeyAlias(DeviceUnlockMode mode) => mode switch
    {
        DeviceUnlockMode.Biometric => BioAlias,
        DeviceUnlockMode.ScreenLock => LockAlias,
        DeviceUnlockMode.Remembered => PlainAlias,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Mode has no keystore alias."),
    };

    internal static DeviceUnlockMode DetectModeFromFiles(bool hasBio, bool hasLock, bool hasPlain) =>
        hasBio ? DeviceUnlockMode.Biometric
        : hasLock ? DeviceUnlockMode.ScreenLock
        : hasPlain ? DeviceUnlockMode.Remembered
        : DeviceUnlockMode.PassphraseEachTime;

    internal static DeviceUnlockMode ChooseWriteMode(
        DeviceUnlockMode current,
        DeviceUnlockMode? lastAttempted,
        DeviceUnlockMode? proposed)
    {
        if (current != DeviceUnlockMode.PassphraseEachTime)
            return current;

        // L'ultimo modo tentato vince solo se il telefono lo regge ancora: tolte le impronte, una chiave
        // AuthBiometricStrong non si può creare e lo sblocco rapido resterebbe spento.
        var preferred = lastAttempted is DeviceUnlockMode.Biometric or DeviceUnlockMode.ScreenLock or DeviceUnlockMode.Remembered
            ? lastAttempted
            : null;
        return DeviceUnlockModes.PreferUsable(preferred, proposed) is { } usable and not DeviceUnlockMode.PassphraseEachTime
            ? usable
            : DeviceUnlockMode.Remembered;
    }

    public DeviceUnlockMode CurrentDbKeyMode()
    {
        lock (_dbKeyGate)
        {
            return DetectModeFromFiles(
                File.Exists(Path.Combine(_keystoreDir, BioFileName)),
                File.Exists(Path.Combine(_keystoreDir, LockFileName)),
                File.Exists(Path.Combine(_keystoreDir, PlainFileName)));
        }
    }

    public string? TryRead(SecretKind kind)
    {
        lock (Gate(kind))
        {
            try
            {
                if (kind == SecretKind.AutoBackup)
                    return TryReadPlain(Path.Combine(_keystoreDir, AutoBackupFileName));

                var mode = DetectModeFromFiles(
                    File.Exists(Path.Combine(_keystoreDir, BioFileName)),
                    File.Exists(Path.Combine(_keystoreDir, LockFileName)),
                    File.Exists(Path.Combine(_keystoreDir, PlainFileName)));
                if (mode == DeviceUnlockMode.PassphraseEachTime) return null;

                _lastAttemptedDbKeyMode = mode;
                var path = Path.Combine(_keystoreDir, GetDbKeyFileName(mode));
                return mode == DeviceUnlockMode.Remembered
                    ? TryReadPlain(path)
                    : TryReadInteractive(path, mode);
            }
            catch (SecretStoreUnavailableException)
            {
                throw;
            }
            catch (KeyPermanentlyInvalidatedException ex)
            {
                throw new SecretStoreUnavailableException("The biometric keystore key was invalidated.", ex, SecretDeclineReason.KeyInvalidated);
            }
#pragma warning disable CA1031 // ogni errore Keystore/JNI/IO esce come SecretStoreUnavailableException (contratto ISecretStore), mai con il segreto
            catch (Exception ex)
#pragma warning restore CA1031
            {
                throw new SecretStoreUnavailableException("Unable to read secret from Android Keystore.", ex, SecretDeclineReason.Unavailable);
            }
        }
    }

    public void Write(SecretKind kind, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (Gate(kind))
        {
            if (kind == SecretKind.AutoBackup)
            {
                WriteAutoBackupCore(value);
                return;
            }

            var current = DetectModeFromFiles(
                File.Exists(Path.Combine(_keystoreDir, BioFileName)),
                File.Exists(Path.Combine(_keystoreDir, LockFileName)),
                File.Exists(Path.Combine(_keystoreDir, PlainFileName)));
            var target = ChooseWriteMode(current, _lastAttemptedDbKeyMode, _proposeMode());
            WriteDbKeyCore(value, target);
        }
    }

    public void WriteDbKey(string value, DeviceUnlockMode mode)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (_dbKeyGate)
        {
            if (mode == DeviceUnlockMode.PassphraseEachTime)
            {
                ChoosePassphraseEachTime();
                return;
            }
            WriteDbKeyCore(value, mode);
        }
    }

    public void Delete(SecretKind kind)
    {
        lock (Gate(kind))
        {
            try
            {
                if (kind == SecretKind.AutoBackup)
                {
                    DeleteFileQuietly(Path.Combine(_keystoreDir, AutoBackupFileName));
                    return;
                }
                DeleteDbKeyFiles();
            }
#pragma warning disable CA1031 // ogni errore IO esce come SecretStoreUnavailableException (contratto ISecretStore)
            catch (Exception ex) when (ex is not SecretStoreUnavailableException)
#pragma warning restore CA1031
            {
                throw new SecretStoreUnavailableException("Unable to delete secret file.", ex);
            }
        }
    }

    private object Gate(SecretKind kind) => kind == SecretKind.DbKey ? _dbKeyGate : _autoBackupGate;

    private void WriteAutoBackupCore(string value)
    {
        try
        {
            var encrypted = EncryptPlain(value);
            WriteAtomic(Path.Combine(_keystoreDir, AutoBackupFileName), encrypted);
        }
        catch (SecretStoreUnavailableException)
        {
            throw;
        }
#pragma warning disable CA1031 // ogni errore Keystore/JNI/IO esce come SecretStoreUnavailableException, mai con il valore
        catch (Exception ex)
#pragma warning restore CA1031
        {
            throw new SecretStoreUnavailableException("Unable to store auto-backup passphrase in Android Keystore.", ex);
        }
    }

    private void WriteDbKeyCore(string value, DeviceUnlockMode mode)
    {
        try
        {
            var encrypted = mode == DeviceUnlockMode.Remembered
                ? EncryptPlain(value)
                : EncryptWithRsaPublicKey(value, mode);

            var targetPath = Path.Combine(_keystoreDir, GetDbKeyFileName(mode));
            WriteAtomic(targetPath, encrypted);

            foreach (var other in new[] { DeviceUnlockMode.Biometric, DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Remembered })
            {
                if (other != mode)
                    DeleteFileQuietly(Path.Combine(_keystoreDir, GetDbKeyFileName(other)));
            }
            DeleteFileQuietly(Path.Combine(_keystoreDir, PassphraseChosenFileName));
        }
        catch (SecretStoreUnavailableException)
        {
            throw;
        }
#pragma warning disable CA1031 // ogni errore Keystore/JNI/IO esce come SecretStoreUnavailableException, mai con il valore
        catch (Exception ex)
#pragma warning restore CA1031
        {
            throw new SecretStoreUnavailableException("Unable to store database key in Android Keystore.", ex, SecretDeclineReason.Unavailable);
        }
    }

    private static string? TryReadPlain(string path)
    {
        if (!File.Exists(path)) return null;
        var blob = File.ReadAllBytes(path);
        if (blob.Length < 2) return null;
        var ivLen = blob[0];
        if (ivLen <= 0 || blob.Length <= 1 + ivLen) return null;

        var iv = new byte[ivLen];
        Buffer.BlockCopy(blob, 1, iv, 0, ivLen);
        var ciphertext = new byte[blob.Length - 1 - ivLen];
        Buffer.BlockCopy(blob, 1 + ivLen, ciphertext, 0, ciphertext.Length);

        var ks = OpenKeyStore();
        var key = ks.GetKey(PlainAlias, null);
        if (key is null) return null;

        var cipher = Cipher.GetInstance(AesTransformation)!;
        cipher.Init(Javax.Crypto.CipherMode.DecryptMode, key, new GCMParameterSpec(GcmTagBits, iv));
        var plain = cipher.DoFinal(ciphertext)!;
        try
        {
            return Encoding.UTF8.GetString(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static string? TryReadInteractive(string path, DeviceUnlockMode mode)
    {
        if (!File.Exists(path)) return null;
        var ciphertext = File.ReadAllBytes(path);
        var alias = GetKeyAlias(mode);

        var ks = OpenKeyStore();
        Cipher decCipher;
        try
        {
            // Tenere come IKey: il cast (IPrivateKey) lancia InvalidCastException su .NET per Android (sonda 2).
            var privateKey = ks.GetKey(alias, null);
            if (privateKey is null)
            {
                DeleteFileQuietly(path);
                throw new SecretStoreUnavailableException("Keystore key missing.", SecretDeclineReason.KeyInvalidated);
            }

            decCipher = Cipher.GetInstance(RsaTransformation)!;
            decCipher.Init(Javax.Crypto.CipherMode.DecryptMode, privateKey, CreateOaepSpec());
        }
        catch (KeyPermanentlyInvalidatedException ex)
        {
            throw InvalidateKey(path, ks, alias, ex);
        }
        catch (UnrecoverableKeyException ex)
        {
            throw InvalidateKey(path, ks, alias, ex);
        }
        catch (InvalidKeyException ex)
        {
            throw InvalidateKey(path, ks, alias, ex);
        }

        var authenticatedCipher = BiometricGate.AuthenticateAsync(mode, decCipher).GetAwaiter().GetResult()
            ?? throw new SecretStoreUnavailableException("No authenticated cipher returned.", SecretDeclineReason.Unavailable);

        var plain = authenticatedCipher.DoFinal(ciphertext)!;
        try
        {
            return Encoding.UTF8.GetString(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static SecretStoreUnavailableException InvalidateKey(string path, KeyStore ks, string alias, Exception ex)
    {
        // Chiave invalidata (es. nuova impronta o blocco schermo cambiato/rimosso): cancella solo il file cifrato e l'alias, mai db.salt né recordum.db.
        DeleteFileQuietly(path);
        DeleteAliasQuietly(ks, alias);
        return new SecretStoreUnavailableException("Keystore key invalidated.", ex, SecretDeclineReason.KeyInvalidated);
    }

    private byte[] EncryptPlain(string value)
    {
        var ks = EnsurePlainKey();
        var key = ks.GetKey(PlainAlias, null)
            ?? throw new SecretStoreUnavailableException("AES key missing in Android Keystore.");
        var cipher = Cipher.GetInstance(AesTransformation)!;
        cipher.Init(Javax.Crypto.CipherMode.EncryptMode, key);
        var iv = cipher.GetIV()!;

        var plain = Encoding.UTF8.GetBytes(value);
        try
        {
            var ciphertext = cipher.DoFinal(plain)!;
            var blob = new byte[1 + iv.Length + ciphertext.Length];
            blob[0] = (byte)iv.Length;
            Buffer.BlockCopy(iv, 0, blob, 1, iv.Length);
            Buffer.BlockCopy(ciphertext, 0, blob, 1 + iv.Length, ciphertext.Length);
            return blob;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private byte[] EncryptWithRsaPublicKey(string value, DeviceUnlockMode mode)
    {
        var alias = GetKeyAlias(mode);
        var ks = EnsureValidRsaKeyPair(alias, mode);
        var cert = ks.GetCertificate(alias)
            ?? throw new SecretStoreUnavailableException("Keystore certificate missing.");
        var encodedPub = cert.PublicKey?.GetEncoded()
            ?? throw new SecretStoreUnavailableException("Keystore public key missing.");

        var keyFactory = KeyFactory.GetInstance(KeyProperties.KeyAlgorithmRsa)!;
        var freePublicKey = keyFactory.GeneratePublic(new X509EncodedKeySpec(encodedPub))!;

        var cipher = Cipher.GetInstance(RsaTransformation)!;
        cipher.Init(Javax.Crypto.CipherMode.EncryptMode, freePublicKey, CreateOaepSpec());

        var plain = Encoding.UTF8.GetBytes(value);
        try
        {
            return cipher.DoFinal(plain)!;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private KeyStore EnsurePlainKey()
    {
        lock (_aliasGate)
        {
            var ks = OpenKeyStore();
            if (ks.ContainsAlias(PlainAlias)) return ks;

            var spec = new KeyGenParameterSpec.Builder(PlainAlias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetKeySize(256)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .Build();
            var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, KeystoreProvider)!;
            generator.Init(spec);
            generator.GenerateKey();
            return ks;
        }
    }

    private KeyStore EnsureValidRsaKeyPair(string alias, DeviceUnlockMode mode)
    {
        lock (_aliasGate)
        {
            var ks = OpenKeyStore();
            if (ks.ContainsAlias(alias))
            {
                try
                {
                    var privateKey = ks.GetKey(alias, null);
                    if (privateKey is not null)
                    {
                        // La pubblica di una coppia invalidata cifra ancora (sonda 2): proviamo Init della privata prima di cifrare.
                        var probe = Cipher.GetInstance(RsaTransformation)!;
                        probe.Init(Javax.Crypto.CipherMode.DecryptMode, privateKey, CreateOaepSpec());
                        return ks;
                    }
                }
                catch (KeyPermanentlyInvalidatedException)
                {
                }
                catch (UnrecoverableKeyException)
                {
                }
                catch (InvalidKeyException)
                {
                }
                catch (GeneralSecurityException)
                {
                }

                DeleteAliasQuietly(ks, alias);
            }

            var authTypes = mode == DeviceUnlockMode.Biometric
                ? AuthBiometricStrong
                : AuthBiometricStrong | AuthDeviceCredential;

            var builder = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetKeySize(2048)
                .SetDigests(KeyProperties.DigestSha256, KeyProperties.DigestSha1)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingRsaOaep)
                .SetUserAuthenticationRequired(true)
                // VERIFICARE-API: SetUserAuthenticationParameters(int, int) vs enum KeyPropertiesAuthType
                .SetUserAuthenticationParameters(0, authTypes)
                .SetInvalidatedByBiometricEnrollment(mode == DeviceUnlockMode.Biometric);

            var generator = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmRsa, KeystoreProvider)!;
            generator.Initialize(builder.Build());
            generator.GenerateKeyPair();
            return ks;
        }
    }

    private static KeyStore OpenKeyStore()
    {
        var ks = KeyStore.GetInstance(KeystoreProvider)!;
        ks.Load(null);
        return ks;
    }

    private static OAEPParameterSpec CreateOaepSpec() =>
        new("SHA-256", "MGF1", MGF1ParameterSpec.Sha1!, PSource.PSpecified.Default!);

    private void WriteAtomic(string path, byte[] data)
    {
        Directory.CreateDirectory(_keystoreDir, OwnerDirectory);
        File.SetUnixFileMode(_keystoreDir, OwnerDirectory);

        var tmp = path + ".tmp";
        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = OwnerFile,
        };
        using (var fs = new FileStream(tmp, options))
        {
            fs.Write(data);
            fs.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
        File.SetUnixFileMode(path, OwnerFile);
    }

    private void DeleteDbKeyFiles()
    {
        DeleteFileQuietly(Path.Combine(_keystoreDir, BioFileName));
        DeleteFileQuietly(Path.Combine(_keystoreDir, LockFileName));
        DeleteFileQuietly(Path.Combine(_keystoreDir, PlainFileName));
    }

    private static void DeleteFileQuietly(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    private static void DeleteAliasQuietly(KeyStore ks, string alias)
    {
        try
        {
            if (ks.ContainsAlias(alias)) ks.DeleteEntry(alias);
        }
#pragma warning disable CA1031 // pulizia best-effort di un alias già invalidato
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
