using System.Globalization;
using Recordum.Core.Errors;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.Presentation.Bootstrap;

/// <summary>Che cosa dire a chi vede l'app fermarsi all'avvio. La causa vera sta nel log.</summary>
public static class StartupFailure
{
#pragma warning disable CA1863 // una volta per processo, e la cultura si conosce solo adesso
    public static string Describe(Exception ex) => ex switch
    {
        DatabaseUpdateException { IsNewer: true } => Strings.Startup_Update_DataIsNewer,
        DatabaseUpdateException { IsTrial: true } => Strings.Startup_Update_DataIsTrial,
        DatabaseUpdateException { BytesNeeded: { } bytes } =>
            string.Format(CultureInfo.CurrentCulture, Strings.Startup_Update_NoSpace, FileSize.Display(bytes)),
        DatabaseUpdateException { NoSpace: true } => Strings.Startup_Update_DiskFull,
        DatabaseUpdateException => Strings.Startup_Update_Failed,
        _ => string.Format(CultureInfo.CurrentCulture, Strings.StartupErrorMessage, ex?.Message),
    };
#pragma warning restore CA1863
}
