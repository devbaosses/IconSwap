# IconSwap — Documentación técnica completa

> Herramienta portable para Windows 10/11 que cambia el ícono de **cualquier programa** en
> **Menú Inicio, Barra de tareas, Escritorio, Bandeja del sistema (^) y ventanas abiertas**.
> Este documento explica cómo funciona todo por dentro, para poder arreglarlo o retomarlo en otro PC
> (o pasárselo a una IA/persona que no conozca el proyecto).

---

## 1. Uso

Ver `README.txt` (uso, primera vez en un PC, límites) o `README.md`, ambos en inglés.

> El programa está en **inglés**. Aquí los botones y menús se nombran en español (Restaurar = *Restore*,
> Elegir proceso = *Choose process*, Desinstalar todo = *Uninstall everything from this PC*, etc.).

---

## 2. Archivos del paquete

| Archivo | Qué es |
|---|---|
| `IconSwap.exe` | Interfaz gráfica (WinForms, tema negro). |
| `IconSwapWatcher.exe` | Vigilante invisible. Se copia a `%LOCALAPPDATA%\IconSwap\` y arranca con Windows (acceso en la carpeta Inicio) **solo mientras haya íconos cambiados**. |
| `iconswap-cli.exe` | Versión por comandos (misma lógica). |
| `IconSwapHost.exe` + `IconSwapShell.dll` | Componente de bandeja (Rust, sección 6). Se copian a `%LOCALAPPDATA%\IconSwap\` y arrancan con Windows mientras haya íconos cambiados. |
| `src\*.cs`, `shell\` + `build.bat` | Código fuente. `build.bat` compila el C# con el `csc.exe` que trae Windows (.NET Framework 4, **C# 5**: no usar `$""`, `?.`, `=>` en propiedades, `out var`, etc.) y el componente con `cargo` si Rust está instalado (sin dependencias externas). |
| `README.txt`, `README.md` | Guía corta para usuarios (inglés); `README.md` es la portada de GitHub. |

Todos los `.exe` y `IconSwapShell.dll` deben ir juntos. No hace falta instalar nada más (ni Windhawk).

### Datos en cada PC (`%LOCALAPPDATA%\IconSwap\`)

| Ruta | Contenido |
|---|---|
| `config.txt` | Programas con ícono cambiado (formato abajo). |
| `icons\` | Copia de cada `.ico` usado, como `Programa-<md5 8>.ico` (md5 del **contenido**: un ícono distinto → nombre distinto, así Windows no muestra el viejo desde su caché; volver a aplicar el **mismo** `.ico` reutiliza el mismo archivo). |
| `backup\` | Copia de cada acceso directo original antes de tocarlo. |
| `IconSwapWatcher.exe`, `IconSwapHost.exe`, `IconSwapShell.dll` | Copias fijas de los procesos de fondo (así funciona aunque IconSwap esté en un pendrive). |
| `gui.txt` | Última carpeta usada para elegir `.ico`. |

### Formato de `config.txt`

```
app|<Nombre>|<spec de procesos>|<ruta .ico guardado>|keep=1[|pkg=<AppUserModelID>]
link|<ruta acceso directo>|<ícono original>|<índice original>[|aumid,own,pkgid]
```

- `spec de procesos`: elementos separados por `;`. `Nombre` = nombre de proceso sin `.exe`;
  `dir:C:\carpeta\` = cualquier proceso cuyo ejecutable esté dentro de esa carpeta (juegos de Steam/Epic).
- `keep=1`: respetar estados dinámicos de la bandeja (ver 6.3). `keep=0`: siempre el ícono propio.
- `pkg=`: app de la Store (ver 5.1).
- Marcas de un `link`: `aumid` = IconSwap le agregó un AppUserModelID (ver 5) y lo quita al restaurar;
  `own` = acceso creado por IconSwap (apps de la Store), se borra al restaurar; `pkgid` = ese acceso lleva el mismo
  ID que el paquete y reemplaza a la app en Inicio y búsqueda (restaurar requiere administrador, ver 5.1).
- El ícono original vacío significa "el ícono del propio programa".

---

## 3. Comandos (`iconswap-cli.exe`)

`iconswap-cli` sin argumentos muestra la ayuda (`check`, `find`, `apply`, `restore`, `list`, `programs`, `uninstall`).
`<programa>` puede ser el nombre del acceso directo, el nombre del `.exe`, o la ruta a un `.lnk`/`.url`/`.exe`.
Los programas que solo están en la bandeja no se encuentran por nombre visible: usar el nombre del exe.

---

## 4. Cómo se cambia cada lugar

### 4.1 Menú Inicio, barra de tareas anclada y escritorio
Son **accesos directos**. Se buscan en:
- `%APPDATA%\Microsoft\Windows\Start Menu` y `%ProgramData%\Microsoft\Windows\Start Menu`
- `%APPDATA%\Microsoft\Internet Explorer\Quick Launch` (incluye `User Pinned\TaskBar` = anclados)
- Escritorio del usuario y público

`.lnk`: se usa `IShellLinkW::SetIconLocation` (vía COM, conserva todo lo demás).
`.url` (juegos de Steam/Epic): se edita `IconFile=`/`IconIndex=` en `[InternetShortcut]`.

Después: `SHChangeNotify(SHCNE_UPDATEITEM)` por archivo, `SHCNE_ASSOCCHANGED`, `ie4uinit.exe -show`, y se
mata `StartMenuExperienceHost.exe` (Windows lo vuelve a abrir solo; el Menú Inicio guarda su propia caché de íconos).

**Agrupación** (qué accesos son "el mismo programa"): por lo que ejecutan exactamente (`exe + argumentos`),
y luego se unen grupos con el mismo nombre visible. ⚠️ No agrupar por proceso: el Riot Client y VALORANT
ejecutan el mismo `RiotClientServices.exe` con distintos argumentos (bug real que hubo).

No se listan los accesos de programas ya desinstalados (el `.exe` de destino no existe, o el juego de Steam/Epic
ya no está en ninguna biblioteca).

Se ocultan por defecto las herramientas de Windows (carpetas Administrative Tools, System Tools, Accessibility,
Windows PowerShell, objetivos dentro de `C:\Windows`…). Aparecen al buscar o con la opción del menú ···.

### 4.2 Proceso real detrás de cada acceso (`src\Procs.cs`, `ProcSpec.Resolve`)
| Acceso | Procesos |
|---|---|
| Normal (`programa.exe`) | `programa` |
| Squirrel (`Update.exe --processStart X.exe`, ej. Discord) | `X` |
| `RiotClientServices.exe --launch-product=valorant` | `VALORANT-Win64-Shipping;VALORANT` |
| `... --launch-product=league_of_legends` | `League of Legends;LeagueClient;LeagueClientUx` |
| `RiotClientServices.exe` sin argumentos (Riot Client) | `RiotClientServices;Riot Client` (servicio = bandeja; `Riot Client.exe` Electron = ventana) |
| `steam://rungameid/N` (también `run/N`, `launch/N`) o `steam.exe -applaunch N` | `dir:<carpeta del juego>` (lee `libraryfolders.vdf` y `appmanifest_N.acf`) |
| `com.epicgames.launcher://apps/...` | `dir:<InstallLocation>` (manifiestos en `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item`) |
| Otro lanzador con argumentos | ninguno (no tocar el lanzador) |
| Ejecutables dentro de `C:\Windows` | ninguno (solo se cambian accesos). **Excepción**: `C:\Windows\System32\DriverStore\` (drivers de NVIDIA, AMD, Realtek…) cuenta como programa normal (`Shortcut.IsWindowsFile`) |

Si no acierta, la interfaz tiene **Elegir proceso** (lista de procesos con ventana abierta).

Lista negra fija (`LiveIcons.Forbidden`): explorer, dwm, svchost, csrss, winlogon, sihost, ctfmon, conhost,
dllhost, rundll32, mmc, StartMenuExperienceHost, SearchHost, etc. Nunca se tocan.

**Anti-cheat**: la ruta de un proceso se obtiene con `NtQuerySystemInformation(SystemProcessIdInformation = 0x58)`,
**sin abrir el proceso** (como el Administrador de tareas). Nunca se inyecta ni se lee memoria de nada.
A las ventanas solo se les manda `WM_SETICON` (y a las de apps de la Store, su AppUserModelID). El componente de
bandeja corre solo en `explorer.exe`.

### 4.3 Ventanas abiertas y barra de tareas sin anclar (vigilante)
Cada 2 s el vigilante busca las ventanas visibles del programa y les manda `WM_SETICON` (ICON_SMALL y ICON_BIG)
con su propio HICON. La barra de tareas actualiza el botón al instante (comprobado).
- Apps Chromium/Electron (Spotify, Discord) **vuelven a poner su ícono** apenas se lo cambian: si una ventana
  "pelea" 2 veces, se la deja en paz (evita parpadeo). Para esas apps manda el acceso directo (4.1) o el caso 5.
- Los HICON viven en el proceso del vigilante: antes de destruirlos (cambio de config) se resetean las
  ventanas que los usan (`WM_SETICON NULL` → vuelven al ícono de su clase).

### 4.4 Bandeja del sistema
Dos modos:
- **Con el componente de bandeja** (normal): ver sección 6. Instantáneo, sin parpadeo, respeta estados,
  funciona con íconos protegidos.
- **Sin componente (respaldo, si faltan `IconSwapHost.exe`/`IconSwapShell.dll`)**: el vigilante llama `Shell_NotifyIcon(NIM_MODIFY)` con el `hWnd`+`uID` del programa.
  Windows lo permite desde otro proceso. El `uID` se descubre probando 0–64 y algunos típicos en las ventanas
  del programa (incluidas las *message-only*, `FindWindowEx(HWND_MESSAGE)`). Si no aparece, se reintenta a los 3 s
  (programa recién abierto) y luego cada 15, 30, 60 s, máximo 2 min (los juegos no tienen bandeja).
  Una vez encontrado, se repite cada 2 s porque las apps reponen su ícono (por eso se ve el original un
  momento, p. ej. Spotify al pasar el mouse).
  **No funciona** con íconos registrados por GUID (`NIF_GUID`: Discord, Vanguard…): Windows exige que lo
  cambie el mismo ejecutable.
  Al **restaurar** sin mod, la bandeja recibe el ícono del `.exe` (aproximado); el exacto vuelve al reabrir el programa.

---

## 5. Programas con AppUserModelID propio (caso Riot Client)

Algunas apps se registran con un identificador (`SetCurrentProcessExplicitAppUserModelID`, típico en Electron,
apps de la Store, Windows Terminal). Para esas ventanas **la barra de tareas ignora el ícono de la ventana**
y usa el del acceso directo con ese mismo ID; si no existe, el del `.exe`.
Ejemplo: Riot Client = `com.riotgames.RiotGames.RiotClient` (está en `resources\app.asar`).

Solución automática (vigilante, `LiveIcons.FixTaskbarIdentity`):
1. Se consulta el resolver interno del Explorador (el mismo que usa la barra):
   `CLSID 660B90C8-73A9-4B58-8CAE-355B7F55341B`, interfaz `IApplicationResolver8`
   `DE25675A-72DE-44B4-9373-05170450C140` (Windows 8+, no documentada):
   `GetAppIDForWindow(hwnd, &id, &pinPrevented, &explicit, &embedded)` y `GetBestShortcutForAppID(id, &IShellItem)`.
2. Si el ID es explícito:
   - y Windows asocia un acceso que no es nuestro → se le pone nuestro ícono (con respaldo);
   - y no hay acceso → se le escribe `System.AppUserModel.ID` (PKEY `{9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3},5`)
     a nuestro acceso del Menú Inicio y se marca `|aumid` en la config.
3. La barra guarda el ícono del botón: se **esconde y muestra la ventana** una vez (`SW_HIDE`/`SW_SHOWNA`)
   para recrearlo. Nunca con la ventana en primer plano (se reintenta después).
4. Restaurar quita el ID agregado y recrea los botones.

Nota: el resolver tiene caché; tras quitar un ID puede seguir reportando el acceso un rato.

### 5.1 Apps de la Store (Bloc de notas, Microsoft Store, Terminal…)
No tienen acceso directo: viven en `shell:AppsFolder` con un AppUserModelID de paquete
(ej. `Microsoft.WindowsNotepad_8wekyb3d8bbwe!App`), y Windows toma su ícono del paquete
(`C:\Program Files\WindowsApps`, protegido).
- **Lista** (`Core.PackagedApps`): se recorre `shell:AppsFolder` con `Shell.Application`; se queda con los
  IDs con `!`. La carpeta del paquete sale de `System.AppUserModel.PackageInstallPath` y el ejecutable, de
  `AppxManifest.xml` (`<Application Id=… Executable=… EntryPoint=…>`). Las del editor Windows
  (`_cw5n1h2txyewy`: Configuración, Copia de seguridad…) cuentan como herramientas de Windows.
- **Inicio y búsqueda, apps con alias de ejecución** (`<uap5:ExecutionAlias Alias="notepad.exe">` en el manifiesto,
  registrado en `%LOCALAPPDATA%\Microsoft\WindowsApps\`; `Core.PackageInfo`): se crea `Start Menu\Programs\<Nombre>.lnk`
  → **el alias**, con nuestro ícono y **el mismo ID que el paquete** (marcas `own,pkgid`). Windows junta las dos
  entradas por ID y se queda con la del acceso: en la búsqueda sale **una sola** "Bloc de notas", con nuestro ícono,
  y la barra de tareas también lo usa (sin tocar la ventana). Comprobado en Win11 26200.
  - El acceso **no** puede apuntar a `explorer.exe shell:AppsFolder\<ID>`: Windows resuelve ese ID a nuestro
    propio acceso y no abre nada. Por eso solo se usa con apps que tienen alias.
  - El Inicio y `SearchHost` toman los íconos del caché de accesos del shell (`%LOCALAPPDATA%\Microsoft\Windows\Caches\*.verNNN.db`),
    que Windows reescribe **~2,6 s** después de cada cambio en un acceso del Menú Inicio (medido). Reiniciarlos antes
    los deja con el ícono viejo. `Core.RestartShellUiWhenReady` toma el estado del caché antes de tocar los accesos,
    espera a que cambie (máx. 10 s) y recién ahí cierra `StartMenuExperienceHost` y `SearchHost`: el ícono sale en ~3 s.
    Corre en un hilo no de fondo, así que el CLI/la interfaz no terminan antes. (La búsqueda de apps de Win11 no usa el
    índice de archivos: tiene su propia base, `...\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\LocalState\Search\AppsIndex.db`,
    sin íconos; la carpeta Inicio del usuario ni siquiera está en el índice de archivos.)
  - **Restaurar requiere administrador**: al borrar el acceso, la app desaparece de la búsqueda (también la original)
    hasta reiniciar el servicio `WSearch` (`net stop/start`). Sin permisos, Restaurar avisa y no toca esa app, y
    *Desinstalar todo* se detiene sin borrar datos.
- **Inicio, apps sin alias**: se crea el acceso → `explorer.exe shell:AppsFolder\<ID>`, con nuestro ícono y el ID
  `IconSwap.<ID del paquete con . en vez de !>` (marca `own`; se borra al restaurar).
  ⚠️ El Inicio muestra **dos entradas** con el mismo nombre (la del paquete no se puede tocar): la nuestra es la del
  ícono nuevo, y es la que conviene anclar.
- **Barra de tareas, apps de escritorio empaquetadas sin alias** (`EntryPoint="Windows.FullTrustApplication"`;
  con marca `pkgid` no hace falta): el vigilante le pone a cada ventana el mismo ID `IconSwap.…` + `RelaunchCommand`,
  `RelaunchIconResource` y `RelaunchDisplayNameResource` (`SHGetPropertyStoreForWindow`, PKEY
  `{9F4C2855-…},2..5`). La barra deja de tratarla como la app del paquete y usa nuestro ícono (comprobado),
  agrupada con nuestro acceso si está anclado. Si el original del paquete está anclado, la ventana aparece aparte.
  Restaurar borra esas propiedades.
- **Apps UWP** (Microsoft Store: corren dentro de `ApplicationFrameHost`): su botón **no se puede cambiar** desde
  fuera (se probó el ID en la ventana marco y recrear el botón). Solo cambia el acceso del Inicio.

---

## 6. Componente de bandeja (`shell\`: `IconSwapShell.dll` + `IconSwapHost.exe`, Rust)

Reemplaza al antiguo mod de Windhawk "IconSwap Tray" (misma lógica). IconSwap ya no necesita Windhawk.

### 6.1 Cómo funciona
Cuando un programa llama `Shell_NotifyIcon`, `shell32` envía a la ventana `Shell_TrayWnd` del Explorador un
`WM_COPYDATA` con `dwData = 1` y una estructura `TRAYNOTIFYDATAW`:

```
offset 0   DWORD signature = 0x34753423
offset 4   DWORD message   (NIM_ADD 0, NIM_MODIFY 1, NIM_DELETE 2, ...)
offset 8   NOTIFYICONDATA32:
             +0  cbSize   +4 hWnd (32 bits)   +8 uID   +12 uFlags   +16 uCallbackMessage
             +20 hIcon (32 bits)  ...  +936 guidItem (GUID)
