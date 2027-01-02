using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Templates;

namespace Recordum.Presentation.ViewModels.HabitBuilder;

/// <summary>Quanto serve alla scheda di un modello nel selettore, letto senza caricarlo in un creatore.</summary>
internal sealed record TemplateOutline(string Name, string? Color, NodeType NodeType, HabitType Type, bool Repeatable, JournalPrimaryGesture Gesture, IReadOnlyList<TemplateOutline> Children)
{
    private static readonly UnitOfMeasure s_some = new() { Id = Guid.NewGuid(), Code = "?", Name = "?" };

    /// <returns>Null se il modello non si può leggere.</returns>
    public static TemplateOutline? Read(string payloadJson)
    {
        try
        {
            var payload = TemplatePayloadJson.Read(payloadJson);
            return Of(payload, payload.Node);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static TemplateOutline Of(TemplatePayload payload, TemplateNode node)
    {
        // Quale unità e quale scala qui non importa: importa se ci sono.
        var view = OldComposition.ToOld(Guid.Empty, payload.ContentOf(node, _ => s_some, _ => s_some.Id), node.Rules?.Repeatable ?? false);
        return new(node.Name, node.Color, node.IsGroup ? NodeType.Group : NodeType.Habit, view.Type, view.Repeatable, node.Prefs?.JournalGesture ?? JournalPrimaryGesture.Diary,
            [.. (node.Children ?? []).Select(c => Of(payload, c))]);
    }

    /// <summary>Le abitudini, anche quelle dei sottogruppi; un sottogruppo non è un'abitudine.</summary>
    public int HabitCount => Children.Sum(c => c.NodeType == NodeType.Group ? c.HabitCount : 1);
}
