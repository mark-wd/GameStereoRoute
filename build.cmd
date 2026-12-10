@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo The .NET Framework 4.x compiler is missing. 1>&2
    popd
    exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /utf8output /codepage:65001 /win32manifest:src\app.manifest /win32icon:src\GameStereoRoute.ico /resource:src\GameStereoRoute.ico,GameStereoRoute.ico /out:GameStereoRoute.exe src\*.cs
set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%
