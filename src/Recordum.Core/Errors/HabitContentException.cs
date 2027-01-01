using Recordum.Core.Content;

namespace Recordum.Core.Errors;

/// <summary>Una modifica che lascerebbe l'abitudine con un contenuto che non può avere.</summary>
public sealed class HabitContentException(Guid habitNodeId, IReadOnlyList<ContentProblem> problems)
    : RecordumDomainException($"HabitNode {habitNodeId} cannot have this content: {string.Join(", ", problems)}.")
{
    public Guid HabitNodeId { get; } = habitNodeId;

    public IReadOnlyList<ContentProblem> Problems { get; } = problems;
}
