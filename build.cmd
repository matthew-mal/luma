@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "w=%fx%\WPF"
if not exist "%fx%\csc.exe" (
  echo .NET Framework 4.x x64 compiler not found
  exit /b 1
)
if not exist dist mkdir dist
set "opts=/nologo /codepage:65001 /optimize+ /warnaserror+ /r:System.Windows.Forms.dll"
"%fx%\csc.exe" %opts% /target:winexe /win32icon:src\Luma.ico /out:dist\Luma.exe ^
  /r:System.Drawing.dll /r:System.Xaml.dll /r:"%w%\WindowsBase.dll" ^
  /r:"%w%\PresentationCore.dll" /r:"%w%\PresentationFramework.dll" ^
  /resource:src\Widget.xaml,Widget.xaml src\*.cs
if errorlevel 1 exit /b 1
"%fx%\csc.exe" %opts% /target:winexe /win32icon:src\Luma.ico /out:dist\Luma-Setup.exe ^
  /win32manifest:setup\app.manifest /resource:dist\Luma.exe,Luma.exe setup\Setup.cs
if errorlevel 1 exit /b 1
if /i not "%~1"=="test" exit /b 0
"%fx%\csc.exe" %opts% /target:exe /main:Checks /out:dist\Checks.exe ^
  /r:System.Drawing.dll /r:System.Xaml.dll /r:"%w%\WindowsBase.dll" ^
  /r:"%w%\PresentationCore.dll" /r:"%w%\PresentationFramework.dll" ^
  /resource:dist\Luma.exe,Luma.exe /resource:src\Widget.xaml,Widget.xaml ^
  src\Panel.cs src\Widget.cs src\Display.cs src\Rates.cs setup\Setup.cs tests\Checks.cs
if errorlevel 1 exit /b 1
dist\Checks.exe
exit /b %errorlevel%
