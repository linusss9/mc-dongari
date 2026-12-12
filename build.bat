@echo off
chcp 65001 >nul
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "DIR=%~dp0"
set "OUT=%DIR%..\마크동아리.exe"

if not exist "%CSC%" (
    echo [ERROR] .NET Framework 4.8 C# compiler not found: %CSC%
    pause
    exit /b 1
)

echo Building "%OUT%" ...
"%CSC%" /nologo /target:winexe /optimize+ /utf8output ^
  /out:"%OUT%" ^
  /win32icon:"%DIR%app.ico" ^
  /resource:"%DIR%manifest.json",manifest.json ^
  /resource:"%DIR%logo.png",logo.png ^
  /reference:System.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /reference:System.Web.Extensions.dll ^
  /reference:System.IO.Compression.dll ^
  /reference:System.IO.Compression.FileSystem.dll ^
  "%DIR%Program.cs"

if errorlevel 1 (
    echo [ERROR] Build failed!
    exit /b 1
)
echo [OK] Build succeeded: "%OUT%"
