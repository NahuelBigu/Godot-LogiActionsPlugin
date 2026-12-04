using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Loupedeck.GodotMxBridge;

if (args.Contains("--inspect"))
{
    foreach(var t in new[] {typeof(Loupedeck.PluginDynamicAdjustment), typeof(Loupedeck.PluginDynamicFolder), typeof(Loupedeck.PluginDynamicCommand)})
    foreach(var m in t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Where(m => m.Name.EndsWith("Changed")))
        Console.WriteLine(t.Name + ": " + m);
    var asm = typeof(Loupedeck.DeviceType).Assembly;
    foreach (var t in asm.GetTypes().Where(t => t.Name.Contains("DeviceType") || t.Name.Contains("EncoderEvent")))
    {
        Console.WriteLine(t);
        foreach (var ctor in t.GetConstructors()) Console.WriteLine(string.Join(", ", ctor.GetParameters().Select(p => p.Name)));
        foreach (var m in t.GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly))
            Console.WriteLine(m);
    }
    return;
}
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static async Task Until(Func<bool> predicate, string message)
{
    var timer = Stopwatch.StartNew();
    while (!predicate() && timer.ElapsedMilliseconds < 3000) await Task.Delay(5);
    Check(predicate(), message);
}
static HttpBridgeTransport Create(FakeHttp handler) => new(handler, new Uri("http://localhost/"));

const string godotFloatIntContext = """
{"context":{"main_screen":"2D","tilemap_snapshot":{"current_layer":0.0,"layer_count":0.0,"active_tool":"line","random_scatter":0.0,"toolbar":{"line":true}}}}
""";
using (var godotNumbers = JsonDocument.Parse("""{"integer":0.0,"fractional":1.5,"overflow":2147483648.0}"""))
{
    var root = godotNumbers.RootElement;
    Check(root.GetIntOrDefault("integer", -1) == 0, "Integer-valued JSON floats must parse as integers");
    Check(root.GetIntOrDefault("fractional", 9) == 9, "Fractional values must not be truncated to integers");
    Check(root.GetIntOrDefault("overflow", 9) == 9, "Out-of-range values must use the fallback");
}
Check(BridgePayloadParser.TryParseContext(godotFloatIntContext, out var parsedTileMap)
    && parsedTileMap.HasTileMap && parsedTileMap.TileMapCurrentLayer == 0,
    "Godot float-encoded integer TileMap fields must keep the bridge connected");
Console.WriteLine("PASS: Godot float-encoded TileMap integer fields parse safely");

var wheelInput = new AdjustmentInput();
Check(wheelInput.Normalize("x", 1, true, 1000) == 1, "First wheel tick must be precise");
Check(wheelInput.Normalize("x", 1, true, 1200) == 1, "Slow wheel tick must be precise");
var fastWheel = wheelInput.Normalize("x", 1, true, 1216);
Check(fastWheel > 1, "Fast wheel tick did not accelerate");
Check(wheelInput.Normalize("x", -1, true, 1232) == -1, "Direction reversal retained acceleration");
Check(wheelInput.Normalize("y", 1, true, 1248) == 1, "Action change retained acceleration");
Check(wheelInput.Normalize("y", 1, true, 1800) == 1, "Pause retained acceleration");
Check(wheelInput.Normalize("y", 12, false, 1816) == 12, "Physical dial changed");
AdjustmentInput.IsWheel = true;
Check(NodeTransformHelper.VelocityDelta(0.1, fastWheel) == 0.1 * fastWheel, "Wheel double acceleration");
AdjustmentInput.IsWheel = false;
Check(NodeTransformHelper.VelocityDelta(0.1, 12) == 5, "Physical dial curve changed");
Console.WriteLine("PASS: wheel acceleration, fine motion, reversal, pause and physical dial regression");
PresentationScheduler.Start();
var owner = new PresentationOwner();
var painted = 0;
var currentValue = "initial";
for (var i = 0; i < 1000; i++)
    owner.Value("value", () => currentValue, () => Interlocked.Increment(ref painted));
await Until(() => painted == 1, "Presentation burst not coalesced");
owner.Value("value", () => currentValue, () => Interlocked.Increment(ref painted));
await Task.Delay(80);
Check(painted == 1, "Identical display repainted");
currentValue = "final";
owner.Value("value", () => currentValue, () => Interlocked.Increment(ref painted));
await Until(() => painted == 2, "Final display lost");
owner.Unload();
owner.Notify("late", () => Interlocked.Increment(ref painted));
await Task.Delay(80);
Check(painted == 2, "Unloaded owner repainted");
PresentationScheduler.Stop();
await PresentationScheduler.Completion;
Console.WriteLine("PASS: 1,000 refreshes coalesced, final value retained, unload cancels presentation");

