namespace Recordum.Android;

/// <summary>Activity effimera in un processo separato (<c>:restart</c>) per rilanciare l'app da zero dopo un
/// ripristino (schema ProcessPhoenix): uccide il processo principale, avvia l'app e si termina.</summary>
[global::Android.App.Activity(
    Name = "io.github.lufo336.recordum.RestartActivity",
    Process = ":restart",
    Exported = false,
    Theme = "@style/RecordumTheme",
    NoHistory = true,
    ExcludeFromRecents = true)]
public sealed class RestartActivity : global::Android.App.Activity
{
    internal const string ExtraMainPid = "io.github.lufo336.recordum.extra.MAIN_PID";
    internal const string ExtraLaunchIntent = "io.github.lufo336.recordum.extra.LAUNCH_INTENT";

    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        try
        {
            var mainPid = Intent?.GetIntExtra(ExtraMainPid, -1) ?? -1;
            if (mainPid > 0 && mainPid != global::Android.OS.Process.MyPid())
                global::Android.OS.Process.KillProcess(mainPid);

            if (ReadLaunchIntent(Intent) is { } launchIntent)
                StartActivity(launchIntent);
        }
        finally
        {
            Finish();
            global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid());
        }
    }

    private static global::Android.Content.Intent? ReadLaunchIntent(global::Android.Content.Intent? intent)
    {
        if (intent is null) return null;
        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && global::Java.Lang.Class.FromType(typeof(global::Android.Content.Intent)) is { } intentClass)
        {
            return intent.GetParcelableExtra(ExtraLaunchIntent, intentClass) as global::Android.Content.Intent;
        }
#pragma warning disable CA1422, CS0618 // sotto API 33 si usa GetParcelableExtra(string)
        return intent.GetParcelableExtra(ExtraLaunchIntent) as global::Android.Content.Intent;
#pragma warning restore CA1422, CS0618
    }
}
