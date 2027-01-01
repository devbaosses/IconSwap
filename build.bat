@echo off
rem Builds IconSwap: the GUI, the CLI and the watcher with the C# compiler that ships with Windows (.NET Framework 4);
rem the tray component (IconSwapShell.dll + IconSwapHost.exe) with Rust (cargo), if installed.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (echo csc.exe not found & exit /b 1)
set OPTS=/nologo /optimize /platform:anycpu
set ICON=
if exist src\app.ico set ICON=/win32icon:src\app.ico
set BASE=src\Core.cs src\Procs.cs
"%CSC%" %OPTS% /target:winexe %ICON% /out:IconSwap.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll %BASE% src\Ops.cs src\Gui.cs || exit /b 1
"%CSC%" %OPTS% /target:exe %ICON% /out:iconswap-cli.exe %BASE% src\Ops.cs src\Cli.cs || exit /b 1
"%CSC%" %OPTS% /target:winexe /out:IconSwapWatcher.exe %BASE% src\Watcher.cs || exit /b 1
where cargo >nul 2>nul || (echo No Rust: skipping the tray component & goto done)
cargo build --release --quiet --manifest-path shell\Cargo.toml || exit /b 1
copy /y shell\target\release\IconSwapShell.dll . >nul
copy /y shell\target\release\IconSwapHost.exe . >nul
:done
echo Built: IconSwap.exe (GUI), iconswap-cli.exe (CLI), IconSwapWatcher.exe (watcher), IconSwapHost.exe + IconSwapShell.dll (tray)
