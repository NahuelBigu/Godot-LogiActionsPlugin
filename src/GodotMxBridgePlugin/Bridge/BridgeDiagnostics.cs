using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Loupedeck.GodotMxBridge;

/// <summary>Opt-in, bounded input traces; I/O is drained only by the bridge worker.</summary>
internal static class BridgeDiagnostics
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("GODOT_MX_TRACE") == "1";
    private static readonly ConcurrentQueue<string> Trace = new();
    private static long _nextFlush;
    private static long _inputs, _notifications, _requests;
    private static long _maxInputUs, _maxNotificationUs, _maxRequestUs;

    internal static void Input(DeviceEncoderEvent input, int normalized, long started)
    {
        Interlocked.Increment(ref _inputs);
        Maximum(ref _maxInputUs, Micros(started));
        if (Enabled && Trace.Count < 256)
            Trace.Enqueue($"{Environment.TickCount64} input {input.DeviceType} raw={input.Clicks} normalized={normalized}");
    }

    internal static void Notification(long started)
    {
        Interlocked.Increment(ref _notifications);
        Maximum(ref _maxNotificationUs, Micros(started));
    }

    internal static void Request(long started)
    {
        Interlocked.Increment(ref _requests);
        Maximum(ref _maxRequestUs, Micros(started));
    }

    private static long Micros(long started) => (long)(Stopwatch.GetElapsedTime(started).TotalMilliseconds * 1000);
    private static void Maximum(ref long location, long value)
    {
        var previous = Interlocked.Read(ref location);
        while (value > previous)
        {
            var observed = Interlocked.CompareExchange(ref location, value, previous);
            if (observed == previous) break;
            previous = observed;
        }
    }

    internal static void Flush(int queueDepth, long rejected)
    {
        var now = Environment.TickCount64;
        if (!Enabled || now < Interlocked.Read(ref _nextFlush)) return;
        Interlocked.Exchange(ref _nextFlush, now + 5000);
        var lines = new List<string>();
        while (Trace.TryDequeue(out var line)) lines.Add(line);
        PluginLog.Info(string.Create(CultureInfo.InvariantCulture,
            $"MX metrics inputs={Interlocked.Read(ref _inputs)} notifications={Interlocked.Read(ref _notifications)} requests={Interlocked.Read(ref _requests)} queue={queueDepth} rejected={rejected} max_input_us={Interlocked.Read(ref _maxInputUs)} max_notification_us={Interlocked.Read(ref _maxNotificationUs)} max_request_us={Interlocked.Read(ref _maxRequestUs)}")
            + Environment.NewLine + string.Join(Environment.NewLine, lines));
    }
}
