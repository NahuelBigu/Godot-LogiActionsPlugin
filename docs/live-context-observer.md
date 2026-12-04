# Live context and input architecture

## Runtime ownership

SDK action IDs and public classes stay stable. BridgeAdjustment, BridgeCommand, and
BridgeDynamicFolder adapt SDK callbacks to three independent responsibilities:

1. AdjustmentInput identifies Actions Ring from the SDK device alias. Wheel acceleration
   uses elapsed time; the physical dial retains its original curve. A callback scope carries
   the gesture identity. Standalone adjustments and dynamic folders use this path.
2. HttpBridgeTransport owns one async worker and a bounded queue (512 events).
   UI getters only read the latest snapshot in memory. No getter requests HTTP.
3. PresentationScheduler serializes SDK notifications every 50 ms. Pending updates replace
   earlier ones for the same surface. Unchanged formatted values are suppressed.

Flow: SDK input → normalization → bounded queue → async HTTP → Godot main thread.
Return: Godot snapshot → local cache → latest presentation per surface → SDK notification.

## Transport and failure behavior

The worker sends at most 64 events per HTTP batch. Adjacent relative values may merge only
when action, kind, unit, direction, session, target and gesture agree. Reset/discrete commands
are barriers. No extra task is created for an input event.

Context polling is 50 ms during input and 350 ms at rest. Failed connections back off from
500 ms to 4 seconds. Request timeout is 1 second. Refresh requests do not bypass offline
backoff or invalidate the displayed cache.

A failed POST is never replayed because Godot might already have applied it. Pending input
is discarded on disconnect, session or target changes. Saturation rejects new input and logs
a counter from the worker. A missing editor is a warning, not a disabled plugin.

Stop cancels pending HTTP and input. Presentation owners unsubscribe on unload; snapshot
fan-out visits all subscribers without restarting a timer wave. Constructors and catalogs
can obtain a safe empty snapshot even before plugin load.

## Protocol and Godot

GET /context: schema 3, session, opaque context_token, context, options.
POST /events: schema 2, events; each event carries the session and context_token captured
at input time and an optional gesture ID. relative=true means a delta; preset stepping
uses kind=set_int, unit=steps. HTTP 204 confirms queue acceptance, not application.

The target token covers the scene path, editor tab, selected node instance IDs, and focused
Inspector object/property. Godot rechecks it before dispatch, so a queued event cannot move
a replacement or newly selected node. Incompatible versions are rejected.

Godot bounds clients (16), request bytes (256 KiB), pending events (512), and events drained
per cycle (64). Partial reads/writes have a 2-second deadline. Network processing has a
2-ms per-frame budget. Motion-triggered refreshes reuse navigation snapshots; selection and
other UI changes request a full refresh.

Transform, Inspector and particle edits commit immediately. mx_gesture_undo.gd uses
MERGE_ENDS to keep initial/final values, separating gestures after 250 ms, target/action
changes, resets and external undo/redo. Movement is never buffered until gesture completion.

## Images and diagnostics

Immutable embedded SVG bytes are cached. SDK BitmapImage instances are not shared or
disposed behind the host's back. Runtime rendering does not read loose icon files.
Rebuild the plugin to change icons.

Set GODOT_MX_TRACE=1 before launching the plugin service to enable bounded input traces
and five-second metric summaries in the normal plugin log. Traces include source, raw and
normalized steps; summaries include queue depth, rejected events, and maximum callback,
HTTP and notification duration. No per-input file writes occur in SDK callbacks.
