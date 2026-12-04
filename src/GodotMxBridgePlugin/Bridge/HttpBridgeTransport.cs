using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Loupedeck.GodotMxBridge;

/// <summary>
/// SDK callbacks only read memory or enqueue. One cancellable worker owns all network I/O.
/// Failed requests are never replayed: a timed-out relative adjustment may already be applied.
/// </summary>
internal sealed class HttpBridgeTransport : IBridgeTransport
{
    private readonly object _gate = new();
    private readonly Queue<JsonObject> _events = new();
    private readonly HttpClient _http;
    private readonly Uri _contextUri;
    private readonly Uri _eventsUri;
    private readonly CancellationTokenSource _stop = new();
    private Task? _worker;
    private bool _stopped;
    private bool _valid;
    private ContextSnapshot _snapshot = new();
    private FocusedPropSnapshot _focused = new();
    private bool _hasFocused;
    private string _session = "", _contextToken = "";
    private bool? _reachable;
    private string? _lastContext;
    private string? _lastOptions;
    private bool _refreshRequested;
    private long _activeUntil;
    private long _rejectedEvents;
    internal const int QueueCapacity = 512;

    public HttpBridgeTransport() : this(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromMilliseconds(500),
    }, new Uri($"http://127.0.0.1:{BridgePorts.Http}/")) { }

    internal HttpBridgeTransport(HttpMessageHandler handler, Uri baseUri)
    {
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(1) };
        _contextUri = new Uri(baseUri, "context");
        _eventsUri = new Uri(baseUri, "events");
    }

    public event Action<bool>? GodotServiceReachableChanged;
    public event Action<string>? CompatibilityError;
    public event Action? ContextChanged;
    public event Action<ContextSnapshot>? PresentationTargetChanged;

    public void Start()
    {
        lock (_gate)
        {
            if (_stopped || _worker != null) return;
            _worker = Task.Run(() => RunAsync(_stop.Token));
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true;
            _valid = false;
            _snapshot = new();
            _events.Clear();
            _stop.Cancel();
            if (_worker == null) _http.Dispose();
        }
    }

    internal Task Completion { get { lock (_gate) return _worker ?? Task.CompletedTask; } }
    internal string ContextIdentity { get { lock (_gate) return _session + ":" + _contextToken; } }
    internal long RejectedEvents => Interlocked.Read(ref _rejectedEvents);

    public bool TryReadSnapshot(out ContextSnapshot snapshot)
    {
        lock (_gate)
        {
            snapshot = _snapshot;
            return _valid && !_stopped;
        }
    }

    public bool TryReadFocusedProp(out FocusedPropSnapshot prop)
    {
        lock (_gate)
        {
            prop = _focused;
            return _valid && _hasFocused && !_stopped;
        }
    }

    public void RequestFreshSnapshot()
    {
        lock (_gate) _refreshRequested = true;
    }
    public void SendTrigger(string eventId) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]   = eventId,
            ["kind"] = EventKind.Trigger,
        });

    public void SendBool(string eventId, bool value) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]    = eventId,
            ["kind"]  = EventKind.SetBool,
            ["value"] = value,
        });

    public void SendFloat(string eventId, double value) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]    = eventId,
            ["kind"]  = EventKind.SetFloat,
            ["value"] = value,
        });

    public void SendRelativeFloat(string eventId, double deltaValue) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]       = eventId,
            ["kind"]     = EventKind.SetFloat,
            ["value"]    = deltaValue,
            ["relative"] = true,
        });

    public void SendInspectorPropStepDelta(int deltaSteps) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]       = EventIds.InspectorProp,
            ["kind"]     = EventKind.SetFloat,
            ["value"]    = (double)deltaSteps,
            ["relative"] = true,
        });

    public void SendInt(string eventId, int value) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]    = eventId,
            ["kind"]  = EventKind.SetInt,
            ["value"] = value,
        });

    public void SendStepDelta(string eventId, int steps) =>
        EnqueueEvent(new JsonObject
        {
            ["id"] = eventId, ["kind"] = EventKind.SetInt,
            ["value"] = (double)steps, ["relative"] = true, ["unit"] = "steps",
        });

    public void SendEditorShortcut(string editorShortcutPath) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]   = EventIds.EditorShortcut,
            ["kind"] = EventKind.EditorShortcut,
            ["path"] = editorShortcutPath,
        });

    public void SendInputAction(string action, string mode) =>
        EnqueueEvent(new JsonObject
        {
            ["id"]     = EventIds.InputAction,
            ["kind"]   = EventKind.Trigger,
            ["action"] = action,
            ["mode"]   = mode,
        });

    private void EnqueueEvent(JsonObject evt)
    {
        lock (_gate)
        {
            if (_stopped || !_valid) return;
            if (_events.Count >= QueueCapacity)
            {
                Interlocked.Increment(ref _rejectedEvents);
                return;
            }
            if (AdjustmentInput.Gesture is { } gesture) evt["gesture"] = gesture;
            evt["session"] = _session;
            evt["context_token"] = _contextToken;
            _events.Enqueue(evt);
            _activeUntil = Environment.TickCount64 + 500;
        }
    }

    internal static void AppendToBatch(JsonArray batch, JsonObject next)
    {
        // Only adjacent, same-direction relative values are algebraically safe to combine.
        // Opposite directions cannot merge across clamping boundaries.
        if (batch.Count > 0 && batch[^1] is JsonObject previous
            && previous["relative"]?.GetValue<bool>() == true
            && next["relative"]?.GetValue<bool>() == true
            && previous["kind"]?.ToString() == next["kind"]?.ToString()
            && previous["unit"]?.ToString() == next["unit"]?.ToString()
            && previous["id"]?.ToString() == next["id"]?.ToString()
            && previous["context_token"]?.ToString() == next["context_token"]?.ToString()
            && previous["session"]?.ToString() == next["session"]?.ToString()
            && previous["gesture"]?.ToString() == next["gesture"]?.ToString())
        {
            var a = previous["value"]!.GetValue<double>();
            var b = next["value"]!.GetValue<double>();
            if (Math.Sign(a) == Math.Sign(b))
            {
                previous["value"] = a + b;
                return;
            }
        }
        batch.Add(next);
    }
    private async Task RunAsync(CancellationToken token)
    {
        long nextPoll = 0;
        var failures = 0;
        long reportedRejected = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                JsonArray batch = new();
                lock (_gate)
                {
                    while (_events.Count > 0 && batch.Count < 64)
                        AppendToBatch(batch, _events.Dequeue());
                }

                if (batch.Count > 0)
                {
                    try
                    {
                        var root = new JsonObject { ["schema"] = BridgeSchema.Events, ["events"] = batch };
                        using var content = new StringContent(root.ToJsonString(), Encoding.UTF8, "application/json");
                        var requestStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                        using var response = await _http.PostAsync(_eventsUri, content, token).ConfigureAwait(false);
                        BridgeDiagnostics.Request(requestStarted);
                        response.EnsureSuccessStatusCode();
                        // Godot consumes events on its next editor tick.
                        nextPoll = Math.Min(nextPoll, Environment.TickCount64 + 32);
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        PluginLog.Warning($"Bridge send failed; pending input discarded: {ex.Message}");
                        PublishDisconnected();
                        nextPoll = Environment.TickCount64 + 500;
                    }
                }

                var now = Environment.TickCount64;
                bool requested;
                long activeUntil;
                lock (_gate)
                {
                    requested = _refreshRequested;
                    _refreshRequested = false;
                    activeUntil = _activeUntil;
                }
                // UI refresh requests cannot bypass offline backoff.
                if (now >= nextPoll || (requested && failures == 0))
                {
                    try
                    {
                        var requestStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                        using var response = await _http.GetAsync(_contextUri, token).ConfigureAwait(false);
                        BridgeDiagnostics.Request(requestStarted);
                        response.EnsureSuccessStatusCode();
                        var json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                        var envelope = JsonNode.Parse(json);
                        // Godot's JSON serializer may emit an integer schema as 3.0.
                        // Accept both numeric representations while keeping the exact version check.
                        var schema = envelope?["schema"]?.GetValue<double>() ?? 0;
                        if (schema != BridgeSchema.Context
                            || string.IsNullOrEmpty(envelope?["session"]?.GetValue<string>())
                            || string.IsNullOrEmpty(envelope?["context_token"]?.GetValue<string>()))
                        {
                            PublishDisconnected();
                            Notify(CompatibilityError, "Update the Godot MX Console addon and Logitech plugin together (bridge v3 required).");
                            throw new InvalidDataException("Incompatible bridge version.");
                        }
                        if (!BridgePayloadParser.TryParseContext(json, out var snapshot)
                            || !BridgePayloadParser.TryGetContextAndOptionsRaw(json, out var context, out var options))
                            throw new InvalidDataException("Invalid bridge context.");
                        token.ThrowIfCancellationRequested();
                        Publish(snapshot, json, context, options, envelope!["session"]!.GetValue<string>(), envelope["context_token"]!.GetValue<string>());
                        failures = 0;
                        nextPoll = Environment.TickCount64 + (now < activeUntil ? 50 : 350);
                    }
                    catch (Exception) when (!token.IsCancellationRequested)
                    {
                        PublishDisconnected();
                        failures = Math.Min(failures + 1, 4);
                        nextPoll = Environment.TickCount64 + Math.Min(4000, 250 * (1 << failures));
                    }
                }

                var rejected = RejectedEvents;
                if (rejected != reportedRejected)
                {
                    PluginLog.Warning($"Bridge queue saturated: {rejected} input events rejected.");
                    reportedRejected = rejected;
                }
                int depth;
                lock (_gate) depth = _events.Count;
                BridgeDiagnostics.Flush(depth, rejected);
                await Task.Delay(16, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { _http.Dispose(); }
    }

    private void Publish(ContextSnapshot snapshot, string json, string context, string options, string session, string contextToken)
    {
        bool changed, targetChanged, connected;
        lock (_gate)
        {
            if (_stopped) return;
            changed = !_valid || session != _session || contextToken != _contextToken || context != _lastContext || options != _lastOptions;
            targetChanged = !_valid || BridgePresentation.TransformPresentationIdentityChanged(
                snapshot, _snapshot.HasTransformNode, BridgePresentation.TransformPresentationPathKey(_snapshot));
            connected = _reachable != true;
            if (session != _session || contextToken != _contextToken) _events.Clear();
            _session = session;
            _contextToken = contextToken;
            _snapshot = snapshot;
            _hasFocused = BridgePayloadParser.TryParseFocusedProp(json, out _focused);
            _valid = true;
            _reachable = true;
            _lastContext = context;
            _lastOptions = options;
        }
        if (connected) Notify(GodotServiceReachableChanged, true);
        if (targetChanged) Notify(PresentationTargetChanged, snapshot);
        if (changed)
        {
            Notify(ContextChanged);
            GodotContextBroadcastService.DispatchSnapshot(snapshot, _stop.Token);
        }
    }

    private void PublishDisconnected()
    {
        bool changed, notify;
        ContextSnapshot empty = new();
        lock (_gate)
        {
            if (_stopped) return;
            changed = _valid;
            notify = _reachable != false;
            _reachable = false;
            _valid = false;
            _snapshot = empty;
            _focused = new();
            _hasFocused = false;
            _events.Clear();
        }
        if (notify) Notify(GodotServiceReachableChanged, false);
        if (changed)
        {
            Notify(PresentationTargetChanged, empty);
            Notify(ContextChanged);
            GodotContextBroadcastService.DispatchSnapshot(empty, _stop.Token);
        }
    }

    private void Notify(Action? handlers)
    {
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            if (_stop.IsCancellationRequested) return;
            try { handler(); }
            catch (Exception ex) { PluginLog.Warning($"Bridge subscriber failed: {ex.Message}"); }
        }
    }

    private void Notify<T>(Action<T>? handlers, T value)
    {
        if (handlers == null) return;
        foreach (Action<T> handler in handlers.GetInvocationList())
        {
            if (_stop.IsCancellationRequested) return;
            try { handler(value); }
            catch (Exception ex) { PluginLog.Warning($"Bridge subscriber failed: {ex.Message}"); }
        }
    }
}





