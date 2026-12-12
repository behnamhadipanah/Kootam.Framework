@echo off
setlocal

rem ==========================================================================
rem  Kootam NuGet pack (Windows): packs every library into <repo>\nugets in
rem  dependency order. Samples and test projects are not packed.
rem
rem  The work is done by dotnet_pack.ps1 next to this file; the project order
rem  comes from script\common\kootam-projects.ps1.
rem
rem  Usage:
rem    dotnet_pack.bat <version>            for example: dotnet_pack.bat 1.2.0
rem    dotnet_pack.bat <version> -DryRun    only print the pack order
rem ==========================================================================

if "%~1"=="" (
    echo ERROR: the package version is required, for example: dotnet_pack.bat 1.2.0
    exit /b 2
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0dotnet_pack.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

echo.
if "%EXITCODE%"=="0" (
    echo Operation completed.
) else (
    echo Operation finished with errors. Exit code: %EXITCODE%
)
endlocal & exit /b %EXITCODE%
