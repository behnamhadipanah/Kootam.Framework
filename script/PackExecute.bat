@echo off
setlocal
title Kootam NuGet Pack

rem ==========================================================================
rem  Kootam NuGet Pack
rem
rem  Updates the NuGet packages of every packable project and packs each one
rem  into <repo>\nugets in dependency order (innermost projects first).
rem  The work is done by PackExecute.ps1 next to this file.
rem
rem  Usage:
rem    PackExecute.bat                    keep the versions in the projects
rem    PackExecute.bat -Version 1.2.0     pack everything as 1.2.0
rem    PackExecute.bat -SkipUpdate        do not run "dotnet package update"
rem    PackExecute.bat -DryRun            only print the pack order
rem ==========================================================================

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0PackExecute.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

echo.
if "%EXITCODE%"=="0" (
    echo Operation completed.
) else (
    echo Operation finished with errors. Exit code: %EXITCODE%
)
pause
endlocal & exit /b %EXITCODE%
