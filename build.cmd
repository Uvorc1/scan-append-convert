@echo off
rem Builds ScanAnhang.exe with the compiler that ships with Windows.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /win32res:src\ScanAnhang.res /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:ScanAnhang.exe src\*.cs
if errorlevel 1 (echo Build failed.) else (echo Done: ScanAnhang.exe)
pause
