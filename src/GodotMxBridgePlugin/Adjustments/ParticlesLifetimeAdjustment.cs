namespace Loupedeck.GodotMxBridge;

/// <summary>
/// Subscribes to <see cref="GodotContextBroadcastService"/> so the dial readout tracks
/// <see cref="ContextSnapshot.ParticlesLifetime"/> after each context poll (same path as transform dials).
/// </summary>
public class ParticlesLifetimeAdjustment : BridgeAdjustment, IGodotContextSubscriber
{
    private static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;
    private Boolean? _lastHas;
    private Double? _lastLifetime;

    public ParticlesLifetimeAdjustment()
        : base("Particles Lifetime", "Dial: lifetime (0.01s steps; same encoder behavior as speed dial)", "Particles", hasReset: false)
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
        var lt  = has ? Math.Round(snapshot.ParticlesLifetime, 4) : (Double?)null;
        if (_lastHas == has && _lastLifetime == lt) return;
        _lastHas      = has;
        _lastLifetime = lt;

        AdjustmentValueChanged();
    }

    protected override void ApplyAdjustment(string actionParameter, int diff)
    {
        ParticleAdjustment.Apply(EventIds.PtLifetime, diff, Bridge);
    }

    protected override string GetAdjustmentValue(string actionParameter)
    {
        if (!Bridge.TryReadSnapshot(out var snap) || !snap.HasParticles) return "—";
        return $"{snap.ParticlesLifetime:F2}s";
    }

    protected override BitmapImage GetAdjustmentImage(string actionParameter, PluginImageSize imageSize) =>
        SvgIcons.GetDialIcon("lifetime_dial");
}


