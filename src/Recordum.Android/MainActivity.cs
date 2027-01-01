using Avalonia.Android;

namespace Recordum.Android;

[global::Android.App.Activity(
    Name = "io.github.lufo336.recordum.MainActivity",
    Label = "Recordum",
    Theme = "@style/RecordumTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = global::Android.Content.PM.LaunchMode.SingleTop,
    ConfigurationChanges =
        global::Android.Content.PM.ConfigChanges.Orientation |
        global::Android.Content.PM.ConfigChanges.ScreenSize |
        global::Android.Content.PM.ConfigChanges.UiMode |
        global::Android.Content.PM.ConfigChanges.ScreenLayout |
        global::Android.Content.PM.ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    private static int _creations;
    private static int _recentsSubscribed;
    private static global::Android.App.Activity? _current;

    // L'abitudine toccata nella notifica di un timer: si tiene finché l'ospite non c'è e si consegna una volta sola.
    private static Guid? _tappedHabit;

    /// <summary>L'activity attiva del processo per <see cref="Security.BiometricGate"/>: impostata in
    /// <c>OnCreate</c>/<c>OnResume</c> e azzerata in <c>OnDestroy</c> solo se corrisponde a questa istanza.</summary>
    internal static global::Android.App.Activity? Current => Volatile.Read(ref _current);

    private static global::Recordum.UI.Phone.PhoneStartupHost? PhoneHost =>
        (global::Avalonia.Application.Current as global::Recordum.UI.App)?.PhoneHost;

    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        Volatile.Write(ref _current, this);
        base.OnCreate(savedInstanceState);

        if (Interlocked.Increment(ref _creations) > 1)
        {
            PhoneHost?.RebuildShell();
        }

        // Un'activity ricreata o riaperta dalle app recenti riceve di nuovo l'intent vecchio: non va riletto.
        if (savedInstanceState is null
            && Intent is { } launch
            && (launch.Flags & global::Android.Content.ActivityFlags.LaunchedFromHistory) == 0)
            RememberTappedHabit(launch);
        DeliverTappedHabit();

        ApplyRecents();
        SubscribeRecents();
    }

    protected override void OnNewIntent(global::Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        RememberTappedHabit(intent);
        DeliverTappedHabit();
    }

    private static void RememberTappedHabit(global::Android.Content.Intent? intent)
    {
        if (intent?.Action == global::Android.Content.Intent.ActionView
            && global::Recordum.UI.Phone.TimerNotification.HabitIn(intent.DataString) is { } habit)
            _tappedHabit = habit;
    }

    private static void DeliverTappedHabit()
    {
        if (_tappedHabit is not { } habit || PhoneHost is not { } host) return;
        _tappedHabit = null;
        host.OpenHabitWhenReady(habit);
    }

    // Onda 5, Task 5: l'esito della fotocamera va ad AndroidCameraCapture; gli altri codici (selettori di file di
    // Avalonia) alla base, che li gestisce.
    protected override void OnActivityResult(int requestCode, global::Android.App.Result resultCode,
        global::Android.Content.Intent? data)
    {
        if (requestCode == Media.AndroidCameraCapture.RequestCode
            && PhoneHost?.Services?.GetService(typeof(Media.AndroidCameraCapture)) is Media.AndroidCameraCapture camera
            && camera.HandleActivityResult(requestCode, resultCode))
            return;
        base.OnActivityResult(requestCode, resultCode, data);
    }

    protected override void OnPause()
    {
        base.OnPause();
        PhoneHost?.NotifyPaused();
    }

    protected override void OnStop()
    {
        base.OnStop();
        if (PhoneHost?.StartupFailed == true)
            global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid());
    }

    protected override void OnResume()
    {
        base.OnResume();
        Volatile.Write(ref _current, this);
        DeliverTappedHabit();
        ApplyRecents();
        SubscribeRecents();
        _ = ResumeAsync();
    }

    // Una volta per processo, appena c'è l'ospite: anche da OnResume, se al primo OnCreate App non era ancora pronta.
    private static void SubscribeRecents()
    {
        if (PhoneHost is not { } host || Interlocked.Exchange(ref _recentsSubscribed, 1) != 0) return;
        host.HideInRecentsChanged += (_, _) =>
        {
            Current?.RunOnUiThread(() =>
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(33) && Current is { } activity)
                    activity.SetRecentsScreenshotEnabled(!host.HideInRecents);
            });
        };
        // Finish qui manda dietro l'activity; OnStop poi chiude il processo, e riaprendo l'app si rifà la domanda.
        host.CloseRequested += (_, _) => Current?.RunOnUiThread(() => Current?.Finish());
    }

    private void ApplyRecents()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            SetRecentsScreenshotEnabled(!(PhoneHost?.HideInRecents ?? true));
    }

    private static async Task ResumeAsync()
    {
        if (PhoneHost is not { } host) return;
        try
        {
            await host.NotifyResumedAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // ripresa asincrona dell'activity: un guasto non deve abbattere il processo
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _ = global::Android.Util.Log.Warn("Recordum", $"NotifyResumedAsync failed: {ex}");
        }
    }

    protected override void OnDestroy()
    {
        _ = Interlocked.CompareExchange(ref _current, null, this);
        base.OnDestroy();
    }

    // Indietro non gestito alla radice: AvaloniaActivity chiama Finish() e chiuderebbe l'activity (sonda 1).
    public override void Finish() => _ = MoveTaskToBack(true);
}
