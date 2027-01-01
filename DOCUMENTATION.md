# IconSwap technical documentation

> A portable Windows 10/11 tool that changes the icon of any program in the
> Start menu, taskbar, desktop, system tray (^) and open windows.
> This document explains how everything works inside, so it can be fixed or picked up on another PC
> by someone who doesn't know the project.

---

## 1. Usage

See `README.txt` (usage, first run on a PC, limitations) or `README.md`.

---

## 2. Package files

| File | What it is |
|---|---|
| `IconSwap.exe` | GUI (WinForms, black theme). |
| `IconSwapWatcher.exe` | Invisible watcher. It's copied to `%LOCALAPPDATA%\IconSwap\` and starts with Windows (shortcut in the Startup folder) **only while there are changed icons**. |
| `iconswap-cli.exe` | Command-line version (same logic). |
| `IconSwapHost.exe` + `IconSwapShell.dll` | Tray component (Rust, section 6). Copied to `%LOCALAPPDATA%\IconSwap\`; they start with Windows while there are changed icons. |
| `src\*.cs`, `shell\` + `build.bat` | Source code. `build.bat` compiles the C# with the `csc.exe` that ships with Windows (.NET Framework 4, **C# 5**: don't use `$""`, `?.`, `=>` on properties, `out var`, etc.) and the component with `cargo` if Rust is installed (no external crates). |
| `README.txt`, `README.md` | Short user guide; `README.md` is the GitHub front page. |
| `installer\IconSwap.iss` | Inno Setup script. `build.bat` turns it into `dist\IconSwap-Setup.exe` if Inno Setup 6 is installed. It installs per user (`%LOCALAPPDATA%\Programs\IconSwap`, no admin), adds a Start menu shortcut and an entry in Settings > Apps. Its uninstaller first runs `iconswap-cli uninstall` (elevated if that fails, for Store apps) and stops without removing anything if icons couldn't be restored. |

In the portable zip, all the `.exe` files and `IconSwapShell.dll` must stay together. Nothing else needs to be installed (not even Windhawk).

### Data on each PC (`%LOCALAPPDATA%\IconSwap\`)

| Path | Contents |
|---|---|
| `config.txt` | Programs with a changed icon (format below). |
| `icons\` | A copy of each `.ico` used, named `Program-<md5 8>.ico` (md5 of the **contents**: a different icon gets a different name, so Windows can't show the old one from its cache; applying the **same** `.ico` again reuses the same file). |
| `backup\` | A copy of each original shortcut before it's touched. |
| `IconSwapWatcher.exe`, `IconSwapHost.exe`, `IconSwapShell.dll` | Fixed copies of the background processes (so it works even if IconSwap runs from a USB drive). |
| `gui.txt` | Last folder used to pick an `.ico`. |

### `config.txt` format

```
app|<Name>|<process spec>|<saved .ico path>|keep=1[|pkg=<AppUserModelID>]
link|<shortcut path>|<original icon>|<original index>[|aumid,own,pkgid]
```

- `process spec`: items separated by `;`. `Name` = process name without `.exe`;
  `dir:C:\folder\` = any process whose executable is inside that folder (Steam/Epic games).
- `keep=1`: respect dynamic tray states (see 6.3). `keep=0`: always use our icon.
- `pkg=`: Store app (see 5.1).
- `link` flags: `aumid` = IconSwap added an AppUserModelID to it (see 5) and removes it on restore;
  `own` = shortcut created by IconSwap (Store apps), deleted on restore; `pkgid` = that shortcut has the same
  ID as the package and replaces the app in Start and search (restoring needs administrator, see 5.1).
- An empty original icon means "the program's own icon".

---

## 3. Commands (`iconswap-cli.exe`)

`iconswap-cli` with no arguments shows the help (`check`, `find`, `apply`, `restore`, `list`, `programs`, `uninstall`).
`<program>` can be the shortcut name, the `.exe` name, or the path to a `.lnk`/`.url`/`.exe`.
Tray-only programs can't be found by their display name: use the exe name.

---

## 4. How each place is changed

### 4.1 Start menu, pinned taskbar and desktop
These are **shortcuts**. IconSwap looks for them in:
- `%APPDATA%\Microsoft\Windows\Start Menu` and `%ProgramData%\Microsoft\Windows\Start Menu`
- `%APPDATA%\Microsoft\Internet Explorer\Quick Launch` (includes `User Pinned\TaskBar` = pinned)
- The user's and the public desktop

`.lnk`: `IShellLinkW::SetIconLocation` (through COM, keeps everything else).
`.url` (Steam/Epic games): `IconFile=`/`IconIndex=` are edited in `[InternetShortcut]`.

Then: `SHChangeNotify(SHCNE_UPDATEITEM)` per file, `SHCNE_ASSOCCHANGED`, `ie4uinit.exe -show`, and
`StartMenuExperienceHost.exe` is killed (Windows restarts it by itself; the Start menu keeps its own icon cache).

**Grouping** (which shortcuts are "the same program"): by exactly what they run (`exe + arguments`),
then groups with the same display name are merged. Don't group by process: Riot Client and VALORANT
run the same `RiotClientServices.exe` with different arguments (this was a real bug).

Shortcuts of uninstalled programs aren't listed (the target `.exe` doesn't exist, or the Steam/Epic game
is no longer in any library).

Windows tools are hidden by default (Administrative Tools, System Tools, Accessibility,
Windows PowerShell folders, targets inside `C:\Windows`...). They show up when searching or with the option in the ··· menu.

### 4.2 The real process behind each shortcut (`src\Procs.cs`, `ProcSpec.Resolve`)
| Shortcut | Processes |
|---|---|
| Normal (`program.exe`) | `program` |
| Squirrel (`Update.exe --processStart X.exe`, e.g. Discord) | `X` |
| `RiotClientServices.exe --launch-product=valorant` | `VALORANT-Win64-Shipping;VALORANT` |
| `... --launch-product=league_of_legends` | `League of Legends;LeagueClient;LeagueClientUx` |
| `RiotClientServices.exe` with no arguments (Riot Client) | `RiotClientServices;Riot Client` (service = tray; `Riot Client.exe` Electron = window) |
| `steam://rungameid/N` (also `run/N`, `launch/N`) or `steam.exe -applaunch N` | `dir:<game folder>` (reads `libraryfolders.vdf` and `appmanifest_N.acf`) |
| `com.epicgames.launcher://apps/...` | `dir:<InstallLocation>` (manifests in `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item`) |
| Another launcher with arguments | none (don't touch the launcher) |
| Executables inside `C:\Windows` | none (only shortcuts change). **Exception**: `C:\Windows\System32\DriverStore\` (NVIDIA, AMD, Realtek drivers...) counts as a normal program (`Shortcut.IsWindowsFile`) |

If it guesses wrong, the GUI has **Choose process** (list of processes with an open window).

Fixed blocklist (`LiveIcons.Forbidden`): explorer, dwm, svchost, csrss, winlogon, sihost, ctfmon, conhost,
dllhost, rundll32, mmc, StartMenuExperienceHost, SearchHost, etc. These are never touched.

**Anti-cheat**: a process's path is read with `NtQuerySystemInformation(SystemProcessIdInformation = 0x58)`,
**without opening the process** (like Task Manager). Nothing is ever injected and no memory is read.
Windows only receive `WM_SETICON` (and Store app windows, their AppUserModelID). The tray
component runs only in `explorer.exe`.

### 4.3 Open windows and unpinned taskbar buttons (watcher)
Every 2 s the watcher finds the program's visible windows and sends them `WM_SETICON` (ICON_SMALL and ICON_BIG)
with its own HICON. The taskbar updates the button right away (tested).
- Chromium/Electron apps (Spotify, Discord) **set their icon back** as soon as it changes: if a window
  "fights" twice, it's left alone (avoids flicker). For those apps the shortcut (4.1) or case 5 decides.
- The HICONs live in the watcher process: before destroying them (config change) the windows using them are
  reset (`WM_SETICON NULL`, so they go back to their class icon).

### 4.4 System tray
Two modes:
- **With the tray component** (normal): see section 6. Instant, no flicker, respects states,
  works with protected icons.
- **Without the component (fallback, if `IconSwapHost.exe`/`IconSwapShell.dll` are missing)**: the watcher calls `Shell_NotifyIcon(NIM_MODIFY)` with the program's `hWnd`+`uID`.
  Windows allows this from another process. The `uID` is found by trying 0–64 and some common values on the program's
  windows (including *message-only* ones, `FindWindowEx(HWND_MESSAGE)`). If it isn't found, it retries after 3 s
  (program just opened) and then every 15, 30, 60 s, for 2 min at most (games have no tray icon).
  Once found, it's repeated every 2 s because apps put their icon back (that's why the original shows for a
  moment, e.g. Spotify on mouse hover).
  Icons registered by GUID (`NIF_GUID`: Discord, Vanguard...) have no uID: IconSwap reads their `IconGuid` from
  `NotifyIconSettings` (the entry whose `ExecutablePath` is the program's exe) and sends `NIF_GUID` with one of the
  program's windows. Windows accepts that from another process; with any other GUID it fails.
  When **restoring** without the component, the tray gets the `.exe` icon (approximate); the exact one comes back when the program is reopened.

---

## 5. Programs with their own AppUserModelID (the Riot Client case)

Some apps register an identifier (`SetCurrentProcessExplicitAppUserModelID`, common in Electron,
Store apps, Windows Terminal). For those windows **the taskbar ignores the window icon**
and uses the icon of the shortcut with the same ID; if there isn't one, the `.exe` icon.
Example: Riot Client = `com.riotgames.RiotGames.RiotClient` (it's in `resources\app.asar`).

Automatic fix (watcher, `LiveIcons.FixTaskbarIdentity`):
1. It queries Explorer's internal resolver (the same one the taskbar uses):
   `CLSID 660B90C8-73A9-4B58-8CAE-355B7F55341B`, interface `IApplicationResolver8`
   `DE25675A-72DE-44B4-9373-05170450C140` (Windows 8+, undocumented):
   `GetAppIDForWindow(hwnd, &id, &pinPrevented, &explicit, &embedded)` and `GetBestShortcutForAppID(id, &IShellItem)`.
2. If the ID is explicit:
   - and Windows links it to a shortcut that isn't ours, that shortcut gets our icon (with a backup);
   - and there's no shortcut, `System.AppUserModel.ID` (PKEY `{9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3},5`)
     is written to our Start menu shortcut and `|aumid` is set in the config.
3. The taskbar caches the button icon: the window is **hidden and shown** once (`SW_HIDE`/`SW_SHOWNA`)
   to recreate it. Never while the window is in the foreground (it retries later).
4. Restore removes the added ID and recreates the buttons.

Note: the resolver has a cache; after an ID is removed it may keep reporting the shortcut for a while.

### 5.1 Store apps (Notepad, Microsoft Store, Terminal...)
They have no shortcut: they live in `shell:AppsFolder` with a package AppUserModelID
(e.g. `Microsoft.WindowsNotepad_8wekyb3d8bbwe!App`), and Windows takes their icon from the package
(`C:\Program Files\WindowsApps`, protected).
- **List** (`Core.PackagedApps`): `shell:AppsFolder` is walked with `Shell.Application`, keeping the
  IDs that contain `!`. The package folder comes from `System.AppUserModel.PackageInstallPath` and the executable from
  `AppxManifest.xml` (`<Application Id=… Executable=… EntryPoint=…>`). Apps from the Windows publisher
  (`_cw5n1h2txyewy`: Settings, Backup...) count as Windows tools.
- **Start and search, apps with an execution alias** (`<uap5:ExecutionAlias Alias="notepad.exe">` in the manifest,
  registered in `%LOCALAPPDATA%\Microsoft\WindowsApps\`; `Core.PackageInfo`): IconSwap creates `Start Menu\Programs\<Name>.lnk`
  pointing to **the alias**, with our icon and **the same ID as the package** (flags `own,pkgid`). Windows merges the two
  entries by ID and keeps the shortcut's: search shows **a single** "Notepad" with our icon,
  and the taskbar uses it too (without touching the window). Tested on Win11 26200.
  - The shortcut **can't** point to `explorer.exe shell:AppsFolder\<ID>`: Windows resolves that ID to our
    own shortcut and nothing opens. That's why this is only used for apps with an alias.
  - Start and `SearchHost` take icons from the shell's shortcut cache (`%LOCALAPPDATA%\Microsoft\Windows\Caches\*.verNNN.db`),
    which Windows rewrites **~2.6 s** after any change to a Start menu shortcut (measured). Restarting them earlier
    leaves them with the old icon. `Core.RestartShellUiWhenReady` records the cache state before touching the shortcuts,
    waits for it to change (10 s max) and only then closes `StartMenuExperienceHost` and `SearchHost`: the icon shows up in ~3 s.
    It runs on a non-background thread, so the CLI/GUI don't exit before it finishes. (Win11 app search doesn't use the
    file index: it has its own database, `...\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\LocalState\Search\AppsIndex.db`,
    with no icons; the user's Start menu folder isn't even in the file index.)
  - **Restoring needs administrator**: when the shortcut is deleted, the app disappears from search (the original too)
    until the `WSearch` service is restarted (`net stop/start`). Without rights, Restore warns and leaves that app alone, and
    *Undo all changes* stops without deleting data.
- **Start, apps without an alias**: IconSwap creates a shortcut to `explorer.exe shell:AppsFolder\<ID>`, with our icon and the ID
  `IconSwap.<package ID with . instead of !>` (flag `own`; deleted on restore).
  Start shows **two entries** with the same name (the package's can't be touched): ours is the one with the
  new icon, and it's the one to pin.
- **Taskbar, packaged desktop apps without an alias** (`EntryPoint="Windows.FullTrustApplication"`;
  not needed with the `pkgid` flag): the watcher gives each window the same `IconSwap.…` ID plus `RelaunchCommand`,
  `RelaunchIconResource` and `RelaunchDisplayNameResource` (`SHGetPropertyStoreForWindow`, PKEY
  `{9F4C2855-…},2..5`). The taskbar stops treating it as the package app and uses our icon (tested),
  grouped with our shortcut if it's pinned. If the package's original is pinned, the window shows up separately.
  Restore deletes those properties.
- **UWP apps** (Microsoft Store: they run inside `ApplicationFrameHost`): their button **can't be changed** from
  outside (tried setting the ID on the frame window and recreating the button). Only the Start shortcut changes.

---

## 6. Tray component (`shell\`: `IconSwapShell.dll` + `IconSwapHost.exe`, Rust)

It replaces the old "IconSwap Tray" Windhawk mod (same logic). IconSwap no longer needs Windhawk.

### 6.1 How it works
When a program calls `Shell_NotifyIcon`, `shell32` sends Explorer's `Shell_TrayWnd` window a
`WM_COPYDATA` with `dwData = 1` and a `TRAYNOTIFYDATAW` structure:

```
offset 0   DWORD signature = 0x34753423
offset 4   DWORD message   (NIM_ADD 0, NIM_MODIFY 1, NIM_DELETE 2, ...)
offset 8   NOTIFYICONDATA32:
             +0  cbSize   +4 hWnd (32 bits)   +8 uID   +12 uFlags   +16 uCallbackMessage
             +20 hIcon (32 bits)  ...  +936 guidItem (GUID)
```
On Windows 11 (build 26200) the message is **1484 bytes** (old docs say 964; there are ~520 extra bytes
at the end, probably the executable path). So **never build this message by hand**:
the component only changes the `hIcon` inside the real message and leaves the rest intact.

The component subclasses `Shell_TrayWnd` and, on each tray `WM_COPYDATA` with `NIF_ICON`:
1. Reads `%LOCALAPPDATA%\IconSwap\config.txt` (at most once per second, if it changed).
2. `hWnd` → PID → exe path (`NtQuerySystemInformation`, 30 s cache) → does it match a `spec`?
3. Loads our `.ico` at the same size as the icon the app sent (`LoadImage` + pixel hash, cached,
   never destroyed).
4. Copies the buffer, replaces `hIcon` and calls the original window procedure with the copy.

While it's changing icons it holds the `Local\IconSwapTrayMod` mutex, so the watcher **stops touching the tray**.
If that mutex already exists when it loads (the old Windhawk mod creates it too), the component hooks in but
changes nothing, and takes over the tray as soon as the mod is gone.

**Resending**: for each tray slot the component keeps the program's **last real message**
(the whole buffer, including the 520-byte tail Windows uses to validate the sender), a copy of its
last icon (`CopyIcon`) and its hash. After saving the config, IconSwap posts the registered message
`IconSwapTrayRefresh` to `Shell_TrayWnd`; the component rereads the config and resends each saved message as
`NIM_MODIFY` with `uFlags = NIF_ICON (| NIF_GUID)` and the new icon (or the saved original if it was restored),
calling the original procedure directly (`DefSubclassProc`). This works with programs that **only
send their icon at startup** (Riot Vanguard) and with protected GUID icons.

When applying, IconSwap first sends `TaskbarCreated` to the program's windows (so the component learns its
message even if it loaded after the program started; Windows ignores the repeated `NIM_ADD` this causes)
and ~0.8 s later posts `IconSwapTrayRefresh`.

When the component reloads, what it learned is lost; it learns it again with that same step when applying,
or when Explorer restarts (Windows sends `TaskbarCreated` to everyone).

### 6.2 Loading into Explorer
- `Core.EnsureWatcher` (on apply) copies `IconSwapHost.exe` + `IconSwapShell.dll` to `%LOCALAPPDATA%\IconSwap`,
  creates `shell:startup\IconSwapHost.lnk` and starts it.
- `IconSwapHost.exe` sets a `WH_GETMESSAGE` hook (`SetWindowsHookEx`) **only on the `Shell_TrayWnd` thread**:
  Windows loads the DLL into Explorer and calls `IconSwapHook` on that thread, which pins itself in memory
  (`GetModuleHandleEx`), creates the `Local\IconSwapShell` mutex and subclasses the tray; then the host removes the hook.
  No `CreateRemoteThread`, and no process is opened.
- Every 5 s the host checks whether the tray changed or the mutex is missing (Explorer restarted) and loads it again.
  Every 30 s it checks the config: with no programs twice in a row, it posts `IconSwapShellUnload` (the component removes the
  subclass and frees itself 1 s later with `FreeLibraryAndExitThread`) and exits.
- To replace the DLL (new version) IconSwap stops the host, unloads the component and copies it.
- Footprint: ~1 MB inside Explorer, CPU only when a tray icon arrives.
- Testing without touching Explorer: `shell\target\release\shelltest.exe <a.ico> <b.ico>` creates a fake tray in its
  own process and sends it 1484-byte messages like Windows does (replace, states, refresh, delete).
- Checking that it's loaded: `tasklist /m IconSwapShell.dll` (should list `explorer.exe`).
- *Undo all changes* deletes the old Windhawk mod (`local@iconswap-tray`) (as administrator: HKLM key).

### 6.3 Dynamic states (`keep=1`)
For each tray "slot" (`hWnd+uID` or GUID) the component remembers the pixel hash of the **first icon the
app sends** (= its normal icon). It only replaces icons with that same hash; if the app sends a different one
(Discord call, unread messages...) it's shown as is. If the incoming icon is already ours, it's left alone.
Limitation: if the component loads while the app is already in a special state, that state counts as "normal"
until the app restarts (or Explorer restarts). With `keep=0` it always replaces.

---

## 7. `.ico` checker (`IcoChecker`)
- Reads the ICO directory (`reserved=0`, `type=1`) and each entry (PNG or BMP/DIB), checks that the data is
  inside the file, real vs. declared size, and that Windows can load it (`LoadImage`).
- Errors (can't apply): PNG renamed to `.ico`, invalid header, corrupt images.
- Warnings: missing sizes for the current scale (tray 16, taskbar 24, Start 32, Alt+Tab 48 px × scale),
  no 256 px, non-square images, sizes without a 32-bit version.
- Ideal: **16, 20, 24, 32, 40, 48, 64 and 256 px, all 32-bit**.

---

## 8. Troubleshooting

| Symptom | Likely cause / fix |
|---|---|
| Start menu still shows the old icon | Cache: apply again (restarts the Start menu). With the same `.ico` the saved file keeps its name; if it persists, `apply ... --restart-explorer` or sign out. |
| "Access denied" on some shortcuts | They're in `C:\ProgramData`: run IconSwap as administrator. |
| The taskbar (open program, not pinned) doesn't change | Right process? (*Choose process*). If the app has its own AppUserModelID, see section 5 (the watcher must be running; the button refreshes when the window isn't in the foreground). |
| The tray goes back to the original for a moment / doesn't change in Discord and GUID apps | The component isn't loaded (section 6.2: `tasklist /m IconSwapShell.dll`, is `IconSwapHost.exe` running?). If the old Windhawk mod is present, it takes over. |
| A program updated and lost its icon | It recreated its shortcut: apply again. |
| The background processes aren't running | `IconSwapWatcher.lnk` and `IconSwapHost.lnk` must exist in shell:startup. They're created when applying. `iconswap-cli list` says whether the watcher is running. |
| Microsoft Store doesn't change on the taskbar | It's UWP: not possible (section 5.1). |
| I want the PC back as it was | ··· menu → *Undo all changes* (or `iconswap-cli uninstall`); then delete the folder. |

Manual uninstall (if IconSwap can't be opened):
1. Restore shortcuts from `%LOCALAPPDATA%\IconSwap\backup\` (original copies). Delete the shortcuts flagged `own`.
2. Delete `shell:startup\IconSwapWatcher.lnk` and `IconSwapHost.lnk`, end `IconSwapWatcher.exe` and `IconSwapHost.exe`,
   sign out (unloads the component from Explorer) and delete `%LOCALAPPDATA%\IconSwap`.
3. If an AppUserModelID was added to a shortcut (`|aumid` in the config), the backed-up copy in `backup\` doesn't have it.

---

## 9. Source code (`src\`)

| File | Contents |
|---|---|
| `Core.cs` | Shared by the 3 C# `.exe` files: Win32 (`Native`), shortcuts (`Shortcut`), `Taskbar` (AppUserModelID of shortcuts and windows, resolver), `Store` (config, backups), `IcoChecker`, `LiveIcons` (fallback tray, `WM_SETICON`, taskbar identity, component state). |
| `Procs.cs` | `ProcSpec`: resolving launchers, Steam/Epic, running processes (one snapshot per second, no handles opened). |
| `Ops.cs` | `Core` (GUI and CLI): listing (shortcuts, tray, Store apps), finding, applying, restoring, uninstalling, background processes. |
| `Gui.cs` | GUI. |
| `Cli.cs` | Commands. |
| `Watcher.cs` | Watcher loop (every 2 s; mutex `Local\IconSwapWatcher`; exits by itself if no programs with a process are left). |
| `shell\src\lib.rs` | `IconSwapShell.dll`: tray inside Explorer (section 6). |
| `shell\src\host.rs` | `IconSwapHost.exe`: loading and reloading the component. |
| `shell\src\win.rs` | Windows functions declared by hand (no crates). |
| `shell\src\shelltest.rs` | Test with a fake tray. |

See `build.bat` for which files go into each `.exe`. The app icon is `src\app.ico`.
Testing the GUI without showing windows (if someone is playing a game): off-screen forms + `DrawToBitmap`.

---

## 10. History of problems found (so they don't happen again)
1. **False 4/8-bit warning**: Windows uses the 32-bit version if there is one, so only warn if a size is missing it.
2. **Spotify/Electron fight `WM_SETICON`**: detect it and stop insisting (flicker).
3. **VALORANT**: the shortcut runs `RiotClientServices --launch-product=valorant`; it was grouped with Riot Client and
   the client's tray was changed instead of the game's. Fix: group by exe+arguments and resolve launchers.
4. **Tray icon that comes back on mouse hover / dynamic states**: Windhawk mod.
5. **1484-byte `TRAYNOTIFYDATA` on Win11**: never build it; change the real one.
6. **Riot Client on the taskbar**: window from `Riot Client.exe` (another process) + its own AppUserModelID,
   see section 5.
7. **Riot Vanguard didn't show up** (it has no shortcuts): the list now adds the programs from
   `HKCU\Control Panel\NotifyIconSettings` (everything that has ever had a tray icon) as "Tray only";
   paths can come as `{known folder GUID}\...`.
8. **Vanguard's icon didn't change**: `vgtray` only sends its icon at startup, and on `TaskbarCreated`
   it sends a `NIM_ADD` that Windows ignores (already exists). Fix: the mod keeps the last real message and resends it (v1.1).
9. **The "NVIDIA Settings" tray icon didn't change**: two processes register it with the same uID 1051:
   `nvcontainer.exe` (NVIDIA App) and `NVDisplay.Container.exe` (driver, in `System32\DriverStore`). Since the latter
   is inside `C:\Windows`, it was hidden from the list and from *Choose process*, and only `nvcontainer` was set up.
   Fix: `DriverStore` no longer counts as "Windows"; recommended spec: `nvcontainer;NVDisplay.Container`.
   On a new PC the list showed each process as its own tray entry, so changing one left the icon as it was.
   `ProcSpec.TraySpec` now pairs them into a single "NVIDIA Settings" entry.
10. **Uninstalled programs showed up** (seen on another Win11 PC): their shortcuts stay in the Start menu or
    desktop. Fix: shortcuts pointing to an `.exe` that no longer exists are skipped (section 4.1).
11. **It depended on Windhawk** for a proper tray: own component in Rust (section 6). First attempt: with
    the Windhawk mod active the component didn't hook in, so it never got the unload order either.
    Now it always hooks in and only changes icons if nothing else does.
12. **Notepad and Microsoft Store didn't show up** (packaged apps, no shortcut): section 5.1.
13. **The original Notepad stayed in search** with its icon, and IconSwap's showed up separately. Fix: a shortcut with the
    same package ID that opens the app through its alias (section 5.1). Learned while testing: with
    `explorer shell:AppsFolder\ID` as the target nothing opens (it resolves to itself); restarting `SearchHost`
    right away isn't enough; and removing the shortcut drops the app from search until `WSearch` restarts (administrator).
14. **Copies of a shortcut went blank after restoring**: the user copied the Notepad shortcut to the desktop;
    the copy wasn't in the config and still pointed to the saved `.ico`, which is deleted on restore.
    Fix: `Core.RestoreCopies`. On restore it looks in Start, the taskbar and the desktop for shortcuts that still point to
    that `.ico` and gives them the icon of the shortcut they were copied from (same exe + arguments), the icon of the
    package `.exe` for a Store app (`Core.PackageExe`; the path includes the version, so it breaks if the app updates), or
    the program's. With no icon of its own, a shortcut to the alias or with the package ID shows the generic icon, not the
    app's (tested). Copies outside those folders (e.g. Documents) aren't found.
15. **Notepad's icon took ~20 s to change in search**: Start and search were restarted right away,
    before Windows updated its shortcut cache (~2.6 s), so they reread the old icon; only the safety
    restart at 20 s fixed it. Fix: wait for that cache to change and restart then (section 5.1). Ruled out:
    `ISearchCatalogManager2::PrioritizeMatchingURLs` returns `0x80040D07` and that folder isn't in the index.
16. **Steam's pinned taskbar icon didn't change** (the pinned shortcut already had the new icon):
    `SHChangeNotify(SHCNE_UPDATEITEM)` with the **path** doesn't reach the taskbar. `Native.NotifyItemChanged` now also sends
    `SHCNE_UPDATEITEM` and `SHCNE_ATTRIBUTES` with the shortcut's **ID list** (`ILCreateFromPathW`): with that it changed
    right away, without restarting Explorer (tested; which of the two notifications is enough wasn't isolated).
17. **A shortcut copied to the desktop while IconSwap was open didn't change**: the GUI builds the program list when it
    opens and `Core.Apply` used those shortcuts. Fix: `Apply` searches again for shortcuts that run the same thing (`LaunchKey`) and adds them.
    If the copy already had our `.ico`, its original is taken from the shortcut it was copied from (otherwise it would go blank).
18. **After an update the old background processes kept running**: the copies in `%LOCALAPPDATA%\IconSwap` were only
    replaced when an icon was applied. Fix: the GUI calls `Core.EnsureWatcher` when it opens if there are changed icons,
    which swaps any copy whose bytes differ from the ones next to `IconSwap.exe`.
19. **NVIDIA's tray icon didn't change on PCs without the old Windhawk mod**: `IconSwapShell.dll` only replaces icons it sees
    being sent, and it loads a few seconds after the first change, logon or an Explorer restart, when NVIDIA has already sent its icon.
    `TaskbarCreated` doesn't help there, because NVIDIA doesn't answer it. Fix: each time the component becomes active on a new tray window,
    and on every apply, IconSwap also changes the icon directly with `NIM_MODIFY`, trying the uIDs Windows keeps in `NotifyIconSettings`.
    These messages carry `NIF_REALTIME` (harmless without a balloon) so the component knows they come from IconSwap: on apply it puts
    the custom icon; on restore IconSwap sends the exe's icon and the component swaps in the program's real one if it ever saw it.
20. **Riot Vanguard's tray icon didn't change on another PC**: there `vgtray` doesn't answer `TaskbarCreated` (after an Explorer
    restart its icon doesn't come back), so the component never sees its message and can't resend it. Its icon is registered by GUID,
    so the direct change from item 19 (uIDs only) didn't reach it either. Fix: the direct change also tries the `IconGuid` values
    Windows keeps in `NotifyIconSettings` for that exe (section 4.4).