var coalesced = new JsonArray();
JsonObject Delta(double value, string gesture = "g") => new()
{
    ["id"] = "x", ["kind"] = "set_float", ["relative"] = true, ["value"] = value,
    ["session"] = "s", ["context_token"] = "t", ["gesture"] = gesture
};
HttpBridgeTransport.AppendToBatch(coalesced, Delta(1));
HttpBridgeTransport.AppendToBatch(coalesced, Delta(2));
HttpBridgeTransport.AppendToBatch(coalesced, Delta(-1));
HttpBridgeTransport.AppendToBatch(coalesced, Delta(-1, "new"));
Check(coalesced.Count == 3 && coalesced[0]!["value"]!.GetValue<double>() == 3,
    "Relative coalescing crossed direction/gesture barrier");
Console.WriteLine("PASS: relative batching preserves direction and gesture boundaries");
var probe = new ProbeAdjustment();
probe.Feed(new Loupedeck.DeviceEncoderEvent(0, (Loupedeck.DeviceType)Loupedeck.DeviceTypeAliases.MxCreativeDialpad, "dial", 1, 0, 12));
Check(probe.LastDiff == 12 && !probe.Wheel, "SDK dial source/argument mapping changed");
probe.Feed(new Loupedeck.DeviceEncoderEvent(1, (Loupedeck.DeviceType)Loupedeck.DeviceTypeAliases.ActionsRing, "ring", 1, 0, 1));
Check(probe.LastDiff == 1 && probe.Wheel, "SDK Actions Ring source was not recognized");
await Task.Delay(10);
probe.Feed(new Loupedeck.DeviceEncoderEvent(2, (Loupedeck.DeviceType)Loupedeck.DeviceTypeAliases.ActionsRing, "ring", 1, 0, 1));
Check(probe.LastDiff > 1 && probe.Wheel, "SDK wheel path did not use temporal acceleration");
Check(!AdjustmentInput.IsWheel && AdjustmentInput.Gesture == null, "Input scope leaked to another callback");
Console.WriteLine("PASS: actual SDK encoder callback path distinguishes wheel and physical dial");

var catalogTypes = typeof(GodotMxBridgePlugin).Assembly.GetTypes()
    .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Loupedeck.PluginDynamicAdjustment))).ToArray();
var valueMethods = new List<(object, System.Reflection.MethodInfo)>();
foreach (var type in catalogTypes)
{
    var action = Activator.CreateInstance(type)!;
    var method = type.GetMethod("GetAdjustmentValue",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
        null, new[] { typeof(string) }, null)!;
    method.Invoke(action, new object[] { "" });
    valueMethods.Add((action, method));
}
var catalogWatch = Stopwatch.StartNew();
for (var i = 0; i < 100; i++)
    foreach (var (action, method) in valueMethods) method.Invoke(action, new object[] { "" });
Check(catalogWatch.ElapsedMilliseconds < 1000, "Offline SDK value getters blocked");
Console.WriteLine($"PASS: {catalogTypes.Length} adjustment types, {catalogTypes.Length * 100} offline catalog reads in {catalogWatch.ElapsedMilliseconds} ms");
var offline = new FakeHttp { Stall = true };
var bridge = Create(offline);
var elapsed = Stopwatch.StartNew();
for (var i = 0; i < 10000; i++)
{
    Check(!bridge.TryReadSnapshot(out var empty) && !empty.HasTransformNode, "Offline fallback");
    Check(!bridge.TryReadFocusedProp(out _), "Offline inspector fallback");
}
Check(offline.Requests == 0, "UI reads must not request HTTP before Start");
Check(elapsed.ElapsedMilliseconds < 1000, "Offline getters blocked");
bridge.Start();
await Until(() => offline.Requests == 1, "Worker did not start");
for (var i = 0; i < 10000; i++) bridge.TryReadSnapshot(out _);
Check(offline.Requests == 1, "UI getters started extra requests while network stalled");
bridge.Stop();
await bridge.Completion.WaitAsync(TimeSpan.FromSeconds(2));
Check(offline.Canceled, "Unload did not cancel network");
Console.WriteLine("PASS: 20,000 offline reads; no callback I/O; cancellation during stalled request");

var handler = new FakeHttp();
bridge = Create(handler);
var notifications = 0;
bridge.ContextChanged += () => Interlocked.Increment(ref notifications);
bridge.Start();
await Until(() => bridge.TryReadSnapshot(out _), "No initial snapshot");
bridge.RequestFreshSnapshot();
Check(bridge.TryReadSnapshot(out _), "Refresh invalidated local UI");
await Task.Delay(450);
Check(notifications == 1, "Identical state repainted");
bridge.SendRelativeFloat("x", 1);
bridge.SendFloat("x", 0);
bridge.SendRelativeFloat("x", -2);
await Until(() => handler.Events.Count == 3, "Events not delivered");
Check(handler.Events.Select(e => e["value"]!.GetValue<double>()).SequenceEqual(new double[] {1,0,-2}), "Command order lost");
bridge.Stop();
await bridge.Completion;
Console.WriteLine("PASS: cached refresh, unchanged-state deduplication, event/reset ordering");

