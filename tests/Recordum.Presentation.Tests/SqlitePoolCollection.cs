using Xunit;

namespace Recordum.Presentation.Tests;

/// <summary>L'avvio svuota tutti i pool di SQLite. Le prove che lo fanno girare stanno da sole: in parallelo possono chiudere la connessione che
/// un'altra prova sta aprendo.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SqlitePoolCollection
{
    public const string Name = "SQLite pool";
}
