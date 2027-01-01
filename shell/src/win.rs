// Funciones de Windows que usan el componente y el anfitrion
#![allow(non_snake_case, non_camel_case_types, dead_code, clippy::upper_case_acronyms)]
use std::ffi::c_void;

pub type HWND = isize;
pub type HANDLE = isize;
pub type HMODULE = isize;
pub type HICON = isize;
pub type BOOL = i32;
pub type WPARAM = usize;
pub type LPARAM = isize;
pub type LRESULT = isize;

pub const WM_NULL: u32 = 0;
pub const WM_COPYDATA: u32 = 0x4A;
pub const WH_GETMESSAGE: i32 = 3;
pub const SYNCHRONIZE: u32 = 0x0010_0000;
pub const ERROR_ALREADY_EXISTS: u32 = 183;

#[repr(C)]
pub struct COPYDATASTRUCT { pub dwData: usize, pub cbData: u32, pub lpData: *mut c_void }
#[repr(C)]
pub struct ICONINFO { pub fIcon: BOOL, pub xHotspot: u32, pub yHotspot: u32, pub hbmMask: isize, pub hbmColor: isize }
#[repr(C)]
pub struct BITMAP { pub bmType: i32, pub bmWidth: i32, pub bmHeight: i32, pub bmWidthBytes: i32, pub bmPlanes: u16, pub bmBitsPixel: u16, pub bmBits: *mut c_void }
#[repr(C)]
pub struct BITMAPINFOHEADER {
    pub biSize: u32, pub biWidth: i32, pub biHeight: i32, pub biPlanes: u16, pub biBitCount: u16, pub biCompression: u32,
    pub biSizeImage: u32, pub biXPelsPerMeter: i32, pub biYPelsPerMeter: i32, pub biClrUsed: u32, pub biClrImportant: u32,
}
#[repr(C)]
pub struct BITMAPINFO { pub bmiHeader: BITMAPINFOHEADER, pub bmiColors: [u32; 1] }
#[repr(C)]
pub struct UNICODE_STRING { pub Length: u16, pub MaximumLength: u16, pub Buffer: *mut u16 }
#[repr(C)]
pub struct SYSTEM_PROCESS_ID_INFORMATION { pub ProcessId: isize, pub ImageName: UNICODE_STRING }

pub type SUBCLASSPROC = unsafe extern "system" fn(HWND, u32, WPARAM, LPARAM, usize, usize) -> LRESULT;
pub type HOOKPROC = unsafe extern "system" fn(i32, WPARAM, LPARAM) -> LRESULT;
pub type THREADPROC = unsafe extern "system" fn(*mut c_void) -> u32;

#[link(name = "user32")]
extern "system" {
    pub fn FindWindowW(cls: *const u16, name: *const u16) -> HWND;
    pub fn GetWindowThreadProcessId(h: HWND, pid: *mut u32) -> u32;
    pub fn IsWindow(h: HWND) -> BOOL;
    pub fn PostMessageW(h: HWND, m: u32, w: WPARAM, l: LPARAM) -> BOOL;
    pub fn LoadImageW(inst: isize, name: *const u16, typ: u32, cx: i32, cy: i32, flags: u32) -> isize;
    pub fn CopyIcon(h: HICON) -> HICON;
    pub fn DestroyIcon(h: HICON) -> BOOL;
    pub fn GetIconInfo(h: HICON, ii: *mut ICONINFO) -> BOOL;
    pub fn GetDC(h: HWND) -> isize;
    pub fn ReleaseDC(h: HWND, dc: isize) -> i32;
    pub fn GetSystemMetrics(i: i32) -> i32;
    pub fn RegisterWindowMessageW(s: *const u16) -> u32;
    pub fn ChangeWindowMessageFilter(msg: u32, flag: u32) -> BOOL;
    pub fn SetWindowsHookExW(id: i32, f: HOOKPROC, m: HMODULE, tid: u32) -> isize;
    pub fn UnhookWindowsHookEx(h: isize) -> BOOL;
    pub fn CallNextHookEx(h: isize, code: i32, w: WPARAM, l: LPARAM) -> LRESULT;
}

#[link(name = "gdi32")]
extern "system" {
    pub fn GetObjectW(h: isize, c: i32, p: *mut c_void) -> i32;
    pub fn GetDIBits(dc: isize, bmp: isize, start: u32, lines: u32, bits: *mut c_void, bi: *mut BITMAPINFO, usage: u32) -> i32;
    pub fn DeleteObject(h: isize) -> BOOL;
}

#[link(name = "kernel32")]
extern "system" {
    pub fn CreateMutexW(attr: *const c_void, own: BOOL, name: *const u16) -> HANDLE;
    pub fn OpenMutexW(access: u32, inherit: BOOL, name: *const u16) -> HANDLE;
    pub fn CloseHandle(h: HANDLE) -> BOOL;
    pub fn GetLastError() -> u32;
    pub fn GetCurrentThreadId() -> u32;
    pub fn LoadLibraryW(name: *const u16) -> HMODULE;
    pub fn FreeLibrary(m: HMODULE) -> BOOL;
    pub fn GetProcAddress(m: HMODULE, name: *const u8) -> *const c_void;
    pub fn GetModuleHandleExW(flags: u32, addr: *const u16, m: *mut HMODULE) -> BOOL;
    pub fn FreeLibraryAndExitThread(m: HMODULE, code: u32) -> !;
    pub fn CreateThread(attr: *const c_void, stack: usize, f: THREADPROC, param: *mut c_void, flags: u32, tid: *mut u32) -> HANDLE;
    pub fn Sleep(ms: u32);
    pub fn GetTickCount() -> u32;
    pub fn GetLogicalDriveStringsW(n: u32, buf: *mut u16) -> u32;
    pub fn QueryDosDeviceW(dev: *const u16, target: *mut u16, n: u32) -> u32;
}

#[link(name = "comctl32")]
extern "system" {
    pub fn SetWindowSubclass(h: HWND, f: SUBCLASSPROC, id: usize, data: usize) -> BOOL;
    pub fn RemoveWindowSubclass(h: HWND, f: SUBCLASSPROC, id: usize) -> BOOL;
    pub fn DefSubclassProc(h: HWND, m: u32, w: WPARAM, l: LPARAM) -> LRESULT;
}

#[link(name = "ntdll")]
extern "system" {
    pub fn NtQuerySystemInformation(cls: u32, info: *mut c_void, len: u32, ret: *mut u32) -> i32;
}

/// Cadena terminada en cero para la API de Windows
pub fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(std::iter::once(0)).collect()
}

pub fn mutex_exists(name: &str) -> bool {
    unsafe {
        let h = OpenMutexW(SYNCHRONIZE, 0, wide(name).as_ptr());
        if h == 0 { return false; }
        CloseHandle(h);
        true
    }
}

// Nombres compartidos con IconSwap (C#)
pub const TRAY_ACTIVE_MUTEX: &str = "Local\\IconSwapTrayMod";   // bandeja instantanea activa (componente o mod de Windhawk)
pub const SHELL_LOADED_MUTEX: &str = "Local\\IconSwapShell";    // el componente esta cargado en el Explorador
pub const REFRESH_MSG: &str = "IconSwapTrayRefresh";            // reenviar los iconos de bandeja con la configuracion nueva
pub const UNLOAD_MSG: &str = "IconSwapShellUnload";             // el componente se descarga del Explorador
