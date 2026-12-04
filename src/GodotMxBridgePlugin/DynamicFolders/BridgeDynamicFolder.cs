namespace Loupedeck.GodotMxBridge;

/// <summary>
/// Base class for dynamic folders that react to Godot context changes.
/// Handles <see cref="IBridgeTransport.ContextChanged"/> subscription/unsubscription
/// and the layout-cache "did the action list change?" pattern shared by all context folders.
/// </summary>
public abstract class BridgeDynamicFolder : PluginDynamicFolder
{
    protected static IBridgeTransport Bridge => GodotMxBridgePlugin.Bridge;

    private readonly AdjustmentInput _input = new();
    private PresentationOwner _presentation = new();
    protected new void AdjustmentValueChanged(string parameter) =>
        _presentation.Value("value:" + parameter, () => GetAdjustmentValue(parameter),
            () => base.AdjustmentValueChanged(parameter));
    protected new void CommandImageChanged(string parameter) =>
        _presentation.Notify("image:" + parameter, () => base.CommandImageChanged(parameter));
    protected void CommandImageChangedIfDifferent(string parameter, string appearance) =>
        _presentation.Value("image:" + parameter, () => appearance,
            () => base.CommandImageChanged(parameter));
    protected new void AdjustmentImageChanged(string parameter) =>
        _presentation.Notify("adjustment-image:" + parameter, () => base.AdjustmentImageChanged(parameter));
    protected new void ButtonActionNamesChanged() =>
        _presentation.Notify("buttons", () => base.ButtonActionNamesChanged());
    protected new void EncoderActionNamesChanged() =>
        _presentation.Notify("encoders", () => base.EncoderActionNamesChanged());
    public override bool ProcessEncoderEvent(string actionParameter, DeviceEncoderEvent encoderEvent) =>
        _input.Process(GetType().Name + ":" + actionParameter, encoderEvent,
            normalized => { ApplyAdjustment(actionParameter, normalized.Clicks); return true; });

    private String[]? _lastTouchActions;
    private String[]? _lastEncoderActions;

    public override Boolean Load()
    {
        _presentation = new();
        if (Bridge != null) Bridge.ContextChanged += HandleContextChanged;
        return base.Load();
    }

    public override Boolean Unload()
    {
        _presentation.Unload();
        if (Bridge != null) Bridge.ContextChanged -= HandleContextChanged;
        return base.Unload();
    }

    // Private — wired to the bridge event. Always updates layout after the subclass hook.
    private void HandleContextChanged()
    {
        OnContextChanged();
        NotifyLayoutIfChanged();
    }

    /// <summary>
    /// Override to refresh command images and adjustment values when the Godot context changes.
    /// <see cref="NotifyLayoutIfChanged"/> is called automatically after this method returns.
    /// </summary>
    protected virtual void OnContextChanged() { }

    /// <summary>
    /// Compares current action-name lists against the cache and notifies the SDK only when
    /// they differ — avoids resetting the touch page on every poll cycle.
    /// </summary>
    protected void NotifyLayoutIfChanged()
    {
        var touch = GetButtonPressActionNames(default(DeviceType)).ToArray();
        if (!DynamicFolderLayoutCache.AreEqual(_lastTouchActions, touch))
        {
            _lastTouchActions = touch;
            ButtonActionNamesChanged();
        }

        var enc = GetEncoderRotateActionNames(default(DeviceType)).ToArray();
        if (!DynamicFolderLayoutCache.AreEqual(_lastEncoderActions, enc))
        {
            _lastEncoderActions = enc;
            EncoderActionNamesChanged();
        }
    }
}





