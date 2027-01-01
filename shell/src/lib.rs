// IconSwapShell.dll: corre dentro del Explorador (explorer.exe) y cambia los iconos de bandeja.
//
// Cuando un programa llama Shell_NotifyIcon, shell32 manda a la ventana Shell_TrayWnd un WM_COPYDATA
// (dwData = 1) con { DWORD firma; DWORD mensaje; NOTIFYICONDATA32 nid; ... }. Este componente subclasea
// Shell_TrayWnd y cambia el hIcon dentro de ese mensaje real (nunca lo fabrica: en Windows 11 mide 1484 bytes
// y Windows valida la cola). Lo carga IconSwapHost.exe con SetWindowsHookEx; no se toca ningun otro proceso.
#![allow(non_snake_case)]
mod win;

use std::collections::HashMap;
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::sync::atomic::{AtomicBool, AtomicIsize, AtomicU32, Ordering::SeqCst};
use std::sync::{LazyLock, Mutex, MutexGuard};
use std::time::SystemTime;
use win::*;

const TRAY_SIGNATURE: u32 = 0x3475_3423;
const NID: usize = 8; // offset de NOTIFYICONDATA32: { cbSize; hWnd; uID; uFlags; uCallbackMessage; hIcon; ... guidItem @936 }
const MIN_SIZE: usize = NID + 6 * 4;
const GUID_OFFSET: usize = NID + 936;
const NIM_ADD: u32 = 0;
const NIM_MODIFY: u32 = 1;
const NIM_DELETE: u32 = 2;
const NIF_ICON: u32 = 2;
const NIF_GUID: u32 = 0x20;

struct Rule {
    names: Vec<String>, // minusculas, sin .exe
    dirs: Vec<String>,  // minusculas, con \ al final
    icon: String,
    keep_states: bool,
}

// Una por icono de bandeja (hWnd+uID o GUID)
#[derive(Default)]
struct Slot {
    last_msg: Vec<u8>, // ultimo mensaje real del programa (para reenviarlo al cambiar la configuracion)
    wparam: WPARAM,
    last_app_icon: HICON, // copia del ultimo icono del programa (para restaurar)
    last_app_hash: u64,
    base: u64, // hash del icono normal del programa (el primero que se vio)
    w: i32,
    h: i32,
    replaced: bool, // mostrando nuestro icono
}

#[derive(Default)]
struct State {
    config_path: String,
    config_time: Option<SystemTime>,
    last_check: u32,
    rules: Vec<Rule>,
    icons: HashMap<String, (HICON, u64)>, // ruta|tamano -> nuestro icono + su hash (no se destruyen: el Explorador puede seguir usandolos)
    slots: HashMap<String, Slot>,
    paths: HashMap<u32, (u32, String)>, // pid -> (tick, ruta del exe en minusculas), 30 s
    drives: Vec<(String, String)>,      // \Device\HarddiskVolumeX -> C:
}

static STATE: LazyLock<Mutex<State>> = LazyLock::new(|| Mutex::new(State::default()));
static TRAY: AtomicIsize = AtomicIsize::new(0);
static ACTIVE: AtomicBool = AtomicBool::new(false); // cambiando iconos (false: el mod de Windhawk ya lo hace)
static ACTIVE_MUTEX: AtomicIsize = AtomicIsize::new(0);
static LOADED_MUTEX: AtomicIsize = AtomicIsize::new(0);
static REFRESH: AtomicU32 = AtomicU32::new(0);
static UNLOAD: AtomicU32 = AtomicU32::new(0);

fn state() -> MutexGuard<'static, State> {
    STATE.lock().unwrap_or_else(|e| e.into_inner())
}

fn u32_at(d: &[u8], o: usize) -> u32 {
    u32::from_le_bytes([d[o], d[o + 1], d[o + 2], d[o + 3]])
}

impl State {
    fn load_config_if_changed(&mut self, force: bool) {
        let now = unsafe { GetTickCount() };
        if !force && self.last_check != 0 && now.wrapping_sub(self.last_check) < 1000 { return; }
        self.last_check = now;
        let Ok(time) = std::fs::metadata(&self.config_path).and_then(|m| m.modified()) else {
            self.rules.clear();
            self.config_time = None;
            return;
        };
        if self.config_time == Some(time) { return; }
        let Ok(text) = std::fs::read_to_string(&self.config_path) else { return }; // se esta reemplazando: reintentar despues
        self.config_time = Some(time);
        self.rules = text.lines().filter_map(parse_rule).collect();
    }

