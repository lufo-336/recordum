using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.Contracts.ExtensionPoints;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeExportFormatter(ExportFormat format) : IExportFormatter
{
    private readonly ExportFormat _format = format;

    /// <summary>Il modello ricevuto per ultimo; null se non è stato chiamato.</summary>
    public ExportModel? Written { get; private set; }

    /// <summary>Eseguita mentre «scrive»: per fermarlo a metà o farlo fallire.</summary>
    public Action? Writing { get; set; }

    public ExtensionPointId PointId => WellKnownExtensionPoints.ExportFormat;
    public string PluginId => "test.export";
    public ExportFormat Format => _format;
    public bool CanFormat(ExportFormat format) => format == _format;

    public ExportOutput Write(ExportModel model)
    {
        Written = model;
        Writing?.Invoke();
        return Output;
    }

    public ExportOutput Output { get; set; } = ExportOutput.Single([1, 2, 3]);
}
