using System.Diagnostics;
using Android.App;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Provider;
using Android.Security.Keystore;
using Java.Security;
using Java.Security.Spec;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace Sonda;

public static class Probes
{
    const string RsaAlias = "sonda.rsa", AesAlias = "sonda.aes", PlainAlias = "sonda.plain";
    const string Oaep = "RSA/ECB/OAEPWithSHA-256AndMGF1Padding";
    static readonly byte[] Secret = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    public static bool HideRecents = true;
    static Android.Net.Uri? pendingShot;

    static MainActivity A => MainActivity.Current ?? throw new InvalidOperationException("nessuna activity");
    static string F(string name) => Path.Combine(A.FilesDir!.AbsolutePath, name);

    static OAEPParameterSpec OaepSpec() =>
        new("SHA-256", "MGF1", MGF1ParameterSpec.Sha1, PSource.PSpecified.Default);

    static KeyStore Ks()
    {
        var ks = KeyStore.GetInstance("AndroidKeyStore")!;
        ks.Load(null);
        return ks;
    }

    public static IEnumerable<(string, Action)> Buttons() =>
    [
        ("Biometria disponibile?", CanAuth),
        ("RSA: crea chiave (bio)", CreateRsa),
        ("RSA: cifra (senza dito)", EncryptRsa),
        ("RSA: decifra (dito, dal pool)", () => Task.Run(DecryptRsaAsync)),
        ("AES: crea chiave (bio)", CreateAes),
        ("AES: cifra senza dito (atteso errore)", EncryptAesNoAuth),
        ("AES: cifra (dito)", () => Task.Run(EncryptAesAsync)),
        ("AES: decifra (dito)", () => Task.Run(DecryptAesAsync)),
        ("Plain: crea, cifra, decifra", PlainRoundTrip),
        ("Elenca chiavi", ListKeys),
        ("Permesso notifiche", AskNotif),
        ("Avvia timer (notifica, da 10 min fa)", StartTimerNotif),
        ("Togli notifica", () => Nm().Cancel(7)),
        ("Scatta nella Galleria (pending)", () => Shoot(true)),
        ("Scatta nella Galleria (non pending)", () => Shoot(false)),
        ("Nascondi nelle recenti: on/off", ToggleRecents),
        ("Cred: crea RSA (impronta o PIN)", CreateCred),
        ("Cred: cifra (senza auth)", () => EncryptRsaAlias(CredAlias, "cred.ct")),
        ("Cred: decifra (PIN, dal pool)", () => Task.Run(DecryptCredAsync)),
    ];

    const string CredAlias = "sonda.cred";

