<#
.SYNOPSIS
    Kootam NuGet pack (Windows). Normally started through dotnet_pack.bat.

.DESCRIPTION
    Packs every library project of the repository into <repo>\nugets with the
    given version, in dependency order: a package is packed only after every
    Kootam package it references has been packed, so each pack restores its
    Kootam.* dependencies from <repo>\nugets (see nuget.config).

    Sample projects (*.Sample) and test projects (*.UnitTest, *.Tests, tests\)
    are never packed.

    After a successful pack the default KootamVersion in Directory.Build.props
    is set to the version, so IDE builds restore the packages just created.

    Keep this script behaviourally equivalent to script/linux/dotnet_pack.sh.

.PARAMETER Version
    Package version to create, for example 1.2.0 or 1.2.0-beta.1.

.PARAMETER DryRun
    Only print the dependency order, do not pack.

.EXAMPLE
    .\dotnet_pack.ps1 1.2.0
    .\dotnet_pack.ps1 1.2.0 -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Version = "",
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version 2

if (-not $Version) {
    Write-Host "ERROR: the package version is required, for example: script\win\dotnet_pack.bat 1.2.0" -ForegroundColor Red
    exit 2
}

. (Join-Path $PSScriptRoot "..\common\kootam-projects.ps1")
Assert-Version $Version

$OutputDir = Join-Path $RepoRoot "nugets"
$PropsFile = Join-Path $RepoRoot "Directory.Build.props"

Step "Pack order for version $Version ($($order.Count) packages)"
Write-Order
if ($DryRun) { exit 0 }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: dotnet SDK not found on PATH." -ForegroundColor Red
    exit 1
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

# A rebuilt version (for example 1.2.0 packed again) would otherwise be served
# from the global packages cache, so drop the cached copy of this version.
$globalPackages = ""
$localsLine = (& dotnet nuget locals global-packages --list) | Select-Object -Last 1
if ($localsLine -match 'global-packages:\s*(.+)$') { $globalPackages = $Matches[1].Trim() }

$i = 0
foreach ($project in $order) {
    $i++
    $id = $projectId[$project]
    Step "[$i/$($order.Count)] $id $Version"
    Write-Host "Project: $($project.Substring($RepoRoot.Length + 1))"

    foreach ($ext in @('nupkg', 'snupkg')) {
        $old = Join-Path $OutputDir "$id.$Version.$ext"
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force }
    }
    if ($globalPackages) {
        $cached = Join-Path (Join-Path $globalPackages $id.ToLowerInvariant()) $Version
        if (Test-Path -LiteralPath $cached) { Remove-Item -LiteralPath $cached -Recurse -Force }
    }

    & dotnet pack $project -c $Configuration -o $OutputDir --force "-p:KootamVersion=$Version"
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "FAILED: $id. Packages that depend on it were not packed." -ForegroundColor Red
        exit 1
    }
}

# Make the new version the default for IDE builds.
if (Test-Path -LiteralPath $PropsFile) {
    $props = [System.IO.File]::ReadAllText($PropsFile)
    $props = [regex]::Replace($props, '(<KootamVersion\b[^>]*>)[^<]*(</KootamVersion>)', "`${1}$Version`${2}")
    [System.IO.File]::WriteAllText($PropsFile, $props, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ""
    Write-Host "Directory.Build.props: KootamVersion set to $Version."
}

Step "Done: $($order.Count) packages, version $Version, in $OutputDir"
exit 0
