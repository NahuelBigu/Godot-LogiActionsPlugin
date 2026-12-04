namespace Loupedeck.GodotMxBridge;

/// <summary>
/// Dial adjustment for engine time scale.
/// Steps through Godot's preset values: 1/16×, 1/8×, 1/4×, 1/2×, 3/4×, 1.0×, 1.25× ... 16.0×
/// </summary>
public class TimeScaleAdjustment : BridgeAdjustment
{
    private static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;

    public TimeScaleAdjustment()
        : base("Time Scale", "Adjust engine time scale with the dial", "Playback", hasReset: true)
    {
        this.DisableLoupedeckLocalization();
    }

    protected override bool OnLoad()
    {
        if (Bridge != null)
            Bridge.ContextChanged += OnBridgeContextChanged;
        return base.OnLoad();
    }

    /// <summary>The value is shown only briefly after the user turns / resets; otherwise the key shows just its name.</summary>
    private const int ValueVisibleMs = 2500;
    private long _showValueUntil;
    private System.Threading.Timer? _hideTimer;

    private void OnBridgeContextChanged()
    {
        if (ValueVisible) AdjustmentValueChanged();
    }

    private bool ValueVisible => Environment.TickCount64 < Interlocked.Read(ref _showValueUntil);

    private void ShowValueBriefly()
    {
        Interlocked.Exchange(ref _showValueUntil, Environment.TickCount64 + ValueVisibleMs);
        AdjustmentValueChanged();
        _hideTimer ??= new System.Threading.Timer(_ =>
        {
            if (ValueVisible) { _hideTimer?.Change(200, Timeout.Infinite); return; }
            AdjustmentValueChanged();
        });
        _hideTimer.Change(ValueVisibleMs + 50, Timeout.Infinite);
    }

    protected override bool OnUnload()
    {
        _hideTimer?.Dispose();
        _hideTimer = null;
        if (Bridge != null)
            Bridge.ContextChanged -= OnBridgeContextChanged;
        return base.OnUnload();
    }

    protected override void ApplyAdjustment(string actionParameter, int diff)
    {
        if (!Bridge.TryReadSnapshot(out var snap)) return;
        if (!snap.IsPlaying) return;
        Bridge.SendStepDelta(EventIds.TimeScale, TimeScalePresetHelper.StepsFromEncoderDiff(diff));
        ShowValueBriefly();
    }

    protected override void RunCommand(string actionParameter)
    {
        if (!Bridge.TryReadSnapshot(out var snap) || !snap.IsPlaying) return;
        Bridge.SendTrigger(EventIds.ResetTimeScale);
        ShowValueBriefly();
    }

    protected override BitmapImage GetAdjustmentImage(string actionParameter, PluginImageSize imageSize) =>
        SvgIcons.GetDialIcon("ts");

    protected override string GetAdjustmentValue(string actionParameter)
    {
        // Idle: no value text, so the key / dial shows only "Time Scale".
        if (!ValueVisible || !Bridge.TryReadSnapshot(out var snap) || !snap.IsPlaying) return null!;
        return TimeScalePresetHelper.FormatLabel(snap.RuntimeTimeScaleEffective);
    }
}


