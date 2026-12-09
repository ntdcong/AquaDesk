@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

if not exist "%CSC%" (
  echo [LOI] Khong tim thay csc.exe.
  pause
  exit /b 1
)

taskkill /IM AquaDesk.exe /F >nul 2>nul
del "%APPDATA%\AquaDesk\settings.ini" >nul 2>nul

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:AquaDesk.exe Program.cs /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll

if errorlevel 1 (
  echo [LOI] Build that bai.
  pause
  exit /b 1
)

start "" AquaDesk.exe
endlocal