    fn image_path(&mut self, pid: u32) -> String {
        let mut buf = vec![0u16; 1024];
        let mut info = SYSTEM_PROCESS_ID_INFORMATION {
            ProcessId: pid as isize,
            ImageName: UNICODE_STRING { Length: 0, MaximumLength: (buf.len() * 2) as u16, Buffer: buf.as_mut_ptr() },
        };
        // SystemProcessIdInformation: la ruta sin abrir el proceso (como el Administrador de tareas)
        let size = std::mem::size_of::<SYSTEM_PROCESS_ID_INFORMATION>() as u32;
        if unsafe { NtQuerySystemInformation(0x58, &mut info as *mut _ as *mut _, size, std::ptr::null_mut()) } != 0 {
            return String::new();
        }
        let nt = String::from_utf16_lossy(&buf[..(info.ImageName.Length / 2) as usize]);
        for retry in [false, true] {
            if self.drives.is_empty() || retry { self.drives = drive_map(); }
            for (dev, letter) in &self.drives {
                if nt.len() > dev.len() && nt[..dev.len()].eq_ignore_ascii_case(dev) && nt.as_bytes()[dev.len()] == b'\\' {
                    return format!("{}{}", letter, &nt[dev.len()..]);
                }
            }
        }
        nt
    }

    fn rule_for_window(&mut self, owner: HWND) -> Option<usize> {
        let mut pid = 0;
        unsafe { GetWindowThreadProcessId(owner, &mut pid) };
        if pid == 0 { return None; }
        let now = unsafe { GetTickCount() };
        let fresh = matches!(self.paths.get(&pid), Some((t, _)) if now.wrapping_sub(*t) <= 30_000);
        if !fresh {
            if self.paths.len() > 512 { self.paths.clear(); }
            let p = self.image_path(pid).to_lowercase();
            self.paths.insert(pid, (now, p));
        }
        let path = &self.paths[&pid].1;
        if path.is_empty() { return None; }
        let file = path.rsplit('\\').next().unwrap_or(path);
        let file = file.strip_suffix(".exe").unwrap_or(file);
        self.rules.iter().position(|r| r.names.iter().any(|n| n == file) || r.dirs.iter().any(|d| path.starts_with(d.as_str())))
    }

    // Nuestro icono a ese tamano, cargado y con su hash calculado una sola vez
    fn custom_icon(&mut self, rule: usize, cx: i32, cy: i32) -> Option<(HICON, u64)> {
        let path = &self.rules[rule].icon;
        let key = format!("{}|{}x{}", path, cx, cy);
        if let Some(c) = self.icons.get(&key) { return Some(*c); }
        let h = unsafe { LoadImageW(0, wide(path).as_ptr(), 1 /*IMAGE_ICON*/, cx, cy, 0x10 /*LR_LOADFROMFILE*/) };
        if h == 0 { return None; }
        let c = (h, icon_hash(h).0);
        self.icons.insert(key, c);
        Some(c)
    }

    fn forget_slot(&mut self, key: &str) {
        if let Some(s) = self.slots.remove(key) {
            if s.last_app_icon != 0 { unsafe { DestroyIcon(s.last_app_icon) }; }
        }
    }
}

// "app|Nombre|spec|icono|keep=1"  (spec: "Nombre;Otro;dir:C:\juego\")
fn parse_rule(line: &str) -> Option<Rule> {
    let f: Vec<&str> = line.trim_end_matches('\r').split('|').collect();
    if f.len() < 4 || f[0] != "app" || f[2].is_empty() || f[3].is_empty() { return None; }
    let mut r = Rule { names: vec![], dirs: vec![], icon: f[3].to_string(), keep_states: !(f.len() >= 5 && f[4] == "keep=0") };
    for item in f[2].split(';').filter(|x| !x.is_empty()).map(str::to_lowercase) {
        if let Some(d) = item.strip_prefix("dir:") {
            r.dirs.push(if d.ends_with('\\') { d.to_string() } else { format!("{}\\", d) });
        } else {
            r.names.push(item.strip_suffix(".exe").unwrap_or(&item).to_string());
        }
    }
    Some(r)
}

