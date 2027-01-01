using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace IconSwap
{
    enum Lvl { Info, Ok, Warn, Err }

    class Match
    {
        public string Name, Proc;
        public List<Shortcut> Links = new List<Shortcut>();
        public AppEntry Custom;
        public bool Keep = true;
        public string TrayExe;
        public string Package;
        public string Alias;
        public bool IsSystem
        {
            // Publisher cw5n1h2txyewy is Windows itself (Settings, Backup...)
            get { return Package != null ? Package.Contains("_cw5n1h2txyewy!") : Links.Count > 0 && Links.All(l => l.IsSystem); }
        }
        public string Places
        {
            get
            {
                if (TrayExe != null && Links.Count == 0) return "Tray only";
                if (Package != null && Links.Count == 0) return "Store app";
                var p = Links.Select(l => Core.Place(l.Path)).Distinct().ToList();
                var order = new[] { "Start menu", "Taskbar", "Desktop" };
                return string.Join(", ", order.Where(p.Contains).Select(x => x == "Start menu" ? "Start" : x == "Taskbar" ? "Taskbar" : x));
            }
        }

        public void Attach(AppEntry custom)
        {
            Custom = custom;
            if (custom != null && !string.IsNullOrEmpty(custom.Proc)) Proc = custom.Proc;
        }
    }

    class ApplyResult { public int Ok, Fail, Tray; public string Name; }

    static class Core
    {
        public static Action<Lvl, string> Log = delegate { };

        static readonly string[] Folders = {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        };

        public static List<Shortcut> AllShortcuts()
        {
            var list = new List<Shortcut>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in Folders.Where(f => !string.IsNullOrEmpty(f) && Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (var f in SafeFiles(root))
                {
                    if (!seen.Add(f)) continue;
                    try { list.Add(Shortcut.Read(f)); } catch { }
                }
            return list;
        }

        static IEnumerable<string> SafeFiles(string root)
        {
            var stack = new Stack<string>(); stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                string[] files = new string[0], dirs = new string[0];
                try { files = Directory.GetFiles(d); dirs = Directory.GetDirectories(d); } catch { }
                foreach (var f in files) if (f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) yield return f;
                foreach (var s in dirs) stack.Push(s);
            }
        }

        public static string Place(string p)
        {
            if (p.IndexOf(@"\TaskBar\", StringComparison.OrdinalIgnoreCase) >= 0) return "Taskbar";
            if (p.IndexOf(@"\Quick Launch\", StringComparison.OrdinalIgnoreCase) >= 0) return "Taskbar (internal)";
            if (p.IndexOf(@"\Start Menu\", StringComparison.OrdinalIgnoreCase) >= 0) return "Start menu";
            if (p.IndexOf(@"\Desktop\", StringComparison.OrdinalIgnoreCase) >= 0) return "Desktop";
            return "Other";
        }

        public static string Safe(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Replace('|', '_'); }

        static readonly Regex Junk = new Regex(
            @"uninstall|desinstal|\buninst|readme|l[eé]eme|\bhelp\b|ayuda|manual|website|sitio web|release notes|documentation|license", RegexOptions.IgnoreCase);

        static string SpecOf(IEnumerable<Shortcut> links) { return ProcSpec.Clean(ProcSpec.Join(links.Select(ProcSpec.Resolve))); }

        public static Shortcut BestOf(List<Shortcut> links)
        {
            return links.OrderBy(l => Place(l.Path) == "Start menu" ? 0 : Place(l.Path) == "Taskbar" ? 1 : 2).ThenBy(l => l.Name.Length).First();
        }

        static bool Useful(Shortcut s)
        {
            if (Junk.IsMatch(s.Name)) return false;
            if (s.Kind == "url")
            {
                if (s.Target.StartsWith("http", StringComparison.OrdinalIgnoreCase) || s.Target.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return false;
                bool store = s.Target.StartsWith("steam:", StringComparison.OrdinalIgnoreCase) || s.Target.StartsWith("com.epicgames.launcher:", StringComparison.OrdinalIgnoreCase);
                return !store || ProcSpec.Resolve(s) != null;
            }
            if (s.Target == "") return true; // advertised shortcuts (Office, etc.)
            var ext = Path.GetExtension(s.Target).ToLowerInvariant();
            if (ext != ".exe" && ext != ".bat" && ext != ".cmd" && ext != ".msc") return false;
            return File.Exists(Environment.ExpandEnvironmentVariables(s.Target));
        }

        public static List<Match> Programs()
        {
            var all = AllShortcuts().Where(Useful).ToList();
            var apps = Store.Load();
            var own = new HashSet<string>(apps.Where(a => a.Package != null).SelectMany(a => a.Links.Where(l => l.Own).Select(l => l.Path)), StringComparer.OrdinalIgnoreCase);
            var pkgLinks = all.Where(s => s.Args.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase) || own.Contains(s.Path)).ToList();
            all = all.Except(pkgLinks).ToList();
            var result = new List<Match>();
            var groups = new List<List<Shortcut>>();
            foreach (var g in all.GroupBy(s => s.LaunchKey))
            {
                var links = g.ToList();
                var name = BestOf(links).Name;
                var same = groups.FirstOrDefault(x => BestOf(x).Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (same != null) same.AddRange(links); else groups.Add(links);
            }
            foreach (var links in groups)
            {
                if (!links.Any(l => { var p = Place(l.Path); return p == "Start menu" || p == "Taskbar" || p == "Desktop"; })) continue;
                var m = new Match { Name = BestOf(links).Name, Proc = SpecOf(links), Links = links };
                m.Attach(apps.FirstOrDefault(a => a.Links.Any(x => links.Any(l => l.Path.Equals(x.Path, StringComparison.OrdinalIgnoreCase))))
                         ?? apps.FirstOrDefault(a => a.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase)));
                result.Add(m);
            }
            foreach (var p in PackagedApps())
            {
                string name = Safe(p[0]).Trim();
                if (result.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                var m = new Match { Name = name, Package = p[1], Proc = ProcSpec.Clean(p[2]), Alias = p[3] == "" ? null : p[3] };
                var entry = apps.FirstOrDefault(a => a.Package == p[1]);
                m.Links = pkgLinks.Where(s => s.Args.Trim().Equals(AppsFolder + p[1], StringComparison.OrdinalIgnoreCase)
                                           || (entry != null && entry.Links.Any(l => l.Own && l.Path.Equals(s.Path, StringComparison.OrdinalIgnoreCase)))).ToList();
                m.Attach(entry);
                result.Add(m);
            }
            var covered = new HashSet<string>(result.SelectMany(r => ProcSpec.Items(r.Proc)).Where(x => !x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
            var dirs = result.SelectMany(r => ProcSpec.Items(r.Proc)).Where(x => x.StartsWith("dir:", StringComparison.OrdinalIgnoreCase)).Select(x => x.Substring(4)).ToList();
            foreach (var pair in TrayApps())
            {
                string exe = pair[0], tooltip = pair[1];
                string proc = Path.GetFileNameWithoutExtension(exe);
                if (covered.Contains(proc) || dirs.Any(d => exe.StartsWith(d, StringComparison.OrdinalIgnoreCase)) || LiveIcons.IsForbidden(proc)) continue;
                string spec = ProcSpec.TraySpec(proc);
                foreach (var p in ProcSpec.Items(spec)) covered.Add(p);
                string name = proc;
                try
                {
                    var vi = FileVersionInfo.GetVersionInfo(exe);
                    if (!string.IsNullOrWhiteSpace(vi.FileDescription)) name = vi.FileDescription.Trim();
                    else if (!string.IsNullOrWhiteSpace(vi.ProductName)) name = vi.ProductName.Trim();
                }
                catch { }
                if ((name.Equals(proc, StringComparison.OrdinalIgnoreCase) || spec != proc) && !string.IsNullOrWhiteSpace(tooltip)) name = tooltip.Trim();
                if (name.Equals("Vanguard Tray", StringComparison.OrdinalIgnoreCase)) name = "Riot Vanguard";
                if (result.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) name += " (" + proc + ")";
                var m = new Match { Name = Safe(name).Trim(), Proc = spec, TrayExe = exe };
                m.Attach(apps.FirstOrDefault(a => a.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))
                         ?? apps.FirstOrDefault(a => a.Links.Count == 0 && (string.Equals(a.Proc, proc, StringComparison.OrdinalIgnoreCase) || string.Equals(a.Proc, spec, StringComparison.OrdinalIgnoreCase))));
                result.Add(m);
            }
            return result.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // process is "" for UWP (its taskbar button can't be changed), alias is "" if there's none
        const string AppsFolder = "shell:AppsFolder\\";

        static List<string[]> PackagedApps()
        {
            var list = new List<string[]>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object shell = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (object item in (System.Collections.IEnumerable)Call(Call(shell, "NameSpace", "shell:AppsFolder"), "Items"))
                {
                    string id = Get(item, "Path") as string, name = Get(item, "Name") as string;
                    if (id == null || name == null || id.IndexOf('!') < 0 || id.StartsWith("{")) continue;
                    var dir = Call(item, "ExtendedProperty", "System.AppUserModel.PackageInstallPath") as string;
                    if (string.IsNullOrEmpty(dir) || !seen.Add(id)) continue;
                    var info = PackageInfo(dir, id.Substring(id.IndexOf('!') + 1));
                    list.Add(new[] { name, id, info[0], info[1] });
                }
            }
            catch { }
            finally { if (shell != null) Marshal.ReleaseComObject(shell); }
            return list;
        }

        static object Call(object o, string method, params object[] args) { return o.GetType().InvokeMember(method, System.Reflection.BindingFlags.InvokeMethod, null, o, args); }
        static object Get(object o, string prop) { return o.GetType().InvokeMember(prop, System.Reflection.BindingFlags.GetProperty, null, o, null); }

        // {process ("" for UWP), alias path ("" if none)}
        static string[] PackageInfo(string dir, string appId)
        {
            try
            {
                var app = System.Xml.Linq.XDocument.Load(Path.Combine(dir, "AppxManifest.xml")).Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "Application" && (string)e.Attribute("Id") == appId);
                if (app == null) return new[] { "", "" };
                string proc = (string)app.Attribute("EntryPoint") == "Windows.FullTrustApplication"
                    ? Path.GetFileNameWithoutExtension((string)app.Attribute("Executable") ?? "") : "";
                string alias = app.Descendants().Where(e => e.Name.LocalName == "ExecutionAlias")
                    .Select(e => (string)e.Attribute("Alias")).FirstOrDefault(a => !string.IsNullOrEmpty(a));
                string path = alias == null ? "" : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps", alias);
                return new[] { proc, path != "" && File.Exists(path) ? path : "" };
            }
            catch { return new[] { "", "" }; }
        }

        // With an alias the shortcut takes the package's ID and replaces the app in Start and search.
        // It has to launch the alias: shell:AppsFolder\ID would resolve back to this shortcut.
        static Shortcut CreatePackageLink(string name, string package, string icon, string alias)
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string path = Path.Combine(dir, Safe(name) + ".lnk");
            if (File.Exists(path)) path = Path.Combine(dir, Safe(name) + " (IconSwap).lnk");
            var link = (IShellLinkW)new ShellLinkCo();
            try
            {
                if (alias != null) link.SetPath(alias);
                else
                {
                    link.SetPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                    link.SetArguments(AppsFolder + package);
                }
                link.SetIconLocation(icon, 0);
                link.SetDescription(name);
                Taskbar.SetNewLinkAppId(link, alias != null ? package : Taskbar.PackageAppId(package));
                ((IPersistFile)link).Save(path, true);
            }
            finally { Marshal.ReleaseComObject(link); }
            Native.NotifyItemChanged(path);
            return Shortcut.Read(path);
        }

        public static bool IsAdmin
        {
            get { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
        }

        // Removing a same-ID shortcut drops the app from search until WSearch restarts (admin)
        static void RestartSearchService()
        {
            foreach (var args in new[] { "stop WSearch /y", "start WSearch" })
                try { var p = Process.Start(new ProcessStartInfo("net.exe", args) { CreateNoWindow = true, UseShellExecute = false }); p.WaitForExit(30000); } catch { }
        }

        // Windows rewrites this cache ~2.6 s after a Start shortcut changes; Start and search read icons from it
        static readonly string ShellCaches = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Caches");
        static string ShellCacheStamp()
        {
            try { return string.Join("|", new DirectoryInfo(ShellCaches).GetFiles("*.db").OrderBy(f => f.Name).Select(f => f.Name + "@" + f.LastWriteTimeUtc.Ticks)); }
            catch { return ""; }
        }

        // Restarting Start before the cache updates reloads the old icon, so wait for it (10 s max).
        // Take the stamp before touching any shortcut.
        static void RestartShellUiWhenReady(string stamp, bool search)
        {
            var t = new Thread(() =>
            {
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 10000 && ShellCacheStamp() == stamp) Thread.Sleep(100);
                Thread.Sleep(300);
                foreach (var name in search ? new[] { "StartMenuExperienceHost", "SearchHost" } : new[] { "StartMenuExperienceHost" })
                    foreach (var p in Process.GetProcessesByName(name)) { try { p.Kill(); } catch { } }
            });
            t.IsBackground = false;
            t.Start();
        }

        static readonly Dictionary<string, Environment.SpecialFolder> KnownFolders = new Dictionary<string, Environment.SpecialFolder>(StringComparer.OrdinalIgnoreCase) {
            { "{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.SpecialFolder.ProgramFiles },
            { "{905E63B6-C1BF-494E-B29C-65B732D3D21A}", Environment.SpecialFolder.ProgramFiles },
            { "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.SpecialFolder.ProgramFilesX86 },
            { "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.SpecialFolder.Windows },
            { "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", Environment.SpecialFolder.System },
            { "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", Environment.SpecialFolder.SystemX86 },
            { "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}", Environment.SpecialFolder.LocalApplicationData },
            { "{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}", Environment.SpecialFolder.ApplicationData },
        };

        static List<string[]> TrayApps()
        {
            var list = new List<string[]>();
            try
            {
                using (var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                {
                    if (root == null) return list;
                    foreach (var k in root.GetSubKeyNames())
                        using (var s = root.OpenSubKey(k))
                        {
                            var p = s == null ? null : s.GetValue("ExecutablePath") as string;
                            if (string.IsNullOrEmpty(p)) continue;
                            if (p.StartsWith("{"))
                            {
                                int end = p.IndexOf('}');
                                Environment.SpecialFolder f;
                                if (end < 0 || !KnownFolders.TryGetValue(p.Substring(0, end + 1), out f)) continue;
                                p = Environment.GetFolderPath(f) + p.Substring(end + 1);
                            }
                            if (!p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(p) || Shortcut.IsWindowsFile(p)) continue;
                            if (p.IndexOf(@"\Temp\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            list.Add(new[] { p, s.GetValue("InitialTooltip") as string ?? "" });
                        }
                }
            }
            catch { }
            return list;
        }

        public static Match Find(string query)
        {
            var all = AllShortcuts().Where(s => !s.Args.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)).ToList();
            var m = new Match();
            Shortcut seed = null;
            string q = query.Trim().Trim('"');

            if (File.Exists(q) && (q.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || q.EndsWith(".url", StringComparison.OrdinalIgnoreCase)))
                seed = Shortcut.Read(Path.GetFullPath(q));
            else if (File.Exists(q) && q.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                seed = new Shortcut { Path = q, Target = Path.GetFullPath(q), Kind = "exe" };
            else
            {
                string qn = q.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? q.Substring(0, q.Length - 4) : q;
                var exact = all.Where(s => s.Name.Equals(qn, StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 0) exact = all.Where(s => string.Equals(ProcSpec.Resolve(s), qn, StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 0)
                {
                    var partial = all.Where(s => s.Name.IndexOf(qn, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    var groups = partial.GroupBy(s => s.LaunchKey).ToList();
                    if (groups.Count == 1) exact = partial;
                    else if (groups.Count > 1)
                    {
                        Log(Lvl.Warn, "Several programs match \"" + q + "\". Be more specific:");
                        foreach (var g in groups) Log(Lvl.Info, "   - " + g.First().Name + "   (" + g.First().Path + ")");
                        return null;
                    }
                }
                if (exact.Count > 0) seed = exact[0];
                else
                {
                    var other = Programs().Where(p => (p.TrayExe != null || p.Package != null) && (p.Name.IndexOf(qn, StringComparison.CurrentCultureIgnoreCase) >= 0 || string.Equals(p.Proc, qn, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (other.Count == 1)
                    {
                        Log(Lvl.Info, "\"" + other[0].Name + "\" " + (other[0].Package != null ? "is a Store app." : "has no shortcuts: only its tray icon will change."));
                        return other[0];
                    }
                    if (ProcSpec.Pids(qn).Count > 0) { m.Name = qn; m.Proc = qn; Log(Lvl.Warn, "No shortcuts for \"" + q + "\", but it's running: only its tray/windows will change."); return m; }
                    Log(Lvl.Err, "Found no shortcut or program named \"" + q + "\".");
                    return null;
                }
            }

            m.Name = seed.Kind == "exe" ? Path.GetFileNameWithoutExtension(seed.Target) : seed.Name;
            string key = seed.Kind == "exe" ? null : seed.LaunchKey;
            string exeTarget = seed.Kind == "exe" ? seed.Target : null;
            foreach (var s in all)
            {
                bool same = (key != null && s.LaunchKey == key)
                         || (exeTarget != null && s.Kind == "lnk" && s.Target.Equals(exeTarget, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(s.Args))
                         || s.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase);
                if (same) m.Links.Add(s);
            }
            if (seed.Kind != "exe" && !m.Links.Any(l => l.Path.Equals(seed.Path, StringComparison.OrdinalIgnoreCase))) m.Links.Add(seed);
            m.Proc = seed.Kind == "exe" ? ProcSpec.Clean(Path.GetFileNameWithoutExtension(seed.Target)) : SpecOf(m.Links);
            return m;
        }

        public static ApplyResult Apply(string ico, Match m)
        {
            var res = new ApplyResult { Name = m.Name };
            string stamp = ShellCacheStamp();
            ico = Path.GetFullPath(ico);
            var cleaned = ProcSpec.Clean(m.Proc);
            if (!string.IsNullOrEmpty(m.Proc) && cleaned != m.Proc) Log(Lvl.Warn, "[!]  Windows processes were ignored: only their shortcuts are changed.");
            m.Proc = cleaned;

            // The GUI list is built when it opens; pick up copies made since then
            var keys = new HashSet<string>(m.Links.Select(l => l.LaunchKey));
            if (keys.Count > 0)
                foreach (var s in AllShortcuts())
                    if (keys.Contains(s.LaunchKey) && !m.Links.Any(l => l.Path.Equals(s.Path, StringComparison.OrdinalIgnoreCase)))
                        m.Links.Add(s);

            // Unique name so Windows can't serve the old icon from its cache
            Directory.CreateDirectory(Store.IconsDir);
            string hash;
            using (var md5 = MD5.Create()) hash = BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(ico))).Replace("-", "").Substring(0, 8).ToLowerInvariant();
            string stored = Path.Combine(Store.IconsDir, Safe(m.Name) + "-" + hash + ".ico");
            if (!File.Exists(stored)) File.Copy(ico, stored);

            var apps = Store.Load();
            var entry = apps.FirstOrDefault(a => a.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))
                     ?? apps.FirstOrDefault(a => a.Links.Any(x => m.Links.Any(l => l.Path.Equals(x.Path, StringComparison.OrdinalIgnoreCase))));
            string oldIcon = entry != null ? entry.Icon : null;
            if (entry == null) { entry = new AppEntry { Name = m.Name }; apps.Add(entry); }
            entry.Proc = m.Proc ?? "";
            entry.Icon = stored;
            entry.Keep = m.Keep;
            entry.Package = m.Package;
            if (m.Package != null && m.Links.Count == 0)
            {
                var own = CreatePackageLink(m.Name, m.Package, stored, m.Alias);
                entry.Links.Add(new LinkEntry { Path = own.Path, Own = true, SameId = m.Alias != null });
                m.Links.Add(own);
            }
            bool sameId = entry.Links.Any(l => l.SameId);

            var changed = new List<string>();
            foreach (var l in m.Links)
            {
                if (!entry.Links.Any(x => x.Path.Equals(l.Path, StringComparison.OrdinalIgnoreCase)))
                {
                    var le = LinkEntry.Of(l);
                    if (le.Icon.StartsWith(Store.IconsDir, StringComparison.OrdinalIgnoreCase))
                    {
                        // Copies that already use our .ico take the original from their twin (our .ico gets deleted)
                        var twin = entry.Links.FirstOrDefault(x => !x.Own && m.Links.Any(s => s.Path.Equals(x.Path, StringComparison.OrdinalIgnoreCase) && s.LaunchKey == l.LaunchKey));
                        le.Icon = twin != null ? twin.Icon : ""; le.Index = twin != null ? twin.Index : 0;
                    }
                    entry.Links.Add(le);
                    Store.Backup(l.Path, Safe(m.Name) + "__" + Place(l.Path).Replace(' ', '_'));
                }
                try { Shortcut.SetIcon(l.Path, stored, 0); res.Ok++; changed.Add(l.Path); Log(Lvl.Ok, "[OK] " + Place(l.Path) + ": " + l.Path); }
                catch (UnauthorizedAccessException) { res.Fail++; Log(Lvl.Err, "[X]  Access denied (run as administrator): " + l.Path); }
                catch (Exception ex) { res.Fail++; Log(Lvl.Err, "[X]  " + l.Path + ": " + ex.Message); }
            }
            Store.Save(apps);

            if (oldIcon != null && !oldIcon.Equals(stored, StringComparison.OrdinalIgnoreCase) && oldIcon.StartsWith(Store.IconsDir, StringComparison.OrdinalIgnoreCase))
                try { File.Delete(oldIcon); } catch { }

            Refresh(changed, false);
            if (changed.Count > 0) RestartShellUiWhenReady(stamp, sameId);
            if (sameId)
            {
                Log(Lvl.Ok, "[OK] Start and search: " + m.Name + " shows up once, with your icon (in about 3 seconds)");
                if (!IsAdmin) Log(Lvl.Warn, "[!]  To restore " + m.Name + " later, open IconSwap as administrator.");
            }

            if (string.IsNullOrEmpty(entry.Proc))
            {
                if (m.Package != null && !sameId) Log(Lvl.Warn, "[..] " + m.Name + " is a UWP app: Windows doesn't allow changing its taskbar icon. To see your icon, open it from the shortcut created in Start, or pin that one.");
                return res;
            }
            if (sameId) LiveIcons.RecreateButtons(entry.Proc);
            else if (m.Package != null) LiveIcons.ApplyPackageIdentity(entry);
            EnsureWatcher();
            string pretty = ProcSpec.Pretty(entry.Proc);
            if (LiveIcons.TrayModActive())
            {
                bool running = ProcSpec.Pids(entry.Proc).Count > 0;
                // TaskbarCreated makes the component learn the real message; the refresh resends it with the new icon
                if (running) { LiveIcons.Nudge(entry.Proc); Thread.Sleep(800); }
                LiveIcons.TrayRefresh();
                if (running)
                {
                    // For programs that don't answer TaskbarCreated (NVIDIA)
                    var live = new LiveIcons();
                    var h = live.IconsFor(stored);
                    if (h != null) live.ApplyTray(entry.Proc, h[0], true);
                    live.Forget(stored);
                }
                res.Tray = running ? 1 : 0;
                if (running) Log(Lvl.Ok, "[OK] Tray: icon changed instantly");
                else Log(Lvl.Info, "[..] " + pretty + ": not open; it will change when it opens.");
            }
            else
            {
                Thread.Sleep(2500);
                var live = new LiveIcons();
                var h = live.IconsFor(stored);
                res.Tray = h == null ? -2 : live.ApplyTray(entry.Proc, h[0], true);
                live.Forget(stored); // Explorer keeps its own copy
                if (res.Tray == 1) Log(Lvl.Ok, "[OK] Tray/window: icon changed (" + pretty + ")");
                else if (res.Tray == 0) Log(Lvl.Info, "[..] " + pretty + ": not open; tray and window will change by themselves when it opens.");
                else Log(Lvl.Warn, "[..] " + pretty + ": open, without its own tray icon; its window is changed.");
            }
            return res;
        }

        public static int Restore(string name)
        {
            var apps = Store.Load();
            var targets = name == null ? apps.ToList() : apps.Where(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (targets.Count == 0 && name != null)
                targets = apps.Where(a => a.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (targets.Count == 0) { Log(Lvl.Warn, "No changed icons" + (name != null ? " for \"" + name + "\"" : "") + "."); return 0; }
            // Deleting a same-ID shortcut needs a WSearch restart (admin); without it, leave these apps alone
            Func<AppEntry, bool> needsSearch = a => a.Links.Any(l => l.SameId && File.Exists(l.Path));
            if (!IsAdmin)
            {
                foreach (var a in targets.Where(needsSearch))
                    Log(Lvl.Warn, "[!]  " + a.Name + ": to restore it, open IconSwap as administrator (otherwise it would disappear from Windows search).");
                targets = targets.Where(a => !needsSearch(a)).ToList();
                if (targets.Count == 0) return 0;
            }
            bool search = targets.Any(needsSearch);
            var changed = new List<string>();
            var all = AllShortcuts();
            string stamp = ShellCacheStamp();
            foreach (var a in targets)
            {
                Log(Lvl.Info, "Restoring " + a.Name + "...");
                foreach (var l in a.Links)
                {
                    if (!File.Exists(l.Path)) continue;
                    if (l.Own)
                    {
                        try { File.Delete(l.Path); changed.Add(l.Path); Log(Lvl.Ok, "[OK] deleted the shortcut IconSwap had created: " + l.Path); }
                        catch (Exception ex) { Log(Lvl.Err, "[X]  " + l.Path + ": " + ex.Message); }
                        continue;
                    }
                    try { Shortcut.SetIcon(l.Path, l.Icon, l.Index); changed.Add(l.Path); Log(Lvl.Ok, "[OK] " + l.Path + (l.Icon == "" ? "  -> program's own icon" : "  -> " + l.Icon)); }
                    catch (Exception ex) { Log(Lvl.Err, "[X]  " + l.Path + ": " + ex.Message); }
                    if (l.Aumid)
                        try { Taskbar.SetLinkAppId(l.Path, null); Log(Lvl.Ok, "[OK] removed the taskbar ID IconSwap had added to " + Path.GetFileName(l.Path)); }
                        catch (Exception ex) { Log(Lvl.Err, "[X]  " + l.Path + ": " + ex.Message); }
                }
                RestoreCopies(a, all, changed);
                if (a.Icon.StartsWith(Store.IconsDir, StringComparison.OrdinalIgnoreCase)) try { File.Delete(a.Icon); } catch { }
                apps.Remove(a);
            }
            Store.Save(apps);

            // After saving, so the watcher and the component don't put the icon back
            bool mod = LiveIcons.TrayModActive();
            if (mod) LiveIcons.TrayRefresh();
            foreach (var a in targets.Where(x => !string.IsNullOrEmpty(x.Proc)))
            {
                var pids = ProcSpec.Pids(a.Proc);
                if (pids.Count == 0) continue;
                foreach (var w in LiveIcons.Windows(pids, false))
                {
                    if (a.Package != null) Taskbar.SetWindowAppId(w, null, null, null, null);
                    Native.SetWindowIcon(w, IntPtr.Zero, IntPtr.Zero);
                }
                LiveIcons.RecreateButtons(a.Proc);
                if (a.Package != null) continue;
                var exe = ProcSpec.ImagePath(pids.First());
                var sm = new IntPtr[1];
                if (exe != null && Native.ExtractIconEx(exe, 0, null, sm, 1) > 0 && sm[0] != IntPtr.Zero)
                {
                    new LiveIcons().ApplyTray(a.Proc, sm[0], true);
                    Native.DestroyIcon(sm[0]);
                }
            }
            if (apps.Count == 0)
            {
                RemoveStartup();
                Log(Lvl.Info, "No changed icons left: IconSwap stops running in the background and no longer starts with Windows.");
            }
            Refresh(changed, false);
            if (search) RestartSearchService();
            if (changed.Count > 0) RestartShellUiWhenReady(stamp, search);
            if (search) Log(Lvl.Ok, "[OK] Windows Search restarted: the original app shows up again (in a few seconds)");
            return targets.Count;
        }

        // User copies of our shortcuts aren't in the config but point at our .ico, which restore deletes
        static void RestoreCopies(AppEntry a, List<Shortcut> all, List<string> changed)
        {
            var known = new HashSet<string>(a.Links.Select(l => l.Path), StringComparer.OrdinalIgnoreCase);
            var copies = all.Where(s => !known.Contains(s.Path) && File.Exists(s.Path)
                                        && string.Equals(s.Icon, a.Icon, StringComparison.OrdinalIgnoreCase)).ToList();
            if (copies.Count == 0) return;
            string pkgExe = a.Package != null ? PackageExe(a.Package) : null;
            foreach (var c in copies)
            {
                var twin = a.Links.Where(l => !l.Own)
                    .FirstOrDefault(l => all.Any(s => s.Path.Equals(l.Path, StringComparison.OrdinalIgnoreCase) && s.LaunchKey == c.LaunchKey));
                string icon = twin != null ? twin.Icon : (pkgExe ?? "");
                int index = twin != null ? twin.Index : 0;
                try { Shortcut.SetIcon(c.Path, icon, index); changed.Add(c.Path); Log(Lvl.Ok, "[OK] copy: " + c.Path + (icon == "" ? "  -> program's own icon" : "  -> " + icon)); }
                catch (Exception ex) { Log(Lvl.Err, "[X]  copy " + c.Path + ": " + ex.Message); }
            }
        }

        // The path includes the version, so it breaks when the app updates
        static string PackageExe(string package)
        {
            object shell = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (object item in (System.Collections.IEnumerable)Call(Call(shell, "NameSpace", "shell:AppsFolder"), "Items"))
                {
                    if (!package.Equals(Get(item, "Path") as string, StringComparison.OrdinalIgnoreCase)) continue;
                    var dir = Call(item, "ExtendedProperty", "System.AppUserModel.PackageInstallPath") as string;
                    if (string.IsNullOrEmpty(dir)) continue;
                    string appId = package.Substring(package.IndexOf('!') + 1);
                    var app = System.Xml.Linq.XDocument.Load(Path.Combine(dir, "AppxManifest.xml")).Descendants()
                        .FirstOrDefault(e => e.Name.LocalName == "Application" && (string)e.Attribute("Id") == appId);
                    var exe = app == null ? null : (string)app.Attribute("Executable");
                    if (string.IsNullOrEmpty(exe)) return null;
                    var path = Path.Combine(dir, exe);
                    return File.Exists(path) ? path : null;
                }
            }
            catch { }
            finally { if (shell != null) Marshal.ReleaseComObject(shell); }
            return null;
        }

        public static bool Uninstall()
        {
            if (Store.Load().Count > 0) Restore(null);
            if (Store.Load().Count > 0)
            {
                Log(Lvl.Err, "[X]  Stopped: some icons couldn't be restored. Open IconSwap as administrator and try again.");
                return false;
            }
            StopBackground();
            RemoveStartup();
            var modErr = RemoveWindhawkMod();
            if (modErr != null) Log(Lvl.Warn, "[!]  Windhawk mod: " + modErr);
            try { if (Directory.Exists(Store.Root)) Directory.Delete(Store.Root, true); Log(Lvl.Ok, "[OK] Deleted IconSwap data (" + Store.Root + ")"); }
            catch (Exception ex) { Log(Lvl.Warn, "[!]  Couldn't delete " + Store.Root + ": " + ex.Message); }
            return true;
        }

        const string ModId = "local@iconswap-tray", ModKey = @"SOFTWARE\Windhawk\Engine\Mods\" + ModId;
        static readonly string WindhawkDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windhawk");

        static string WindhawkIni(string key)
        {
            try
            {
                var m = Regex.Match(File.ReadAllText(Path.Combine(WindhawkDir, "windhawk.ini")), "^" + key + "=(.*)$", RegexOptions.Multiline);
                return m.Success ? m.Groups[1].Value.Trim() : null;
            }
            catch { return null; }
        }
        static string WindhawkData { get { return Environment.ExpandEnvironmentVariables(WindhawkIni("AppDataPath") ?? @"%ProgramData%\Windhawk"); } }

        public static string RemoveWindhawkMod()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ModKey))
                    if (k == null) return null;
                Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(ModKey, false);
                string data = WindhawkData;
                try { File.Delete(Path.Combine(data, "ModsSource", ModId + ".wh.cpp")); } catch { }
                // DLLs may still be loaded in Explorer; delete what we can
                foreach (var dir in new[] { @"Engine\Mods\64", @"Engine\Mods\32", @"Engine\Mods\arm64" })
                {
                    var d = Path.Combine(data, dir);
                    if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, ModId + "_*.dll")) try { File.Delete(f); } catch { }
                }
                Log(Lvl.Ok, "[OK] Windhawk mod \"IconSwap Tray\" uninstalled");
                return null;
            }
            catch (UnauthorizedAccessException) { return "access denied: run as administrator, or remove it from Windhawk"; }
            catch (Exception ex) { return ex.Message; }
        }

        public static void Refresh(List<string> files, bool restartExplorer)
        {
            foreach (var f in files) Native.NotifyItemChanged(f);
            Native.SHChangeNotify(0x08000000 /*SHCNE_ASSOCCHANGED*/, 0x1000 /*SHCNF_FLUSH*/, IntPtr.Zero, IntPtr.Zero);
            try { var p = Process.Start(new ProcessStartInfo("ie4uinit.exe", "-show") { CreateNoWindow = true, UseShellExecute = false }); p.WaitForExit(10000); } catch { }
            foreach (var p in Process.GetProcessesByName("StartMenuExperienceHost")) { try { p.Kill(); } catch { } }
            if (restartExplorer)
            {
                foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
                Thread.Sleep(1500);
                if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe");
            }
        }

        static bool Running(string name) { return Process.GetProcessesByName(name).Length > 0; }
        public static bool WatcherRunning { get { return Running(Store.WatcherName); } }

        static void Stop(string name)
        {
            foreach (var p in Process.GetProcessesByName(name)) { try { p.Kill(); p.WaitForExit(3000); } catch { } }
        }

        static void StopBackground()
        {
            Stop(Store.WatcherName);
            Stop(Store.HostName);
            UnloadShell();
        }

        static void UnloadShell()
        {
            if (!LiveIcons.ShellLoaded()) return;
            LiveIcons.PostTray("IconSwapShellUnload");
            for (int i = 0; i < 30 && LiveIcons.ShellLoaded(); i++) Thread.Sleep(100);
            Thread.Sleep(1500); // the DLL frees itself 1 s later
        }

        static void RemoveStartup()
        {
            foreach (var name in new[] { Store.WatcherName, Store.HostName }) try { File.Delete(Store.StartupLnk(name)); } catch { }
        }

        // Fixed copy so it still works when IconSwap runs from a USB drive
        static bool StartBackground(string name, string description, params string[] extra)
        {
            var files = new[] { name + ".exe" }.Concat(extra).ToList();
            var stale = files.Where(f =>
            {
                string src = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, f), dst = Path.Combine(Store.Root, f);
                return File.Exists(src) && !src.Equals(dst, StringComparison.OrdinalIgnoreCase)
                    && (!File.Exists(dst) || !File.ReadAllBytes(src).SequenceEqual(File.ReadAllBytes(dst)));
            }).ToList();
            if (stale.Count > 0)
            {
                Stop(name);
                if (stale.Contains(Store.ShellDll)) UnloadShell();
                foreach (var f in stale)
                    for (int i = 0; ; i++)
                        try { File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, f), Path.Combine(Store.Root, f), true); break; }
                        catch (IOException) { if (i >= 20) throw; Thread.Sleep(200); }
            }
            string exe = Path.Combine(Store.Root, name + ".exe");
            if (files.Any(f => !File.Exists(Path.Combine(Store.Root, f)))) return false;
            string lnk = Store.StartupLnk(name);
            if (!File.Exists(lnk))
            {
                var link = (IShellLinkW)new ShellLinkCo();
                link.SetPath(exe); link.SetWorkingDirectory(Store.Root); link.SetDescription(description);
                ((IPersistFile)link).Save(lnk, true);
                Marshal.ReleaseComObject(link);
            }
            if (!Running(name)) Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Store.Root, UseShellExecute = true });
            return true;
        }

        public static void EnsureWatcher()
        {
            Directory.CreateDirectory(Store.Root);
            if (!StartBackground(Store.WatcherName, "IconSwap: keeps window and taskbar icons"))
                Log(Lvl.Err, "[X] IconSwapWatcher.exe not found next to IconSwap.exe: windows and tray won't change.");
            bool trayWasActive = LiveIcons.TrayModActive();
            if (!StartBackground(Store.HostName, "IconSwap: instant tray icons", Store.ShellDll))
                Log(Lvl.Warn, "[!]  IconSwapHost.exe and IconSwapShell.dll not found next to IconSwap.exe: the tray is fixed every few seconds.");
            for (int i = 0; i < 30 && !trayWasActive && !LiveIcons.TrayModActive(); i++) Thread.Sleep(100);
        }
    }
}
