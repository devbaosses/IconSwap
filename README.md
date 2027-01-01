# IconSwap

A small Windows 10/11 tool to change a program's icon in the Start menu, the taskbar, the desktop, the system tray and its open windows. It comes as an installer or as a portable zip.

![IconSwap demo](docs/demo.gif)

## What it changes

- Start menu, pinned taskbar and desktop shortcuts
- The taskbar button of a window that's already open
- The tray icon. A small component running inside Explorer swaps it, so it doesn't flicker. It can also keep special states, like Discord's in-call icon.
- Store apps such as Notepad or Terminal, including how they show up in Start and in Windows search
- Steam, Epic and Riot games: the shortcut is matched to the game's real process

When you pick an `.ico`, IconSwap shows it at every size and warns you if sizes are missing, if it's really a renamed PNG, or if the file is broken.

You can restore a single program or all of them. The original shortcuts are backed up first.

IconSwap never opens or injects into game processes. Windows only get a normal `WM_SETICON` message, so anti-cheat shouldn't care.

## How to use it

1. Download `IconSwap-Setup.exe` from Releases and run it. It installs for your user only, so it doesn't ask for admin rights.
2. Open IconSwap from the Start menu. Run it as administrator if you want to change shortcuts in the all-users Start menu.
3. Double-click a program, or drag an `.ico` onto it.
4. Check the preview and click Apply. Restore puts the original icon back.

To update, run the newer `IconSwap-Setup.exe`. Your changed icons stay as they are.

If you'd rather not install anything, the release also has a portable zip: extract it and run `IconSwap.exe`, keeping all the files in the same folder.

Neither file is signed, so SmartScreen will probably complain. Click More info, then Run anyway.

## Command line

```
iconswap-cli check    <file.ico> [...]
iconswap-cli find     <program>
iconswap-cli apply    <file.ico> <program> [--proc "A;B;dir:C:\x\"] [--force] [--restart-explorer]
iconswap-cli restore  <program> | --all
iconswap-cli list
iconswap-cli programs
iconswap-cli uninstall
```

## Known limitations

- Electron and Chromium apps (Spotify, Discord...) set their own title bar and Alt+Tab icon back. Start, the taskbar and the tray still change.
- UWP apps like the Microsoft Store don't let you change their taskbar icon.
- If a program updates and recreates its shortcut, you'll need to apply the icon again.
- Restoring a Store app that has a single search entry (Notepad, for example) needs administrator rights.

## Building

Run `build.bat`. It builds:

- `IconSwap.exe`, `iconswap-cli.exe` and `IconSwapWatcher.exe` with the C# compiler that comes with Windows (.NET Framework 4, C# 5)
- `IconSwapShell.dll` and `IconSwapHost.exe`, the tray component in `shell/`, with Rust if `cargo` is installed
- `dist\IconSwap-Setup.exe` from `installer/IconSwap.iss`, if Inno Setup 6 is installed

The full technical docs are in [DOCUMENTATION.md](DOCUMENTATION.md).

## Uninstalling

If you installed it, go to Settings > Apps > Installed apps, find IconSwap and click Uninstall. It puts every original icon back before removing the program.

With the portable zip, open the `···` menu and choose "Uninstall everything from this PC" (or run `iconswap-cli uninstall`). Then delete the folder.
