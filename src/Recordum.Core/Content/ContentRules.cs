namespace Recordum.Core.Content;

public enum ContentProblem
{
    /// <summary>«Da quanto va avanti» con altro accanto.</summary>
    ElapsedNotAlone,
    ElapsedInBlock,
    /// <summary>Lo stesso blocco due volte nella stessa abitudine.</summary>
    BlockTwice,
    BlockWithoutName,
    RatingWithoutScale,
    /// <summary>Un'impostazione su un elemento che non la usa: una scala su un tempo, un'unità su un testo.</summary>
    FieldOnWrongKind,
    StepNotPositive,
    /// <summary>«Di solito» senza quante volte, o quante volte senza «di solito».</summary>
    RepeatCountMissing,
}

/// <summary>I vincoli su ciò di cui è fatta un'abitudine, in un posto solo: li usano i servizi, il creatore e le prove.</summary>
public static class ContentRules
{
    /// <returns>Ogni problema una volta sola; vuoto = va bene.</returns>
    public static IReadOnlyList<ContentProblem> Problems(HabitContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return [.. All(content).Distinct().Order()];
    }

    private static IEnumerable<ContentProblem> All(HabitContent content)
    {
        if (content.Loose.Any(e => e.Kind == ElementKind.Elapsed) && content.Loose.Count + content.Blocks.Count > 1)
            yield return ContentProblem.ElapsedNotAlone;
        if (content.Blocks.DistinctBy(b => b.Id).Count() < content.Blocks.Count)
            yield return ContentProblem.BlockTwice;

        foreach (var block in content.Blocks)
        {
            if (block.Elements.Any(e => e.Kind == ElementKind.Elapsed)) yield return ContentProblem.ElapsedInBlock;
            if (string.IsNullOrWhiteSpace(block.Name)) yield return ContentProblem.BlockWithoutName;
            if (block.Repeat == BlockRepeat.Usual ? block.RepeatCount is null or < 1 : block.RepeatCount is not null)
                yield return ContentProblem.RepeatCountMissing;
        }

        foreach (var element in content.InOrder())
        {
            if (element is { Kind: ElementKind.Rating, ScaleId: null }) yield return ContentProblem.RatingWithoutScale;
            if (HasFieldOfAnotherKind(element)) yield return ContentProblem.FieldOnWrongKind;
            if (element.Kind == ElementKind.Quantity && (element.Step <= 0 || element is { IsCounted: true, Step: null }))
                yield return ContentProblem.StepNotPositive;
        }
    }

    private static bool HasFieldOfAnotherKind(ElementSpec element) =>
        (element.Kind != ElementKind.Rating && (element.ScaleId is not null || element.Look is not null))
        || (element.Kind is not (ElementKind.Time or ElementKind.Quantity) && element.UnitId is not null)
        || (element.Kind != ElementKind.Quantity && (element.IsCounted || element.Step is not null || element.HasDecimals));
}
