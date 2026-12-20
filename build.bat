@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /platform:anycpu /out:WRDL.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /r:System.Security.dll /r:System.Xml.dll ^
  src\Program.cs src\Engine.cs src\Quark.cs
echo.
if errorlevel 1 (echo 编译失败) else (echo 编译完成：WRDL.exe)
pause
