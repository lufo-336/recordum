using Recordum.Core.Abstractions;

namespace Recordum.Android;

public sealed class AndroidApplicationLifetime : IApplicationLifetime
{
    public void Shutdown()
    {
        // Dopo un ripristino il processo deve ripartire da zero sul nuovo database: passiamo il testimone a
        // RestartActivity (processo :restart), che chiude questo processo e rilancia l'app automaticamente.
        var pid = global::Android.OS.Process.MyPid();
        try
        {
            global::Android.Content.Context context =
                (global::Android.Content.Context?)MainActivity.Current ?? global::Android.App.Application.Context;
            var launchIntent = context.PackageName is { } pkg
                ? context.PackageManager?.GetLaunchIntentForPackage(pkg)
                : null;
            if (launchIntent is not null)
            {
                launchIntent.AddFlags(
                    global::Android.Content.ActivityFlags.NewTask |
                    global::Android.Content.ActivityFlags.ClearTask);

                var restartIntent = new global::Android.Content.Intent(context, typeof(RestartActivity));
                restartIntent.AddFlags(global::Android.Content.ActivityFlags.NewTask);
                restartIntent.PutExtra(RestartActivity.ExtraMainPid, pid);
                restartIntent.PutExtra(RestartActivity.ExtraLaunchIntent, launchIntent);
                context.StartActivity(restartIntent);
            }
        }
#pragma warning disable CA1031 // se RestartActivity non parte, il processo si chiude comunque come ripiego
        catch (Exception) { }
#pragma warning restore CA1031

        global::Android.OS.Process.KillProcess(pid);
    }
}
