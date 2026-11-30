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
    private static global::Android.App.Activity? _current;

    /// <summary>L'activity attiva del processo per <see cref="Security.BiometricGate"/>: impostata in
    /// <c>OnCreate</c>/<c>OnResume</c> e azzerata in <c>OnDestroy</c> solo se corrisponde a questa istanza.</summary>
    internal static global::Android.App.Activity? Current => Volatile.Read(ref _current);

    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        Volatile.Write(ref _current, this);
        base.OnCreate(savedInstanceState);

        if (Interlocked.Increment(ref _creations) > 1)
        {
            (global::Avalonia.Application.Current as global::Recordum.UI.App)?.PhoneHost?.RebuildShell();
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        Volatile.Write(ref _current, this);
    }

    protected override void OnDestroy()
    {
        _ = Interlocked.CompareExchange(ref _current, null, this);
        base.OnDestroy();
    }

    // Indietro non gestito alla radice: AvaloniaActivity chiama Finish() e chiuderebbe l'activity (sonda 1).
    public override void Finish() => _ = MoveTaskToBack(true);
}
