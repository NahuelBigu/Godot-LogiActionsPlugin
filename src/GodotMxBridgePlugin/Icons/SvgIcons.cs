using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Loupedeck.GodotMxBridge;

/// <summary>Embedded SVG assets; immutable bytes are cached for repeated catalog and screen requests.</summary>
internal static class SvgIcons
{
    private static readonly Assembly Asm = typeof(SvgIcons).Assembly;
    private const string Prefix = "Loupedeck.GodotMxBridge.Icons.svg.";
    // ═════════════════════════════════════════════════════════════════════════
    //  PUBLIC API
    // ═════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Returns the appropriate icon for a command button based on action
    /// parameter and current context state. Icons toggle reactively.
    /// </summary>
    public static BitmapImage GetReactiveIcon(string actionParameter, ContextSnapshot snap) =>
        actionParameter switch
        {
            // ── Runtime ──────────────────────────────────────────────
            ActionKeys.RtPause      => snap.RuntimePaused ? Load("play") : Load("pause"),
            ActionKeys.RtStop       => Load("stop"),
            ActionKeys.RtRestart    => Load("restart"),
            ActionKeys.RtResetTs   => Load("reset_ts"),
            ActionKeys.RtFocusGame   => Load("game_tab"),
            ActionKeys.RtFocus2D     => Load("editor_tab_2d"),
            ActionKeys.RtFocus3D     => Load("editor_tab_3d"),
            ActionKeys.RtFocusScript => Load("editor_tab_script"),

            // ── Particles ────────────────────────────────────────────
            ActionKeys.PtEmitting   => snap.ParticlesEmitting ? Load("particles_on") : Load("particles_off"),
            ActionKeys.PtOneShot   => snap.ParticlesOneShot  ? Load("oneshot_on")   : Load("oneshot_off"),
            ActionKeys.PtRestart    => Load("restart"),
            ActionKeys.PtSpeedScale   => snap.HasParticles ? Load("particles_speed_scale") : Load("godot"),
            ActionKeys.PtExplosiveness => snap.HasParticles ? Load("particles_explosiveness") : Load("godot"),
            ActionKeys.PtRandomness    => snap.HasParticles ? Load("particles_randomness") : Load("godot"),

            // ── Transform (visibility) ───────────────────────────────
            ActionKeys.TfVis       => snap.HasTransformNode && snap.Visible ? Load("eye_open") : Load("eye_closed"),

            // ── Script ───────────────────────────────────────────────
            ActionKeys.ScNew   => Load("file_new"),
            ActionKeys.ScSave  => Load("save"),
            ActionKeys.ScRun   => Load("play"),
            ActionKeys.ScCut   => Load("cut"),
            ActionKeys.ScCopy  => Load("copy"),
            ActionKeys.ScPaste => Load("paste"),
            ActionKeys.ScFind  => Load("find"),
            ActionKeys.ScHelp  => Load("help"),

            // ── Idle ─────────────────────────────────────────────────
            ActionKeys.IdlePlayCur   => Load("play_scene"),
            ActionKeys.IdlePlayMain  => Load("play_main"),
            ActionKeys.IdleFocusGame   => Load("game_tab"),
            ActionKeys.IdleFocus2D     => Load("editor_tab_2d"),
            ActionKeys.IdleFocus3D     => Load("editor_tab_3d"),
            ActionKeys.IdleFocusScript => Load("editor_tab_script"),

            ActionKeys.FocusGame   => Load("game_tab"),
            ActionKeys.Focus2D     => Load("editor_tab_2d"),
            ActionKeys.Focus3D     => Load("editor_tab_3d"),
            ActionKeys.FocusScript => Load("editor_tab_script"),

            _ => Load("godot"),
        };

    /// <summary>Layer or mask slot: on vs off (collision_layer / collision_mask bits).</summary>
    public static BitmapImage GetCollisionBitIcon(bool bitEnabled) =>
        bitEnabled ? Load("collision_bit_on") : Load("collision_bit_off");

