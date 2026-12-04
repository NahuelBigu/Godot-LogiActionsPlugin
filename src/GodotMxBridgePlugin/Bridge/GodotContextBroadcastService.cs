namespace Loupedeck.GodotMxBridge;

/// <summary>
/// Serial fan-out from the transport worker. Each changed snapshot reaches every subscriber;
/// a new snapshot cannot restart a partially delivered wave or leave timer callbacks after unload.
/// </summary>
internal static class GodotContextBroadcastService
{
    private static readonly object Gate = new();
    private static readonly HashSet<IGodotContextSubscriber> Subscribers = [];

    public static void Subscribe(IGodotContextSubscriber subscriber)
    {
        lock (Gate) Subscribers.Add(subscriber);
    }

    public static void Unsubscribe(IGodotContextSubscriber subscriber)
    {
        lock (Gate) Subscribers.Remove(subscriber);
    }

    public static void Clear()
    {
        lock (Gate) Subscribers.Clear();
    }

    public static void DispatchSnapshot(ContextSnapshot snapshot, CancellationToken token = default)
    {
        IGodotContextSubscriber[] subscribers;
        lock (Gate) subscribers = Subscribers.ToArray();
        foreach (var subscriber in subscribers)
        {
            if (token.IsCancellationRequested) return;
            lock (Gate)
                if (!Subscribers.Contains(subscriber)) continue;
            try { subscriber.OnGodotContextSnapshot(snapshot); }
            catch (Exception ex) { PluginLog.Warning($"Context subscriber failed: {ex.Message}"); }
        }
    }
}

