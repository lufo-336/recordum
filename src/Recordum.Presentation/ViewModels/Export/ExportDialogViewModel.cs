using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Data.Services.Queries;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.Contracts.ExtensionPoints;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.Presentation.ViewModels.Export;

public enum ExportPeriod { All, Year, Days90, Days30 }

/// <summary>«Esporta…»: in che formato, di che periodo, che cosa ci va dentro. Leggere, impaginare e scrivere avviene
/// fuori dal thread dell'interfaccia: cinque anni di diario in PDF sono una dozzina di secondi.</summary>
public sealed partial class ExportDialogViewModel : ObservableObject
{
    private readonly IExportQueryService _query;
    private readonly IExportJobService _jobs;
    private readonly IExtensionPointRegistry _registry;
    private readonly ISaveFileDialog _picker;
    private readonly IReferenceDataQueryService _references;
    private readonly IFolderOpener _folders;
    private readonly IClock _clock;
    private readonly IResetTimeResolver _resetTimes;
    private readonly ILogger<ExportDialogViewModel>? _logger;

    private ExportSubject _subject = ExportSubject.Library;
    private Guid? _nodeId;
    private string? _name;
    private SavedExport? _saved;
    private CancellationTokenSource? _stop;
    private Task _work = Task.CompletedTask;

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Export to {Format} failed")]
    private static partial void LogFailed(ILogger logger, Exception exception, ExportFormat format);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The export was written but not recorded")]
    private static partial void LogNotRecorded(ILogger logger, Exception exception);

    public ExportDialogViewModel(
        IExportQueryService query, IExportJobService jobs, IExtensionPointRegistry registry, ISaveFileDialog picker,
        IReferenceDataQueryService references, IFolderOpener folders, IClock clock, IResetTimeResolver resetTimes,
        ILogger<ExportDialogViewModel>? logger = null)
    {
        (_query, _jobs, _registry, _picker, _references, _folders, _clock, _resetTimes, _logger) =
            (query, jobs, registry, picker, references, folders, clock, resetTimes, logger);
        if (!HasEngine) ErrorMessage = Strings.Export_Error_Engine;
    }

