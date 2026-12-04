namespace Loupedeck.GodotMxBridge;

/// <summary>One physical input stream. The SDK identifies Actions Ring explicitly via DeviceTypeAliases.</summary>
internal sealed class AdjustmentInput
{
    [ThreadStatic] internal static bool IsWheel;
    [ThreadStatic] internal static string? Gesture;
    private readonly object _gate = new();
    private string _key = "";
    private long _lastMs;
    private int _direction;
    private double _rate;
    private double _remainder;
    private string _gesture = "";

    internal int Normalize(string key, int diff, bool wheel, long now)
    {
        lock (_gate) return NormalizeCore(key, diff, wheel, now);
    }

    private int NormalizeCore(string key, int diff, bool wheel, long now)
    {
        if (diff == 0) return 0;
        var direction = Math.Sign(diff);
        var gap = now - _lastMs;
        var newGesture = key != _key || gap >= 250 || gap < 0;
        if (newGesture)
            _gesture = Guid.NewGuid().ToString("N");
        if (newGesture || direction != _direction)
        {
            _rate = 0;
            _remainder = 0;
        }
        else if (gap > 0)
        {
            var rate = Math.Min(120, Math.Abs((double)diff) * 1000 / gap);
            _rate = _rate == 0 ? rate : _rate * 0.65 + rate * 0.35;
        }
        _key = key;
        _lastMs = now;
        _direction = direction;
        if (!wheel) return diff;
        var t = Math.Clamp((_rate - 8) / 52, 0, 1);
        var gain = 1 + 15 * t * t * (3 - 2 * t);
        var value = diff * gain + _remainder;
        var steps = (int)Math.Clamp(Math.Truncate(value), -1024, 1024);
        _remainder = Math.Abs(value) <= 1024 ? value - steps : 0;
        return steps;
    }

    internal bool Process(string key, DeviceEncoderEvent input, Func<DeviceEncoderEvent, bool> dispatch)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var wheel = input.DeviceType == (DeviceType)DeviceTypeAliases.ActionsRing;
        var target = GodotMxBridgePlugin.Bridge is HttpBridgeTransport http ? http.ContextIdentity : "";
        int diff;
        string gesture;
        lock (_gate)
        {
            diff = NormalizeCore(key + ":" + input.DeviceId + ":" + input.ControlId + ":" + target,
                input.Clicks, wheel, Environment.TickCount64);
            gesture = _gesture;
        }
        var oldWheel = IsWheel;
        var oldGesture = Gesture;
        IsWheel = wheel;
        Gesture = gesture;
        try
        {
            return dispatch(new DeviceEncoderEvent(input.TimeStamp, input.DeviceType, input.DeviceId,
                input.ControlId, input.ModifierIds, diff));
        }
        finally { IsWheel = oldWheel; Gesture = oldGesture; BridgeDiagnostics.Input(input, diff, started); }
    }
}

/// <summary>Captures input source before the SDK calls ApplyAdjustment; action IDs stay unchanged.</summary>
public abstract class BridgeAdjustment : PluginDynamicAdjustment
{
    private readonly AdjustmentInput _input = new();
    private PresentationOwner _presentation = new();
    protected override bool OnLoad() { _presentation = new(); return base.OnLoad(); }
    protected override bool OnUnload() { _presentation.Unload(); return base.OnUnload(); }
    protected new void AdjustmentValueChanged() =>
        _presentation.Value("value", () => GetAdjustmentValue(""), () => base.AdjustmentValueChanged());
    protected new void AdjustmentValueChanged(double value) => AdjustmentValueChanged();
    protected new void ActionImageChanged() =>
        _presentation.Notify("image", () => base.ActionImageChanged());
    protected BridgeAdjustment(string name, string description, string group, bool hasReset)
        : base(name, description, group, hasReset) { }

    protected override bool ProcessEncoderEvent(string actionParameter, DeviceEncoderEvent encoderEvent) =>
        _input.Process(GetType().Name + ":" + actionParameter, encoderEvent,
            normalized => { ApplyAdjustment(actionParameter, normalized.Clicks); return true; });
}




