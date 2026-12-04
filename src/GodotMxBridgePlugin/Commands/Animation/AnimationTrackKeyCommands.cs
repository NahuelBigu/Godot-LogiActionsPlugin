namespace Loupedeck.GodotMxBridge;

/// <summary>Animation command whose key image follows the live Godot snapshot.</summary>
public abstract class AnimationLiveCommand : BridgeCommand, IGodotContextSubscriber
{
    protected static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;
    private string? _lastPaintKey;

    protected AnimationLiveCommand(string displayName, string description)
        : base(displayName, description, "Animation")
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

    void IGodotContextSubscriber.OnGodotContextSnapshot(ContextSnapshot s)
    {
        var key = PaintKey(s);
        if (key == _lastPaintKey) return;
        _lastPaintKey = key;
        ActionImageChanged();
    }

    /// <summary>Repaint only when this string changes.</summary>
    protected abstract string PaintKey(ContextSnapshot s);

    protected void Send(string eventId)
    {
        if (!Bridge.TryReadSnapshot(out var snap) || !snap.HasAnimation) return;
        Bridge.SendTrigger(eventId);
        Bridge.RequestFreshSnapshot();
    }

    protected static ContextSnapshot Snap()
    {
        Bridge.TryReadSnapshot(out var snap);
        return snap;
    }
}

/// <summary>Track navigation key: shows the selected track (name, type, n/total) and moves up or down.</summary>
public abstract class AnimationTrackStepCommand : AnimationLiveCommand
{
    private readonly string _eventId;
    private readonly string _glyph;

    protected AnimationTrackStepCommand(string name, string description, string eventId, string glyph)
        : base(name, description)
    {
        _eventId = eventId;
        _glyph = glyph;
    }

    protected override string PaintKey(ContextSnapshot s) =>
        $"{s.HasAnimation}|{s.AnimationName}|{s.AnimationSelectedTrack}|{s.AnimationTrackCount}";

    protected override void RunCommand(string actionParameter) => Send(_eventId);

    protected override BitmapImage GetCommandImage(string actionParameter, PluginImageSize imageSize)
    {
        var s = Snap();
        if (!s.HasAnimation || s.AnimationTrackCount <= 0)
            return AnimationTrackLabel.Tile(imageSize, _glyph, "Track", "no tracks", dim: true);
        var (target, type) = AnimationTrackLabel.Parts(s, Math.Clamp(s.AnimationSelectedTrack, 0, s.AnimationTrackCount - 1));
        return AnimationTrackLabel.Tile(imageSize, _glyph, target,
            $"{type} {AnimationTrackLabel.Position(s)}".Trim());
    }

    protected override string GetCommandDisplayName(string actionParameter, PluginImageSize imageSize)
    {
        var s = Snap();
        return s.HasAnimation ? $"{_glyph} {AnimationTrackLabel.Short(s, s.AnimationSelectedTrack)}" : $"{_glyph} Track";
    }
}

public sealed class AnimationPrevTrackCommand : AnimationTrackStepCommand
{
    public AnimationPrevTrackCommand()
        : base("Anim - Previous Track", "Select the track above (Animation panel row)", EventIds.AnimTrackPrev, "▲") { }
}

public sealed class AnimationNextTrackCommand : AnimationTrackStepCommand
{
    public AnimationNextTrackCommand()
        : base("Anim - Next Track", "Select the track below (Animation panel row)", EventIds.AnimTrackNext, "▼") { }
}

/// <summary>Jump the cursor to the previous / next key of the selected track.</summary>
public abstract class AnimationKeyJumpCommand : AnimationLiveCommand
{
    private readonly string _eventId;
    private readonly string _icon;
    private readonly string _label;

    protected AnimationKeyJumpCommand(string name, string description, string eventId, string icon, string label)
        : base(name, description)
    {
        _eventId = eventId;
        _icon = icon;
        _label = label;
    }

    protected override string PaintKey(ContextSnapshot s) => $"{s.HasAnimation}|{s.AnimationSelectedTrackKeys > 0}";

    protected override void RunCommand(string actionParameter) => Send(_eventId);

    protected override BitmapImage GetCommandImage(string actionParameter, PluginImageSize imageSize)
    {
        var s = Snap();
        return SvgIcons.GetAnimIcon(_icon, dimmed: !s.HasAnimation || s.AnimationTrackCount <= 0);
    }

    protected override string GetCommandDisplayName(string actionParameter, PluginImageSize imageSize) => _label;
}

public sealed class AnimationPrevKeyCommand : AnimationKeyJumpCommand
{
    public AnimationPrevKeyCommand()
        : base("Anim - Previous Key", "Move the cursor to the previous key of the selected track",
            EventIds.AnimKeyPrev, "anim_key_prev", "◄ Key") { }
}

public sealed class AnimationNextKeyCommand : AnimationKeyJumpCommand
{
    public AnimationNextKeyCommand()
        : base("Anim - Next Key", "Move the cursor to the next key of the selected track",
            EventIds.AnimKeyNext, "anim_key_next", "Key ►") { }
}

/// <summary>Delete the selected track's key under the cursor (dimmed when there is none).</summary>
public sealed class AnimationDeleteKeyCommand : AnimationLiveCommand
{
    public AnimationDeleteKeyCommand()
        : base("Anim - Delete Key", "Delete the key of the selected track at the cursor") { }

    protected override string PaintKey(ContextSnapshot s) => $"{s.HasAnimation}|{s.AnimationKeyAtCursor}";

    protected override void RunCommand(string actionParameter)
    {
        if (Snap().AnimationKeyAtCursor) Send(EventIds.AnimDeleteKey);
    }

    protected override BitmapImage GetCommandImage(string actionParameter, PluginImageSize imageSize) =>
        SvgIcons.GetAnimIcon("anim_key_delete", dimmed: !Snap().AnimationKeyAtCursor);

    protected override string GetCommandDisplayName(string actionParameter, PluginImageSize imageSize) => "Delete Key";
}
