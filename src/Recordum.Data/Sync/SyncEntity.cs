namespace Recordum.Data.Sync;

/// <summary>Come viene trattato un campo durante la serializzazione e l'unione.</summary>
public enum SyncFieldKind
{
    Plain,
    /// <summary>Testo libero lungo soggetto alla regola B (due versioni in coda).</summary>
    Text,
    /// <summary>BLOB binario esternalizzato in photos/.</summary>
    Photo,
}

public sealed record SyncField(
    string Column,
    string PublicName,
    SyncFieldKind Kind);

public sealed record SyncEntity(
    string Table,
    string PublicName,
    IReadOnlyList<string> KeyColumns,
    IReadOnlyList<SyncField> Fields,
    IReadOnlyList<string> NaturalKey,
    bool IsHistory)
{
    /// <summary>La riga di cui questa è un pezzo: quella indicata dalla prima di queste colonne che non è vuota. Il pezzo la segue: cancellata lei se ne va anche
    /// lui, e se lei torna torna anche lui.</summary>
    public IReadOnlyList<string> OwnerColumns { get; init; } = [];

    /// <summary>Solo per le cose di tutti (unità, scale, blocchi, elementi): le entità che le usano. Cancellata altrove, una riga che qui è ancora usata resta.</summary>
    public IReadOnlyList<string> UsedBy { get; init; } = [];
}
