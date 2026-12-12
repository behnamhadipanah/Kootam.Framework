<#
.SYNOPSIS
    Kootam build (Windows). Normally started through dotnet_build.bat.

.DESCRIPTION
    Builds every library project of the repository in dependency order: a
    project is built only after every Kootam package it references, and the
    first failure stops the run. Kootam.* dependencies are restored from
    <repo>\nugets, so pack them first (script\win\dotnet_pack.bat).

    Sample projects (*.Sample) and test projects (*.UnitTest, *.Tests, tests\)
    are not built.

    Keep this script behaviourally equivalent to script/linux/dotnet_build.sh.

.PARAMETER Version
    KootamVersion of the Kootam.* packages to build against.
    Default: the KootamVersion in Directory.Build.props.

.PARAMETER DryRun
    Only print the dependency order, do not build.

.EXAMPLE
    .\dotnet_build.ps1
    .\dotnet_build.ps1 1.2.0
    .\dotnet_build.ps1 -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Version = "",
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version 2

. (Join-Path $PSScriptRoot "..\common\kootam-projects.ps1")
if (-not $Version) { $Version = Get-PropsVersion }
Assert-Version $Version

Step "Build order for version $Version ($($order.Count) projects)"
Write-Order
if ($DryRun) { exit 0 }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: dotnet SDK not found on PATH." -ForegroundColor Red
    exit 1
}

$i = 0
foreach ($project in $order) {
    $i++
    $id = $projectId[$project]
    Step "[$i/$($order.Count)] $id"
    Write-Host "Project: $($project.Substring($RepoRoot.Length + 1))"

    & dotnet build $project -c $Configuration "-p:KootamVersion=$Version"
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "FAILED: $id. Projects that depend on it were not built." -ForegroundColor Red
        exit 1
    }
}

Step "Done: $($order.Count) projects built ($Configuration, KootamVersion $Version)"
exit 0