fn drive_map() -> Vec<(String, String)> {
    let mut out = vec![];
    let mut buf = [0u16; 512];
    let n = unsafe { GetLogicalDriveStringsW(511, buf.as_mut_ptr()) } as usize;
    for d in buf[..n.min(511)].split(|&c| c == 0).filter(|d| d.len() >= 2) {
        let letter = String::from_utf16_lossy(&d[..2]);
        let mut dev = [0u16; 260];
        let len = unsafe { QueryDosDeviceW(wide(&letter).as_ptr(), dev.as_mut_ptr(), 260) };
        if len > 0 {
            let end = dev.iter().position(|&c| c == 0).unwrap_or(0);
            out.push((String::from_utf16_lossy(&dev[..end]), letter));
        }
    }
    out
}

// Hash de los pixeles del icono + su tamano real
fn icon_hash(icon: HICON) -> (u64, i32, i32) {
    unsafe {
        let mut ii: ICONINFO = std::mem::zeroed();
        if GetIconInfo(icon, &mut ii) == 0 { return (0, 0, 0); }
        let bmp = if ii.hbmColor != 0 { ii.hbmColor } else { ii.hbmMask };
        let mut bm: BITMAP = std::mem::zeroed();
        GetObjectW(bmp, std::mem::size_of::<BITMAP>() as i32, &mut bm as *mut _ as *mut _);
        let height = if ii.hbmColor != 0 { bm.bmHeight } else { bm.bmHeight / 2 };
        let mut hash: u64 = 0xcbf2_9ce4_8422_2325;
        if bm.bmWidth > 0 && bm.bmHeight > 0 && bm.bmWidth <= 1024 && bm.bmHeight <= 2048 {
            let mut bi: BITMAPINFO = std::mem::zeroed();
            bi.bmiHeader.biSize = std::mem::size_of::<BITMAPINFOHEADER>() as u32;
            bi.bmiHeader.biWidth = bm.bmWidth;
            bi.bmiHeader.biHeight = -bm.bmHeight;
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            let mut px = vec![0u8; bm.bmWidth as usize * bm.bmHeight as usize * 4];
            let dc = GetDC(0);
            GetDIBits(dc, bmp, 0, bm.bmHeight as u32, px.as_mut_ptr() as *mut _, &mut bi, 0);
            ReleaseDC(0, dc);
            for b in px { hash ^= b as u64; hash = hash.wrapping_mul(0x100_0000_01b3); }
        }
        hash ^= ((bm.bmWidth as u64) << 32) | bm.bmHeight as u32 as u64;
        if ii.hbmColor != 0 { DeleteObject(ii.hbmColor); }
        if ii.hbmMask != 0 { DeleteObject(ii.hbmMask); }
        (hash, bm.bmWidth, height)
    }
}

fn slot_key(d: &[u8], flags: u32) -> String {
    if flags & NIF_GUID != 0 && d.len() >= GUID_OFFSET + 16 {
        let g = &d[GUID_OFFSET..GUID_OFFSET + 16];
        let hex: String = g.iter().map(|b| format!("{:02X}", b)).collect();
        format!("g{}", hex)
    } else {
        format!("w{:X}:{}", u32_at(d, NID + 4), u32_at(d, NID + 8))
    }
}

// Que icono debe recibir el Explorador. None = dejar el mensaje tal cual.
fn replacement(d: &[u8]) -> Option<HICON> {
    let mut st = state();
    let message = u32_at(d, 4);
    let owner = u32_at(d, NID + 4) as HWND;
    let flags = u32_at(d, NID + 12);
    let icon = u32_at(d, NID + 20) as HICON;

    st.load_config_if_changed(false);
    if st.rules.is_empty() { return None; }
    let key = slot_key(d, flags);
    if message == NIM_DELETE { st.forget_slot(&key); return None; }
    if (message != NIM_ADD && message != NIM_MODIFY) || flags & NIF_ICON == 0 || icon == 0 { return None; }

    let (hash, mut w, mut h) = icon_hash(icon);
    if w <= 0 || h <= 0 { w = unsafe { GetSystemMetrics(49 /*SM_CXSMICON*/) }; h = w; }
    let rule = st.rule_for_window(owner);
    let custom = rule.and_then(|r| st.custom_icon(r, w, h));
    if matches!(custom, Some((_, ch)) if ch == hash) { return None; } // nuestro propio icono (de IconSwap o reenviado aqui)
    let keep = rule.map_or(true, |r| st.rules[r].keep_states);

    // Guardar el mensaje real y el icono del programa: algunos (Riot Vanguard) solo lo mandan una vez
    let s = st.slots.entry(key).or_default();
    s.last_msg = d.to_vec();
    s.wparam = owner as WPARAM;
    if s.last_app_icon != 0 { unsafe { DestroyIcon(s.last_app_icon) }; }
    s.last_app_icon = unsafe { CopyIcon(icon) };
    s.last_app_hash = hash;
    s.w = w;
    s.h = h;
    if s.base == 0 { s.base = hash; }
    // keep_states: un icono distinto al normal es un estado (llamada, mensajes...): mostrar el original
    s.replaced = custom.is_some() && !(keep && hash != s.base);
    if s.replaced { custom.map(|c| c.0) } else { None }
}

