namespace Loupedeck.GodotMxBridge;

/// <summary>
/// Dial to change <see cref="ContextSnapshot.ParticlesAmount"/> (±1 per detent; larger jumps when spinning fast).
/// Subscribes to <see cref="GodotContextBroadcastService"/> for live readouts.
/// </summary>
public class ParticlesAmountAdjustment : BridgeAdjustment, IGodotContextSubscriber
{
    private static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;
    private Boolean? _lastHas;
    private Int32? _lastAmount;

    public ParticlesAmountAdjustment()
        : base("Particles Amount", "Dial to increase or decrease particle amount", "Particles", hasReset: false)
    {
        this.DisableLoupedeckLocalization();
    }

    protected override bool OnLoad()
    {
        GodotContextBroadcastService.Subscribe(this);
        return base.OnLoad();
    }

    protected override bool OnUnload()
    {
        GodotContextBroadcastService.Unsubscribe(this);
        return base.OnUnload();
    }

    void IGodotContextSubscriber.OnGodotContextSnapshot(ContextSnapshot snapshot)
    {
        var has = snapshot.HasParticles;
        var amt = snapshot.ParticlesAmount;
        if (_lastHas == has && _lastAmount == amt) return;
        _lastHas    = has;
        _lastAmount = amt;

        AdjustmentValueChanged();
    }

    protected override void ApplyAdjustment(string actionParameter, int diff)
    {
        ParticleAdjustment.Apply(EventIds.PtAmount, diff, Bridge);
    }

    protected override string GetAdjustmentValue(string actionParameter)
    {
        if (!Bridge.TryReadSnapshot(out var snap) || !snap.HasParticles) return "—";
        return $"{snap.ParticlesAmount}";
    }

    protected override BitmapImage GetAdjustmentImage(string actionParameter, PluginImageSize imageSize) =>
        SvgIcons.GetDialIcon("amount_dial");
}


