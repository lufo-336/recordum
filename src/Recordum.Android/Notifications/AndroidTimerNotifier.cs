using Recordum.Presentation.Resources;
using Recordum.UI.Phone;

namespace Recordum.Android.Notifications;

/// <summary>La notifica di un timer che corre: la mette Android e la disegna Android, anche a app chiusa. Niente servizio in primo
/// piano e niente pulsanti. Quando e per quale abitudine lo decide <see cref="TimerNotifications"/>.</summary>
internal sealed class AndroidTimerNotifier : ITimerNotifier
{
    private const string ChannelId = "recordum_active_timer";

    // Una sola id per tutte: a distinguere le abitudini è il tag (il loro Guid).
    private const int NotificationId = 7101;
    private const int PermissionRequestCode = 1003;
    private const string PrefsName = "timer_notifications";
    private const string AskedKey = "permission_asked";

    private readonly global::Android.Content.Context _context;
    private readonly Func<global::Android.App.Activity?> _activity;

    public AndroidTimerNotifier(global::Android.Content.Context context, Func<global::Android.App.Activity?> activity)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(activity);
        _context = context;
        _activity = activity;
    }

    private global::Android.App.NotificationManager? Manager =>
        _context.GetSystemService(global::Android.Content.Context.NotificationService) as global::Android.App.NotificationManager;

    public IReadOnlyCollection<Guid> Shown()
    {
        var shown = new List<Guid>();
        if (Manager?.GetActiveNotifications() is not { } active) return shown;
        foreach (var item in active)
        {
            if (item is { Id: NotificationId } && Guid.TryParse(item.Tag, out var habit))
                shown.Add(habit);
        }
        return shown;
    }

    public void Show(TimerNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (Manager is not { } manager) return;
        EnsureChannel(manager);

        // Per chi nasconde i contenuti delicati dalla schermata di blocco: stessa notifica, senza il nome dell'abitudine.
        using var publicBuilder = NewBuilder(Strings.Phone_Timer_Notification_Hidden, notification);
        using var publicVersion = publicBuilder.Build();

        using var builder = NewBuilder(notification.Title, notification);
        _ = builder.SetContentText(notification.Text);
        _ = builder.SetOngoing(true);
        _ = builder.SetOnlyAlertOnce(true);
        _ = builder.SetVisibility(global::Android.App.NotificationVisibility.Private);
        if (publicVersion is not null)
            _ = builder.SetPublicVersion(publicVersion);
        using var tap = TapIntent(notification.HabitNodeId);
        if (tap is not null)
            _ = builder.SetContentIntent(tap);
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
            _ = builder.SetCategory(global::Android.App.Notification.CategoryStopwatch);

        using var built = builder.Build();
        if (built is not null)
            manager.Notify(notification.HabitNodeId.ToString(), NotificationId, built);
    }

    public void Remove(Guid habitNodeId)
    {
        if (Manager is { } manager)
            manager.Cancel(habitNodeId.ToString(), NotificationId);
    }

    public void AskPermissionOnce()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return;
        var permission = global::Android.Manifest.Permission.PostNotifications;
        if (_context.CheckSelfPermission(permission) == global::Android.Content.PM.Permission.Granted) return;

        using var prefs = _context.GetSharedPreferences(PrefsName, global::Android.Content.FileCreationMode.Private);
        if (prefs is null || prefs.GetBoolean(AskedKey, false)) return;

        // Senza un'activity davanti non si può chiedere, e non si segna: si riproverà al prossimo timer.
        if (_activity() is not { } activity) return;

        using (var editor = prefs.Edit())
        {
            _ = editor?.PutBoolean(AskedKey, true);
            editor?.Apply();
        }
        activity.RunOnUiThread(() => activity.RequestPermissions([permission], PermissionRequestCode));
    }

    // Ricrearlo è gratis e ne aggiorna il nome se è cambiata la lingua. Importanza Default, perché con Low sparisce dalla
    // schermata di blocco; il silenzio sta nel canale.
    private static void EnsureChannel(global::Android.App.NotificationManager manager)
    {
        using var channel = new global::Android.App.NotificationChannel(
            ChannelId,
            Strings.Phone_Timer_Notification_Channel,
            global::Android.App.NotificationImportance.Default)
        {
            Description = Strings.Phone_Timer_Notification_ChannelDesc,
        };
        channel.SetSound(null, null);
        channel.EnableVibration(false);
        channel.SetShowBadge(false);
        manager.CreateNotificationChannel(channel);
    }

    private global::Android.App.Notification.Builder NewBuilder(string title, TimerNotification notification)
    {
        var builder = new global::Android.App.Notification.Builder(_context, ChannelId);
        _ = builder.SetSmallIcon(Resource.Drawable.ic_timer);
        _ = builder.SetContentTitle(title);
        if (TryParseColor(notification.ColorHex, out var color))
            _ = builder.SetColor(color);
        if (notification.RunsFromMs is { } runsFrom)
        {
            _ = builder.SetWhen(runsFrom);
            _ = builder.SetShowWhen(true);
            _ = builder.SetUsesChronometer(true);
        }
        else
        {
            _ = builder.SetShowWhen(false);
            _ = builder.SetUsesChronometer(false);
        }
        return builder;
    }

    // Al tocco si apre l'abitudine: l'indirizzo diverso per ognuna tiene separati i PendingIntent di due timer.
    private global::Android.App.PendingIntent? TapIntent(Guid habitNodeId)
    {
        using var intent = new global::Android.Content.Intent(_context, typeof(MainActivity));
        _ = intent.SetAction(global::Android.Content.Intent.ActionView);
        using var link = global::Android.Net.Uri.Parse(TimerNotification.LinkTo(habitNodeId));
        _ = intent.SetData(link);
        _ = intent.SetFlags(global::Android.Content.ActivityFlags.NewTask
            | global::Android.Content.ActivityFlags.SingleTop | global::Android.Content.ActivityFlags.ClearTop);
        return global::Android.App.PendingIntent.GetActivity(
            _context,
            0,
            intent,
            global::Android.App.PendingIntentFlags.UpdateCurrent | global::Android.App.PendingIntentFlags.Immutable);
    }

    private static bool TryParseColor(string hex, out global::Android.Graphics.Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            color = global::Android.Graphics.Color.ParseColor(hex);
            return true;
        }
        catch (global::Java.Lang.IllegalArgumentException)
        {
            return false;
        }
    }
}
