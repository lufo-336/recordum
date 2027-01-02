using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.HabitBuilder;

/// <summary>Le due strade da un modello a un'abitudine, sul database vero: «Usa» lo passa al servizio, «Personalizza…» al creatore. Devono dare la stessa cosa.</summary>
public partial class TemplatesOnARealDatabaseTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-templates");

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")]
    private static partial Regex AnId();

    /// <summary>Il modello che l'abitudine diventerebbe, con gli id chiamati in ordine: dice tutto ciò che l'abitudine è.</summary>
    private static async Task<string> ReadAsync(IServiceProvider sp, Guid habit)
    {
        var templates = sp.GetRequiredService<IHabitTemplateService>();
        var id = await templates.CreateFromNodeAsync(habit);
        var payload = (await templates.GetAsync(id))!.PayloadJson;
        await templates.DeleteAsync(id);
        var seen = new List<string>();
        return AnId().Replace(payload, m =>
        {
            if (!seen.Contains(m.Value)) seen.Add(m.Value);
            return $"#{seen.IndexOf(m.Value)}";
        });
    }

    private static async Task<(Guid Used, Guid Customized)> BothAsync(IServiceProvider sp, Guid template)
    {
        var used = await sp.GetRequiredService<IHabitTemplateService>().InstantiateAsync(template, null);
        var creator = sp.GetRequiredService<HabitBuilderViewModel>();
        await creator.InitializeAsync();
        await creator.LoadTemplateAsync(template);
        await creator.LaunchCommand.ExecuteAsync(null);
        creator.CreatedHabitNodeId.Should().NotBeNull(creator.LaunchBlockedReason);
        return (used, creator.CreatedHabitNodeId!.Value);
    }

    private static async Task<IReadOnlyList<Guid>> BlocksOfAsync(IServiceProvider sp, Guid habit) =>
        [.. (await sp.GetRequiredService<IHabitContentService>().GetAsync(habit)).Blocks.Select(b => b.Id)];

    [AvaloniaFact]
    public async Task The_creator_and_the_service_make_the_same_habit_from_every_official_template()
    {
        using var culture = TestCulture.Pin("en-US");
        using var scope = Host.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        var official = (await sp.GetRequiredService<IHabitTemplateService>().ListAsync()).Where(t => t.IsOfficial).ToList();
        official.Should().HaveCount(8);

        foreach (var t in official)
        {
            var (used, customized) = await BothAsync(sp, t.Id);

            (await ReadAsync(sp, customized)).Should().Be(await ReadAsync(sp, used), t.Name);
            (await BlocksOfAsync(sp, customized)).Should().Equal(await BlocksOfAsync(sp, used), $"{t.Name}: lo stesso blocco, non una copia");
        }
    }

    /// <summary>Un modello arrivato da un altro archivio porta con sé il suo blocco, la sua unità e la sua scala: nascono una volta sola.</summary>
    [AvaloniaFact]
    public async Task What_only_the_template_knows_is_born_with_the_habit()
    {
        using var culture = TestCulture.Pin();
        using var scope = Host.Provider.CreateScope();
        var sp = scope.ServiceProvider;
        var laps = new TemplateBlock(Guid.NewGuid(), "Vasche", BlockRepeat.Free, null,
        [
            new(Guid.NewGuid(), ElementKind.Quantity, 0) { Name = "Bracciate", Unit = "bracciate", HasDecimals = true },
            new(Guid.NewGuid(), ElementKind.Rating, 1) { Name = "Fiato", Scale = "fiato" },
        ]);
        var template = await sp.GetRequiredService<IHabitTemplateService>().CreateAsync(new HabitTemplate
        {
            Name = "Nuoto",
            PayloadJson = TemplatePayloadJson.Write(new TemplatePayload
            {
                Node = new() { Name = "Nuoto", Color = "#112233", Blocks = [new(laps.Id, 0)], Rules = new(), Goal = new() { Target = 40, BlockId = laps.Id } },
                Blocks = [laps],
                Units = [new("bracciate", "Bracciate", null, MeasureNature.Adds)],
                Scales = [new("fiato", "Fiato", 1, 3, ScalePrecision.Integer, [new(1, "Corto"), new(3, "Lungo")])],
            }),
        });

        var creator = sp.GetRequiredService<HabitBuilderViewModel>();   // prima il creatore: unità e scala non ci sono ancora
        await creator.InitializeAsync();
        await creator.LoadTemplateAsync(template);
        await creator.LaunchCommand.ExecuteAsync(null);
        var customized = creator.CreatedHabitNodeId!.Value;
        var (used, _) = await BothAsync(sp, template);

        (await ReadAsync(sp, customized)).Should().Be(await ReadAsync(sp, used)).And.Contain("\"code\":\"bracciate\"").And.Contain("\"code\":\"fiato\"").And.Contain("\"block_id\"");
        (await BlocksOfAsync(sp, customized)).Should().Equal([laps.Id]).And.Equal(await BlocksOfAsync(sp, used));
        (await sp.GetRequiredService<IReferenceDataQueryService>().ListUnitsAsync()).Should().ContainSingle(u => u.Code == "bracciate");
    }
}
