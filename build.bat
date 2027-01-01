@echo off
rem Builds the three C# programs with the compiler that comes with Windows,
rem then the tray component with Rust and the installer with Inno Setup, if installed.
setlocal
cd /d "%~dp0"

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo csc.exe not found
    exit /b 1
)

set FLAGS=/nologo /optimize /platform:anycpu /win32icon:src\app.ico
set COMMON=src\Core.cs src\Procs.cs
set FORMS=/r:System.Windows.Forms.dll /r:System.Drawing.dll

"%CSC%" %FLAGS% /target:winexe /out:IconSwap.exe        %FORMS% %COMMON% src\Ops.cs src\Gui.cs || exit /b 1
"%CSC%" %FLAGS% /target:exe    /out:iconswap-cli.exe            %COMMON% src\Ops.cs src\Cli.cs || exit /b 1
"%CSC%" %FLAGS% /target:winexe /out:IconSwapWatcher.exe         %COMMON% src\Watcher.cs        || exit /b 1
echo Built IconSwap.exe, iconswap-cli.exe and IconSwapWatcher.exe

where cargo >nul 2>nul || (
    echo cargo not found, skipping the tray component
    exit /b 0
)
cargo build --release --quiet --manifest-path shell\Cargo.toml || exit /b 1
copy /y shell\target\release\IconSwapShell.dll . >nul
copy /y shell\target\release\IconSwapHost.exe . >nul
echo Built IconSwapShell.dll and IconSwapHost.exe

set ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe
if not exist "%ISCC%" set ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe
if not exist "%ISCC%" (
    echo Inno Setup not found, skipping the installer
    exit /b 0
)
"%ISCC%" /Q installer\IconSwap.iss || exit /b 1
echo Built dist\IconSwap-Setup.exe
