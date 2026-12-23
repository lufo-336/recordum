using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitEditor;

/// <summary>W2V-11: un'unità propria nasceva solo nel creatore, e un errore di battitura restava per sempre. Da Configura si
/// aggiunge in fondo all'elenco e si corregge accanto al campo che la usa.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public class MetricsSectionUnitTests
{
    private readonly FakeMetricDefinitionService _metrics = new();
    private readonly FakeReferenceData _refData = new();
    private readonly FakeUnitOfMeasureService _units;
    private readonly HabitNode _node = new() { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter };

    public MetricsSectionUnitTests() => _units = new FakeUnitOfMeasureService(_refData);

    private async Task<MetricsSectionViewModel> OpenAsync(params MetricDefinition[] fields)
    {
        for (var i = 0; i < fields.Length; i++)
        {
            (fields[i].Id, fields[i].HabitNodeId, fields[i].SortOrder) = (Guid.NewGuid(), _node.Id, i);
            await _metrics.CreateAsync(fields[i]);
        }
        var sut = new MetricsSectionViewModel(_metrics, _refData, units: _units);
        await sut.LoadAsync(_node);
        return sut;
    }

    private static MetricDefinition Field(string name, Guid? unit = null, MetricType type = MetricType.Integer) =>
        new() { Name = name, Type = type, UnitOfMeasureId = unit };

    private UnitOfMeasure Own(string name, string? symbol = null)
    {
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = name.ToLowerInvariant(), Name = name, Symbol = symbol };
        _refData.Units.Add(unit);
        return unit;
    }

    [Fact]
    public async Task The_units_are_in_the_order_they_read_and_a_new_one_is_last()
    {
        using var it = new CultureScope("it-IT");
        _refData.Units.Clear();
        _refData.Units.AddRange([
            new() { Id = Guid.NewGuid(), Code = "g", Name = "Gram", IsOfficial = true },
            new() { Id = Guid.NewGuid(), Code = "kg", Name = "Kilogram", IsOfficial = true },
            new() { Id = Guid.NewGuid(), Code = "minutes", Name = "Minutes", IsOfficial = true },
        ]);
        Own("facciate");
        var sut = await OpenAsync(Field("Peso"), Field("Durata", type: MetricType.Seconds));

        sut.Metrics[0].Units.Select(OfficialTexts.UnitName).Should().Equal(
            "Nessuna unità", "Chilogrammo", "facciate", "Grammo", "Minuti", "Nuova unità…");
        sut.Metrics[1].Units.Select(OfficialTexts.UnitName).Should().Equal(["Minuti"], "una durata si misura solo in ore, minuti o secondi");
    }

    [Fact]
    public async Task Choosing_the_last_entry_opens_the_form_and_leaves_the_field_as_it_was()
    {
        var litres = _refData.Units[0].Id;
        var sut = await OpenAsync(Field("Acqua", litres));
        var row = sut.Metrics[0];
        var before = _metrics.UpdateCallCount;

        row.UnitOfMeasureId = row.Units[^1].Id;

        row.UnitForm.Should().NotBeNull();
        row.UnitOfMeasureId.Should().Be(litres);
        _metrics.UpdateCallCount.Should().Be(before);

        row.CancelUnitCommand.Execute(null);
        row.UnitForm.Should().BeNull();
        (row.UnitOfMeasureId, _metrics.UpdateCallCount).Should().Be((litres, before));
    }

    [Fact]
    public async Task A_new_unit_goes_on_this_field_and_into_every_list()
    {
        var sut = await OpenAsync(Field("Nuoto"), Field("Riscaldamento"));
        var changes = 0;
        sut.FieldsChanged += (_, _) => changes++;
        var row = sut.Metrics[0];
        row.UnitOfMeasureId = row.Units[^1].Id;
        row.UnitForm!.Name = " Vasche ";
        row.UnitForm.Symbol = " ";

        await row.ConfirmUnitCommand.ExecuteAsync(null);

        var vasche = _refData.Units.Single(u => u.Name == "Vasche");
        row.UnitForm.Should().BeNull();
        row.UnitOfMeasureId.Should().Be(vasche.Id);
        _metrics.Store[row.Id].UnitOfMeasureId.Should().Be(vasche.Id);
        _metrics.Store[sut.Metrics[1].Id].UnitOfMeasureId.Should().BeNull();
        sut.Metrics.Select(m => (m.Units.Count(u => u.Id == vasche.Id), m.Units[^1].Name)).Should().AllBeEquivalentTo((1, Strings.HabitBuilder_NewUnit));
        changes.Should().BePositive();

        await sut.AddMetricCommand.ExecuteAsync(null);
        sut.Metrics[2].Units.Should().Contain(u => u.Id == vasche.Id, "anche un campo aggiunto dopo");
    }

    [Fact]
    public async Task A_unit_of_the_user_can_be_corrected_where_it_is_used()
    {
        using var it = new CultureScope("it-IT");
        var own = Own("Vashe", "v");
        var sut = await OpenAsync(Field("Nuoto", own.Id), Field("Acqua", _refData.Units[0].Id), Field("Dorso", own.Id));
        var (row, official, other) = (sut.Metrics[0], sut.Metrics[1], sut.Metrics[2]);
        var changes = 0;
        sut.FieldsChanged += (_, _) => changes++;

        official.CanEditUnit.Should().BeFalse("le unità dell'app non si toccano");
        row.CanEditUnit.Should().BeTrue();
        row.EditUnitLabel.Should().Be("Modifica «Vashe»…");

        row.EditUnitCommand.Execute(null);
        row.CanEditUnit.Should().BeFalse("la scheda è già aperta");
        (row.UnitForm!.Name, row.UnitForm.Symbol, row.UnitForm.IsNew).Should().Be(("Vashe", "v", false));
        row.UnitForm.CanConfirm.Should().BeTrue("il suo stesso nome non è un doppione");
        row.UnitForm.Name = "Vasche";
        row.UnitForm.Symbol = "";
        await row.ConfirmUnitCommand.ExecuteAsync(null);

        _units.Updates.Should().Equal((own.Id, "Vasche", null));
        (row.UnitForm, row.UnitOfMeasureId, other.UnitOfMeasureId).Should().Be((null, own.Id, own.Id));
        sut.Metrics.Select(m => m.Units.Single(u => u.Id == own.Id).Name).Should().Equal("Vasche", "Vasche", "Vasche");
        (row.EditUnitLabel, other.EditUnitLabel).Should().Be(("Modifica «Vasche»…", "Modifica «Vasche»…"));
        _metrics.Store[row.Id].UnitOfMeasureId.Should().Be(own.Id);
        changes.Should().BePositive("l'obiettivo la scrive accanto al numero");
    }

    [Fact]
    public async Task A_name_already_in_the_list_is_refused_with_the_reason()
    {
        using var it = new CultureScope("it-IT");
        Own("Vasche");
        var sut = await OpenAsync(Field("Nuoto"));
        var row = sut.Metrics[0];
        row.UnitOfMeasureId = row.Units[^1].Id;
        var form = row.UnitForm!;

        form.Name = " vasche ";
        (form.CanConfirm, form.Error).Should().Be((false, "«vasche» c'è già nell'elenco."));
        form.Name = "Chilogrammo";
        (form.CanConfirm, form.Error).Should().Be((false, "«Chilogrammo» c'è già nell'elenco."), "conta il nome che si legge, non quello inglese");
        await row.ConfirmUnitCommand.ExecuteAsync(null);
        row.UnitForm.Should().BeSameAs(form);
        _refData.Units.Should().HaveCount(6);

        form.Name = "Bracciate";
        (form.CanConfirm, form.Error).Should().Be((true, null));
    }

    [Fact]
    public async Task A_failure_leaves_the_form_open_with_what_was_typed()
    {
        var sut = await OpenAsync(Field("Nuoto"));
        var row = sut.Metrics[0];
        row.UnitOfMeasureId = row.Units[^1].Id;
        row.UnitForm!.Name = "Vasche";
        _units.NextException = new InvalidOperationException("no");

        await row.ConfirmUnitCommand.ExecuteAsync(null);

        row.UnitForm!.Name.Should().Be("Vasche");
        row.UnitOfMeasureId.Should().BeNull();
        sut.Status.Should().Be(EditorStatus.Error);
    }

    [Fact]
    public async Task Only_a_number_has_a_unit_and_a_scale_says_which_one()
    {
        using var it = new CultureScope("it-IT");
        var scale = _refData.Scales[0];
        var litres = _refData.Units[0].Id;
        var sut = await OpenAsync(Field("Acqua", litres), Field("Commento", type: MetricType.Text),
            new MetricDefinition { Name = "Fatica", Type = MetricType.Decimal, ScaleTemplateId = scale.Id });

        sut.Metrics.Select(m => (m.HasType, m.HasUnit, m.ScaleLabel)).Should().Equal(
            (true, true, null), (true, false, null), (false, false, "Scala · Mood (1-5)"));

        sut.Metrics[0].Type = MetricType.Text;
        sut.Metrics[0].HasUnit.Should().BeFalse();
        _metrics.Store[sut.Metrics[0].Id].UnitOfMeasureId.Should().BeNull("un testo non si misura in litri");
    }

    [Theory]
    [InlineData("Vasche", "vs", "Si leggerà «12 vs».")]
    [InlineData("Vasche", " ", "Si leggerà «12 Vasche».")]
    [InlineData(" ", "vs", null)]
    public void The_form_shows_how_the_unit_will_read(string name, string symbol, string? example)
    {
        using var it = new CultureScope("it-IT");
        new NewUnitFormViewModel { Name = name, Symbol = symbol }.Example.Should().Be(example);
    }
}
