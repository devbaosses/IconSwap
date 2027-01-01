// Base compartida por los 3 .exe: Win32, accesos directos, configuracion, validador de .ico y cambio de iconos en vivo
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace IconSwap
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NOTIFYICONDATA
        {
            public int cbSize; public IntPtr hWnd; public uint uID; public uint uFlags; public uint uCallbackMessage; public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public uint dwState; public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
        }
        public const uint NIM_MODIFY = 1, NIF_ICON = 2;
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA d);
        [DllImport("shell32.dll")] public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint n);

        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadImage(IntPtr hinst, string name, uint type, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr OpenMutex(uint access, bool inherit, string name);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

        public const uint WM_SETICON = 0x80, WM_GETICON = 0x7F, SMTO_ABORTIFHUNG = 2;
        public const uint IMAGE_ICON = 1, LR_LOADFROMFILE = 0x10;
        public const int SM_CXICON = 11, SM_CXSMICON = 49;
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
        public const uint GW_OWNER = 4;

        public static void DpiAware()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }
        public static int Dpi() { try { return (int)GetDpiForSystem(); } catch { return 96; } }

        public static IntPtr LoadIco(string path, int size) { return LoadImage(IntPtr.Zero, path, IMAGE_ICON, size, size, LR_LOADFROMFILE); }

        public static IntPtr GetSmallIcon(IntPtr w)
        {
            IntPtr cur;
            SendMessageTimeout(w, WM_GETICON, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 300, out cur);
            return cur;
        }

        // IntPtr.Zero en ambos: la ventana vuelve al icono de su clase
        public static void SetWindowIcon(IntPtr w, IntPtr small, IntPtr big)
        {
            IntPtr r;
            SendMessageTimeout(w, WM_SETICON, IntPtr.Zero, small, SMTO_ABORTIFHUNG, 300, out r);
            SendMessageTimeout(w, WM_SETICON, new IntPtr(1), big, SMTO_ABORTIFHUNG, 300, out r);
        }

        // Ventana con boton en la barra de tareas. allowOwned: tambien las ventanas con dueno que piden boton (WS_EX_APPWINDOW)
        public static bool IsAppWindow(IntPtr w, bool allowOwned)
        {
            if (!IsWindowVisible(w)) return false;
            long ex = GetWindowLongPtr(w, GWL_EXSTYLE).ToInt64();
            bool app = (ex & WS_EX_APPWINDOW) != 0, tool = (ex & WS_EX_TOOLWINDOW) != 0;
            if (GetWindow(w, GW_OWNER) != IntPtr.Zero) return allowOwned && app;
            return app || !tool;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr ILCreateFromPathW(string path);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr pidl);

        public static void NotifyItemChanged(string path)
        {
            const int SHCNE_UPDATEITEM = 0x2000, SHCNE_ATTRIBUTES = 0x800; const uint SHCNF_IDLIST = 0, SHCNF_PATHW = 5, SHCNF_FLUSH = 0x1000;
            var p = Marshal.StringToHGlobalUni(path);
            try { SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, p, IntPtr.Zero); } finally { Marshal.FreeHGlobal(p); }
            // Los anclados de la barra de tareas no se enteran con la ruta: hace falta el aviso con ID list
            // (comprobado con Steam anclado: solo con la ruta seguia el icono viejo hasta reiniciar el Explorador)
            var pidl = ILCreateFromPathW(path);
            if (pidl == IntPtr.Zero) return;
            try
            {
                SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_IDLIST | SHCNF_FLUSH, pidl, IntPtr.Zero);
                SHChangeNotify(SHCNE_ATTRIBUTES, SHCNF_IDLIST | SHCNF_FLUSH, pidl, IntPtr.Zero);
            }
            finally { ILFree(pidl); }
        }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr fd, uint flags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetHotkey(out short k);
        void SetHotkey(short k);
        void GetShowCmd(out int c);
        void SetShowCmd(int c);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, out int idx);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int idx);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLinkCo { }

    class Shortcut
    {
        public string Path, Target = "", Args = "", Icon = "", Kind; public int IconIndex;

        public static Shortcut Read(string path)
        {
            var s = new Shortcut { Path = path };
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                s.Kind = "url";
                foreach (var line in File.ReadAllLines(path))
                {
                    var l = line.Trim();
                    if (l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) s.Target = l.Substring(4);
                    else if (l.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) s.Icon = l.Substring(9);
                    else if (l.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(10), out s.IconIndex);
                }
                return s;
            }
            s.Kind = "lnk";
            var link = (IShellLinkW)new ShellLinkCo();
            try
            {
                ((IPersistFile)link).Load(path, 0);
                var sb = new StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0); s.Target = sb.ToString();
                sb.Clear(); link.GetArguments(sb, sb.Capacity); s.Args = sb.ToString();
                sb.Clear(); link.GetIconLocation(sb, sb.Capacity, out s.IconIndex); s.Icon = sb.ToString();
            }
            finally { Marshal.ReleaseComObject(link); }
            return s;
        }

        public static void SetIcon(string path, string icon, int index)
        {
            if (path.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                var lines = File.ReadAllLines(path).ToList();
                int sec = lines.FindIndex(l => l.Trim().Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase));
                if (sec < 0) { lines.Insert(0, "[InternetShortcut]"); sec = 0; }
                int end = lines.FindIndex(sec + 1, l => l.TrimStart().StartsWith("["));
                if (end < 0) end = lines.Count;
                for (int i = end - 1; i > sec; i--)
                {
                    var t = lines[i].TrimStart();
                    if (t.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase) || t.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) { lines.RemoveAt(i); end--; }
                }
                if (!string.IsNullOrEmpty(icon)) { lines.Insert(end, "IconIndex=" + index); lines.Insert(end, "IconFile=" + icon); }
                var attr = File.GetAttributes(path);
                if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
                File.WriteAllLines(path, lines, Encoding.Default);
                return;
            }
            var link = (IShellLinkW)new ShellLinkCo();
            try
            {
                var pf = (IPersistFile)link;
                pf.Load(path, 2 /*STGM_READWRITE*/);
                link.SetIconLocation(icon ?? "", index);
                pf.Save(path, true);
            }
            finally { Marshal.ReleaseComObject(link); }
        }

        public string Name { get { return System.IO.Path.GetFileNameWithoutExtension(Path); } }

        // Identidad del acceso: que se ejecuta exactamente (exe + argumentos). Dos accesos con la misma
        // identidad son el mismo programa; mismo exe con distintos argumentos NO (ej. Riot Client vs VALORANT).
        public string LaunchKey
        {
            get
            {
                if (Kind == "url") return "u:" + (Target ?? "").Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(Target)) return "n:" + Name.ToLowerInvariant();
                var squirrel = ProcSpec.SquirrelExe(Args);
                if (squirrel != null) return "p:" + squirrel.ToLowerInvariant();
                return "t:" + Target.ToLowerInvariant() + "|" + System.Text.RegularExpressions.Regex.Replace((Args ?? "").Trim().ToLowerInvariant(), "\\s+", " ");
            }
        }

        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        // Los drivers (System32\DriverStore: NVIDIA, AMD, Realtek...) son de terceros aunque esten dentro de C:\Windows
        static readonly string DriverStore = WinDir + @"System32\DriverStore\";
        public static bool IsWindowsFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var p = Environment.ExpandEnvironmentVariables(path);
            return p.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase) && !p.StartsWith(DriverStore, StringComparison.OrdinalIgnoreCase);
        }

        // Herramientas de Windows / desarrollo que no interesan en la lista principal
        static readonly string[] SystemFolders = { @"\Administrative Tools\", @"\Windows Tools\", @"\Accessibility\", @"\System Tools\", @"\Windows PowerShell\",
                                                   @"\Windows Kits\", @"\Accessories\", @"\Windows Accessories\", @"\Windows Administrative Tools\", @"\Windows Ease of Access\", @"\Windows System\" };
        public bool IsSystem
        {
            get
            {
                if (SystemFolders.Any(f => Path.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)) return true;
                if (Kind == "lnk" && IsWindowsFile(Target)) return true;
                return Target.IndexOf(@"\Windows Kits\", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
    }

    // Programas con AppUserModelID propio (Electron, Riot Client, apps de la Store...): la barra de tareas
    // ignora el icono de su ventana y usa el del acceso directo con ese mismo ID.
    static class Taskbar
    {
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv); void GetParent(out IShellItem ppsi); void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name); void GetAttributes(uint mask, out uint attrs); void Compare(IShellItem psi, uint hint, out int order); }
        // Resolver interno del Explorador (el mismo que usa la barra de tareas), Windows 8+, no documentado
        [ComImport, Guid("DE25675A-72DE-44B4-9373-05170450C140"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationResolver8
        {
            [PreserveSig] int GetAppIDForShortcut(IShellItem si, [MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetAppIDForShortcutObject(IntPtr link, IShellItem si, [MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetAppIDForWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] out string id, out int pinPrevented, out int explicitId, out int embedded);
            [PreserveSig] int GetAppIDForProcess(uint pid, [MarshalAs(UnmanagedType.LPWStr)] out string id, out int pinPrevented, out int explicitId, out int embedded);
            [PreserveSig] int GetShortcutForProcess(uint pid, out IShellItem si);
            [PreserveSig] int GetBestShortcutForAppID([MarshalAs(UnmanagedType.LPWStr)] string id, out IShellItem si);
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Explicit)] struct PROPVARIANT { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; [FieldOffset(16)] public IntPtr p2; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore { void GetCount(out uint c); void GetAt(uint i, out PROPERTYKEY k); void GetValue(ref PROPERTYKEY k, out PROPVARIANT v); void SetValue(ref PROPERTYKEY k, ref PROPVARIANT v); void Commit(); }
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        static readonly Guid AumidFmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

        static IApplicationResolver8 resolver;
        static IApplicationResolver8 Resolver()
        {
            if (resolver == null) resolver = (IApplicationResolver8)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("660B90C8-73A9-4B58-8CAE-355B7F55341B")));
            return resolver;
        }

        // ID explicito de la ventana (o null si no tiene) y el acceso directo que Windows le asocia (o null)
        public static string ExplicitAppId(IntPtr hwnd, out string shortcut)
        {
            shortcut = null;
            try
            {
                string id; int pp, ex, em;
                if (Resolver().GetAppIDForWindow(hwnd, out id, out pp, out ex, out em) != 0 || ex == 0 || string.IsNullOrEmpty(id)) return null;
                IShellItem si;
                if (Resolver().GetBestShortcutForAppID(id, out si) == 0 && si != null) { si.GetDisplayName(0x80058000 /*FILESYSPATH*/, out shortcut); Marshal.ReleaseComObject(si); }
                return id;
            }
            catch { return null; }
        }

        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore ps);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

        // Propiedades System.AppUserModel.*: 2 RelaunchCommand, 3 RelaunchIconResource, 4 RelaunchDisplayNameResource, 5 ID
        static string GetId(IPropertyStore ps)
        {
            var k = new PROPERTYKEY { fmtid = AumidFmt, pid = 5 }; PROPVARIANT v;
            ps.GetValue(ref k, out v);
            string id = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null;
            PropVariantClear(ref v);
            return id;
        }

        static void Put(IPropertyStore ps, uint pid, string value) // null borra la propiedad
        {
            var k = new PROPERTYKEY { fmtid = AumidFmt, pid = pid };
            var v = new PROPVARIANT();
            if (value != null) { v.vt = 31; v.p = Marshal.StringToCoTaskMemUni(value); }
            try { ps.SetValue(ref k, ref v); } finally { if (v.p != IntPtr.Zero) Marshal.FreeCoTaskMem(v.p); }
        }

        public static string GetLinkAppId(string lnk)
        {
            var link = new ShellLinkCo();
            try { ((IPersistFile)link).Load(lnk, 0); return GetId((IPropertyStore)link); }
            catch { return null; }
            finally { Marshal.ReleaseComObject(link); }
        }

        // Poner el ID en un acceso que se esta creando, ANTES de guardarlo por primera vez: si se guarda sin ID y se le
        // agrega despues, Windows puede leer la primera version y tarda en ver el ID (el Inicio no cambia al instante)
        public static void SetNewLinkAppId(object link, string id)
        {
            var ps = (IPropertyStore)link;
            Put(ps, 5, id); ps.Commit();
        }

        // id == null -> quitar el ID
        public static void SetLinkAppId(string lnk, string id)
        {
            var link = new ShellLinkCo();
            try
            {
                var pf = (IPersistFile)link; pf.Load(lnk, 2);
                var ps = (IPropertyStore)link;
                Put(ps, 5, id); ps.Commit(); pf.Save(lnk, true);
            }
            finally { Marshal.ReleaseComObject(link); }
            Native.NotifyItemChanged(lnk);
        }

        // Apps de la Store (Bloc de notas, Terminal...): la barra de tareas usa el icono del paquete. Con un ID propio en
        // la ventana (el mismo del acceso que crea IconSwap) usa nuestro icono, y la agrupa con ese acceso si esta anclado.
        public static string PackageAppId(string package) { return "IconSwap." + package.Replace('!', '.'); }

        static IPropertyStore WindowStore(IntPtr w)
        {
            var iid = typeof(IPropertyStore).GUID; IPropertyStore ps;
            return SHGetPropertyStoreForWindow(w, ref iid, out ps) == 0 ? ps : null;
        }

        public static string GetWindowAppId(IntPtr w)
        {
            var ps = WindowStore(w);
            if (ps == null) return null;
            try { return GetId(ps); } catch { return null; } finally { Marshal.ReleaseComObject(ps); }
        }

        // id == null: la ventana vuelve a su identidad normal. Los datos para anclarla van antes que el ID.
        public static void SetWindowAppId(IntPtr w, string id, string icon, string command, string name)
        {
            var ps = WindowStore(w);
            if (ps == null) return;
            try
            {
                Put(ps, 2, id == null ? null : command);
                Put(ps, 3, id == null ? null : icon + ",0");
                Put(ps, 4, id == null ? null : name);
                Put(ps, 5, id);
            }
            catch { }
            finally { Marshal.ReleaseComObject(ps); }
        }

        // La barra de tareas guarda el icono del boton: esconder y mostrar la ventana un instante lo recrea.
        // Nunca con la ventana que estas usando (devuelve false para reintentar despues).
        public static bool Recreate(IntPtr hwnd)
        {
            if (!Native.IsWindow(hwnd)) return true;
            if (GetForegroundWindow() == hwnd || !Native.IsWindowVisible(hwnd)) return false;
            ShowWindowAsync(hwnd, 0 /*SW_HIDE*/);
            Thread.Sleep(350);
            ShowWindowAsync(hwnd, 8 /*SW_SHOWNA*/);
            return true;
        }
    }

    class LinkEntry
    {
        public string Path, Icon = ""; public int Index;
        public bool Aumid; // IconSwap le agrego el AppUserModelID: quitarlo al restaurar
        public bool Own;   // acceso creado por IconSwap (apps de la Store): borrarlo al restaurar
        public bool SameId; // acceso propio con el MISMO ID que el paquete: reemplaza a la app en Inicio/busqueda (seccion 5.1)
        public static LinkEntry Of(Shortcut s) { return new LinkEntry { Path = s.Path, Icon = s.Icon ?? "", Index = s.IconIndex }; }
    }

    class AppEntry
    {
        public string Name, Proc, Icon;
        public string Package; // AppUserModelID de una app de la Store (ej. Microsoft.WindowsNotepad_8wekyb3d8bbwe!App), o null
        public bool Keep = true; // mod de bandeja: respetar estados dinamicos (llamada, notificaciones)
        public List<LinkEntry> Links = new List<LinkEntry>();
    }

    static class Store
    {
        // Procesos de fondo: el vigilante (ventanas y barra de tareas) y el anfitrion que carga el componente de bandeja en el Explorador
        public const string WatcherName = "IconSwapWatcher", HostName = "IconSwapHost", ShellDll = "IconSwapShell.dll";
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IconSwap");
        public static string ConfigPath { get { return Path.Combine(Root, "config.txt"); } }
        public static string IconsDir { get { return Path.Combine(Root, "icons"); } }
        public static string BackupDir { get { return Path.Combine(Root, "backup"); } }
        public static string StartupLnk(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), name + ".lnk"); }

        // Formato: "app|Nombre|proceso|icono|keep=1[|pkg=ID]" seguida de sus "link|ruta|iconoOriginal|indice[|aumid,own]"
        public static List<AppEntry> Load()
        {
            var list = new List<AppEntry>();
            if (!File.Exists(ConfigPath)) return list;
            AppEntry cur = null;
            foreach (var raw in ReadShared(ConfigPath))
            {
                var p = raw.Split('|');
                if (p[0] == "app" && p.Length >= 4)
                {
                    cur = new AppEntry { Name = p[1], Proc = p[2], Icon = p[3], Keep = !(p.Length >= 5 && p[4] == "keep=0") };
                    if (p.Length >= 6 && p[5].StartsWith("pkg=")) cur.Package = p[5].Substring(4);
                    list.Add(cur);
                }
                else if (p[0] == "link" && p.Length >= 4 && cur != null)
                {
                    var flags = p.Length >= 5 ? p[4].Split(',') : new string[0];
                    var l = new LinkEntry { Path = p[1], Icon = p[2], Aumid = flags.Contains("aumid"), Own = flags.Contains("own"), SameId = flags.Contains("pkgid") };
                    int.TryParse(p[3], out l.Index);
                    cur.Links.Add(l);
                }
            }
            return list;
        }

        static string[] ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8))
                return sr.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        }

        public static void Save(List<AppEntry> list)
        {
            Directory.CreateDirectory(Root);
            var sb = new StringBuilder();
            sb.AppendLine("# IconSwap config - don't edit by hand while IconSwap is running");
            foreach (var a in list)
            {
                sb.AppendLine("app|" + a.Name + "|" + (a.Proc ?? "") + "|" + a.Icon + "|" + (a.Keep ? "keep=1" : "keep=0") + (a.Package != null ? "|pkg=" + a.Package : ""));
                foreach (var l in a.Links)
                {
                    var flags = string.Join(",", new[] { l.Aumid ? "aumid" : null, l.Own ? "own" : null, l.SameId ? "pkgid" : null }.Where(f => f != null));
                    sb.AppendLine("link|" + l.Path + "|" + (l.Icon ?? "").Replace('|', '_') + "|" + l.Index + (flags != "" ? "|" + flags : ""));
                }
            }
            var tmp = ConfigPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(ConfigPath)) File.Replace(tmp, ConfigPath, null); else File.Move(tmp, ConfigPath);
        }

        // Copia del acceso directo original, antes de tocarlo
        public static void Backup(string file, string prefix)
        {
            try
            {
                Directory.CreateDirectory(BackupDir);
                File.Copy(file, Path.Combine(BackupDir, prefix + "__" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "__" + Path.GetFileName(file)), false);
            }
            catch { }
        }
    }

    class IcoImage { public int W, H, Bits; public bool Png; public string Problem; }

    class IcoReport
    {
        public List<IcoImage> Images = new List<IcoImage>();
        public List<string> Errors = new List<string>(), Warnings = new List<string>(), Info = new List<string>();
        public List<int> Sizes = new List<int>(); // lados de las imagenes legibles, de menor a mayor
        public string Tip;                        // tamanos que convendria agregar (o null)
        public bool Ok { get { return Errors.Count == 0; } }
    }

    static class IcoChecker
    {
        public static IcoReport Check(string path)
        {
            var r = new IcoReport();
            if (!File.Exists(path)) { r.Errors.Add("File not found: " + path); return r; }
            byte[] d = File.ReadAllBytes(path);
            if (d.Length >= 8 && d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G') { r.Errors.Add("It's a PNG renamed to .ico, not a real .ico. Convert it (e.g. with a PNG->ICO converter, with several sizes)."); return r; }
            if (d.Length < 6 || BitConverter.ToUInt16(d, 0) != 0 || BitConverter.ToUInt16(d, 2) != 1) { r.Errors.Add("Not a valid .ico file (bad header)."); return r; }
            int count = BitConverter.ToUInt16(d, 4);
            if (count == 0) { r.Errors.Add("The .ico contains no images."); return r; }
            if (6 + 16 * count > d.Length) { r.Errors.Add("The .ico is truncated/corrupt (incomplete directory)."); return r; }

            for (int i = 0; i < count; i++)
            {
                int e = 6 + 16 * i;
                int dw = d[e] == 0 ? 256 : d[e], dh = d[e + 1] == 0 ? 256 : d[e + 1];
                int dbits = BitConverter.ToUInt16(d, e + 6);
                uint size = BitConverter.ToUInt32(d, e + 8), off = BitConverter.ToUInt32(d, e + 12);
                var img = new IcoImage { W = dw, H = dh, Bits = dbits };
                if (off + (long)size > d.Length || size < 16) { img.Problem = "data outside the file (corrupt)"; r.Images.Add(img); continue; }
                int o = (int)off, hdr = BitConverter.ToInt32(d, o);
                if (d[o] == 0x89 && d[o + 1] == 'P' && d[o + 2] == 'N' && d[o + 3] == 'G')
                {
                    img.Png = true;
                    img.W = BE32(d, o + 16); img.H = BE32(d, o + 20);
                    int depth = d[o + 24], ctype = d[o + 25];
                    img.Bits = ctype == 6 ? depth * 4 : ctype == 2 ? depth * 3 : ctype == 4 ? depth * 2 : depth;
                }
                else if (hdr == 40 || hdr == 108 || hdr == 124)
                {
                    img.W = BitConverter.ToInt32(d, o + 4);
                    img.H = Math.Abs(BitConverter.ToInt32(d, o + 8)) / 2;
                    img.Bits = BitConverter.ToUInt16(d, o + 14);
                }
                else img.Problem = "unknown image format";
                if (img.Problem == null && (img.W != dw || img.H != dh))
                    r.Warnings.Add(string.Format("An image claims to be {0}x{1} but is actually {2}x{3} (the .ico was badly generated).", dw, dh, img.W, img.H));
                r.Images.Add(img);
            }

            foreach (var im in r.Images.Where(x => x.Problem != null))
                r.Errors.Add(string.Format("Image {0}x{1}: {2}.", im.W, im.H, im.Problem));
            var good = r.Images.Where(x => x.Problem == null).ToList();
            if (good.Count == 0) { r.Errors.Add("None of the images in the .ico can be read."); return r; }

            IntPtr h = Native.LoadIco(path, 32);
            if (h == IntPtr.Zero) r.Errors.Add("Windows can't load this .ico (it's damaged or uses an unsupported format).");
            else Native.DestroyIcon(h);

            foreach (var im in good.Where(x => x.W != x.H))
                r.Warnings.Add(string.Format("The {0}x{1} image isn't square: it will look distorted.", im.W, im.H));
            // Windows elige la version de 32 bits si existe; solo avisar por tamanos que NO tienen version de 32 bits
            var low = good.GroupBy(x => x.W).Where(g => g.Max(x => x.Bits) < 32).Select(g => g.Key + "px/" + g.Max(x => x.Bits) + "bit").ToList();
            if (low.Count > 0)
                r.Warnings.Add("These sizes have no 32-bit version (" + string.Join(", ", low) + "): they may have rough edges or no smooth transparency.");

            // Tamanos que Windows 11 usa en ESTA pantalla
            int dpi = Native.Dpi();
            double s = dpi / 96.0;
            var places = new[] {
                new { Where = "System tray", Px = (int)Math.Round(16 * s) },
                new { Where = "Taskbar",     Px = (int)Math.Round(24 * s) },
                new { Where = "Start menu",         Px = (int)Math.Round(32 * s) },
                new { Where = "Alt+Tab / large icons", Px = (int)Math.Round(48 * s) },
            };
            var sizes = r.Sizes = good.Select(x => Math.Min(x.W, x.H)).Distinct().OrderBy(x => x).ToList();
            r.Info.Add(string.Format("Your display scale: {0}% ({1} DPI)", (int)Math.Round(s * 100), dpi));
            foreach (var p in places)
            {
                if (sizes.Contains(p.Px)) { r.Info.Add(string.Format("[OK] {0,-26} uses {1}px -> exact match", p.Where, p.Px)); continue; }
                int bigger = sizes.Where(x => x > p.Px).DefaultIfEmpty(0).Min();
                if (bigger > 0)
                {
                    r.Info.Add(string.Format("[~]  {0,-26} uses {1}px -> missing, Windows scales down the {2}px one", p.Where, p.Px, bigger));
                    r.Warnings.Add(string.Format("Missing size {0}px ({1}): Windows will scale down the {2}px one and it may look a bit blurry.", p.Px, p.Where, bigger));
                }
                else
                {
                    r.Info.Add(string.Format("[X]  {0,-26} uses {1}px -> the largest is {2}px, it will look PIXELATED", p.Where, p.Px, sizes.Max()));
                    r.Warnings.Add(string.Format("The largest size is {0}px and {1} needs {2}px: it will look pixelated.", sizes.Max(), p.Where, p.Px));
                }
            }
            if (!sizes.Contains(256)) r.Warnings.Add("No 256x256 image: if you change the display scale or use a 4K/150% PC, it will look worse.");
            var portable = new[] { 16, 20, 24, 32, 40, 48, 64, 256 }.Where(x => !sizes.Contains(x)).ToList();
            if (portable.Count > 0) { r.Tip = "To look perfect on any PC/scale, also add: " + string.Join(", ", portable.Select(x => x + "px")); r.Info.Add(r.Tip); }
            return r;
        }

        static int BE32(byte[] d, int o) { return (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3]; }
    }

    // Bandeja y ventanas en vivo (vigilante y restauracion)
    class LiveIcons
    {
        class Cache { public IntPtr Hwnd; public uint Uid; public DateTime NextProbe; public int Misses; public HashSet<uint> Pids = new HashSet<uint>(); }
        readonly Dictionary<string, Cache> cache = new Dictionary<string, Cache>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, IntPtr[]> icons = new Dictionary<string, IntPtr[]>(StringComparer.OrdinalIgnoreCase); // ruta -> {small, big}

        public IntPtr[] IconsFor(string path)
        {
            IntPtr[] h;
            if (icons.TryGetValue(path, out h)) return h;
            h = new[] { Native.LoadIco(path, Native.GetSystemMetrics(Native.SM_CXSMICON)), Native.LoadIco(path, Native.GetSystemMetrics(Native.SM_CXICON)) };
            if (h[0] == IntPtr.Zero) return null;
            icons[path] = h;
            return h;
        }

        public void Forget(string path)
        {
            IntPtr[] h;
            if (!icons.TryGetValue(path, out h)) return;
            // Antes de destruir el icono, las ventanas que aun lo muestran vuelven a su icono propio
            foreach (var w in touched.ToList())
            {
                if (!Native.IsWindow(w)) continue;
                var cur = Native.GetSmallIcon(w);
                if (cur == h[0] || cur == h[1])
                {
                    Native.SetWindowIcon(w, IntPtr.Zero, IntPtr.Zero);
                    touched.Remove(w); fights.Remove(w);
                }
            }
            foreach (var x in h) if (x != IntPtr.Zero) Native.DestroyIcon(x);
            icons.Remove(path);
        }

        // Procesos del sistema que jamas se tocan (su bandeja/ventanas son de Windows)
        static readonly HashSet<string> Forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "explorer", "dwm", "svchost", "csrss", "winlogon", "wininit", "lsass", "services", "smss", "sihost", "ctfmon", "taskhostw",
            "RuntimeBroker", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp",
            "TextInputHost", "conhost", "fontdrvhost", "dllhost", "rundll32", "mmc", "SystemSettings", "LockApp", "ShellHost",
            "System", "Registry", "Memory Compression", "Secure System", "Idle" };
        public static bool IsForbidden(string proc) { return proc != null && Forbidden.Contains(proc); }

        public static bool MutexExists(string name)
        {
            IntPtr h = Native.OpenMutex(0x00100000 /*SYNCHRONIZE*/, false, name);
            if (h == IntPtr.Zero) return false;
            Native.CloseHandle(h); return true;
        }

        // Bandeja instantanea: el componente IconSwapShell.dll (o el antiguo mod de Windhawk) reemplaza los iconos
        // dentro del Explorador. Mientras esta activo, el vigilante no toca la bandeja.
        public static bool TrayModActive() { return MutexExists("Local\\IconSwapTrayMod"); }
        public static bool ShellLoaded() { return MutexExists("Local\\IconSwapShell"); }

        // Mensaje a la bandeja del Explorador, donde vive el componente
        public static void PostTray(string message)
        {
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero) Native.PostMessage(tray, Native.RegisterWindowMessage(message), IntPtr.Zero, IntPtr.Zero);
        }

        // Reenviar todos los iconos de bandeja conocidos con la configuracion nueva (usa el mensaje real de
        // cada programa: funciona aunque el programa solo envie su icono al arrancar)
        public static void TrayRefresh() { PostTray("IconSwapTrayRefresh"); }

        // Pide al programa que vuelva a enviar sus iconos de bandeja (el mismo aviso que manda Windows al reiniciar el Explorador)
        public static int Nudge(string spec)
        {
            uint msg = Native.RegisterWindowMessage("TaskbarCreated");
            var ws = Windows(ProcSpec.Pids(spec), true);
            foreach (var w in ws) Native.PostMessage(w, msg, IntPtr.Zero, IntPtr.Zero);
            return ws.Count;
        }

        public static List<IntPtr> Windows(HashSet<uint> pids, bool includeMessageOnly)
        {
            var list = new List<IntPtr>();
            if (pids.Count == 0) return list;
            Native.EnumWindows((h, l) => { uint p; Native.GetWindowThreadProcessId(h, out p); if (pids.Contains(p)) list.Add(h); return true; }, IntPtr.Zero);
            if (includeMessageOnly)
            {
                IntPtr x = IntPtr.Zero;
                while ((x = Native.FindWindowEx(new IntPtr(-3), x, null, null)) != IntPtr.Zero)
                { uint p; Native.GetWindowThreadProcessId(x, out p); if (pids.Contains(p)) list.Add(x); }
            }
            return list;
        }

        static readonly HashSet<string> SkipClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "IME", "MSCTFIME UI", "OleMainThreadWndClass", "CicMarshalWndClass", "GDI+ Hook Window Class", "Base_PowerMessageWindow", "crashpad_SessionEndWatcher" };

        static bool Modify(IntPtr hwnd, uint uid, IntPtr icon)
        {
            var n = new Native.NOTIFYICONDATA { cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)), hWnd = hwnd, uID = uid, uFlags = Native.NIF_ICON, hIcon = icon };
            return Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref n);
        }

        // uID de bandeja que se prueban: 0-64 y algunos tipicos
        static readonly uint[] ProbeIds = Enumerable.Range(0, 65).Select(i => (uint)i)
            .Concat(new uint[] { 100, 101, 128, 1000, 1001, 1024, 1025, 2000, 4096, 0x7FFF, 0xFFFF }).ToArray();

        // Devuelve: 1 = cambiado, 0 = el programa no corre, -1 = corre pero no se encontro su icono de bandeja
        public int ApplyTray(string proc, IntPtr icon, bool forceProbe)
        {
            var pids = ProcSpec.Pids(proc);
            if (pids.Count == 0) { cache.Remove(proc); return 0; }
            Cache c;
            if (!cache.TryGetValue(proc, out c)) { c = new Cache(); cache[proc] = c; }
            if (c.Hwnd != IntPtr.Zero && Native.IsWindow(c.Hwnd) && Modify(c.Hwnd, c.Uid, icon)) { c.Pids = pids; return 1; }
            c.Hwnd = IntPtr.Zero;
            bool newProcess = !pids.SetEquals(c.Pids);
            if (!forceProbe && !newProcess && DateTime.UtcNow < c.NextProbe) return -1;
            c.Pids = pids;
            if (newProcess) c.Misses = 0;
            foreach (var w in Windows(pids, true))
            {
                var sb = new StringBuilder(256); Native.GetClassName(w, sb, 256);
                if (SkipClasses.Contains(sb.ToString())) continue;
                foreach (var id in ProbeIds)
                    if (Modify(w, id, icon)) { c.Hwnd = w; c.Uid = id; c.Misses = 0; return 1; }
            }
            // El icono puede aparecer unos segundos despues de abrir el programa: reintentar pronto, luego cada vez
            // mas espaciado (15, 30, 60 s, maximo 2 min) para no cargar al Explorador con programas sin bandeja (juegos)
            c.NextProbe = DateTime.UtcNow.AddSeconds(newProcess ? 3 : 15 << Math.Min(c.Misses++, 3));
            return -1;
        }

        // Programas con AppUserModelID propio: asociar su ventana a un acceso directo con nuestro icono.
        // Devuelve true si cambio la configuracion (hay que guardarla).
        readonly HashSet<IntPtr> idChecked = new HashSet<IntPtr>();
        readonly HashSet<IntPtr> pendingRecreate = new HashSet<IntPtr>();

        public bool FixTaskbarIdentity(AppEntry a)
        {
            bool changed = false;
            foreach (var w in TaskbarWindows(ProcSpec.Pids(a.Proc)))
            {
                if (pendingRecreate.Contains(w)) { if (Taskbar.Recreate(w)) pendingRecreate.Remove(w); continue; }
                if (!idChecked.Add(w)) continue;
                string shortcut;
                string id = Taskbar.ExplicitAppId(w, out shortcut);
                if (id == null) continue; // la barra usa el icono de la ventana: ApplyWindows basta
                var ours = shortcut == null ? null : a.Links.FirstOrDefault(l => l.Path.Equals(shortcut, StringComparison.OrdinalIgnoreCase));
                if (ours != null)
                {
                    // Ya es uno de nuestros accesos (con nuestro icono). Asegurar que tenga el ID (el resolver puede estar en cache).
                    if (ours.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(Taskbar.GetLinkAppId(ours.Path)))
                        try { Taskbar.SetLinkAppId(ours.Path, id); ours.Aumid = true; changed = true; } catch { }
                    pendingRecreate.Add(w); // el boton puede tener guardado el icono viejo
                    continue;
                }
                if (shortcut != null)
                {
                    // Windows ya asocia otro acceso directo: ponerle nuestro icono (con respaldo)
                    try
                    {
                        a.Links.Add(LinkEntry.Of(Shortcut.Read(shortcut)));
                        Store.Backup(shortcut, "auto");
                        Shortcut.SetIcon(shortcut, a.Icon, 0);
                        changed = true; pendingRecreate.Add(w);
                    }
                    catch { }
                    continue;
                }
                // Ningun acceso directo tiene ese ID: darselo a uno nuestro (preferir el del Menu Inicio, sin ID propio)
                var target = a.Links.Where(l => l.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(l.Path))
                                    .OrderBy(l => l.Path.IndexOf(@"\Start Menu\", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1)
                                    .FirstOrDefault(l => string.IsNullOrEmpty(Taskbar.GetLinkAppId(l.Path)));
                if (target == null) continue;
                try { Taskbar.SetLinkAppId(target.Path, id); target.Aumid = true; changed = true; pendingRecreate.Add(w); }
                catch { }
            }
            foreach (var dead in idChecked.Where(h => !Native.IsWindow(h)).ToList()) idChecked.Remove(dead);
            return changed;
        }

        public static void ApplyPackageIdentity(AppEntry a)
        {
            // Con un acceso del mismo ID que el paquete la barra ya usa nuestro icono: la ventana no necesita otro ID
            if (a.Links.Any(l => l.SameId)) return;
            string id = Taskbar.PackageAppId(a.Package);
            foreach (var w in TaskbarWindows(ProcSpec.Pids(a.Proc)))
                if (Taskbar.GetWindowAppId(w) != id) Taskbar.SetWindowAppId(w, id, a.Icon, "explorer.exe shell:AppsFolder\\" + a.Package, a.Name);
        }

        static List<IntPtr> TaskbarWindows(HashSet<uint> pids)
        {
            return Windows(pids, false).Where(w => Native.IsAppWindow(w, true)).ToList();
        }

        // Tras restaurar: recrear los botones para que la barra tome el icono original
        public static void RecreateButtons(string spec)
        {
            foreach (var w in TaskbarWindows(ProcSpec.Pids(spec))) Taskbar.Recreate(w);
        }

        // Ventanas principales del programa (barra de titulo, Alt+Tab, boton de la barra de tareas si no esta anclado).
        // Algunas apps (Chromium/Electron: Spotify, Discord...) vuelven a poner su icono apenas se lo cambian:
        // si una ventana "se resiste" 2 veces se deja en paz, para no provocar parpadeos.
        readonly Dictionary<IntPtr, int> fights = new Dictionary<IntPtr, int>();
        readonly HashSet<IntPtr> touched = new HashSet<IntPtr>();

        public int ApplyWindows(string proc, IntPtr small, IntPtr big)
        {
            int n = 0;
            foreach (var w in Windows(ProcSpec.Pids(proc), false))
            {
                if (!Native.IsAppWindow(w, false)) continue;
                int f; fights.TryGetValue(w, out f);
                if (f >= 2) continue;
                if (Native.GetSmallIcon(w) == small) { n++; continue; }
                if (touched.Contains(w) && (fights[w] = f + 1) >= 2) continue; // ya se lo habiamos puesto y la app lo cambio
                touched.Add(w);
                Native.SetWindowIcon(w, small, big);
                n++;
            }
            foreach (var dead in touched.Where(h => !Native.IsWindow(h)).ToList()) { touched.Remove(dead); fights.Remove(dead); }
            return n;
        }
    }
}