// IconSwap avisa que cambio la configuracion: reenviar cada icono conocido (con el mensaje real del programa)
// con el icono nuevo, o con el original si se restauro.
fn refresh(tray: HWND) {
    let mut out: Vec<(Vec<u8>, WPARAM)> = vec![];
    {
        let mut st = state();
        st.load_config_if_changed(true);
        let keys: Vec<String> = st.slots.keys().cloned().collect();
        for key in keys {
            let (owner, w, h) = match &st.slots[&key] {
                s if s.last_msg.len() >= MIN_SIZE => (u32_at(&s.last_msg, NID + 4) as HWND, s.w, s.h),
                _ => continue,
            };
            if unsafe { IsWindow(owner) } == 0 { continue; }
            let rule = st.rule_for_window(owner);
            let custom = rule.and_then(|r| st.custom_icon(r, w, h));
            let keep = rule.map_or(true, |r| st.rules[r].keep_states);
            let s = st.slots.get_mut(&key).unwrap();
            let send = match (rule, custom) {
                (Some(_), Some((c, _))) if !keep || s.last_app_hash == s.base => c,
                (None, _) if s.replaced => s.last_app_icon,
                _ => continue,
            };
            s.replaced = rule.is_some();
            let mut msg = s.last_msg.clone();
            msg[4..8].copy_from_slice(&NIM_MODIFY.to_le_bytes());
            let flags = NIF_ICON | (u32_at(&msg, NID + 12) & NIF_GUID);
            msg[NID + 12..NID + 16].copy_from_slice(&flags.to_le_bytes());
            msg[NID + 20..NID + 24].copy_from_slice(&(send as u32).to_le_bytes());
            out.push((msg, s.wparam));
        }
    }
    for (mut msg, wparam) in out {
        let mut c = COPYDATASTRUCT { dwData: 1, cbData: msg.len() as u32, lpData: msg.as_mut_ptr() as *mut _ };
        unsafe { DefSubclassProc(tray, WM_COPYDATA, wparam, &mut c as *mut _ as LPARAM) };
    }
}

unsafe extern "system" fn tray_proc(h: HWND, msg: u32, w: WPARAM, l: LPARAM, _id: usize, _data: usize) -> LRESULT {
    let refresh_msg = REFRESH.load(SeqCst);
    if msg == refresh_msg && refresh_msg != 0 && ACTIVE.load(SeqCst) {
        let _ = catch_unwind(|| refresh(h));
        return 1;
    }
    let unload_msg = UNLOAD.load(SeqCst);
    if msg == unload_msg && unload_msg != 0 {
        detach();
        return 1;
    }
    if !ACTIVE.load(SeqCst) { return DefSubclassProc(h, msg, w, l); } // el mod de Windhawk maneja la bandeja
    if msg == WM_COPYDATA && l != 0 {
        let cds = &*(l as *const COPYDATASTRUCT);
        let size = cds.cbData as usize;
        if cds.dwData == 1 && !cds.lpData.is_null() && size >= MIN_SIZE {
            let data = std::slice::from_raw_parts(cds.lpData as *const u8, size);
            if u32_at(data, 0) == TRAY_SIGNATURE {
                if let Ok(Some(icon)) = catch_unwind(AssertUnwindSafe(|| replacement(data))) {
                    let mut copy = data.to_vec();
                    copy[NID + 20..NID + 24].copy_from_slice(&(icon as u32).to_le_bytes());
                    let mut c = COPYDATASTRUCT { dwData: cds.dwData, cbData: cds.cbData, lpData: copy.as_mut_ptr() as *mut _ };
                    return DefSubclassProc(h, msg, w, &mut c as *mut _ as LPARAM);
                }
            }
        }
    }
    DefSubclassProc(h, msg, w, l)
}

