// IconSwapWatcher.exe: vigilante sin ventana que mantiene los iconos de bandeja, ventanas y barra de tareas
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace IconSwap
{
    static class Watcher
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\IconSwapWatcher", out created))
            {
                if (!created) return;
                Native.DpiAware();
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                var live = new LiveIcons();
                DateTime stamp = DateTime.MinValue;
                var apps = new List<AppEntry>();
                int emptyTicks = 0;
                while (true)
                {
                    try
                    {
                        var t = File.GetLastWriteTimeUtc(Store.ConfigPath); // 1601 si no existe
                        if (t != stamp)
                        {
                            stamp = t;
                            foreach (var a in apps) live.Forget(a.Icon);
                            apps = Store.Load().Where(a => !string.IsNullOrEmpty(a.Proc) && File.Exists(a.Icon)).ToList();
                        }
                        if (apps.Count == 0) { if (++emptyTicks > 5) return; } else emptyTicks = 0;
                        // Con el componente de bandeja activo la maneja el Explorador: aqui solo ventanas y barra de tareas
                        bool mod = LiveIcons.TrayModActive();
                        bool configChanged = false;
                        foreach (var a in apps)
                        {
                            var h = live.IconsFor(a.Icon);
                            if (h == null) continue;
                            if (!mod) live.ApplyTray(a.Proc, h[0], false);
                            live.ApplyWindows(a.Proc, h[0], h[1]);
                            if (a.Package != null) LiveIcons.ApplyPackageIdentity(a);
                            else if (live.FixTaskbarIdentity(a)) configChanged = true;
                        }
                        if (configChanged)
                        {
                            // Guardar sin recargar (asi no se sueltan los iconos que estan en uso)
                            var fresh = Store.Load();
                            foreach (var a in apps)
                            {
                                var f = fresh.FirstOrDefault(x => x.Name == a.Name);
                                if (f != null) f.Links = a.Links;
                            }
                            Store.Save(fresh);
                            stamp = File.GetLastWriteTimeUtc(Store.ConfigPath);
                        }
                    }
                    catch { }
                    Thread.Sleep(2000);
                }
            }
        }
    }
}
