using Recordum.Presentation.ViewModels.HabitBuilder;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>Il creatore: risponde con ciò che il test prepara (di suo null, come chi annulla) e dice com'è stato aperto.</summary>
public sealed class FakeHabitBuilderLauncher : IHabitBuilderLauncher
{
    public Func<Guid?> Answer { get; set; } = () => null;
    public int Blank { get; private set; }
    public List<Guid> Templates { get; } = [];

    public Task<Guid?> LaunchAsync(Guid? parentId = null, CancellationToken ct = default)
    {
        Blank++;
        return Task.FromResult(Answer());
    }

    public Task<Guid?> LaunchFromTemplateAsync(Guid templateId, Guid? parentId = null, CancellationToken ct = default)
    {
        Templates.Add(templateId);
        return Task.FromResult(Answer());
    }
}
