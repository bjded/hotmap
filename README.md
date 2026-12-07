# HotMap

**Hotkey Mapper for Path of Exile 2.** A small Windows tray app that swaps one key for another, only while the game has focus.

![The HotMap window over Path of Exile 2](docs/hotmap-window.png)

## About

Path of Exile 2 ties a few actions to keys you cannot freely change. Picking up and interacting is always left click, and putting Dodge Roll on Shift breaks Shift + click in the inventory.

HotMap sits between your keyboard and the game and lets you choose what the game receives. Two remaps it was made for:

| You press | Game receives | Why |
| --- | --- | --- |
| `F` | Left Click | Pick up items and talk to people with a key |
| `Shift` | `F9` (bound to Dodge Roll in game) | Dodge on Shift without binding Shift in game |

HotMap starts with no remaps, so you add only the ones you want.

### What it does and does not do

- **One press in, one press out.** Each key you press sends exactly one key or click. There are no sequences, repeats, timers or toggles.
- **Only in the game.** Remaps apply while the Path of Exile 2 window has focus. Everywhere else your keyboard is untouched.
- **Never touches the game.** HotMap recognises the game by its window title. It does not read or change game files or memory.

> HotMap is a fan project and is not affiliated with or endorsed by Grinding Gear Games. It is built to stay within the "one action per key press" rule, but you use any third-party tool at your own risk.

## Install

1. Download `HotMap.exe` from the [latest release](../../releases/latest) and put it in a folder of its own, such as `Documents\HotMap`.
2. Run it. The HotMap window opens and an **H** icon appears in the system tray.

There is nothing else to install. The first time you run it, Windows may show **Windows protected your PC** because the app is not code-signed: choose **More info**, then **Run anyway**.

Requirements:

- Windows 10 or 11, 64-bit
- Microsoft Edge WebView2 Runtime (already part of Windows 11)
- Path of Exile 2 running in **Windowed Fullscreen** or **Windowed**, so the window and toast can appear over it

## How to use

### Set up a remap

1. Open the **Remaps** tab and choose **Add Remap**.
2. Click the **You Press** box and press the key or mouse button you want to use.
3. Click the **Game Receives** box and press what the game should get. This one can include Ctrl, Shift or Alt, for example `Ctrl + 1`.
4. Click the name to rename it, then **Save**.

To bind a mouse button, click the box once so it reads "Press a key", then click it again with the button you want. `Esc` cancels. Use the round tick to switch a remap off without deleting it, or hover the row and click **✕** to remove it.

### Dodge Roll on Shift

1. In Path of Exile 2, bind **Dodge Roll** to a key you never press, such as `F9`.
2. In HotMap, add a remap with **You Press** set to `Shift` and **Game Receives** set to `F9`.

Shift now dodges, and the game never sees Shift itself.

### Pause when you need the real keys

Press the pause key (default `Pause`, change it under **Settings**) to switch every remap off, and again to switch them back on. A small toast at the top of the game shows the state. "Paused" stays on screen until you resume.

![The Active and Paused toasts](docs/hotmap-toasts.png)

Pause before you:

- Shift + click to split a stack or compare items
- type in the stash or passive tree search box

Chat is handled for you: with **Pause While Typing in Chat** on, remaps pause when you press your chat key and resume on the chat key or `Esc`. If your chat key is not `Enter`, set it under **Chat Key**. This is a guess from your key presses, so if it ever gets out of step, press the pause key to reset it.

### Controls

| Action | Default |
| --- | --- |
| Open HotMap from the game | `Ctrl + Alt + M` |
| Pause or resume all remaps | `Pause` |
| Open, pause or exit | Right-click the tray icon |

The tray icon is gold while remaps are active and red while they are paused. **Start With Windows** is off by default.

Settings are saved to `config.json` next to `HotMap.exe`.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
dotnet test HotMap.slnx
dotnet publish src/HotMap/HotMap.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish
```

The app is at `publish/HotMap.exe`.

| Folder | Contents |
| --- | --- |
| `src/HotMap.Core` | The remap rules, with no Windows calls, so they can be tested directly |
| `src/HotMap` | The tray app: keyboard and mouse hooks, toast, and the window (`ui.html`) |
| `tests/HotMap.Tests` | Tests for the remap rules and config handling |

### Releases

Pushing a tag such as `v0.1.0` runs the tests, builds `HotMap.exe` and attaches it to a GitHub release. See `.github/workflows/build.yml`.

## Contributing

Forks and pull requests are welcome. Please keep the core rule intact: one key press produces one key press. Features that send sequences, repeat keys or act on a timer will not be merged.

## License

[MIT](LICENSE)
