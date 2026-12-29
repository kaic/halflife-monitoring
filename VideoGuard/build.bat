@echo off
rem Builds VideoGuard.exe into @Resources with the compiler that ships with Windows
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /target:winexe /platform:x64 /out:"%~dp0..\@Resources\VideoGuard.exe" "%~dp0VideoGuard.cs"