    /// <summary>Generic Godot logo tile for editor-shortcut commands without a dedicated asset.</summary>
    public static BitmapImage GetGodotBrandingIcon(PluginImageSize _) => Load("godot");

    /// <summary>Inspector Property dial — same asset as <c>InspectorPropAdjustment.svg</c> in <c>actionicons</c>.</summary>
    public static BitmapImage GetInspectorPropIcon(PluginImageSize _) => Load("inspector_prop");

    /// <summary>3D spatial views folder + ortho/persp commands (see <see cref="SpatialViewsDynamicFolder"/>).</summary>
    public static BitmapImage GetSpatialViewsFolderIcon(PluginImageSize _) => Load("spatial_views_3d");

    /// <summary>Scene dock toolbar: <paramref name="actionParameter"/> is <c>add_child</c>, <c>instantiate_scene</c>, or <c>attach_script</c>.</summary>
    public static BitmapImage GetSceneTreeToolbarIcon(string actionParameter, PluginImageSize _) =>
        actionParameter switch
        {
            ActionKeys.SceneAddChild         => Load("scene_tree_add_child"),
            ActionKeys.SceneInstantiate      => Load("scene_tree_instantiate"),
            ActionKeys.SceneAttachScript     => Load("scene_tree_attach_script"),
            _                                => Load("godot"),
        };

    /// <summary>Parent tile for <see cref="SceneTreeToolbarDynamicFolder"/>.</summary>
    public static BitmapImage GetSceneTreeFolderIcon(PluginImageSize _) => Load("scene_tree_folder");

    /// <summary>Parent tile for <see cref="AnimationTracksDynamicFolder"/> (uses embedded <c>anim_track_scroll.svg</c>).</summary>
    public static BitmapImage GetAnimationTracksFolderIcon(PluginImageSize _) => Load("anim_track_scroll");

    /// <summary>Parent tile for <see cref="AnimationClipsDynamicFolder"/> (uses embedded <c>anim_clip_scroll.svg</c>).</summary>
    public static BitmapImage GetAnimationClipsFolderIcon(PluginImageSize _) => Load("anim_clip_scroll");

    /// <summary>Parent tile for <see cref="InputMapDynamicFolder"/> (embedded <c>input_gamepad.svg</c>).</summary>
    public static BitmapImage GetInputGamepadIcon(PluginImageSize _) => Load("input_gamepad");

    /// <summary>Idle tile for <see cref="PerformanceDynamicFolder"/> when no game is running (embedded <c>perf_monitor.svg</c>).</summary>
    public static BitmapImage GetPerfMonitorIcon(PluginImageSize _) => Load("perf_monitor");

    /// <summary>
    /// Invisible tile surface for label-only dynamic-folder commands. Logi Plugin Service must not receive
    /// <c>null</c> from <see cref="Loupedeck.PluginDynamicFolder.GetCommandImage"/> — that can crash native UI and disable the plugin.
    /// </summary>
    public static BitmapImage GetTransparentCommandTile(PluginImageSize _) => Load("transparent_tile");

    /// <summary>Smart snap + 3D use snap (magnet + blocks motif), on/off from Godot toolbar.</summary>
    public static BitmapImage GetEditorSnapSmartIcon(bool active) =>
        active ? Load("snap_smart") : Load("snap_smart_off");

    /// <summary>Grid snap (grid + magnet motif), on/off from Godot toolbar.</summary>
    public static BitmapImage GetEditorSnapGridIcon(bool active) =>
        active ? Load("snap_grid") : Load("snap_grid_off");

    /// <summary>
    /// Reset icon for the transform active-dial reset button (Node2D / Node3D).
    /// </summary>
    public static BitmapImage GetTransformResetIcon(bool active) =>
        active ? Load("reset_n3d") : Load("reset_n3d_off");

