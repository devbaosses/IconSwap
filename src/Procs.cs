// Que proceso(s) corren realmente detras de un acceso directo (lanzadores: Riot, Steam, Epic, Squirrel...)
// Formato "spec": elementos separados por ';'  ->  "Nombre" (sin .exe)  o  "dir:C:\carpeta\del\juego"
// IMPORTANTE (anti-cheat): nunca se abre un handle a los procesos; la ruta se obtiene con
// NtQuerySystemInformation(SystemProcessIdInformation), igual que el Administrador de tareas.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace IconSwap
{
    static class ProcSpec
    {
        // Acceso directo -> spec
        static readonly Dictionary<string, string> RiotProducts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "valorant", "VALORANT-Win64-Shipping;VALORANT" },
            { "league_of_legends", "League of Legends;LeagueClient;LeagueClientUx" },
            { "bacon", "LoR" },
        };
        static readonly HashSet<string> Launchers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "RiotClientServices", "steam", "EpicGamesLauncher", "Battle.net", "Battle.net Launcher", "EADesktop", "Origin", "UbisoftConnect", "upc", "GalaxyClient", "Playnite.DesktopApp" };

        public static string Resolve(Shortcut s)
        {
            if (s.Kind == "url") return FromUrl(s.Target);
            if (s.Kind != "lnk" || string.IsNullOrEmpty(s.Target) || !s.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            if (Shortcut.IsWindowsFile(s.Target)) return null; // nunca procesos de Windows
            string exe = Path.GetFileNameWithoutExtension(s.Target), args = s.Args ?? "";

            var squirrel = SquirrelExe(args);
            if (squirrel != null) return Path.GetFileNameWithoutExtension(squirrel);

            if (exe.Equals("RiotClientServices", StringComparison.OrdinalIgnoreCase))
            {
                var m = Regex.Match(args, "--launch-product=([\\w\\-]+)", RegexOptions.IgnoreCase);
                if (!m.Success) return "RiotClientServices;Riot Client"; // el propio Riot Client: servicio (bandeja) + interfaz Electron (ventana)
                string spec; return RiotProducts.TryGetValue(m.Groups[1].Value, out spec) ? spec : null;
            }
            if (exe.Equals("steam", StringComparison.OrdinalIgnoreCase))
            {
                var m = Regex.Match(args, "(?:-applaunch\\s+|rungameid/)(\\d+)", RegexOptions.IgnoreCase);
                if (!m.Success) return exe;
                var dir = SteamGameDir(m.Groups[1].Value); return dir != null ? "dir:" + dir : null;
            }
            // Otro lanzador con argumentos: no sabemos que abre -> no tocar el lanzador
            if (Launchers.Contains(exe) && args.Trim() != "") return null;
            return exe;
        }

        // Update.exe --processStart X.exe (Squirrel: Discord, etc.) -> "X.exe", o null
        static readonly Regex Squirrel = new Regex("--processStart\\s+\"?([^\"\\s]+\\.exe)", RegexOptions.IgnoreCase);
        public static string SquirrelExe(string args)
        {
            var m = Squirrel.Match(args ?? "");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string FromUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            var m = Regex.Match(url, "^steam://(?:rungameid|run|launch)/(\\d+)", RegexOptions.IgnoreCase);
            if (m.Success) { var d = SteamGameDir(m.Groups[1].Value); return d != null ? "dir:" + d : null; }
            m = Regex.Match(url, "^com\\.epicgames\\.launcher://apps/([^?]+)", RegexOptions.IgnoreCase);
            if (m.Success) { var d = EpicGameDir(Uri.UnescapeDataString(m.Groups[1].Value)); return d != null ? "dir:" + d : null; }
            return null;
        }

        static string SteamGameDir(string appId)
        {
            try
            {
                string steam = null;
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) if (k != null) steam = k.GetValue("SteamPath") as string;
                if (steam == null) using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")) if (k != null) steam = k.GetValue("InstallPath") as string;
                if (steam == null) return null;
                steam = steam.Replace('/', '\\');
                var libs = new List<string> { steam };
                var vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (System.Text.RegularExpressions.Match lm in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        libs.Add(lm.Groups[1].Value.Replace(@"\\", @"\"));
                foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var acf = Path.Combine(lib, @"steamapps\appmanifest_" + appId + ".acf");
                    if (!File.Exists(acf)) continue;
                    var im = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (!im.Success) continue;
                    var dir = Path.Combine(lib, @"steamapps\common", im.Groups[1].Value);
                    if (Directory.Exists(dir)) return dir.TrimEnd('\\') + "\\";
                }
            }
            catch { }
            return null;
        }

        static string EpicGameDir(string idPart)
        {
            try
            {
                var keys = idPart.Split(new[] { ':', '/' }, StringSplitOptions.RemoveEmptyEntries);
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (!Directory.Exists(dir)) return null;
                foreach (var f in Directory.GetFiles(dir, "*.item"))
                {
                    var t = File.ReadAllText(f);
                    var ids = new[] { "AppName", "CatalogItemId", "MainGameAppName" }.Select(k => Regex.Match(t, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\"")).Where(x => x.Success).Select(x => x.Groups[1].Value).ToList();
                    if (!keys.Any(k => ids.Contains(k, StringComparer.OrdinalIgnoreCase))) continue;
                    var loc = Regex.Match(t, "\"InstallLocation\"\\s*:\\s*\"([^\"]+)\"");
                    if (loc.Success) { var d = loc.Groups[1].Value.Replace(@"\\", @"\").Replace('/', '\\'); if (Directory.Exists(d)) return d.TrimEnd('\\') + "\\"; }
                }
            }
            catch { }
            return null;
        }

        public static List<string> Items(string spec)
        {
            return (spec ?? "").Split(';').Select(x => x.Trim()).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static string Join(IEnumerable<string> items)
        {
            var l = items.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return l.Count == 0 ? null : string.Join(";", l);
        }
        // Quita procesos de Windows / prohibidos
        public static string Clean(string spec)
        {
            return Join(Items(spec).Select(x => x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase) ? x : (x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x.Substring(0, x.Length - 4) : x))
                                   .Where(x => !LiveIcons.IsForbidden(x)
                                            && !(x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase) && Shortcut.IsWindowsFile(x.Substring(4)))));
        }
        public static string Pretty(string spec)
        {
            var items = Items(spec);
            if (items.Count == 0) return "none";
            return string.Join(", ", items.Select(x => x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)
                ? "whatever runs in " + Path.GetFileName(x.Substring(4).TrimEnd('\\')) : x + ".exe"));
        }

        // Procesos en ejecucion que cumplen el spec (sin abrir handles).
        // Una sola foto de los procesos por segundo: el vigilante y la lista preguntan por muchos programas seguidos,
        // y cada Process.GetProcessesByName recorre TODOS los procesos del PC.
        static readonly object snapLock = new object();
        static List<KeyValuePair<uint, string>> snapshot;
        static int snapTick;
        static readonly Dictionary<string, string> pathCache = new Dictionary<string, string>();

        static List<KeyValuePair<uint, string>> Snapshot()
        {
            if (snapshot != null && unchecked(Environment.TickCount - snapTick) < 1000) return snapshot;
            var list = new List<KeyValuePair<uint, string>>();
            foreach (var p in Process.GetProcesses())
            {
                try { if (p.Id > 4) list.Add(new KeyValuePair<uint, string>((uint)p.Id, p.ProcessName)); }
                catch { }
                finally { p.Dispose(); }
            }
            snapTick = Environment.TickCount;
            return snapshot = list;
        }

        public static HashSet<uint> Pids(string spec)
        {
            var set = new HashSet<uint>();
            var items = Items(spec);
            if (items.Count == 0) return set;
            var names = new HashSet<string>(items.Where(x => !x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase) && !LiveIcons.IsForbidden(x)), StringComparer.OrdinalIgnoreCase);
            var dirs = items.Where(x => x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)).Select(x => x.Substring(4).TrimEnd('\\') + "\\").ToList();
            lock (snapLock)
            {
                var procs = Snapshot();
                foreach (var p in procs) if (names.Contains(p.Value)) set.Add(p.Key);
                if (dirs.Count == 0) return set;
                var alive = new HashSet<string>();
                foreach (var p in procs)
                {
                    if (LiveIcons.IsForbidden(p.Value)) continue;
                    string key = p.Key + "|" + p.Value, path; alive.Add(key);
                    if (!pathCache.TryGetValue(key, out path)) { path = ImagePath(p.Key) ?? ""; pathCache[key] = path; }
                    if (path != "" && dirs.Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase))) set.Add(p.Key);
                }
                foreach (var k in pathCache.Keys.Where(k => !alive.Contains(k)).ToList()) pathCache.Remove(k);
            }
            return set;
        }

        // Ruta del ejecutable sin abrir el proceso
        [StructLayout(LayoutKind.Sequential)] struct UNICODE_STRING { public ushort Length, MaximumLength; public IntPtr Buffer; }
        [StructLayout(LayoutKind.Sequential)] struct SYSTEM_PROCESS_ID_INFORMATION { public IntPtr ProcessId; public UNICODE_STRING ImageName; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, ref SYSTEM_PROCESS_ID_INFORMATION info, int len, out int ret);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint QueryDosDevice(string dev, StringBuilder target, int max);

        static Dictionary<string, string> devices;
        static string NtToDos(string nt)
        {
            if (devices == null)
            {
                devices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var drive in Environment.GetLogicalDrives())
                {
                    var letter = drive.Substring(0, 2); var sb = new StringBuilder(512);
                    if (QueryDosDevice(letter, sb, sb.Capacity) > 0) devices[sb.ToString()] = letter;
                }
            }
            foreach (var kv in devices)
                if (nt.StartsWith(kv.Key + "\\", StringComparison.OrdinalIgnoreCase)) return kv.Value + nt.Substring(kv.Key.Length);
            return nt;
        }

        public static string ImagePath(uint pid)
        {
            const int SystemProcessIdInformation = 0x58;
            var buf = Marshal.AllocHGlobal(2048);
            try
            {
                var info = new SYSTEM_PROCESS_ID_INFORMATION { ProcessId = new IntPtr(pid), ImageName = new UNICODE_STRING { Length = 0, MaximumLength = 2048, Buffer = buf } };
                int ret;
                if (NtQuerySystemInformation(SystemProcessIdInformation, ref info, Marshal.SizeOf(info), out ret) != 0) return null;
                return NtToDos(Marshal.PtrToStringUni(buf, info.ImageName.Length / 2));
            }
            catch { return null; }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }
}
