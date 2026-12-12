@echo off
setlocal

rem ==========================================================================
rem  Kootam build (Windows): builds every library in dependency order.
rem  Samples and test projects are not built. A project with no package of
rem  this version in <repo>\nugets yet is packed there after its build.
rem
rem  The work is done by dotnet_build.ps1 next to this file; the project order
rem  comes from script\common\kootam-projects.ps1.
rem
rem  Usage:
rem    dotnet_build.bat                     build with the KootamVersion in Directory.Build.props
rem    dotnet_build.bat <version>           build against Kootam packages of <version>
rem    dotnet_build.bat -DryRun             only print the build order
rem ==========================================================================

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0dotnet_build.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

echo.
if "%EXITCODE%"=="0" (
    echo Operation completed.
) else (
    echo Operation finished with errors. Exit code: %EXITCODE%
)
endlocal & exit /b %EXITCODE%
