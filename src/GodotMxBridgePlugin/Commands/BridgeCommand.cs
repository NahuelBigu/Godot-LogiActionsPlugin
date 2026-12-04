namespace Loupedeck.GodotMxBridge;

public abstract class BridgeCommand : PluginDynamicCommand
{
    private PresentationOwner _presentation = new();
    protected BridgeCommand(string displayName, string description, string group)
        : base(displayName, description, group) { }
    protected override bool OnLoad() { _presentation = new(); return base.OnLoad(); }
    protected override bool OnUnload() { _presentation.Unload(); return base.OnUnload(); }
    protected new void ActionImageChanged() =>
        _presentation.Notify("image", () => base.ActionImageChanged());
    protected new void ActionImageChanged(string parameter) =>
        _presentation.Notify("image:" + parameter, () => base.ActionImageChanged(parameter));
}
