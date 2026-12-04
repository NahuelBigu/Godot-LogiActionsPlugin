namespace Loupedeck.GodotMxBridge;

/// <summary>Latest notification per surface, serialized at most 20 times/s, independently of HTTP.</summary>
internal static class PresentationScheduler
{
    private static readonly object Gate = new();
    private static readonly Dictionary<(PresentationOwner, string), Action> Pending = [];
    private static CancellationTokenSource? _stop;
    private static Task _completion = Task.CompletedTask;
    internal static Task Completion { get { lock (Gate) return _completion; } }

    internal static void Start()
    {
        lock (Gate)
        {
            if (_stop != null) return;
            var stop = new CancellationTokenSource();
            _stop = stop;
            var previous = _completion;
            _completion = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        await Task.Delay(50, stop.Token).ConfigureAwait(false);
                        Flush(stop.Token);
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                finally { stop.Dispose(); }
            });
        }
    }

    internal static void Stop()
    {
        lock (Gate)
        {
            _stop?.Cancel();
            _stop = null;
            Pending.Clear();
        }
    }

    internal static void Schedule(PresentationOwner owner, string surface, Action callback)
    {
        lock (Gate)
        {
            if (owner.Active && _stop != null)
                Pending[(owner, surface)] = callback;
        }
    }

    internal static void Remove(PresentationOwner owner)
    {
        lock (Gate)
        {
            owner.Active = false;
            foreach (var key in Pending.Keys.Where(k => ReferenceEquals(k.Item1, owner)).ToArray())
                Pending.Remove(key);
        }
    }

    private static void Flush(CancellationToken token)
    {
        KeyValuePair<(PresentationOwner, string), Action>[] work;
        lock (Gate)
        {
            work = Pending.ToArray();
            Pending.Clear();
        }
        foreach (var item in work)
        {
            if (token.IsCancellationRequested) return;
            if (!item.Key.Item1.Active) continue;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            try { item.Value(); }
            catch (Exception ex) { PluginLog.Warning($"Presentation notification failed: {ex.Message}"); }
            finally { BridgeDiagnostics.Notification(started); }
        }
    }
}

internal sealed class PresentationOwner
{
    internal volatile bool Active = true;
    // Accessed only by the serialized presentation worker.
    private readonly Dictionary<string, string?> _values = [];
    internal void Value(string key, Func<string?> read, Action notify) =>
        PresentationScheduler.Schedule(this, key, () =>
        {
            var value = read();
            if (_values.TryGetValue(key, out var previous) && previous == value) return;
            notify();
            _values[key] = value;
        });
    internal void Notify(string key, Action notify) => PresentationScheduler.Schedule(this, key, notify);
    internal void Unload() => PresentationScheduler.Remove(this);
}

