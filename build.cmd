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
copy /y docs\CHANGELOG.txt dist\CHANGELOG.txt >nul
if errorlevel 1 exit /b 1
set "notes=/resource:docs\CHANGELOG.txt,CHANGELOG.txt /resource:src\Settings.xaml,Settings.xaml"
set "opts=/nologo /codepage:65001 /optimize+ /warnaserror+ /r:System.Windows.Forms.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Xml.Linq.dll"
"%fx%\csc.exe" %opts% %notes% /target:winexe /win32icon:src\Luma.ico /out:dist\Luma.exe ^
  /r:System.Drawing.dll /r:System.Xaml.dll /r:"%w%\WindowsBase.dll" ^
  /r:"%w%\PresentationCore.dll" /r:"%w%\PresentationFramework.dll" ^
  /resource:src\Widget.xaml,Widget.xaml src\*.cs
if errorlevel 1 exit /b 1
"%fx%\csc.exe" %opts% /target:winexe /win32icon:src\Luma.ico /out:dist\Luma-Setup.exe ^
  /win32manifest:setup\app.manifest /resource:dist\Luma.exe,Luma.exe src\Shortcuts.cs setup\Setup.cs
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $sha=[Security.Cryptography.SHA256]::Create(); $lines=foreach($name in 'Luma.exe','Luma-Setup.exe'){[BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes('dist\'+$name))).Replace('-','').ToLowerInvariant()+'  '+$name}; [IO.File]::WriteAllLines('dist\SHA256SUMS.txt',[string[]]$lines,[Text.Encoding]::ASCII)"
if errorlevel 1 exit /b 1
if /i not "%~1"=="test" exit /b 0
"%fx%\csc.exe" %opts% %notes% /target:exe /main:Checks /out:dist\Checks.exe ^
  /r:System.Drawing.dll /r:System.Xaml.dll /r:"%w%\WindowsBase.dll" ^
  /r:"%w%\PresentationCore.dll" /r:"%w%\PresentationFramework.dll" ^
  /resource:dist\Luma.exe,Luma.exe /resource:src\Widget.xaml,Widget.xaml ^
  src\Studio.cs src\StudioEditor.cs src\Group.cs src\Shade.cs src\Radial.cs src\Breaks.cs ^
  src\Usage.cs src\Hardware.cs src\StudioRuntime.cs tests\StudioChecks.cs ^
  src\MonitorTarget.cs src\MonitorBook.cs src\Displays.cs tests\MonitorChecks.cs ^
  src\Panel.cs src\Widget.cs src\Display.cs src\Rates.cs src\Updates.cs src\Releases.cs ^
  src\Profiles.cs src\Desktop.cs src\Indicator.cs src\PanelOptions.cs tests\FeatureChecks.cs ^
  src\Rules.cs src\Sessions.cs src\RuleEditor.cs src\Transfer.cs tests\AutomationChecks.cs ^
  src\Appearance.cs src\Themes.cs src\Layout.cs src\Personalize.cs src\Tray.cs src\Motion.cs tests\AppearanceChecks.cs ^
  src\Sun.cs src\Comfort.cs src\Away.cs src\Timed.cs src\Health.cs src\Versions.cs src\Archive.cs tests\SmartChecks.cs ^
  src\Automation.cs src\Schedule.cs src\ScheduleEditor.cs ^
  src\UpdateInstaller.cs src\Preferences.cs src\Settings.cs src\Hotkeys.cs src\Shortcuts.cs setup\Setup.cs tests\Checks.cs tests\ScheduleChecks.cs
if errorlevel 1 exit /b 1
dist\Checks.exe
exit /b %errorlevel%
