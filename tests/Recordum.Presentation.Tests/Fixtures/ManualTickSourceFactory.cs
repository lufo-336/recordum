using Recordum.Core.Abstractions;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>Battiti comandati dal test: <see cref="FireAll"/> fa battere ogni sorgente avviata.</summary>
public sealed class ManualTickSourceFactory : ITickSourceFactory
{
    public List<ManualTickSource> Sources { get; } = [];

    public ITickSource Create(TimeSpan interval)
    {
        var s = new ManualTickSource(interval);
        Sources.Add(s);
        return s;
    }

    public void FireAll()
    {
        foreach (var s in Sources.ToList())
            if (s.IsRunning && !s.IsDisposed) s.Fire();
    }
}

public sealed class ManualTickSource(TimeSpan interval) : ITickSource
{
    public TimeSpan Interval { get; } = interval;
    public bool IsRunning { get; private set; }
    public bool IsDisposed { get; private set; }

    public event EventHandler? Tick;

    public void Start() => IsRunning = true;
    public void Stop() => IsRunning = false;
    public void Fire() => Tick?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        IsRunning = false;
        IsDisposed = true;
    }
}
