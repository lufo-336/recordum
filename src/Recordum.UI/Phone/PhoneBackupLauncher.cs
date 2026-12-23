using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Phone;

/// <summary>Apre Backup ora, Ripristina e la passphrase dei backup come pagine spinte sullo stack Impostazioni di <see cref="PhoneShell"/>.
/// Dopo un ripristino riuscito ferma lo scheduler e chiude l'app, come fa la finestra sul computer.</summary>
public sealed class PhoneBackupLauncher(IServiceProvider services, Func<PhoneShell?> shell) : IBackupDialogLauncher
{
    public async Task<string?> ShowBackupAsync()
    {
        if (shell() is not { } s) return null;
        if (await s.PushBackupPageAsync().ConfigureAwait(true) is not { } page) return null;
        var done = await page.Completion.ConfigureAwait(true);
        var savedTo = page.ViewModel.SuccessPath;
        await s.PopBackupPageAsync(page).ConfigureAwait(true);
        return done ? savedTo : null;
    }

    public async Task<bool> ShowAutoBackupPassphraseAsync(bool replacesOne)
    {
        if (shell() is not { } s) return false;
        if (await s.PushBackupPassphrasePageAsync(replacesOne).ConfigureAwait(true) is not { } page) return false;
        var saved = await page.Completion.ConfigureAwait(true);
        await s.PopBackupPageAsync(page).ConfigureAwait(true);
        return saved;
    }

    public async Task<bool> ShowRestoreAsync()
    {
        if (shell() is not { } s) return false;
        if (await s.PushRestorePageAsync().ConfigureAwait(true) is not { } page) return false;
        if (!await page.Completion.ConfigureAwait(true))
        {
            await s.PopBackupPageAsync(page).ConfigureAwait(true);
            (services.GetService<IOpenFileDialog>() as IDisposable)?.Dispose();
            return false;
        }
        // Il database è stato sostituito: da qui all'uscita nessun backup automatico deve toccarlo.
        services.GetService<BackupSchedulerHost>()?.Dispose();
        (services.GetService<IOpenFileDialog>() as IDisposable)?.Dispose();
        services.GetRequiredService<IApplicationLifetime>().Shutdown();
        return true;
    }
}
