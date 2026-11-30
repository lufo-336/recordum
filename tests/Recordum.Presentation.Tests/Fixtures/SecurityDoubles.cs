using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>Un portachiavi del dispositivo finto: modi scelti dal test, conferma dell'utente programmabile.</summary>
public sealed class FakeDeviceKeyAccess(params DeviceUnlockMode[] supported) : IDeviceKeyAccess
{
    public DeviceUnlockMode Mode { get; set; } = DeviceUnlockMode.PassphraseEachTime;

    /// <summary>Risposte di <see cref="ConfirmUserAsync"/> in ordine; finite le risposte, <c>false</c>.</summary>
    public Queue<bool> ConfirmAnswers { get; } = new();

    /// <summary>Se valorizzata, <see cref="ConfirmUserAsync"/> aspetta questa attività (riquadro aperto).</summary>
    public TaskCompletionSource<bool>? PendingConfirm { get; set; }

    public int ConfirmCalls { get; private set; }

    public List<DeviceUnlockMode> SetCalls { get; } = [];

    public Exception? ThrowOnSet { get; set; }

    public IReadOnlyList<DeviceUnlockMode> SupportedModes { get; } = supported;

    public DeviceUnlockMode? ProposedMode => null;

    public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default) => Task.FromResult(Mode);

    public Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default)
    {
        if (ThrowOnSet is { } boom) return Task.FromException(boom);
        SetCalls.Add(mode);
        Mode = mode;
        return Task.CompletedTask;
    }

    public Task<bool> ConfirmUserAsync(CancellationToken ct = default)
    {
        ConfirmCalls++;
        if (PendingConfirm is { } pending) return pending.Task;
        return Task.FromResult(ConfirmAnswers.Count > 0 && ConfirmAnswers.Dequeue());
    }
}

/// <summary>Il controllo della passphrase finto: giusta è solo <see cref="Right"/>.</summary>
public sealed class FakePassphraseCheck(string right) : IPassphraseCheck
{
    public string Right { get; } = right;

    public List<string> Asked { get; } = [];

    public Task<bool> MatchesAsync(string passphrase, CancellationToken ct = default)
    {
        Asked.Add(passphrase);
        return Task.FromResult(passphrase == Right);
    }
}
