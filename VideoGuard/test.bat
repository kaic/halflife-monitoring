@echo off
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /main:Tests /out:"%TEMP%\VideoGuardTests.exe" "%~dp0VideoGuard.cs" "%~dp0Tests.cs" && "%TEMP%\VideoGuardTests.exe"
