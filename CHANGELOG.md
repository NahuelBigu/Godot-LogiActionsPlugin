# Changelog

## 1.1.0

First packaged release (`GodotMxBridge_1.1.0.lplug4`). Use it with the Godot addon [Godot-MXConsoleAddon](https://github.com/NahuelBigu/Godot-MXConsoleAddon) 1.1.0.

### Added
- **Game page:** pause, Time Scale dial with Godot's 13 Game tab speeds (1/16× … 1.0× … 16.0×, value shown briefly while turning), reset to 1.0×.
- **InputMap gamepad folder:** fire the project's input actions into the running game (tap or hold, release all).
- **Performance (live) folder:** compact tile with FPS, frame time, memory and an FPS sparkline; press for 13 detailed metrics with color thresholds.
- **Animation editing:** previous/next track (shows track name, type and n/total), previous/next key, delete key. Insert Key shows "Update Key" when a key exists at the cursor.
- Default keypad profile: Game page and an animation editing page.

### Changed
- Encoder input is normalized: one detent moves one step (Time Scale, animation scrub). Fast spins still move further.
- Track names include their type (Pos/Rot/Scale/Blend…).
- Monochrome icons for the new actions; TileMap previous/next layer icons match Godot's.

### Fixed
- Time Scale and animation scrubbing skipped every other value (the host reports 2 per detent).
- Duplicate Play/Restart/Stop keys on the first two default keypad pages.