    /// <summary>
    /// Returns the icon for an encoder dial action.
    /// </summary>
    public static BitmapImage GetDialIcon(string actionParameter) =>
        actionParameter switch
        {
            ActionKeys.DialTimeScale                => Load("ts"),
            ActionKeys.DialAmount       => Load("particles_amount"),
            ActionKeys.DialLifetime     => Load("particles_lifetime"),
            ActionKeys.DialAmountRatio => Load("particles_amount_ratio"),
            ActionKeys.DialSpeedScale    => Load("particles_speed_scale"),
            ActionKeys.DialExplosiveness => Load("particles_explosiveness"),
            ActionKeys.DialRandomness   => Load("particles_randomness"),
            ActionKeys.TmScroll       => Load("tm_scroll"),
            ActionKeys.TmRandomScatter => Load("tm_random_tile"),
            ActionKeys.TfPosX                => Load("pos_x"),
            ActionKeys.TfPosY                => Load("pos_y"),
            ActionKeys.TfPosZ                => Load("pos_z"),
            ActionKeys.TfRotX                => Load("rot_x"),
            ActionKeys.TfRotY                => Load("rot_y"),
            ActionKeys.TfRotZ                => Load("rot_z"),
            ActionKeys.TfFocusOrbit       => Load("focus_orbit"),
            ActionKeys.TfScale             => Load("scale"),
            _ => Load("godot"),
        };

    /// <summary>Returns an animation icon by its short SVG name (e.g. "anim_play", "anim_pause", "anim_loop_on").</summary>
    public static BitmapImage GetAnimIcon(string name) => Load(name);
    public static BitmapImage GetAnimIcon(string name, bool dimmed) => dimmed ? LoadDimmed(name) : Load(name);

    /// <summary>Loop tile: Godot <c>Animation.LoopMode</c> 0 / 1 / 2.</summary>
    public static BitmapImage GetAnimationLoopIcon(int loopMode) =>
        loopMode switch
        {
            1 => Load("anim_loop_on"),
            2 => Load("anim_loop_pingpong"),
            _ => Load("anim_loop_off"),
        };

    /// <summary>TileMap tools (no live Godot state — use <see cref="GetTileMapCommandImage(string,ContextSnapshot,PluginImageSize)"/>).</summary>
    public static BitmapImage GetTileMapCommandImage(String actionParameter, PluginImageSize sz) =>
        GetTileMapCommandImage(actionParameter, new ContextSnapshot(), sz);

    /// <summary>TileMap command icon from snapshot (folder + standalone commands).</summary>
    public static BitmapImage GetTileMapCommandImage(String actionParameter, ContextSnapshot snap, PluginImageSize sz)
    {
        // Tool not present in the active TileMap tab (e.g. Select/Random/Rotate in Terrains): dimmed icon.
        if (!IsTileMapToolAvailable(actionParameter, snap))
            return LoadDimmed(TileMapToolResourceBaseName(actionParameter));
        return GetTileMapToolSurfaceIcon(actionParameter, IsTileMapToolLit(actionParameter, snap), sz);
    }

    /// <summary>
    /// False only when the addon explicitly reports <c>avail_&lt;tool&gt;=false</c> for the active TileMap tab
    /// (Tiles / Patterns / Terrains differ). Older addon versions send no such key, so everything stays available.
    /// </summary>
    public static Boolean IsTileMapToolAvailable(String toolKey, ContextSnapshot snap)
    {
        if (!snap.HasTileMap)
            return true;
        return !snap.TileMapToolbar.TryGetValue("avail_" + toolKey, out var avail) || avail;
    }

    /// <summary>
    /// Tool keys that ship embedded <c>tm_*</c> + <c>tm_*_on</c> pairs (toolbar mirror). Others use a single static tile.
    /// </summary>
    public static Boolean TileMapToolSupportsLitPair(String toolKey) =>
        TileMapToolbarKeysWithLitIcons.Contains(toolKey);

