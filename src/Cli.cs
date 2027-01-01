// iconswap-cli.exe - version por comandos de IconSwap
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace IconSwap
{
    static class Cli
    {
        static void Color(ConsoleColor c, string s) { var o = Console.ForegroundColor; Console.ForegroundColor = c; Console.WriteLine(s); Console.ForegroundColor = o; }

        static void PrintReport(string path, IcoReport r)
        {
            Console.WriteLine();
            Console.WriteLine("File: " + path + (File.Exists(path) ? "  (" + (new FileInfo(path).Length / 1024.0).ToString("0.#") + " KB)" : ""));
            if (r.Images.Count > 0)
            {
                Console.WriteLine("Images inside the .ico:");
                foreach (var im in r.Images.OrderBy(x => x.W))
                    Console.WriteLine(string.Format("   {0,4}x{1,-4} {2,2}-bit {3}{4}", im.W, im.H, im.Bits, im.Png ? "PNG" : "BMP", im.Problem != null ? "  <- " + im.Problem : ""));
            }
            foreach (var i in r.Info) Console.WriteLine("   " + i);
            foreach (var e in r.Errors) Color(ConsoleColor.Red, "   ERROR: " + e);
            foreach (var w in r.Warnings) Color(ConsoleColor.Yellow, "   WARNING: " + w);
            if (r.Ok && r.Warnings.Count == 0) Color(ConsoleColor.Green, "   Result: PERFECT, the .ico is fine everywhere.");
            else if (r.Ok) Color(ConsoleColor.Yellow, "   Result: USABLE, but check the warnings.");
            else Color(ConsoleColor.Red, "   Result: this .ico CAN'T BE USED.");
        }

        static void PrintMatch(Match m)
        {
            Console.WriteLine("Program: " + m.Name + (m.Proc != null ? "   (tray/window: " + ProcSpec.Pretty(m.Proc) + ")" : "   (no process: shortcuts only)"));
            Console.WriteLine("Shortcuts:");
            foreach (var l in m.Links) Console.WriteLine("   [" + Core.Place(l.Path) + "] " + l.Path);
            if (m.Links.Count == 0) Console.WriteLine("   (none)");
        }

        static int Main(string[] args)
        {
            Native.DpiAware();
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            Core.Log = (lvl, s) => Color(lvl == Lvl.Ok ? ConsoleColor.Green : lvl == Lvl.Warn ? ConsoleColor.Yellow : lvl == Lvl.Err ? ConsoleColor.Red : ConsoleColor.Gray, "   " + s);
            try
            {
                if (args.Length == 0) return Usage();
                string cmd = args[0].ToLowerInvariant();
                var opts = new HashSet<string>(args.Where(a => a.StartsWith("--")).Select(a => a.ToLowerInvariant()));
                var pos = new List<string>(); string proc = null;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i].Equals("--proc", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) { proc = args[++i]; continue; }
                    if (!args[i].StartsWith("--")) pos.Add(args[i]);
                }
                switch (cmd)
                {
                    case "check":
                    {
                        if (pos.Count < 1) return Usage();
                        int bad = 0;
                        foreach (var f in pos) { var r = IcoChecker.Check(f); PrintReport(f, r); if (!r.Ok) bad++; }
                        return bad > 0 ? 2 : 0;
                    }
                    case "find":
                    {
                        if (pos.Count < 1) return Usage();
                        var m = Core.Find(string.Join(" ", pos));
                        if (m != null) PrintMatch(m);
                        return m == null ? 3 : 0;
                    }
                    case "apply":
                    {
                        if (pos.Count < 2) return Usage();
                        string ico = Path.GetFullPath(pos[0]);
                        var r = IcoChecker.Check(ico); PrintReport(ico, r);
                        if (!r.Ok && !opts.Contains("--force")) { Color(ConsoleColor.Red, "\nNothing was applied. Fix the .ico (or use --force)."); return 2; }
                        Console.WriteLine();
                        var m = Core.Find(string.Join(" ", pos.Skip(1)));
                        if (m == null) return 3;
                        if (proc != null) m.Proc = ProcSpec.Clean(proc);
                        PrintMatch(m);
                        var res = Core.Apply(ico, m);
                        if (opts.Contains("--restart-explorer")) Core.Refresh(new List<string>(), true);
                        Console.WriteLine();
                        if (res.Fail == 0) Color(ConsoleColor.Green, "Done: " + m.Name + " now uses " + Path.GetFileName(ico) + " (" + res.Ok + " shortcuts).");
                        else Color(ConsoleColor.Yellow, "Done with " + res.Fail + " error(s).");
                        return res.Fail == 0 ? 0 : 4;
                    }
                    case "restore":
                        if (pos.Count < 1 && !opts.Contains("--all")) return Usage();
                        Core.Restore(opts.Contains("--all") ? null : string.Join(" ", pos));
                        return 0;
                    case "list":
                    {
                        var apps = Store.Load();
                        Console.WriteLine("Watcher: " + (Core.WatcherRunning ? "running" : "stopped"));
                        foreach (var a in apps)
                        {
                            Console.WriteLine("\n" + a.Name + (string.IsNullOrEmpty(a.Proc) ? "" : "   (tray/window: " + ProcSpec.Pretty(a.Proc) + ")") + "\n   icon: " + a.Icon);
                            foreach (var l in a.Links) Console.WriteLine("   [" + Core.Place(l.Path) + "] " + l.Path);
                        }
                        if (apps.Count == 0) Console.WriteLine("No changed icons.");
                        return 0;
                    }
                    case "uninstall":
                        if (!Core.Uninstall()) return 1;
                        Console.WriteLine("Done: IconSwap was uninstalled from this PC (you can delete the program folder).");
                        return 0;
                    case "programs":
                        foreach (var m in Core.Programs()) Console.WriteLine(string.Format("{0,-40} {1,-28} {2}{3}", m.Name, m.Places, m.Proc ?? "-", m.Custom != null ? "  [changed]" : ""));
                        return 0;
                    default: return Usage();
                }
            }
            catch (Exception ex) { Color(ConsoleColor.Red, "Error: " + ex.Message); return 1; }
        }

        static int Usage()
        {
            Console.WriteLine(@"
iconswap-cli  (for the graphical interface open IconSwap.exe)

  check    <file.ico> [...]                checks the .ico sizes/quality
  find     <program>                       shows which shortcuts would change
  apply    <file.ico> <program> [--proc ""A;B;dir:C:\x\""] [--force] [--restart-explorer]
  restore  <program> | --all               goes back to the original icons
  list                                     programs with a changed icon
  programs                                 detected programs
  uninstall                                restores everything and removes background processes and data
");
            return 1;
        }
    }
}
