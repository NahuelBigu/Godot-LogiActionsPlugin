using System;
using System.Collections.Generic;
using System.Globalization;

namespace Loupedeck.GodotMxBridge;

/// <summary>
/// InputMap "gamepad": one console button that opens every InputMap action of the Godot project.
/// Pressing an action fires it in the running game (via the addon's debugger channel + MXInputRuntime autoload).
/// <list type="bullet">
/// <item>Tap mode (default): press + automatic release (~0.12 s) — jumps, interacts, menus.</item>
/// <item>Hold mode: each press latches / unlatches the action — keep "move_right" held while you watch.</item>
/// </list>
/// </summary>
public sealed class InputMapDynamicFolder : PluginDynamicFolder, IGodotContextSubscriber
{
    private static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;

    private const int MaxActions = 128;
    private const string HoldKey = "hold";
    private const string ReleaseKey = "release";

    private readonly HashSet<string> _held = new(StringComparer.Ordinal);
    private bool _holdMode;
    private bool _wasPlaying;
    private string[]? _lastTouchActions;
    private int _lastSig = int.MinValue;

    public InputMapDynamicFolder()
    {
        DisplayName = "Game - Input actions (gamepad)";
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
        // Game stopped: the game process is gone, so forget latched actions.
        if (_wasPlaying && !snap.IsPlaying)
            _held.Clear();
        _wasPlaying = snap.IsPlaying;

        var hc = new HashCode();
        hc.Add(snap.IsPlaying);
        hc.Add(snap.InputRuntimeReady);
        foreach (var a in snap.InputActions) hc.Add(a);
        var sig = hc.ToHashCode();
        if (sig == _lastSig) return;
        _lastSig = sig;
        RefreshLayout();
    }

    private void RefreshLayout()
    {
        var touch = new List<string>(GetButtonPressActionNames(default(DeviceType)));
        if (!DynamicFolderLayoutCache.AreEqual(_lastTouchActions, touch.ToArray()))
        {
            _lastTouchActions = touch.ToArray();
            ButtonActionNamesChanged();
        }
        RepaintAll();
    }

    private void RepaintAll()
    {
        CommandImageChanged(HoldKey);
        CommandImageChanged(ReleaseKey);
        if (!Bridge.TryReadSnapshot(out var snap)) return;
        var n = Math.Min(snap.InputActions.Length, MaxActions);
        for (var i = 0; i < n; i++)
            CommandImageChanged(ActionKey(i));
    }

    // ── Layout ──────────────────────────────────────────────────────────────

    public override IEnumerable<string> GetButtonPressActionNames(DeviceType _)
    {
        yield return NavigateUpActionName;
        yield return CreateCommandName(HoldKey);
        yield return CreateCommandName(ReleaseKey);
        if (!Bridge.TryReadSnapshot(out var snap)) yield break;
        var n = Math.Min(snap.InputActions.Length, MaxActions);
        for (var i = 0; i < n; i++)
            yield return CreateCommandName(ActionKey(i));
    }

    // ── Commands ────────────────────────────────────────────────────────────

    public override void RunCommand(string actionParameter)
    {
        if (actionParameter == HoldKey)
        {
            _holdMode = !_holdMode;
            if (!_holdMode) ReleaseAll();
            RepaintAll();
            return;
        }
        if (actionParameter == ReleaseKey)
        {
            ReleaseAll();
            RepaintAll();
            return;
        }
        if (!TryGetAction(actionParameter, out var action)) return;

        if (_holdMode)
        {
            if (_held.Remove(action))
                Bridge.SendInputAction(action, "release");
            else
            {
                _held.Add(action);
                Bridge.SendInputAction(action, "press");
            }
        }
        else
            Bridge.SendInputAction(action, "tap");
        CommandImageChanged(actionParameter);
    }

    private void ReleaseAll()
    {
        _held.Clear();
        Bridge.SendTrigger(EventIds.InputReleaseAll);
    }

    // ── Display ─────────────────────────────────────────────────────────────

    public override BitmapImage GetButtonImage(PluginImageSize imageSize) =>
        SvgIcons.GetInputGamepadIcon(imageSize);

    public override string GetButtonDisplayName(PluginImageSize _)
    {
        if (!Bridge.TryReadSnapshot(out var snap)) return "Input gamepad";
        return snap.InputActions.Length == 0
            ? "Input gamepad (no actions)"
            : $"Input gamepad - {snap.InputActions.Length}";
    }

    public override string? GetCommandDisplayName(string actionParameter, PluginImageSize _)
    {
        if (actionParameter == NavigateUpActionName) return "Back";
        if (actionParameter == HoldKey) return _holdMode ? "Hold: ON" : "Hold: OFF";
        if (actionParameter == ReleaseKey) return "Release all";
        if (!TryGetAction(actionParameter, out var action)) return actionParameter;
        return _held.Contains(action) ? $"● {action}" : action;
    }

    public override BitmapImage? GetCommandImage(string actionParameter, PluginImageSize imageSize)
    {
        Bridge.TryReadSnapshot(out var snap);
        var live = snap is { IsPlaying: true, InputRuntimeReady: true };

        string text;
        BitmapColor bg;
        if (actionParameter == HoldKey)
        {
            text = _holdMode ? "HOLD\nON" : "HOLD\nOFF";
            bg = _holdMode ? new BitmapColor(200, 120, 20) : new BitmapColor(45, 45, 45);
        }
        else if (actionParameter == ReleaseKey)
        {
            text = "RELEASE\nALL";
            bg = new BitmapColor(90, 30, 30);
        }
        else if (TryGetAction(actionParameter, out var action))
        {
            text = PrettyActionName(action);
            bg = _held.Contains(action)
                ? new BitmapColor(46, 160, 67)
                : live ? new BitmapColor(40, 70, 110) : new BitmapColor(35, 35, 35);
        }
        else
            return null;

        using var b = new BitmapBuilder(imageSize);
        b.Clear(bg);
        b.DrawText(text, live || actionParameter == HoldKey ? BitmapColor.White : new BitmapColor(140, 140, 140),
            text.Length > 14 ? 11 : 14);
        return b.ToImage();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private static string ActionKey(int i) => $"a{i}";

    private static bool TryGetAction(string actionParameter, out string action)
    {
        action = "";
        if (string.IsNullOrEmpty(actionParameter) || actionParameter[0] != 'a') return false;
        if (!int.TryParse(actionParameter.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx))
            return false;
        if (!Bridge.TryReadSnapshot(out var snap) || idx < 0 || idx >= snap.InputActions.Length) return false;
        action = snap.InputActions[idx];
        return !string.IsNullOrEmpty(action);
    }

    /// <summary><c>move_right</c> → <c>move\nright</c> so long names wrap on the small LCD keys.</summary>
    private static string PrettyActionName(string action) =>
        action.Replace('_', '\n');
}
