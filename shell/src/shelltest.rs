// shelltest.exe <a.ico> <b.ico>: tests the DLL against a fake tray in this process
#![allow(non_snake_case)]
#[path = "win.rs"]
mod win;

use std::sync::atomic::{AtomicIsize, Ordering::SeqCst};
use win::*;

#[repr(C)]
struct WNDCLASSW { style: u32, proc_: unsafe extern "system" fn(HWND, u32, WPARAM, LPARAM) -> LRESULT, cls: i32, wnd: i32, inst: isize, icon: isize, cursor: isize, bg: isize, menu: *const u16, name: *const u16 }

#[link(name = "user32")]
extern "system" {
    fn RegisterClassW(c: *const WNDCLASSW) -> u16;
    fn CreateWindowExW(ex: u32, cls: *const u16, name: *const u16, style: u32, x: i32, y: i32, w: i32, h: i32, parent: HWND, menu: isize, inst: isize, p: *const std::ffi::c_void) -> HWND;
    fn DefWindowProcW(h: HWND, m: u32, w: WPARAM, l: LPARAM) -> LRESULT;
    fn SendMessageW(h: HWND, m: u32, w: WPARAM, l: LPARAM) -> LRESULT;
    fn LoadIconW(inst: isize, id: usize) -> HICON;
}

static RECEIVED: AtomicIsize = AtomicIsize::new(0);

unsafe extern "system" fn fake_tray(h: HWND, m: u32, w: WPARAM, l: LPARAM) -> LRESULT {
    if m == WM_COPYDATA {
        let c = &*(l as *const COPYDATASTRUCT);
        let d = std::slice::from_raw_parts(c.lpData as *const u8, c.cbData as usize);
        RECEIVED.store(u32::from_le_bytes([d[28], d[29], d[30], d[31]]) as isize, SeqCst);
        return 1;
    }
    DefWindowProcW(h, m, w, l)
}

fn pixels(icon: HICON) -> Vec<u8> {
    unsafe {
        let mut ii: ICONINFO = std::mem::zeroed();
        if GetIconInfo(icon, &mut ii) == 0 { return vec![]; }
        let bmp = if ii.hbmColor != 0 { ii.hbmColor } else { ii.hbmMask };
        let mut bm: BITMAP = std::mem::zeroed();
        GetObjectW(bmp, std::mem::size_of::<BITMAP>() as i32, &mut bm as *mut _ as *mut _);
        let mut bi: BITMAPINFO = std::mem::zeroed();
        bi.bmiHeader.biSize = std::mem::size_of::<BITMAPINFOHEADER>() as u32;
        bi.bmiHeader.biWidth = bm.bmWidth;
        bi.bmiHeader.biHeight = -bm.bmHeight;
        bi.bmiHeader.biPlanes = 1;
        bi.bmiHeader.biBitCount = 32;
        let mut px = vec![0u8; (bm.bmWidth * bm.bmHeight * 4) as usize];
        let dc = GetDC(0);
        GetDIBits(dc, bmp, 0, bm.bmHeight as u32, px.as_mut_ptr() as *mut _, &mut bi, 0);
        ReleaseDC(0, dc);
        if ii.hbmColor != 0 { DeleteObject(ii.hbmColor); }
        if ii.hbmMask != 0 { DeleteObject(ii.hbmMask); }
        px
    }
}

fn tray_msg(message: u32, owner: HWND, icon: HICON) -> Vec<u8> {
    tray_msg_ex(message, owner, icon, 7, 2)
}

fn tray_msg_ex(message: u32, owner: HWND, icon: HICON, uid: u32, flags: u32) -> Vec<u8> {
    let mut d = vec![0u8; 1484]; // real size on Windows 11
    let mut put = |o: usize, v: u32| d[o..o + 4].copy_from_slice(&v.to_le_bytes());
    put(0, 0x3475_3423);
    put(4, message);
    put(8, 956);
    put(12, owner as u32);
    put(16, uid);
    put(20, flags);
    put(28, icon as u32);
    d
}

fn send(tray: HWND, mut d: Vec<u8>) -> HICON {
    RECEIVED.store(0, SeqCst);
    let mut c = COPYDATASTRUCT { dwData: 1, cbData: d.len() as u32, lpData: d.as_mut_ptr() as *mut _ };
    unsafe { SendMessageW(tray, WM_COPYDATA, tray as usize, &mut c as *mut _ as LPARAM) };
    RECEIVED.load(SeqCst)
}

