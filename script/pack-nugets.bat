@echo off
setlocal

rem ==========================================================================
rem  Kootam NuGet pack (Windows)
rem
rem  Packs every library project into <repo>\nugets with the given version,
rem  in dependency order. Samples and test projects are not packed.
rem  The work is done by pack-nugets.ps1 next to this file.
rem
rem  Usage:
rem    pack-nugets.bat <version>            for example: pack-nugets.bat 1.2.0
rem    pack-nugets.bat <version> -DryRun    only print the pack order
rem ==========================================================================

if "%~1"=="" (
    echo ERROR: the package version is required, for example: pack-nugets.bat 1.2.0
    exit /b 2
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0pack-nugets.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

echo.
if "%EXITCODE%"=="0" (
    echo Operation completed.
) else (
    echo Operation finished with errors. Exit code: %EXITCODE%
)
endlocal & exit /b %EXITCODE%
