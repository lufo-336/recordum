using FluentAssertions;
using Recordum.Core.Composition;
using Recordum.Core.Enums;
using Xunit;

namespace Recordum.Core.Tests.Composition;

public class HabitCompositionRulesTests
{
    private static HabitComposition C(bool counts = false, bool abst = false, params FieldNature[] fields) =>
        new(fields, counts, abst);

    private static HabitComposition S(bool counts = true, params FieldNature[] fields) =>
        new(fields, counts, Abstinence: false, Sessions: true);

    [Fact] public void Count_nature_no_longer_addable() => Assert.False(HabitCompositionRules.CanAddField(C(), FieldNature.Count));
    [Fact] public void Fields_blocked_when_counting() => Assert.All(
        new[] { FieldNature.Quantity, FieldNature.Time, FieldNature.Scale, FieldNature.Text },
        n => Assert.False(HabitCompositionRules.CanAddField(C(counts: true), n)));
    // Il contenuto nuovo lo vieta (ContentProblem.ElapsedNotAlone): una ricaduta non ha mai registrato campi.
    [Fact] public void Abstinence_stands_alone() => Assert.All(Enum.GetValues<FieldNature>(), n =>
    {
        Assert.False(HabitCompositionRules.CanAddField(C(abst: true), n));
        Assert.False(HabitCompositionRules.CanEnableAbstinence(C(fields: [n])));
    });
    // Il «rilassamento» journal+tempo (spec del builder, §4.3) offriva un campo che nessuna schermata del diario sa registrare (W2V-15).
    [Fact] public void A_journal_holds_only_its_text() =>
        Assert.All(Enum.GetValues<FieldNature>(), nature => Assert.False(HabitCompositionRules.CanAddField(C(fields: [FieldNature.Text]), nature)));

    [Fact] public void Text_does_not_join_a_time() =>
        Assert.False(HabitCompositionRules.CanAddField(C(fields: [FieldNature.Time]), FieldNature.Text));

    [Fact] public void Counter_block_requires_empty_canvas() { Assert.True(HabitCompositionRules.CanEnableCounter(C())); Assert.False(HabitCompositionRules.CanEnableCounter(C(fields: [FieldNature.Quantity]))); Assert.False(HabitCompositionRules.CanEnableCounter(C(abst: true))); }
    [Fact] public void Abstinence_blocked_by_the_counter() { Assert.True(HabitCompositionRules.CanEnableAbstinence(C())); Assert.False(HabitCompositionRules.CanEnableAbstinence(C(counts: true))); }

    [Fact]
    public void Composition_has_no_recording_mode()
    {
        typeof(HabitComposition).GetProperty("Mode").Should().BeNull(
            "il modo di registrazione è uscito dalla grammatica (Onda 2.5, decisione 4: il mattone Sessione lo sostituisce)");
    }

    [Fact]
    public void Sessions_allows_quantity_and_scale_fields()
    {
        Assert.True(HabitCompositionRules.CanAddField(S(), FieldNature.Quantity));
        Assert.True(HabitCompositionRules.CanAddField(S(), FieldNature.Scale));
        Assert.True(HabitCompositionRules.CanAddField(S(counts: true, FieldNature.Quantity), FieldNature.Scale));
    }

    [Fact]
    public void Sessions_blocks_time_text_and_count_fields()
    {
        Assert.False(HabitCompositionRules.CanAddField(S(), FieldNature.Time));
        Assert.False(HabitCompositionRules.CanAddField(S(), FieldNature.Text));
        Assert.False(HabitCompositionRules.CanAddField(S(), FieldNature.Count));
    }

    [Fact]
    public void Sessions_blocks_abstinence_even_when_counts_flag_is_false()
    {
        Assert.False(HabitCompositionRules.CanEnableAbstinence(S(counts: false)));
    }
}
