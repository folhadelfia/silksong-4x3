# Silksong 4:3

A [BepInEx](https://github.com/BepInEx/BepInEx) 5 plugin that gives Hollow Knight: Silksong proper support for
4:3 and 5:4 screens. Without it, the game shows black bars on these screens. With it, the picture keeps the usual
16:9 width and shows more of the level above and below, with no bars and no stretching.

It was made for the Retroid Pocket Nova (1280×960 panel, running Silksong through Proton), but it works for any
narrow screen or window.

> **AI disclosure:** this plugin was written with an AI coding assistant ([Claude Code](https://claude.com/claude-code)):
> the code, this README and the analysis of the game's code behind them. I tested it by hand on my own device. If
> you'd rather not use AI-generated code, I'm sorry, but that's how this was made.

## What it does

Silksong already supports aspect ratios from 16:10 to 21:9. On screens narrower than 16:9 it shows more of the
level vertically. Anything narrower than 16:10 gets black bars. The plugin:

1. **Lowers that 16:10 limit** to 4:3 (or 5:4), using the game's own handling of narrow screens, so the HUD,
   vignettes, blur effects and cutscenes all adjust.
2. **Keeps the camera inside each room.** The game's camera limits assume a 16:9 view. They now follow the taller
   view, so the camera never shows past a room's top or bottom. Rooms shorter than the view are centred.
3. **Fixes the game's checks for what is on screen** (on-screen clamping, Needolin performance areas, memory
   orbs, an enemy behaviour check). These assumed a 16:9 view height.

## In-game settings

These are under **Options → Video → Advanced Settings**, below *Noise*:

| Setting | Values | Default |
|---|---|---|
| **Screen Fill** | Off (game default, bars below 16:10) / 4:3 / 5:4 | 4:3 |
| **Camera Room Lock** | On / Off | On |

Changes apply immediately, even mid-game. They are saved to `BepInEx/config/local.silksong.4x3.cfg` (as `MinAspect`
and `CameraBounds`), and you can also edit that file directly while the game is closed.

## Build

You need the .NET SDK (any version that can build `netstandard2.1`, such as .NET 8 or later).

The build compiles against the game's and BepInEx's DLLs. You can't redistribute those, so they aren't in this
repository. Copy them into `lib/`:

- **From the game**, in `Hollow Knight Silksong_Data/Managed/`:
  `Assembly-CSharp.dll`, `PlayMaker.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll`, `UnityEngine.UI.dll`,
  `UnityEngine.UIModule.dll`, `UnityEngine.TextRenderingModule.dll`, `netstandard.dll`, `mscorlib.dll`,
  `System.dll`, `System.Core.dll`
- **From BepInEx**, in `BepInEx/core/`: `BepInEx.dll`, `0Harmony.dll`

```sh
mkdir -p lib
GAME="$HOME/.local/share/Steam/steamapps/common/Hollow Knight Silksong"
M="$GAME/Hollow Knight Silksong_Data/Managed"
cp "$M"/{Assembly-CSharp,PlayMaker,UnityEngine,UnityEngine.CoreModule,UnityEngine.UI,UnityEngine.UIModule,UnityEngine.TextRenderingModule,netstandard,mscorlib,System,System.Core}.dll lib/
cp "$GAME"/BepInEx/core/{BepInEx,0Harmony}.dll lib/   # once BepInEx is installed (see below)

dotnet build -c Release
```

The output is `bin/Release/netstandard2.1/Silksong4x3.dll`.

## Install

1. **Install BepInEx 5** (Mono build, Windows x64; tested with
   [5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)). Extract `BepInEx_win_x64_5.4.23.6.zip`
   into the game folder, so `winhttp.dll`, `doorstop_config.ini` and `BepInEx/` sit next to
   `Hollow Knight Silksong.exe`.
2. **Copy the plugin**: put `Silksong4x3.dll` in `BepInEx/plugins/`.
3. **On Linux (Proton)**, Wine has to be told to load BepInEx's `winhttp.dll` instead of its own. Use either of
   these:
   - In Steam, set the game's launch options to `WINEDLLOVERRIDES="winhttp=n,b" %command%`, or
   - Add the override to the game's Proton prefix while the game is closed. In
     `steamapps/compatdata/1030300/pfx/user.reg`, under `[Software\\Wine\\DllOverrides]`, add
     `"winhttp"="native,builtin"` on the line after the `#time=` line. The prefix only exists after the game has
     been launched once.

   On Windows you can skip this step.
4. Start the game. The bars should be gone, and `BepInEx/LogOutput.log` should contain a line like:

   ```
   [Info   :Silksong 4:3] min aspect 1.3333, camera bounds on; patched 1 bound and 5 view methods
   ```

**To uninstall**, delete `winhttp.dll` from the game folder (this turns off BepInEx entirely), or delete only
`BepInEx/plugins/Silksong4x3.dll`.

## After game updates

The plugin edits the game's code as it loads, rather than modifying files on disk. A Silksong update can move or
rename the parts it changes. If 4:3 stops working after an update, check `BepInEx/LogOutput.log`:

- `1.6 clamp not found`: the aspect limit moved. The game falls back to bars.
- `no camera bound constant found` or `patched 0 bound`: the camera limits moved. You may see past room edges.
- `could not add the in-game options`: the Advanced Settings menu changed. The config file still works.

Tested with Steam build 27278562 (game version 1.1.33339).