    [ObservableProperty] private string _title = Strings.Export_Title_All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OffersFigures), nameof(OffersMap), nameof(OffersRecords), nameof(OffersPhotos))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private ExportFormat _format = ExportFormat.Pdf;

    [ObservableProperty] private ExportPeriod _period = ExportPeriod.All;

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand))] private bool _includeFigures = true;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand))] private bool _includeMap = true;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand))] private bool _includeRecords = true;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand)), NotifyPropertyChangedFor(nameof(OffersPhotos))] private bool _includeNotes = true;
    [ObservableProperty] private bool _includePhotos = true;

    // Un foglio di calcolo e un file di dati hanno sempre i loro valori, e non hanno una mappa né un posto per le foto.
    // Il Markdown ha il posto per le foto e non per la mappa.
    private bool IsDocument => Format is ExportFormat.Pdf or ExportFormat.Html or ExportFormat.Markdown;
    public bool OffersFigures => IsDocument;
    public bool OffersMap => Format is ExportFormat.Pdf or ExportFormat.Html;
    public bool OffersRecords => IsDocument;
    public bool OffersPhotos => IsDocument && IncludeNotes;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(StopCommand))]
    private bool _isBusy;

    [ObservableProperty] private string? _errorMessage;

    /// <summary>Dov'è finito l'ultimo documento scritto; la finestra resta aperta per farne un altro.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpenFolder))] private string? _savedMessage;

    public bool CanOpenFolder => SavedMessage is not null && _folders.IsAvailable;

    public void LoadForNode(Guid nodeId, string name, bool isGroup)
    {
        (_subject, _nodeId, _name) = (isGroup ? ExportSubject.Group : ExportSubject.SingleHabit, nodeId, name);
        Title = Fill(Strings.Export_Title_One, name);
    }

    public void LoadForLibrary()
    {
        (_subject, _nodeId, _name) = (ExportSubject.Library, null, null);
        Title = Strings.Export_Title_All;
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (!CanExport() || Formatter(Format) is not { } formatter) return;   // ExecuteAsync non consulta CanExecute
        // Le scelte di adesso: mentre la finestra di sistema è aperta, su Linux questa si può ancora toccare.
        var (format, layout, period) = (Format, Layout(), Period);
        (SavedMessage, ErrorMessage) = (null, null);

        // Il nome porta la data del calendario, quando è stato fatto: non è detto che sia l'ultima giornata che contiene.
        var date = new DayBoundary(_clock.LocalTimeZone, TimeOnly.MinValue).Today(_clock);
        if (await _picker.PromptAsync(ExportFileName.For(_name, date, format), format).ConfigureAwait(true) is not { Length: > 0 } picked) return;
        var path = ExportFileName.WithExtension(picked, format, File.Exists);

        using var stop = new CancellationTokenSource();
        _stop = stop;
        IsBusy = true;
        try
        {
            var work = Task.Run(() => ProduceAsync(formatter, path, format, layout, period, stop.Token), CancellationToken.None);
            _work = work;
            // Impaginare un PDF non si interrompe a metà: fermato, si torna subito e ciò che ne esce non viene scritto.
            _saved = await work.WaitAsync(stop.Token).ConfigureAwait(true);
            SavedMessage = Fill(Strings.Export_Saved, _saved.Path, FileSize.Display(_saved.Bytes));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_logger is not null) LogFailed(_logger, ex, format);
            ErrorMessage = ex switch
            {
                ExportWriteException { Problem: ExportWriteProblem.Folder } => Strings.Export_Error_Folder,
                ExportWriteException { Problem: ExportWriteProblem.Taken } => Strings.Export_Error_Taken,
                ExportWriteException { Problem: ExportWriteProblem.Space } => Strings.Export_Error_Space,
                _ => Fill(Strings.Export_Error_Failed, ex.Message),
            };
        }
        finally
        {
            _stop = null;
            IsBusy = false;
        }
    }

    private bool CanExport() => !IsBusy && HasEngine
        && (!IsDocument || IncludeFigures || IncludeRecords || IncludeNotes || (OffersMap && IncludeMap));

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Stop() => _stop?.Cancel();

    /// <summary>Per chi chiude la finestra: ferma ciò che è in corso e aspetta che smetta di usare i servizi.</summary>
    public async Task StopAsync()
    {
        Stop();
        // L'esito l'ha già mostrato chi l'ha lanciato; qui conta solo che sia finito.
        await _work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
    }

    [RelayCommand]
    private Task OpenFolderAsync() => _saved is { } saved ? _folders.OpenAsync(Path.GetDirectoryName(saved.Path)!) : Task.CompletedTask;

    private async Task<SavedExport> ProduceAsync(
        IExportFormatter formatter, string path, ExportFormat format, ExportLayout layout, ExportPeriod period, CancellationToken ct)
    {
        // Per un'abitudine conta il suo inizio della giornata; per tutte insieme quello dell'app.
        var day = _nodeId is { } id
            ? await _resetTimes.GetDayBoundaryAsync(id, ct).ConfigureAwait(false)
            : await _resetTimes.GetAppDayBoundaryAsync(ct).ConfigureAwait(false);
        var today = day.Today(_clock);
        DateOnly? from = period switch
        {
            ExportPeriod.Year => today.AddDays(-364),
            ExportPeriod.Days90 => today.AddDays(-89),
            ExportPeriod.Days30 => today.AddDays(-29),
            _ => null,
        };

        var model = await _query.BuildAsync(new ExportRequest(_subject, _nodeId, from, today, layout), ct).ConfigureAwait(false);
        var units = await _references.ListUnitsAsync(ct).ConfigureAwait(false);
        var scales = await _references.ListScalesAsync(ct).ConfigureAwait(false);
        var output = formatter.Write(model with { Reading = ExportReadingBuilder.For(format, model, layout, units, scales) });
        var saved = await ExportFileWriter.WriteAsync(path, output, ct).ConfigureAwait(false);

        // Il documento c'è: se la cronologia non si lascia scrivere, l'esportazione è riuscita lo stesso.
        try { await _jobs.RecordAsync(new ExportJob { Format = format, FilePath = saved.Path }, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) { if (_logger is not null) LogNotRecorded(_logger, ex); }
        return saved;
    }

    private ExportLayout Layout() => new(
        Metadata: true,
        Summary: !IsDocument || IncludeFigures,
        Heatmap: OffersMap && IncludeMap,
        Completions: !IsDocument || IncludeRecords,
        Notes: IncludeNotes,
        Photos: OffersPhotos && IncludePhotos);

    private IEnumerable<IExportFormatter> Formatters => _registry.GetExtensions(WellKnownExtensionPoints.ExportFormat).OfType<IExportFormatter>();
    private IExportFormatter? Formatter(ExportFormat format) => Formatters.FirstOrDefault(f => f.CanFormat(format));
    private bool HasEngine => Formatters.Any();

#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
    private static string Fill(string text, params object[] values) => string.Format(CultureInfo.CurrentCulture, text, values);
#pragma warning restore CA1863
}