handler = new FakeHttp { FailPosts = true };
bridge = Create(handler);
bridge.Start();
await Until(() => bridge.TryReadSnapshot(out _), "No initial connection");
bridge.SendRelativeFloat("x", 1);
await Until(() => handler.Posts == 1, "No failed send");
await Task.Delay(750);
Check(handler.Posts == 1, "Ambiguous POST was replayed");
bridge.Stop();
await bridge.Completion;
Console.WriteLine("PASS: failed POST is never replayed");

handler = new FakeHttp { StallPosts = true };
bridge = Create(handler);
bridge.Start();
await Until(() => bridge.TryReadSnapshot(out _), "No connection for overload test");
bridge.SendTrigger("first");
await Until(() => handler.Posts == 1, "No stalled POST");
elapsed.Restart();
for (var i = 0; i < 2000; i++) bridge.SendTrigger("queued");
Check(bridge.RejectedEvents == 2000 - HttpBridgeTransport.QueueCapacity, "Queue not bounded");
Check(elapsed.ElapsedMilliseconds < 1000, "Overload blocked callback");
bridge.Stop();
await bridge.Completion.WaitAsync(TimeSpan.FromSeconds(2));
Console.WriteLine("PASS: bounded queue and nonblocking overload");

var first = new Subscriber();
var last = new Subscriber();
GodotContextBroadcastService.Subscribe(first);
GodotContextBroadcastService.Subscribe(last);
for (var i = 0; i < 100; i++) GodotContextBroadcastService.DispatchSnapshot(new());
Check(first.Count == 100 && last.Count == 100, "Subscriber starvation");
GodotContextBroadcastService.Unsubscribe(last);
GodotContextBroadcastService.DispatchSnapshot(new());
Check(last.Count == 100, "Unloaded subscriber called");
GodotContextBroadcastService.Clear();
Console.WriteLine("PASS: no starvation and unsubscribe");
for (var cycle = 0; cycle < 20; cycle++)
{
    var reloadHandler = new FakeHttp();
    var reloadBridge = Create(reloadHandler);
    var calls = 0;
    reloadBridge.ContextChanged += () => calls++;
    reloadBridge.Start();
    await Until(() => reloadBridge.TryReadSnapshot(out _), "Reload failed to connect");
    reloadBridge.Stop();
    await reloadBridge.Completion;
    var completedCalls = calls;
    reloadBridge.RequestFreshSnapshot();
    reloadBridge.SendTrigger("late");
    reloadBridge.Start();
    await Task.Delay(20);
    Check(calls == completedCalls && !reloadBridge.TryReadSnapshot(out _), "Stopped generation resumed");
}
Console.WriteLine("PASS: 20 connect/unload cycles; stopped instances do not resume");
Console.WriteLine("All bridge regression tests passed.");

sealed class Subscriber : IGodotContextSubscriber
{
    public int Count;
    public void OnGodotContextSnapshot(ContextSnapshot snapshot) => Count++;
}
sealed class FakeHttp : HttpMessageHandler
{
    public bool Stall, StallPosts, FailPosts, Canceled;
    public int Requests, Posts;
    public readonly System.Collections.Concurrent.ConcurrentQueue<JsonNode> Events = new();
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Interlocked.Increment(ref Requests);
        if (request.Method == HttpMethod.Post) Interlocked.Increment(ref Posts);
        if (Stall || (StallPosts && request.Method == HttpMethod.Post))
        {
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { Canceled = true; throw; }
        }
        if (request.Method == HttpMethod.Post)
        {
            if (FailPosts) throw new HttpRequestException("simulated lost response");
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!;
            foreach (var ev in body["events"]!.AsArray()) Events.Enqueue(ev!.DeepClone());
            return new(HttpStatusCode.NoContent);
        }
        return new(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"schema":3,"session":"test","context_token":"target","context":{},"options":[]}""")
        };
    }
}






sealed class ProbeAdjustment : BridgeAdjustment
{
    public int LastDiff;
    public bool Wheel;
    public ProbeAdjustment() : base("Probe", "Probe", "Tests", false) { }
    protected override void ApplyAdjustment(string parameter, int diff)
    {
        LastDiff = diff;
        Wheel = AdjustmentInput.IsWheel;
    }
    public void Feed(Loupedeck.DeviceEncoderEvent input) => ProcessEncoderEvent("", input);
}
