using System;
using System.Collections.Generic;
using System.Globalization;

namespace Loupedeck.GodotMxBridge;

/// <summary>
/// Live performance of the running game on the console LCD.
/// <list type="bullet">
/// <item>The folder key itself is a compact live tile: FPS (color-coded), CPU frame time, RAM and an FPS sparkline.</item>
/// <item>Pressing it opens one key per metric (FPS, CPU / physics ms, RAM, VRAM, draw calls, primitives, nodes, orphans…).</item>
/// </list>
/// Metrics come from the addon's <c>MXInputRuntime</c> autoload (Godot <c>Performance</c> monitors, ~2 updates/s)
/// over the debugger channel, so they work for embedded and separate-window runs.
/// </summary>
public sealed class PerformanceDynamicFolder : PluginDynamicFolder, IGodotContextSubscriber
{
    private static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;

    private const int HistoryLength = 30;

    private sealed record Metric(string Key, string Label, Func<double, string> Format, Func<double, BitmapColor> Color);

    private static readonly BitmapColor Good = new(46, 160, 67);
    private static readonly BitmapColor Warn = new(215, 150, 25);
    private static readonly BitmapColor Bad = new(205, 55, 55);
    private static readonly BitmapColor Neutral = new(40, 70, 110);
    private static readonly BitmapColor Idle = new(35, 35, 35);
    private static readonly BitmapColor Dim = new(140, 140, 140);

    private static readonly Metric[] Metrics =
    [
        new("fps",            "FPS",          v => v.ToString("0", CultureInfo.InvariantCulture), FpsColor),
        new("process_ms",     "CPU frame",    Ms,  v => MsColor(v)),
        new("physics_ms",     "Physics",      Ms,  v => MsColor(v)),
        new("mem_static_mb",  "RAM",          Mb,  _ => Neutral),
        new("mem_video_mb",   "VRAM",         Mb,  _ => Neutral),
        new("draw_calls",     "Draw calls",   Count, v => v >= 5000 ? Bad : v >= 2000 ? Warn : Neutral),
        new("primitives",     "Primitives",   Count, _ => Neutral),
        new("render_objects", "Drawn objs",   Count, _ => Neutral),
        new("nodes",          "Nodes",        Count, _ => Neutral),
        new("orphans",        "Orphan nodes", Count, v => v > 0 ? Warn : Neutral),
        new("objects",        "Objects",      Count, _ => Neutral),
        new("phys2d_active",  "Physics 2D",   Count, _ => Neutral),
        new("phys3d_active",  "Physics 3D",   Count, _ => Neutral),
    ];

    private readonly object _gate = new();
    private readonly Queue<double> _fpsHistory = new();
    private bool _wasLive;
    private string _lastSig = "";

    public PerformanceDynamicFolder()
    {
        DisplayName = "Game - Performance (live)";
        GroupName   = "Playback";
    }

    public override bool Load()
    {
        GodotContextBroadcastService.Subscribe(this);
        return base.Load();
    }

    public override bool Unload()
    {
        GodotContextBroadcastService.Unsubscribe(this);
        return base.Unload();
    }

    void IGodotContextSubscriber.OnGodotContextSnapshot(ContextSnapshot snap)
    {
        var live = snap.IsPlaying && snap.HasPerf;
        var sig = live ? string.Join("|", snap.Perf) : "";
        if (live == _wasLive && sig == _lastSig) return;

        lock (_gate)
        {
            if (!live) _fpsHistory.Clear();
            else if (sig != _lastSig)
            {
                _fpsHistory.Enqueue(snap.PerfValue("fps"));
                while (_fpsHistory.Count > HistoryLength) _fpsHistory.Dequeue();
            }
        }
        _wasLive = live;
        _lastSig = sig;

        RepaintFolderKey();
        foreach (var m in Metrics)
            CommandImageChanged(m.Key);
    }

    /// <summary>The SDK has no "folder image changed" helper; the folder key is the action <see cref="PluginDynamicFolder.CommandName"/>.</summary>
    private void RepaintFolderKey()
    {
        try { Plugin.OnActionImageChanged(CommandName, null, true); }
        catch (Exception ex) { PluginLog.Warning($"Perf folder repaint failed: {ex.Message}"); }
    }

    // ── Layout ──────────────────────────────────────────────────────────────

    public override IEnumerable<string> GetButtonPressActionNames(DeviceType _)
    {
        yield return NavigateUpActionName;
        foreach (var m in Metrics)
            yield return CreateCommandName(m.Key);
    }

    public override void RunCommand(string actionParameter)
    {
        // Metric keys are read-only; a press just forces a repaint.
        CommandImageChanged(actionParameter);
    }

    // ── Folder key (compact live tile) ──────────────────────────────────────

    public override string GetButtonDisplayName(PluginImageSize _)
    {
        if (!TryLive(out var snap)) return "Performance";
        return $"{snap.PerfValue("fps"):0} FPS";
    }

