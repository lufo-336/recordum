using System.Globalization;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;
using Recordum.Plugins.Contracts.ExtensionPoints;

namespace Recordum.Plugins.ExportEngine;

public abstract class ExportFormatterBase : IExportFormatter
{
    public const string EnginePluginId = "io.recordum.export-engine";

    public ExtensionPointId PointId => WellKnownExtensionPoints.ExportFormat;
    public string PluginId => EnginePluginId;

    public abstract ExportFormat Format { get; }
    public bool CanFormat(ExportFormat format) => format == Format;
    public abstract ExportOutput Write(ExportModel model);

    /// <summary>Le parole del documento. Un formato da leggere le impagina e non ne aggiunge: se mancano è un errore di chi
    /// chiama, non un documento in inglese.</summary>
    protected static ExportReading Reading(ExportModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Reading ?? throw new ArgumentException("This format lays out ExportModel.Reading.", nameof(model));
    }

    protected static string Missing(ExportReading reading, string photoName)
        => string.Format(CultureInfo.InvariantCulture, reading.MissingPhoto, photoName);
}