    static void CreateCred()
    {
        var kpg = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmRsa, "AndroidKeyStore")!;
        kpg.Initialize(new KeyGenParameterSpec.Builder(CredAlias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetKeySize(2048)
            .SetDigests(KeyProperties.DigestSha256, KeyProperties.DigestSha1)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingRsaOaep)
            .SetUserAuthenticationRequired(true)
            .SetUserAuthenticationParameters(0, (int)(KeyPropertiesAuthType.BiometricStrong | KeyPropertiesAuthType.DeviceCredential))
            .SetInvalidatedByBiometricEnrollment(false)
            .Build());
        var sw = Stopwatch.StartNew();
        kpg.GenerateKeyPair();
        P.Log($"Cred RSA creata in {sw.ElapsedMilliseconds} ms");
    }

    static void EncryptRsaAlias(string alias, string file)
    {
        var pub = Ks().GetCertificate(alias)!.PublicKey!;
        var unrestricted = KeyFactory.GetInstance(pub.Algorithm)!.GeneratePublic(new X509EncodedKeySpec(pub.GetEncoded()));
        var c = Cipher.GetInstance(Oaep)!;
        c.Init(Javax.Crypto.CipherMode.EncryptMode, unrestricted, OaepSpec());
        var ct = c.DoFinal(Secret)!;
        File.WriteAllBytes(F(file), ct);
        P.Log($"{alias}: cifrato senza autenticazione, {ct.Length} byte");
    }

    static async Task DecryptCredAsync()
    {
        try
        {
            var priv = Ks().GetKey(CredAlias, null)!;
            var c = Cipher.GetInstance(Oaep)!;
            c.Init(Javax.Crypto.CipherMode.DecryptMode, priv, OaepSpec());
            var sw = Stopwatch.StartNew();
            var ok = await AuthAsync(c, withCredential: true);
            if (ok is null) return;
            var pt = ok.DoFinal(File.ReadAllBytes(F("cred.ct")))!;
            P.Log($"Cred decifrato in {sw.ElapsedMilliseconds} ms (riquadro incluso), uguale={pt.SequenceEqual(Secret)}");
        }
        catch (Exception ex) { P.Log($"Cred decifra ERRORE {ex.GetType().FullName}: {ex.Message}"); }
    }

    // ---------- Keystore ----------

    static void CanAuth()
    {
        var bm = (BiometricManager)A.GetSystemService(Context.BiometricService)!;
        P.Log($"canAuthenticate(STRONG)={bm.CanAuthenticate((int)BiometricManagerAuthenticators.BiometricStrong)}");
    }

    static void CreateRsa()
    {
        var kpg = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmRsa, "AndroidKeyStore")!;
        kpg.Initialize(new KeyGenParameterSpec.Builder(RsaAlias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetKeySize(2048)
            .SetDigests(KeyProperties.DigestSha256, KeyProperties.DigestSha1)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingRsaOaep)
            .SetUserAuthenticationRequired(true)
            .SetUserAuthenticationParameters(0, (int)KeyPropertiesAuthType.BiometricStrong)
            .SetInvalidatedByBiometricEnrollment(true)
            .Build());
        var sw = Stopwatch.StartNew();
        kpg.GenerateKeyPair();
        P.Log($"RSA creata in {sw.ElapsedMilliseconds} ms");
    }

    static void EncryptRsa()
    {
        var pub = Ks().GetCertificate(RsaAlias)!.PublicKey!;
        var unrestricted = KeyFactory.GetInstance(pub.Algorithm)!.GeneratePublic(new X509EncodedKeySpec(pub.GetEncoded()));
        var c = Cipher.GetInstance(Oaep)!;
        c.Init(Javax.Crypto.CipherMode.EncryptMode, unrestricted, OaepSpec());
        var ct = c.DoFinal(Secret)!;
        File.WriteAllBytes(F("rsa.ct"), ct);
        P.Log($"RSA cifrato senza dito: {ct.Length} byte");
    }

    static async Task DecryptRsaAsync()
    {
        try
        {
            P.Log($"RSA decifra: thread UI? {Avalonia.Threading.Dispatcher.UIThread.CheckAccess()}");
            var priv = Ks().GetKey(RsaAlias, null)!;
            var c = Cipher.GetInstance(Oaep)!;
            c.Init(Javax.Crypto.CipherMode.DecryptMode, priv, OaepSpec());
            var sw = Stopwatch.StartNew();
            var ok = await AuthAsync(c);
            if (ok is null) return;
            var pt = ok.DoFinal(File.ReadAllBytes(F("rsa.ct")))!;
            P.Log($"RSA decifrato in {sw.ElapsedMilliseconds} ms (riquadro incluso), uguale={pt.SequenceEqual(Secret)}");
        }
        catch (Exception ex) { P.Log($"RSA decifra ERRORE {ex.GetType().FullName}: {ex.Message}"); }
    }

    static void CreateAes()
    {
        var kg = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
        kg.Init(new KeyGenParameterSpec.Builder(AesAlias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
            .SetKeySize(256)
            .SetUserAuthenticationRequired(true)
            .SetUserAuthenticationParameters(0, (int)KeyPropertiesAuthType.BiometricStrong)
            .SetInvalidatedByBiometricEnrollment(true)
            .Build());
        kg.GenerateKey();
        P.Log("AES creata");
    }

    static void EncryptAesNoAuth()
    {
        var c = Cipher.GetInstance("AES/GCM/NoPadding")!;
        c.Init(Javax.Crypto.CipherMode.EncryptMode, Ks().GetKey(AesAlias, null));
        var ct = c.DoFinal(Secret);
        P.Log($"AES cifrato SENZA dito?! {ct?.Length}");
    }

    static async Task EncryptAesAsync()
    {
        try
        {
            var c = Cipher.GetInstance("AES/GCM/NoPadding")!;
            c.Init(Javax.Crypto.CipherMode.EncryptMode, Ks().GetKey(AesAlias, null));
            var ok = await AuthAsync(c);
            if (ok is null) return;
            var ct = ok.DoFinal(Secret)!;
            File.WriteAllBytes(F("aes.ct"), ct);
            File.WriteAllBytes(F("aes.iv"), ok.GetIV()!);
            P.Log($"AES cifrato col dito: {ct.Length} byte");
        }
        catch (Exception ex) { P.Log($"AES cifra ERRORE {ex.GetType().FullName}: {ex.Message}"); }
    }

    static async Task DecryptAesAsync()
    {
        try
        {
            var c = Cipher.GetInstance("AES/GCM/NoPadding")!;
            c.Init(Javax.Crypto.CipherMode.DecryptMode, Ks().GetKey(AesAlias, null), new GCMParameterSpec(128, File.ReadAllBytes(F("aes.iv"))));
            var ok = await AuthAsync(c);
            if (ok is null) return;
            var pt = ok.DoFinal(File.ReadAllBytes(F("aes.ct")))!;
            P.Log($"AES decifrato, uguale={pt.SequenceEqual(Secret)}");
        }
        catch (Exception ex) { P.Log($"AES decifra ERRORE {ex.GetType().FullName}: {ex.Message}"); }
    }

    static void PlainRoundTrip()
    {
        var ks = Ks();
        if (!ks.ContainsAlias(PlainAlias))
        {
            var kg = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
            kg.Init(new KeyGenParameterSpec.Builder(PlainAlias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm).SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256).Build());
            kg.GenerateKey();
        }
        var sw = Stopwatch.StartNew();
        var c = Cipher.GetInstance("AES/GCM/NoPadding")!;
        c.Init(Javax.Crypto.CipherMode.EncryptMode, ks.GetKey(PlainAlias, null));
        var ct = c.DoFinal(Secret)!;
        var d = Cipher.GetInstance("AES/GCM/NoPadding")!;
        d.Init(Javax.Crypto.CipherMode.DecryptMode, ks.GetKey(PlainAlias, null), new GCMParameterSpec(128, c.GetIV()));
        P.Log($"Plain: andata e ritorno in {sw.ElapsedMilliseconds} ms, uguale={d.DoFinal(ct)!.SequenceEqual(Secret)}");
    }

    static void ListKeys()
    {
        var ks = Ks();
        var e = ks.Aliases()!;
        var names = new List<string>();
        while (e.HasMoreElements) names.Add(e.NextElement()!.ToString()!);
        P.Log($"chiavi: {string.Join(", ", names)}; file: {string.Join(", ", Directory.GetFiles(A.FilesDir!.AbsolutePath).Select(Path.GetFileName))}");
    }

    // Il riquadro sul thread UI di Android, chi chiama aspetta da un thread del pool.
    static Task<Cipher?> AuthAsync(Cipher cipher, bool withCredential = false)
    {
        var tcs = new TaskCompletionSource<Cipher?>(TaskCreationOptions.RunContinuationsAsynchronously);
        A.RunOnUiThread(() =>
        {
            var b = new BiometricPrompt.Builder(A)
                .SetTitle("Sblocca i tuoi dati")
                .SetSubtitle(withCredential ? "Usa il blocco schermo" : "Usa l'impronta");
            if (withCredential)
                b.SetAllowedAuthenticators((int)(BiometricManagerAuthenticators.BiometricStrong | BiometricManagerAuthenticators.DeviceCredential));
            else
                b.SetAllowedAuthenticators((int)BiometricManagerAuthenticators.BiometricStrong)
                 .SetNegativeButton("Usa la passphrase", A.MainExecutor!, new NegativeClick(() =>
                 {
                     P.Log("riquadro: Usa la passphrase");
                     tcs.TrySetResult(null);
                 }));
            var prompt = b.Build();
            prompt.Authenticate(new BiometricPrompt.CryptoObject(cipher), new CancellationSignal(), A.MainExecutor!,
                new Callback(tcs));
        });
        return tcs.Task;
    }

    sealed class NegativeClick(Action a) : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        public void OnClick(IDialogInterface? dialog, int which) => a();
    }

    sealed class Callback(TaskCompletionSource<Cipher?> tcs) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result)
        {
            P.Log($"riquadro: riuscito (tipo {result?.AuthenticationType})");
            tcs.TrySetResult(result?.CryptoObject?.Cipher);
        }

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
        {
            P.Log($"riquadro: errore {errorCode} '{errString}'");
            tcs.TrySetResult(null);
        }

        public override void OnAuthenticationFailed() => P.Log("riquadro: dito non riconosciuto (riprova)");
    }

    // ---------- Notifica ----------

    static NotificationManager Nm() => (NotificationManager)A.GetSystemService(Context.NotificationService)!;

    static void AskNotif()
    {
        P.Log($"permesso notifiche ora: {A.CheckSelfPermission(Android.Manifest.Permission.PostNotifications)}");
        A.RequestPermissions([Android.Manifest.Permission.PostNotifications], 100);
    }

    static void StartTimerNotif()
    {
        var nm = Nm();
        nm.CreateNotificationChannel(new NotificationChannel("timer", "Timer in corso", NotificationImportance.Low));
        var intent = new Intent(A, typeof(MainActivity));
        intent.PutExtra("habit", "42");
        intent.AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var pi = PendingIntent.GetActivity(A, 1, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var startMs = Java.Lang.JavaSystem.CurrentTimeMillis() - 10 * 60 * 1000;
        var n = new Notification.Builder(A, "timer")
            .SetSmallIcon(Android.Resource.Drawable.IcMediaPlay)
            .SetContentTitle("Corsa")
            .SetContentText("Sessione in corso")
            .SetUsesChronometer(true)
            .SetWhen(startMs)
            .SetShowWhen(true)
            .SetOngoing(true)
            .SetCategory(Notification.CategoryStopwatch)
            .SetContentIntent(pi)
            .Build();
        nm.Notify(7, n);
        P.Log($"notifica messa; abilitate={nm.AreNotificationsEnabled()}");
    }

    // ---------- Fotocamera ----------

    static void Shoot(bool pending)
    {
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, $"sonda_{DateTime.Now:HHmmss}.jpg");
        values.Put(MediaStore.IMediaColumns.MimeType, "image/jpeg");
        values.Put(MediaStore.IMediaColumns.RelativePath, "Pictures/Recordum");
        if (pending) values.Put(MediaStore.IMediaColumns.IsPending, 1);
        pendingShot = A.ContentResolver!.Insert(MediaStore.Images.Media.ExternalContentUri!, values);
        P.Log($"voce MediaStore: {pendingShot} (pending={pending})");
        var intent = new Intent(MediaStore.ActionImageCapture);
        intent.PutExtra(MediaStore.ExtraOutput, pendingShot);
        intent.AddFlags(ActivityFlags.GrantWriteUriPermission | ActivityFlags.GrantReadUriPermission);
        A.StartActivityForResult(intent, 200);
    }

    public static void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != 200 || pendingShot is null) return;
        var uri = pendingShot;
        pendingShot = null;
        P.Log($"scatto: risultato {resultCode}");
        var cr = A.ContentResolver!;
        long size = -1;
        try
        {
            using var s = cr.OpenInputStream(uri);
            if (s is not null) { using var ms = new MemoryStream(); s.CopyTo(ms); size = ms.Length; }
        }
        catch (Exception ex) { P.Log($"lettura: {ex.GetType().Name} {ex.Message}"); }
        P.Log($"byte nella voce: {size}");
        if (resultCode != Result.Ok)
        {
            P.Log("annullato: cancello la voce");
            P.Log($"cancellate: {cr.Delete(uri, null, null)}");
            return;
        }
        var done = new ContentValues();
        done.Put(MediaStore.IMediaColumns.IsPending, 0);
        P.Log($"pending→0: {cr.Update(uri, done, null, null)} righe");
        try
        {
            using var s = cr.OpenInputStream(uri)!;
            var exif = new Android.Media.ExifInterface(s);
            string[] tags = [Android.Media.ExifInterface.TagMake, Android.Media.ExifInterface.TagModel,
                Android.Media.ExifInterface.TagDatetime, Android.Media.ExifInterface.TagGpsLatitude,
                Android.Media.ExifInterface.TagGpsLongitude, Android.Media.ExifInterface.TagOrientation,
                Android.Media.ExifInterface.TagImageWidth, Android.Media.ExifInterface.TagImageLength];
            P.Log("EXIF: " + string.Join("; ", tags.Select(t => $"{t}={exif.GetAttribute(t)}")));
        }
        catch (Exception ex) { P.Log($"EXIF: {ex.GetType().Name} {ex.Message}"); }
    }

    // ---------- Recenti ----------

    public static void ApplyRecents()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) A.SetRecentsScreenshotEnabled(!HideRecents);
        P.Log($"recenti coperte={HideRecents}");
    }

    static void ToggleRecents() { HideRecents = !HideRecents; ApplyRecents(); }
}