    public override BitmapImage GetButtonImage(PluginImageSize imageSize)
    {
        if (!TryLive(out var snap))
            return SvgIcons.GetPerfMonitorIcon(imageSize);

        var fps = snap.PerfValue("fps");
        using var b = new BitmapBuilder(imageSize);
        int w = b.Width, h = b.Height;
        b.Clear(BitmapColor.Black);

        // FPS sparkline along the bottom third (each bar colored by its own FPS).
        double[] hist;
        lock (_gate) hist = _fpsHistory.ToArray();
        var graphTop = h * 64 / 100;
        var graphH = h - graphTop - 2;
        if (hist.Length > 0 && graphH > 4)
        {
            var scale = Math.Max(60.0, Max(hist));
            var barW = Math.Max(1, (w - 4) / HistoryLength);
            var x0 = w - 2 - hist.Length * barW;
            for (var i = 0; i < hist.Length; i++)
            {
                var bh = Math.Max(1, (int)Math.Round(graphH * Math.Min(1.0, hist[i] / scale)));
                b.FillRectangle(x0 + i * barW, graphTop + graphH - bh, Math.Max(1, barW - 1), bh, FpsColor(hist[i]));
            }
        }

        b.DrawText(fps.ToString("0", CultureInfo.InvariantCulture), 0, h * 2 / 100, w, h * 34 / 100,
            FpsColor(fps), Math.Max(12, h * 30 / 100));
        var sub = $"{snap.PerfValue("process_ms"):0.0}ms {Mb(snap.PerfValue("mem_static_mb"))}";
        b.DrawText(sub, 0, h * 36 / 100, w, h * 26 / 100, BitmapColor.White, Math.Max(8, h * 13 / 100));
        return b.ToImage();
    }

    // ── Metric keys ─────────────────────────────────────────────────────────

    public override string? GetCommandDisplayName(string actionParameter, PluginImageSize _)
    {
        if (actionParameter == NavigateUpActionName) return "Back";
        var m = Find(actionParameter);
        if (m == null) return actionParameter;
        return TryLive(out var snap) ? $"{m.Label}: {m.Format(snap.PerfValue(m.Key))}" : m.Label;
    }

    public override BitmapImage? GetCommandImage(string actionParameter, PluginImageSize imageSize)
    {
        var m = Find(actionParameter);
        if (m == null) return null;

        using var b = new BitmapBuilder(imageSize);
        int w = b.Width, h = b.Height;
        var live = TryLive(out var snap);
        var value = live ? snap.PerfValue(m.Key) : 0.0;
        b.Clear(live ? m.Color(value) : Idle);

        if (m.Key == "fps" && live)
        {
            double[] hist;
            lock (_gate) hist = _fpsHistory.ToArray();
            var graphTop = h * 68 / 100;
            var graphH = h - graphTop - 3;
            if (hist.Length > 0)
            {
                var scale = Math.Max(60.0, Max(hist));
                var barW = Math.Max(1, (w - 6) / HistoryLength);
                var x0 = w - 3 - hist.Length * barW;
                for (var i = 0; i < hist.Length; i++)
                {
                    var bh = Math.Max(1, (int)Math.Round(graphH * Math.Min(1.0, hist[i] / scale)));
                    b.FillRectangle(x0 + i * barW, graphTop + graphH - bh, Math.Max(1, barW - 1), bh,
                        new BitmapColor(255, 255, 255, 170));
                }
            }
        }

        var fg = live ? BitmapColor.White : Dim;
        b.DrawText(m.Label, 0, h * 6 / 100, w, h * 22 / 100, fg, Math.Max(8, h * 13 / 100));
        b.DrawText(live ? m.Format(value) : "—", 0, h * 28 / 100, w, h * 38 / 100, fg,
            Math.Max(10, h * 22 / 100));
        return b.ToImage();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private static bool TryLive(out ContextSnapshot snap) =>
        Bridge.TryReadSnapshot(out snap) && snap.IsPlaying && snap.HasPerf;

    private static Metric? Find(string key)
    {
        foreach (var m in Metrics)
            if (m.Key == key) return m;
        return null;
    }

    private static double Max(double[] values)
    {
        var mx = 0.0;
        foreach (var v in values) mx = Math.Max(mx, v);
        return mx;
    }

    private static BitmapColor FpsColor(double fps) => fps >= 55 ? Good : fps >= 30 ? Warn : Bad;

    /// <summary>Budget at 60 FPS ≈ 16.7 ms.</summary>
    private static BitmapColor MsColor(double ms) => ms <= 12 ? Good : ms <= 16.7 ? Warn : Bad;

    private static string Ms(double v) => v.ToString(v < 10 ? "0.00" : "0.0", CultureInfo.InvariantCulture) + " ms";

    private static string Mb(double v) =>
        v >= 1024 ? (v / 1024).ToString("0.0", CultureInfo.InvariantCulture) + "G"
                  : v.ToString("0", CultureInfo.InvariantCulture) + "M";

    private static string Count(double v) =>
        v >= 1_000_000 ? (v / 1_000_000).ToString("0.0", CultureInfo.InvariantCulture) + "M"
      : v >= 10_000    ? (v / 1_000).ToString("0", CultureInfo.InvariantCulture) + "k"
      : v >= 1_000     ? (v / 1_000).ToString("0.0", CultureInfo.InvariantCulture) + "k"
      : v.ToString("0", CultureInfo.InvariantCulture);
}
