namespace Loupedeck.GodotMxBridge;

/// <summary>Readable labels for AnimationPlayer tracks and the text tiles that show them.</summary>
internal static class AnimationTrackLabel
{
    /// <summary>
    /// Compact track label: bone / blend shape + type ("hand_DEF.L · Rot"), or node:property
    /// ("Sprite2D:position") for value and bezier tracks.
    /// </summary>
    public static string Short(ContextSnapshot s, int index)
    {
        var (target, type) = Parts(s, index);
        return type is "" or "Value" or "Bezier" ? target : $"{target} · {type}";
    }

    /// <summary>Target (bone, blend shape or node:property) and short type of a track.</summary>
    public static (string Target, string Type) Parts(ContextSnapshot s, int index)
    {
        if (!s.HasAnimation || index < 0 || index >= s.AnimationTrackCount) return ("—", "");
        var path = index < s.AnimationTrackNames.Length ? s.AnimationTrackNames[index] ?? "" : "";
        var type = index < s.AnimationTrackTypes.Length ? s.AnimationTrackTypes[index] ?? "" : "";
        string target;
        var colon = path.IndexOf(':');
        if (colon >= 0)
        {
            var node = LastSegment(path[..colon]);
            var sub = path[(colon + 1)..];
            target = type is "Pos" or "Rot" or "Scale" or "Blend" ? sub : $"{node}:{sub}";
        }
        else
        {
            target = LastSegment(path);
        }
        if (target.Length == 0) target = $"#{index + 1}";
        return (target, type);
    }

    /// <summary>"6/103" for the selected track.</summary>
    public static string Position(ContextSnapshot s) =>
        s.HasAnimation && s.AnimationTrackCount > 0
            ? $"{Math.Clamp(s.AnimationSelectedTrack, 0, s.AnimationTrackCount - 1) + 1}/{s.AnimationTrackCount}"
            : "—";

    private static string LastSegment(string nodePath)
    {
        var slash = nodePath.LastIndexOf('/');
        return slash >= 0 ? nodePath[(slash + 1)..] : nodePath;
    }

    /// <summary>Text-only key tile: large glyph on top, then up to two small lines.</summary>
    public static BitmapImage Tile(PluginImageSize size, string glyph, string line1, string line2, bool dim = false)
    {
        using var b = new BitmapBuilder(size);
        b.Clear(BitmapColor.Black);
        var w = b.Width;
        var h = b.Height;
        var fg = dim ? new BitmapColor(110, 110, 110) : BitmapColor.White;
        var sub = dim ? new BitmapColor(90, 90, 90) : new BitmapColor(170, 200, 255);
        b.DrawText(glyph, 0, 0, w, h * 38 / 100, fg, h * 24 / 100);
        b.DrawText(Fit(line1, 13), 0, h * 38 / 100, w, h * 28 / 100, fg, h * 14 / 100);
        if (!string.IsNullOrEmpty(line2))
            b.DrawText(Fit(line2, 15), 0, h * 66 / 100, w, h * 28 / 100, sub, h * 12 / 100);
        return b.ToImage();
    }

    private static string Fit(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