fn main() {
    let args: Vec<String> = std::env::args().collect();
    let (ours_path, app_path) = (&args[1], &args[2]);
    let dir = std::env::temp_dir().join("iconswap-shelltest");
    std::fs::create_dir_all(&dir).unwrap();
    let config = dir.join("config.txt");
    let write = |line: &str| {
        std::fs::write(&config, format!("# prueba\n{}\n", line)).unwrap();
        unsafe { Sleep(1100) }; // the DLL rereads the config at most once per second
    };
    let me = std::env::current_exe().unwrap().file_stem().unwrap().to_string_lossy().to_string();
    write(&format!("app|Prueba|{};otro|{}|keep=1", me, ours_path));

    let mut ok = true;
    let mut check = |name: &str, pass: bool| { println!("{} {}", if pass { "OK   " } else { "FALLA" }, name); ok &= pass; };
    unsafe {
        let cls = wide("IconSwapTestTray");
        let wc = WNDCLASSW { style: 0, proc_: fake_tray, cls: 0, wnd: 0, inst: 0, icon: 0, cursor: 0, bg: 0, menu: std::ptr::null(), name: cls.as_ptr() };
        RegisterClassW(&wc);
        let tray = CreateWindowExW(0, cls.as_ptr(), cls.as_ptr(), 0, 0, 0, 0, 0, -3 /*HWND_MESSAGE*/, 0, 0, std::ptr::null());
        let dll = std::env::current_exe().unwrap().with_file_name("IconSwapShell.dll");
        let module = LoadLibraryW(wide(&dll.to_string_lossy()).as_ptr());
        let attach: unsafe extern "system" fn(HWND, *const u16) -> BOOL = std::mem::transmute(GetProcAddress(module, b"IconSwapAttachForTest\0".as_ptr()));
        check("engancha la ventana", attach(tray, wide(&config.to_string_lossy()).as_ptr()) != 0);

        let app = LoadImageW(0, wide(app_path).as_ptr(), 1, 16, 16, 0x10);
        let ours = LoadImageW(0, wide(ours_path).as_ptr(), 1, 16, 16, 0x10);
        let state = LoadIconW(0, 32515); // stands in for a state (call, unread)
        let refresh = RegisterWindowMessageW(wide(REFRESH_MSG).as_ptr());

        let r = send(tray, tray_msg(0, tray, app));
        check("icono normal del programa -> se reemplaza por el nuestro", r != app && pixels(r) == pixels(ours));
        check("nuestro propio icono -> no se toca", send(tray, tray_msg(1, tray, ours)) == ours);
        check("icono de estado con keep=1 -> se muestra el original", send(tray, tray_msg(1, tray, state)) == state);
        let r = send(tray, tray_msg(1, tray, app));
        check("vuelve el icono normal -> se reemplaza otra vez", pixels(r) == pixels(ours));

        write(&format!("app|Prueba|{}|{}|keep=0", me, ours_path));
        let r = send(tray, tray_msg(1, tray, state));
        let ours32 = LoadImageW(0, wide(ours_path).as_ptr(), 1, 32, 32, 0x10); // IDI_WARNING is 32 px
        check("icono de estado con keep=0 -> se reemplaza (al mismo tamano)", r != state && pixels(r) == pixels(ours32));

        write(&format!("app|Otro|otro_programa|{}|keep=1", ours_path));
        check("programa sin regla -> no se toca", send(tray, tray_msg(1, tray, app)) == app);

        write(&format!("app|Prueba|{}|{}|keep=0", me, ours_path));
        RECEIVED.store(0, SeqCst);
        SendMessageW(tray, refresh, 0, 0);
        let r = RECEIVED.load(SeqCst);
        check("refresco tras aplicar -> reenvia con nuestro icono", r != 0 && pixels(r) == pixels(ours));

        write(&format!("app|Otro|otro_programa|{}|keep=1", ours_path));
        RECEIVED.store(0, SeqCst);
        SendMessageW(tray, refresh, 0, 0);
        let r = RECEIVED.load(SeqCst);
        check("refresco tras restaurar -> reenvia el icono del programa", r != 0 && pixels(r) == pixels(app));

        let marked = 2 | 0x40; // NIF_ICON | NIF_REALTIME, as IconSwap sends it
        let r = send(tray, tray_msg_ex(1, tray, state, 7, marked));
        check("restaurar desde IconSwap con icono conocido -> vuelve el real del programa", pixels(r) == pixels(app));
        check("restaurar desde IconSwap sin icono conocido -> se deja el que manda", send(tray, tray_msg_ex(1, tray, state, 8, marked)) == state);
        write(&format!("app|Prueba|{}|{}|keep=1", me, ours_path));
        let r = send(tray, tray_msg_ex(1, tray, app, 8, marked));
        check("aplicar desde IconSwap sin icono conocido -> se pone el nuestro", r != app && pixels(r) == pixels(ours));
        write(&format!("app|Otro|otro_programa|{}|keep=1", ours_path));

        send(tray, tray_msg(2, tray, 0)); // NIM_DELETE
        RECEIVED.store(0, SeqCst);
        SendMessageW(tray, refresh, 0, 0);
        check("icono borrado -> ya no se reenvia", RECEIVED.load(SeqCst) == 0);
    }
    let _ = std::fs::remove_dir_all(&dir);
    println!("{}", if ok { "TODO OK" } else { "HAY FALLAS" });
    std::process::exit(if ok { 0 } else { 1 });
}
