// IconSwapHost.exe: carga IconSwapShell.dll en el Explorador y la vuelve a cargar si el Explorador se reinicia.
// Cada 5 s mira si la bandeja sigue con el componente (dos llamadas baratas, sin abrir ningun proceso).
// Se cierra solo, y descarga el componente, cuando ya no quedan programas con icono cambiado.
#![windows_subsystem = "windows"]
#[path = "win.rs"]
mod win;

use win::*;

fn tray_window() -> HWND {
    unsafe { FindWindowW(wide("Shell_TrayWnd").as_ptr(), std::ptr::null()) }
}

fn config_has_apps() -> bool {
    let path = std::env::var("LOCALAPPDATA").unwrap_or_default() + "\\IconSwap\\config.txt";
    std::fs::read_to_string(path).map_or(false, |t| t.lines().any(|l| l.starts_with("app|")))
}

// Pone un gancho en el hilo de la bandeja, espera a que corra una vez y lo quita (la DLL se queda cargada sola)
fn load_into(tray: HWND, dll: &[u16]) {
    unsafe {
        let tid = GetWindowThreadProcessId(tray, std::ptr::null_mut());
        let module = LoadLibraryW(dll.as_ptr());
        if module == 0 { return; }
        let proc_ = GetProcAddress(module, b"IconSwapHook\0".as_ptr());
        let hook = if proc_.is_null() { 0 } else { SetWindowsHookExW(WH_GETMESSAGE, std::mem::transmute::<_, HOOKPROC>(proc_), module, tid) };
        if hook != 0 {
            PostMessageW(tray, WM_NULL, 0, 0);
            for _ in 0..30 {
                Sleep(100);
                if mutex_exists(SHELL_LOADED_MUTEX) { break; }
            }
            Sleep(300);
            UnhookWindowsHookEx(hook);
        }
        FreeLibrary(module);
    }
}

fn main() {
    unsafe {
        let _single = CreateMutexW(std::ptr::null(), 0, wide("Local\\IconSwapHost").as_ptr());
        if GetLastError() == ERROR_ALREADY_EXISTS { return; }
        let dll_path = std::env::current_exe().map(|p| p.with_file_name("IconSwapShell.dll")).unwrap_or_default();
        let dll = wide(&dll_path.to_string_lossy());
        let unload = RegisterWindowMessageW(wide(UNLOAD_MSG).as_ptr());
        let (mut last_tray, mut idle) = (0, 0);
        for tick in 0u32.. {
            let tray = tray_window();
            // Explorador nuevo (sin el componente), bandeja recreada, o nadie manejando la bandeja (se quito el mod de Windhawk)
            if tray != 0 && (tray != last_tray || !mutex_exists(SHELL_LOADED_MUTEX) || !mutex_exists(TRAY_ACTIVE_MUTEX)) {
                load_into(tray, &dll);
                last_tray = tray;
            }
            if tick % 6 == 0 {
                idle = if config_has_apps() { 0 } else { idle + 1 };
                if idle >= 2 {
                    if tray != 0 { PostMessageW(tray, unload, 0, 0); }
                    return;
                }
            }
            Sleep(5000);
        }
    }
}
