namespace Recordum.Presentation;

/// <summary>I guasti che l'app assorbe: un gestore in secondo piano che non può lanciare, un salvataggio che a schermo dice solo «non riuscito».
/// Finiscono nel registro in ogni versione: <c>Debug.WriteLine</c>, in quelle installate, non c'è (F2a-5).</summary>
public static class FailureLog
{
    private static readonly FailureThrottle Throttle = new(() => Environment.TickCount64);

    /// <summary>Dove si scrive. Lo dice chi ha il file del registro; finché manca, un guasto non lascia traccia.</summary>
    public static Action<string, Exception>? Sink { get; set; }

    public static void Write(string what, Exception ex)
    {
        if (Sink is { } sink && Throttle.Allows(what, ex)) sink(what, ex);
    }
}

/// <summary>Che cosa vale la pena di scrivere. Un'operazione annullata non è un guasto. Lo stesso guasto, che un orologio può ripetere a ogni
/// battito, si scrive al più una volta al minuto: il registro non ha un limite, e riempirebbe il disco.</summary>
internal sealed class FailureThrottle(Func<long> milliseconds)
{
    private const long Quiet = 60_000;
    private const int Remembered = 100;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, long> _written = [];

    public bool Allows(string what, Exception ex)
    {
        if (ex is OperationCanceledException) return false;
        var failure = $"{what}\n{ex.GetType()}\n{ex.Message}";
        var now = milliseconds();
        lock (_gate)
        {
            if (_written.TryGetValue(failure, out var last) && now - last < Quiet) return false;
            if (_written.Count >= Remembered) _written.Clear();   // messaggi sempre diversi: non si tengono tutti
            _written[failure] = now;
            return true;
        }
    }
}
