using Recordum.Core.Abstractions.Services;
using Recordum.Core.Formatting;
using Recordum.Core.Models;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>Le unità dell'utente in memoria, scritte nello stesso <see cref="FakeReferenceData"/> che leggono gli elenchi.</summary>
public sealed class FakeUnitOfMeasureService(FakeReferenceData refData) : IUnitOfMeasureService
{
    public Exception? NextException { get; set; }
    public List<(Guid Id, string Name, string? Symbol)> Updates { get; } = [];

    public ValueTask<UnitOfMeasure> CreateAsync(string name, string? symbol, CancellationToken ct = default)
    {
        Fail();
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = ReferenceCodeSlug.From(name, refData.Units.Select(u => u.Code).ToList()), Name = name.Trim(), Symbol = Blank(symbol) };
        refData.Units.Add(unit);
        return new(Copy(unit));
    }

    public ValueTask UpdateAsync(Guid id, string name, string? symbol, CancellationToken ct = default)
    {
        Fail();
        Updates.Add((id, name.Trim(), Blank(symbol)));
        var i = refData.Units.FindIndex(u => u.Id == id);
        var now = Copy(refData.Units[i]);
        (now.Name, now.Symbol) = (name.Trim(), Blank(symbol));
        refData.Units[i] = now;
        return ValueTask.CompletedTask;
    }

    private void Fail()
    {
        if (NextException is not { } e) return;
        NextException = null;
        throw e;
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static UnitOfMeasure Copy(UnitOfMeasure u) => new() { Id = u.Id, Code = u.Code, Name = u.Name, Symbol = u.Symbol, IsOfficial = u.IsOfficial, Nature = u.Nature };
}
