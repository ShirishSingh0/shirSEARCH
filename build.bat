@echo off
echo Building shirSEARCH (WPF Control Center)...
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF
set XAML=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll

"%CSC%" /target:winexe /optimize+ /platform:anycpu ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:"%XAML%" ^
  /out:shirSEARCH.exe shirSEARCH.cs ControlCenterWindow.cs

if %ERRORLEVEL% EQU 0 (
    echo [SUCCESS] shirSEARCH.exe compiled successfully!
) else (
    echo [ERROR] Compilation failed.
)
pause