// Engancha la ventana de bandeja (llamar desde el hilo de esa ventana). Solo cambia iconos con ACTIVE.
fn attach(tray: HWND, config_path: String) -> bool {
    unsafe {
        REFRESH.store(RegisterWindowMessageW(wide(REFRESH_MSG).as_ptr()), SeqCst);
        UNLOAD.store(RegisterWindowMessageW(wide(UNLOAD_MSG).as_ptr()), SeqCst);
        ChangeWindowMessageFilter(REFRESH.load(SeqCst), 1 /*MSGFLT_ADD*/);
        ChangeWindowMessageFilter(UNLOAD.load(SeqCst), 1);
        state().config_path = config_path;
        if SetWindowSubclass(tray, tray_proc, 1, 0) == 0 { return false; }
        TRAY.store(tray, SeqCst);
        true
    }
}

fn detach() {
    unsafe {
        ACTIVE.store(false, SeqCst);
        let tray = TRAY.swap(0, SeqCst);
        if tray != 0 { RemoveWindowSubclass(tray, tray_proc, 1); }
        for m in [&ACTIVE_MUTEX, &LOADED_MUTEX] {
            let h = m.swap(0, SeqCst);
            if h != 0 { CloseHandle(h); }
        }
        let mut st = state();
        for s in st.slots.values() { if s.last_app_icon != 0 { DestroyIcon(s.last_app_icon); } }
        st.slots.clear();
        drop(st);
        // Salir del Explorador: un hilo aparte espera a que tray_proc termine y libera la DLL
        let mut module: HMODULE = 0;
        if GetModuleHandleExW(4 /*FROM_ADDRESS*/ | 2 /*UNCHANGED_REFCOUNT*/, tray_proc as *const u16, &mut module) != 0 {
            CreateThread(std::ptr::null(), 0, unload_thread, module as *mut _, 0, std::ptr::null_mut());
        }
    }
}

unsafe extern "system" fn unload_thread(module: *mut std::ffi::c_void) -> u32 {
    Sleep(1000);
    FreeLibraryAndExitThread(module as HMODULE, 0)
}

/// Gancho WH_GETMESSAGE que pone IconSwapHost.exe en el hilo de Shell_TrayWnd. Corre ya dentro del Explorador,
/// en el hilo correcto: engancha la bandeja y la activa si nadie mas la maneja.
#[no_mangle]
pub unsafe extern "system" fn IconSwapHook(code: i32, w: WPARAM, l: LPARAM) -> LRESULT {
    let _ = catch_unwind(|| {
        let tray = FindWindowW(wide("Shell_TrayWnd").as_ptr(), std::ptr::null());
        if tray == 0 || GetWindowThreadProcessId(tray, std::ptr::null_mut()) != GetCurrentThreadId() { return; }
        if LOADED_MUTEX.load(SeqCst) == 0 {
            // Quedarse cargado aunque IconSwapHost quite el gancho
            let mut module: HMODULE = 0;
            GetModuleHandleExW(4 /*FROM_ADDRESS*/, IconSwapHook as *const u16, &mut module);
            LOADED_MUTEX.store(CreateMutexW(std::ptr::null(), 0, wide(SHELL_LOADED_MUTEX).as_ptr()), SeqCst);
        }
        if tray != TRAY.load(SeqCst) {
            let old = TRAY.swap(0, SeqCst);
            if old != 0 { RemoveWindowSubclass(old, tray_proc, 1); } // la bandeja se recreo
            attach(tray, std::env::var("LOCALAPPDATA").unwrap_or_default() + "\\IconSwap\\config.txt");
        }
        // Si el mod de Windhawk ya maneja la bandeja, no pisarlo; si se quito, tomarla
        if TRAY.load(SeqCst) != 0 && !ACTIVE.load(SeqCst) && !mutex_exists(TRAY_ACTIVE_MUTEX) {
            // IconSwap ve este mutex y deja que la bandeja la maneje el Explorador
            ACTIVE_MUTEX.store(CreateMutexW(std::ptr::null(), 0, wide(TRAY_ACTIVE_MUTEX).as_ptr()), SeqCst);
            ACTIVE.store(true, SeqCst);
        }
    });
    CallNextHookEx(0, code, w, l)
}

/// Solo para shelltest.exe: engancha una ventana cualquiera con otra configuracion, sin mutex.
#[no_mangle]
pub unsafe extern "system" fn IconSwapAttachForTest(hwnd: HWND, config: *const u16) -> BOOL {
    let len = (0..).take_while(|&i| *config.add(i) != 0).count();
    let path = String::from_utf16_lossy(std::slice::from_raw_parts(config, len));
    let ok = attach(hwnd, path);
    ACTIVE.store(ok, SeqCst);
    ok as BOOL
}