    /// <summary>
    /// Whether Godot reports this tool as active (toggle pressed and/or exclusive <see cref="ContextSnapshot.TileMapActiveTool"/>).
    /// </summary>
    public static Boolean IsTileMapToolLit(String toolKey, ContextSnapshot snap)
    {
        if (!snap.HasTileMap || !TileMapToolbarKeysWithLitIcons.Contains(toolKey))
            return false;
        if (snap.TileMapToolbar.TryGetValue(toolKey, out var tb) && tb)
            return true;
        var active = (snap.TileMapActiveTool ?? "").Trim();
        if (active.Length > 0
            && active.Equals(toolKey, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    /// <summary>
    /// Picks <c>tm_*</c> vs <c>tm_*_on</c> when <paramref name="lit"/> and the tool has an on pair; otherwise base asset.
    /// </summary>
    public static BitmapImage GetTileMapToolSurfaceIcon(String toolKey, Boolean lit, PluginImageSize _)
    {
        var baseName = TileMapToolResourceBaseName(toolKey);
        if (baseName == "godot")
            return Load("godot");
        if (lit && TileMapToolbarKeysWithLitIcons.Contains(toolKey))
            return Load($"{baseName}_on");
        return Load(baseName);
    }

    private static String TileMapToolResourceBaseName(String toolKey) =>
        toolKey switch
        {
            ActionKeys.TmSelect       => "tm_select",
            ActionKeys.TmPaint        => "tm_paint",
            ActionKeys.TmLine         => "tm_line",
            ActionKeys.TmRect         => "tm_rect",
            ActionKeys.TmBucket       => "tm_bucket",
            ActionKeys.TmPicker       => "tm_picker",
            ActionKeys.TmEraser       => "tm_eraser",
            ActionKeys.TmRandomTile  => "tm_random_tile",
            ActionKeys.TmRotateLeft  => "tm_rotate_left",
            ActionKeys.TmRotateRight => "tm_rotate_right",
            ActionKeys.TmFlipH       => "tm_flip_h",
            ActionKeys.TmFlipV       => "tm_flip_v",
            ActionKeys.TmPrevLayer   => "tm_prev_layer",
            ActionKeys.TmNextLayer   => "tm_next_layer",
            _                        => "godot",
        };

    /// <summary>Keys that mirror Godot TileMap toolbar toggles (shortcut + random tile).</summary>
    private static readonly HashSet<string> TileMapToolbarKeysWithLitIcons = new(StringComparer.Ordinal)
    {
        ActionKeys.TmSelect, ActionKeys.TmPaint, ActionKeys.TmLine, ActionKeys.TmRect, ActionKeys.TmBucket, ActionKeys.TmPicker, ActionKeys.TmEraser, ActionKeys.TmRandomTile,
    };

    // ═════════════════════════════════════════════════════════════════════════
    //  INTERNAL
    // ═════════════════════════════════════════════════════════════════════════

    // Cache immutable SVG bytes, not SDK-owned BitmapImage instances.
    // Runtime rendering never reads loose package files; assets update with the plugin build.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<byte[]>> IconBytes = new();

    /// <summary>Same embedded SVG with reduced opacity (used for tools unavailable in the current editor tab).</summary>
    private static BitmapImage LoadDimmed(string name) =>
        BitmapImage.FromArray(IconBytes.GetOrAdd(name + "#dim", _ => new Lazy<byte[]>(() =>
        {
            using var stream = Asm.GetManifestResourceStream($"{Prefix}{name}.svg")
                ?? Asm.GetManifestResourceStream($"{Prefix}godot.svg")
                ?? throw new InvalidOperationException("Missing embedded Godot icon.");
            using var reader = new StreamReader(stream);
            var svg = reader.ReadToEnd();
            var i = svg.IndexOf("<svg", StringComparison.Ordinal);
            if (i >= 0)
                svg = svg.Insert(i + 4, " opacity=\"0.3\"");
            return System.Text.Encoding.UTF8.GetBytes(svg);
        })).Value);

    private static BitmapImage Load(string name) =>
        BitmapImage.FromArray(IconBytes.GetOrAdd(name, key => new Lazy<byte[]>(() =>
        {
            using var stream = Asm.GetManifestResourceStream($"{Prefix}{key}.svg")
                ?? Asm.GetManifestResourceStream($"{Prefix}godot.svg")
                ?? throw new InvalidOperationException("Missing embedded Godot icon.");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        })).Value);
}
