IconSwap - change the icon of any program in:
  Start menu, Taskbar, Desktop, System tray (^) and windows.

Works on Windows 10 and 11, no other programs needed.
Installed with IconSwap-Setup.exe, or portable from the zip. In the portable version,
all the files (.exe and IconSwapShell.dll) must stay together.
(Full technical documentation: DOCUMENTATION.md in the GitHub repo)

FIRST TIME
  - If Windows says "Windows protected your PC": click "More info" -> "Run anyway"
    (it shows up because the program isn't signed; that's normal).
  - Recommended: right-click IconSwap.exe -> "Run as administrator". Some Start menu shortcuts
    belong to "all users" and can't be changed without administrator rights
    (IconSwap tells you which ones).

USAGE
  1. Open IconSwap.exe.
  2. Double-click the program (or select it and click "Change icon"), or drag an .ico onto it.
     Type anywhere to search.
  3. Choose the .ico. The preview shows how it will look at each size and warns if something is missing.
  4. "Apply". Done: it changes in Start, taskbar, desktop and tray.
  - "Restore" brings back the original icon.
  - "Tray and window": which running program it applies to. It's almost always detected
    automatically (Steam/Epic/Riot games too). If not, use "Choose process" with the program open.
  - "Keep the program's own states": special states (e.g. Discord in a call) keep their original icon.

STORE APPS (Notepad, Terminal, Microsoft Store...)
  They show up as "Store app". When you change their icon, IconSwap creates a shortcut with your
  icon in the Start menu.
  - Apps that can be started by name (Notepad, Terminal...): they still show up once in Start and
    search, now with your icon (it takes about 3 seconds). To restore them, open IconSwap as
    administrator (Windows Search has to be restarted).
  - Other apps: Start shows two entries with the same name; yours is the one to pin.
  - Microsoft Store (and other UWP apps) don't allow changing their taskbar icon.

··· MENU
  Rescan / Show Windows tools / Restore all icons /
  Open data and backups folder / Uninstall everything from this PC.

IN THE BACKGROUND
  While there are changed icons, two small processes start with Windows: the watcher
  (windows and taskbar) and IconSwapHost, which loads a ~1 MB component into Explorer
  so the tray changes instantly. If you restore everything, they close by themselves.

ICONS
  Use real .ico files (not a renamed .png). Ideally with sizes 16, 20, 24, 32, 40, 48, 64 and 256 px.
  IconSwap keeps its own copy: you can move or delete the original .ico afterwards.

UPDATING
  Installed: run the newer IconSwap-Setup.exe. Portable: replace the files in the folder.
  Your changed icons stay as they are.

TO LEAVE THE PC AS IT WAS
  Installed: Settings -> Apps -> Installed apps -> IconSwap -> Uninstall (it restores every icon first).
  Portable: ··· menu -> "Uninstall everything from this PC", then delete the IconSwap folder.

ANTI-CHEAT
  IconSwap doesn't open or inject anything into games; it only changes their window icon with a
  normal Windows message. The tray component only runs inside Windows Explorer.

LIMITS
  - Spotify, Discord and similar apps don't allow changing their title bar / Alt+Tab icon
    (Start, taskbar and tray do change).
  - Windows programs (Task Manager, cmd...): only their shortcuts are changed.
  - If a program updates and recreates its shortcut, apply the icon again.
