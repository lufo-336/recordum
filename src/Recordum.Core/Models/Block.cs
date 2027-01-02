using Recordum.Core.Content;

namespace Recordum.Core.Models;

/// <summary>Elementi che si segnano insieme, per giri. È uno solo per tutte le abitudini che lo usano: «I miei blocchi» è questa tabella.</summary>
public sealed class Block
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public BlockRepeat RepeatKind { get; set; }

    /// <summary>Quanti giri di solito; solo con <see cref="BlockRepeat.Usual"/>.</summary>
    public int? RepeatCount { get; set; }

    /// <summary>Quando è stato tolto da «I miei blocchi»: non si aggiunge più, ma le sue registrazioni restano nei totali.</summary>
    public DateTime? RemovedAt { get; set; }

    public long UpdatedAtMs { get; set; }

    public List<Element> Elements { get; set; } = [];
}
