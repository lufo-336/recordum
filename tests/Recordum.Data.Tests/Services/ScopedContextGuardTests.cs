using FluentAssertions;
using Xunit;

namespace Recordum.Data.Tests.Services;

/// <summary>Un servizio che tiene il contesto del proprio scope muore con la pagina che l'ha chiesto: chi usciva da «Dati e backup»
/// durante «Prova adesso» trovava il backup dato per fallito e l'app chiusa. Ogni servizio apre il suo contesto dalla fabbrica.</summary>
public class ScopedContextGuardTests
{
    [Fact]
    public void No_service_keeps_the_context_of_its_scope() =>
        typeof(RecordumDbContext).Assembly.GetTypes()
            .Where(t => t.GetConstructors().Any(c => c.GetParameters().Any(p => p.ParameterType == typeof(RecordumDbContext))))
            .Select(t => t.FullName)
            .Should().BeEmpty("si chiede IDbContextFactory<RecordumDbContext>");
}
