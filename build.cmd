@echo off
setlocal
cd /d "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" set "FX=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
set "WPF=%FX%\WPF"
"%FX%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:anycpu ^
 /out:EthernetSwitch.exe /win32icon:Switch.ico /win32manifest:app.manifest ^
 /r:System.Management.dll /r:System.Xaml.dll /r:"%WPF%\WindowsBase.dll" ^
 /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\PresentationFramework.dll" ^
 /resource:Main.xaml,Main.xaml App.cs Ethernet.cs
exit /b %errorlevel%
