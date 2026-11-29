using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace Sonda;

[Android.App.Application]
public class SondaApplication : AvaloniaAndroidApplication<App>
{
    protected SondaApplication(nint handle, JniHandleOwnership ownership) : base(handle, ownership) { }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).LogToTrace();
}

[Activity(Name = "it.recordum.sondatelefono.MainActivity", Label = "Sonda telefono", Theme = "@style/SondaTheme", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    public static MainActivity? Current { get; private set; }
    public static int Created;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Current = this;
        Created++;
        if (Created > 1 && RootView.FreshOnRecreate
            && Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.ISingleViewApplicationLifetime life)
        {
            life.MainView = RootView.Instance = new RootView();
            P.Log("activity nuova: vista nuova");
        }
        base.OnCreate(savedInstanceState);
        P.Log($"activity OnCreate #{Created} saved={savedInstanceState != null} habit={Intent?.GetStringExtra("habit")}");
        Probes.ApplyRecents();
        RunProbe(Intent);
    }

    // L'activity è esportata (serve al launcher): le prove da intent esistono solo nelle build Debug,
    // altrimenti qualunque app installata potrebbe lanciare Keystore/biometria/screenshot.
    static void RunProbe(Intent? intent)
    {
#if DEBUG
        var i = intent?.GetIntExtra("probe", -1) ?? -1;
        var buttons = Probes.Buttons().ToList();
        if (i < 0 || i >= buttons.Count) return;
        var (label, action) = buttons[i];
        P.Log($"sonda da intent: {label}");
        try { action(); } catch (Exception ex) { P.Log($"ERRORE {label}: {ex.GetType().Name} {ex.Message}"); }
#endif
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        P.Log($"activity OnNewIntent habit={intent?.GetStringExtra("habit")}");
        RunProbe(intent);
    }

    protected override void OnPause() { P.Log("activity OnPause"); base.OnPause(); }

    protected override void OnResume() { base.OnResume(); P.Log("activity OnResume"); }

    protected override void OnDestroy() { P.Log($"activity OnDestroy finishing={IsFinishing}"); base.OnDestroy(); }

    public override void OnBackPressed()
    {
        P.Log("activity OnBackPressed (base)");
        base.OnBackPressed();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        Probes.OnActivityResult(requestCode, resultCode, data);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        P.Log($"permessi {requestCode}: {string.Join(",", permissions)} → {string.Join(",", grantResults)}");
    }
}
