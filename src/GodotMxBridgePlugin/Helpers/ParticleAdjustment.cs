namespace Loupedeck.GodotMxBridge;

internal static class ParticleAdjustment
{
    internal static void Apply(string id, int diff, IBridgeTransport bridge)
    {
        if (diff == 0 || !bridge.TryReadSnapshot(out var snapshot) || !snapshot.HasParticles) return;
        if (id == EventIds.PtAmountRatio && !snapshot.ParticlesSupportsAmountRatio) return;
        var wheel = AdjustmentInput.IsWheel;
        var delta = id switch
        {
            EventIds.PtAmount => wheel ? diff : ParticleAmountDialHelper.DeltaFromEncoderDiff(diff),
            EventIds.PtLifetime => wheel ? diff * ParticleLifetimeDialHelper.Step :
                ParticleLifetimeDialHelper.ApplyEncoderDiff(1, diff) - 1,
            EventIds.PtSpeedScale => wheel ? diff * ParticleSpeedScaleDialHelper.Step :
                ParticleSpeedScaleDialHelper.ApplyEncoderDiff(1, diff) - 1,
            _ => wheel ? diff * ParticleAmountRatioHelper.Step :
                ParticleAmountRatioHelper.ApplyEncoderDiff(0.5, diff) - 0.5,
        };
        bridge.SendRelativeFloat(id, delta);
    }

    internal static string? EventForAction(string key) => key switch
    {
        ActionKeys.DialAmount => EventIds.PtAmount,
        ActionKeys.DialLifetime => EventIds.PtLifetime,
        ActionKeys.DialAmountRatio => EventIds.PtAmountRatio,
        ActionKeys.DialSpeedScale => EventIds.PtSpeedScale,
        ActionKeys.DialExplosiveness => EventIds.PtExplosiveness,
        ActionKeys.DialRandomness => EventIds.PtRandomness,
        _ => null,
    };
}