```
⚠️ En Windows 11 (build 26200) el mensaje mide **1484 bytes** (la documentación vieja dice 964; hay ~520 bytes
extra al final, probablemente la ruta del ejecutable). Por eso **no se debe fabricar este mensaje a mano**:
el componente solo modifica el `hIcon` dentro del mensaje real y deja el resto intacto.

El componente subclasea `Shell_TrayWnd` y en cada `WM_COPYDATA` de bandeja con `NIF_ICON`:
1. Lee `%LOCALAPPDATA%\IconSwap\config.txt` (máx. una vez por segundo si cambió).
2. `hWnd` → PID → ruta del exe (`NtQuerySystemInformation`, caché 30 s) → ¿coincide con algún `spec`?
3. Carga nuestro `.ico` al mismo tamaño que el ícono que mandó la app (`LoadImage` + hash de píxeles, cacheado,
   nunca se destruye).
4. Copia el buffer, reemplaza `hIcon` y llama al procedimiento original con la copia.

Mientras cambia íconos tiene el mutex `Local\IconSwapTrayMod`: así el vigilante **deja de tocar la bandeja**.
Si ese mutex ya existe al cargarse (lo crea también el antiguo mod de Windhawk), el componente se engancha pero
no cambia nada, y toma la bandeja apenas el mod desaparece.

**Reenvío**: por cada casilla de bandeja el componente guarda el **último mensaje real** del programa
(buffer completo, incluida la cola de 520 bytes con la que Windows valida al remitente), una copia de su
último ícono (`CopyIcon`) y su hash. IconSwap, después de guardar la config, publica el mensaje registrado
`IconSwapTrayRefresh` a `Shell_TrayWnd`; el componente relee la config y reenvía cada mensaje guardado como
`NIM_MODIFY` con `uFlags = NIF_ICON (| NIF_GUID)` y el ícono nuevo (o el original guardado si se restauró),
llamando directamente al procedimiento original (`DefSubclassProc`). Así funciona con programas que **solo
mandan su ícono al arrancar** (Riot Vanguard) y con íconos GUID protegidos.

Al aplicar, IconSwap primero manda `TaskbarCreated` a las ventanas del programa (así el componente aprende su
mensaje aunque se haya cargado después de que el programa arrancó; el `NIM_ADD` repetido que eso provoca
Windows lo ignora) y ~0,8 s después publica `IconSwapTrayRefresh`.

⚠️ Al recargar el componente se pierde lo aprendido; se vuelve a aprender con ese mismo paso al aplicar,
o al reiniciar el Explorador (Windows manda `TaskbarCreated` a todos).

### 6.2 Carga en el Explorador
- `Core.EnsureWatcher` (al aplicar) copia `IconSwapHost.exe` + `IconSwapShell.dll` a `%LOCALAPPDATA%\IconSwap`,
  crea `shell:startup\IconSwapHost.lnk` y lo arranca.
- `IconSwapHost.exe` pone un gancho `WH_GETMESSAGE` (`SetWindowsHookEx`) **solo en el hilo de `Shell_TrayWnd`**:
  Windows carga la DLL en el Explorador y llama `IconSwapHook` en ese hilo, que se fija en memoria
  (`GetModuleHandleEx`), crea el mutex `Local\IconSwapShell` y subclasea la bandeja; luego el anfitrión quita el gancho.
  No se usa `CreateRemoteThread` ni se abre ningún proceso.
- Cada 5 s el anfitrión mira si la bandeja cambió o si falta el mutex (Explorador reiniciado) y vuelve a cargarla.
  Cada 30 s mira la config: sin programas dos veces seguidas, publica `IconSwapShellUnload` (el componente quita la
  subclase y se libera 1 s después con `FreeLibraryAndExitThread`) y se cierra.
- Para reemplazar la DLL (versión nueva) IconSwap detiene el anfitrión, descarga el componente y copia.
- Consumo: ~1 MB dentro del Explorador, CPU solo cuando llega un ícono de bandeja.
- Pruebas sin tocar el Explorador: `shell\target\release\shelltest.exe <a.ico> <b.ico>` crea una bandeja falsa en su
  propio proceso y le manda mensajes de 1484 bytes como los de Windows (reemplazar, estados, refresco, borrado).
- Comprobar que está cargado: `tasklist /m IconSwapShell.dll` (debe salir `explorer.exe`).
- El antiguo mod de Windhawk (`local@iconswap-tray`) lo borra *Desinstalar todo* (como administrador: clave de HKLM).

### 6.3 Estados dinámicos (`keep=1`)
Por cada "casilla" de bandeja (`hWnd+uID` o GUID) el componente recuerda el hash de píxeles del **primer ícono que
manda la app** (= su ícono normal). Solo reemplaza los íconos con ese mismo hash; si la app manda uno distinto
(llamada en Discord, mensajes sin leer…) se muestra tal cual. Si el ícono entrante ya es el nuestro, no se toca.
Limitación: si el componente se carga cuando la app ya está en un estado especial, ese estado queda como "normal"
hasta que la app se reinicie (o se reinicie el Explorador). Con `keep=0` siempre se reemplaza.

---

## 7. Validador de `.ico` (`IcoChecker`)
- Lee el directorio ICO (`reserved=0`, `type=1`), cada entrada (PNG o BMP/DIB), comprueba que los datos estén
  dentro del archivo, tamaño real vs. declarado, que Windows lo pueda cargar (`LoadImage`).
- Errores (no deja aplicar): PNG renombrado a `.ico`, cabecera inválida, imágenes corruptas.
- Avisos: tamaños faltantes para la escala actual (bandeja 16, barra 24, Inicio 32, Alt+Tab 48 px × escala),
  sin 256 px, imágenes no cuadradas, tamaños sin versión de 32 bits.
- Ideal: **16, 20, 24, 32, 40, 48, 64 y 256 px, todos de 32 bits**.

---

## 8. Solución de problemas

| Síntoma | Causa probable / arreglo |
|---|---|
| El Menú Inicio sigue con el ícono viejo | Caché: volver a aplicar (reinicia el Menú Inicio). Si es el mismo `.ico` el archivo guardado no cambia de nombre; si persiste, `apply ... --restart-explorer` o cerrar sesión. |
| "Sin permiso" en algunos accesos | Están en `C:\ProgramData`: abrir IconSwap como administrador. |
| La barra de tareas (programa abierto, no anclado) no cambia | ¿Proceso correcto? (*Elegir proceso*). Si la app tiene AppUserModelID propio, ver sección 5 (el vigilante debe estar corriendo; el botón se refresca cuando la ventana no está en primer plano). |
| La bandeja vuelve al original un momento / no cambia en Discord y apps con GUID | El componente no está cargado (sección 6.2: `tasklist /m IconSwapShell.dll`, ¿corre `IconSwapHost.exe`?). Si está el antiguo mod de Windhawk, ese manda. |
| Un programa se actualizó y perdió el ícono | Recreó su acceso directo: volver a aplicar. |
| Los procesos de fondo no corren | Deben existir `IconSwapWatcher.lnk` e `IconSwapHost.lnk` en shell:startup. Se crean al aplicar. `iconswap-cli list` dice si corre el vigilante. |
| La Microsoft Store no cambia en la barra | Es UWP: no se puede (sección 5.1). |
| Quiero dejar el PC como estaba | Menú ··· → *Desinstalar todo* (o `iconswap-cli uninstall`); luego borrar la carpeta. |

Desinstalación manual (si no hay forma de abrir IconSwap):
1. Restaurar accesos desde `%LOCALAPPDATA%\IconSwap\backup\` (copias originales). Borrar los accesos marcados `own`.
2. Borrar `shell:startup\IconSwapWatcher.lnk` e `IconSwapHost.lnk`, terminar `IconSwapWatcher.exe` e `IconSwapHost.exe`,
   cerrar sesión (descarga el componente del Explorador) y borrar `%LOCALAPPDATA%\IconSwap`.
3. Si se agregó un AppUserModelID a un acceso (`|aumid` en la config), ese acceso respaldado en `backup\` no lo tiene.

---

## 9. Código fuente (`src\`)

| Archivo | Contenido |
|---|---|
| `Core.cs` | Común a los 3 `.exe` de C#: Win32 (`Native`), accesos directos (`Shortcut`), `Taskbar` (AppUserModelID de accesos y ventanas, resolver), `Store` (config, respaldos), `IcoChecker`, `LiveIcons` (bandeja de respaldo, `WM_SETICON`, identidad de barra, estado del componente). |
| `Procs.cs` | `ProcSpec`: resolver lanzadores, Steam/Epic, procesos en ejecución (una foto por segundo, sin abrir handles). |
| `Ops.cs` | `Core` (interfaz y CLI): listar (accesos, bandeja, apps de la Store), buscar, aplicar, restaurar, desinstalar, procesos de fondo. |
| `Gui.cs` | Interfaz. |
| `Cli.cs` | Comandos. |
| `Watcher.cs` | Bucle del vigilante (cada 2 s; mutex `Local\IconSwapWatcher`; se cierra solo si no quedan programas con proceso). |
| `shell\src\lib.rs` | `IconSwapShell.dll`: bandeja dentro del Explorador (sección 6). |
| `shell\src\host.rs` | `IconSwapHost.exe`: carga y recarga del componente. |
| `shell\src\win.rs` | Funciones de Windows declaradas a mano (sin crates). |
| `shell\src\shelltest.rs` | Prueba con bandeja falsa. |

Ver `build.bat` para qué archivos van en cada `.exe`. El ícono de la app es `src\app.ico`.
Probar la interfaz sin mostrar ventanas (si alguien está jugando): formularios fuera de pantalla + `DrawToBitmap`.

---

## 10. Historia de problemas encontrados (para no repetirlos)
1. **Falso aviso de 4/8 bits**: Windows usa la versión de 32 bits si existe → avisar solo si a un tamaño le falta.
2. **Spotify/Electron pelean `WM_SETICON`** → detectar y dejar de insistir (parpadeo).
3. **VALORANT**: el acceso abre `RiotClientServices --launch-product=valorant`; se agrupó con el Riot Client y se
   tocó la bandeja del cliente en vez del juego → agrupar por exe+argumentos y resolver lanzadores.
4. **Bandeja que vuelve al pasar el mouse / estados dinámicos** → mod de Windhawk.
5. **`TRAYNOTIFYDATA` de 1484 bytes en Win11** → nunca fabricarlo; modificar el real.
6. **Riot Client en la barra de tareas**: ventana de `Riot Client.exe` (otro proceso) + AppUserModelID propio →
   sección 5.
7. **Riot Vanguard no aparecía** (no tiene accesos directos): la lista ahora suma los programas de
   `HKCU\Control Panel\NotifyIconSettings` (todos los que han tenido ícono de bandeja) como "Solo bandeja";
   las rutas pueden venir como `{GUID de carpeta conocida}\...`.
8. **El ícono de Vanguard no cambiaba**: `vgtray` solo envía su ícono al arrancar y ante `TaskbarCreated`
   hace un `NIM_ADD` que Windows ignora (ya existe) → el mod guarda el último mensaje real y lo reenvía (v1.1).
9. **El ícono "NVIDIA Settings" de la bandeja no cambiaba**: lo registran dos procesos con el mismo uID 1051:
   `nvcontainer.exe` (NVIDIA App) y `NVDisplay.Container.exe` (driver, en `System32\DriverStore`). Como este último
   está dentro de `C:\Windows`, se escondía de la lista y de *Elegir proceso*, y solo se configuraba `nvcontainer`.
   → `DriverStore` ya no cuenta como "de Windows"; spec recomendado: `nvcontainer;NVDisplay.Container`.
10. **Aparecían programas desinstalados** (visto en otro PC con Win11): sus accesos directos quedan en el Menú
    Inicio/escritorio → se descartan los que apuntan a un `.exe` que ya no existe (sección 4.1).
11. **Dependía de Windhawk** para la bandeja perfecta → componente propio en Rust (sección 6). Primer intento: con
    el mod de Windhawk activo el componente no se enganchaba y por eso tampoco recibía la orden de descargarse →
    ahora siempre se engancha y solo cambia íconos si nadie más lo hace.
12. **Bloc de notas y Microsoft Store no aparecían** (apps empaquetadas, sin acceso directo) → sección 5.1.
13. **El Bloc de notas original seguía en la búsqueda** con su ícono, y el de IconSwap salía aparte → acceso con el
    mismo ID del paquete que abre la app por su alias (sección 5.1). Lo que se aprendió probando: con
    `explorer shell:AppsFolder\ID` como destino no abre nada (se resuelve a sí mismo); reiniciar `SearchHost` al
    instante no basta; y quitar el acceso borra la app de la búsqueda hasta reiniciar `WSearch` (administrador).
14. **Copias de un acceso quedaban en blanco al restaurar**: el usuario copió el acceso del Bloc de notas al escritorio;
    la copia no estaba en la config y seguía apuntando al `.ico` guardado, que se borra al restaurar →
    `Core.RestoreCopies`: al restaurar se buscan en Inicio, barra de tareas y escritorio los accesos que aún apuntan a
    ese `.ico` y se les devuelve el ícono del acceso del que se copiaron (mismo exe + argumentos), el del `.exe` del
    paquete si es app de la Store (`Core.PackageExe`; la ruta lleva la versión, se rompe si la app se actualiza), o
    el del programa. Sin ícono propio, un acceso al alias o con el ID del paquete muestra el ícono genérico, no el de
    la app (comprobado). Copias fuera de esas carpetas (ej. Documentos) no se encuentran.
15. **El ícono del Bloc de notas tardaba ~20 s en la búsqueda**: el Inicio y la búsqueda se reiniciaban al instante,
    antes de que Windows actualizara su caché de accesos (~2,6 s), y releían el ícono viejo; lo arreglaba recién el
    reinicio de seguridad de los 20 s → esperar a que cambie ese caché y reiniciar entonces (sección 5.1). Se descartó
    `ISearchCatalogManager2::PrioritizeMatchingURLs`: devuelve `0x80040D07` y esa carpeta no está en el índice.
16. **El ícono anclado de Steam en la barra de tareas no cambiaba** (el acceso anclado ya tenía el ícono nuevo):
    `SHChangeNotify(SHCNE_UPDATEITEM)` con la **ruta** no le llega a la barra. `Native.NotifyItemChanged` ahora manda
    además `SHCNE_UPDATEITEM` y `SHCNE_ATTRIBUTES` con el **ID list** del acceso (`ILCreateFromPathW`): con eso cambió al
    instante, sin reiniciar el Explorador (comprobado; no se aisló cuál de los dos avisos basta).
17. **Un acceso copiado al escritorio con IconSwap abierto no cambiaba**: la interfaz arma la lista de programas al
    abrirse y `Core.Apply` usaba esos accesos → `Apply` vuelve a buscar los que abren lo mismo (`LaunchKey`) y los suma.
    Si la copia ya tenía nuestro `.ico`, su original se toma del acceso del que se copió (si no, quedaría en blanco).
