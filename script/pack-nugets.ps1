<#
.SYNOPSIS
    Kootam NuGet pack (Windows). Normally started through pack-nugets.bat.

.DESCRIPTION
    Packs every library project of the repository into <repo>\nugets with the
    given version, in dependency order: a package is packed only after every
    Kootam package it references has been packed, so each pack restores its
    Kootam.* dependencies from <repo>\nugets (see nuget.config).

    Sample projects (*.Sample) and test projects (*.UnitTest, *.Tests, tests\)
    are never packed.

    After a successful pack the default KootamVersion in Directory.Build.props
    is set to the version, so IDE builds restore the packages just created.

    Keep this script behaviourally equivalent to script/pack-nugets.sh.

.PARAMETER Version
    Package version to create, for example 1.2.0 or 1.2.0-beta.1.

.PARAMETER DryRun
    Only print the dependency order, do not pack.

.EXAMPLE
    .\pack-nugets.ps1 1.2.0
    .\pack-nugets.ps1 1.2.0 -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Version = "",
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version 2

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$OutputDir = Join-Path $RepoRoot "nugets"
$PropsFile = Join-Path $RepoRoot "Directory.Build.props"
$Configuration = "Release"

if (-not $Version) {
    Write-Host "ERROR: the package version is required, for example: pack-nugets.bat 1.2.0" -ForegroundColor Red
    exit 2
}
if ($Version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$') {
    Write-Host "ERROR: '$Version' is not a valid package version (expected x.y.z or x.y.z-suffix)." -ForegroundColor Red
    exit 2
}

function Step([string]$message) {
    Write-Host ""
    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host $message -ForegroundColor Yellow
    Write-Host "==================================================" -ForegroundColor Cyan
}

# ---------------------------------------------------------------------------
# 1. Find the packable projects
# ---------------------------------------------------------------------------

# Project file without XML comments.
function Get-ProjectXml([string]$path) {
    $text = [System.IO.File]::ReadAllText($path)
    return [regex]::Replace($text, '<!--.*?-->', '', [System.Text.RegularExpressions.RegexOptions]::Singleline)
}

function Get-Property([string]$xml, [string]$name) {
    $m = [regex]::Match($xml, "<$name>\s*([^<]*?)\s*</$name>")
    if ($m.Success) { return $m.Groups[1].Value }
    return ""
}

function Test-Packable([string]$path, [string]$xml) {
    $relative = $path.Substring($RepoRoot.Length).Replace('\', '/')
    if ($relative -match '/(tests|test)/') { return $false }
    $name = [System.IO.Path]::GetFileNameWithoutExtension($path)
    if ($name -match '\.(Sample|Samples|UnitTest|UnitTests|Test|Tests|IntegrationTest|IntegrationTests)$') { return $false }
    if ($xml -match '(?i)<IsPackable>\s*false\s*</IsPackable>') { return $false }
    return $true
}

# Every *.csproj, skipping bin, obj, nugets and hidden folders.
function Find-Projects([string]$dir) {
    foreach ($sub in Get-ChildItem -LiteralPath $dir -Directory -Force) {
        if ($sub.Name.StartsWith('.') -or @('bin', 'obj', 'nugets') -contains $sub.Name) { continue }
        Find-Projects $sub.FullName
    }
    Get-ChildItem -LiteralPath $dir -File -Filter '*.csproj' -Force | ForEach-Object { $_.FullName }
}

$projects = New-Object System.Collections.Generic.List[string]
$projectId = @{}   # project path -> package id
$idProject = @{}   # package id   -> project path
$projectXml = @{}

foreach ($project in (Find-Projects $RepoRoot | Sort-Object { $_ } -CaseSensitive)) {
    $xml = Get-ProjectXml $project
    if (-not (Test-Packable $project $xml)) { continue }
    $id = Get-Property $xml 'PackageId'
    if (-not $id) { $id = Get-Property $xml 'AssemblyName' }
    if (-not $id) { $id = [System.IO.Path]::GetFileNameWithoutExtension($project) }
    if ($idProject.ContainsKey($id)) {
        Write-Host "ERROR: package id '$id' is produced by two projects:" -ForegroundColor Red
        Write-Host "  $($idProject[$id])"
        Write-Host "  $project"
        exit 1
    }
    $projects.Add($project)
    $projectId[$project] = $id
    $idProject[$id] = $project
    $projectXml[$project] = $xml
}

if ($projects.Count -eq 0) {
    Write-Host "ERROR: no packable projects found under $RepoRoot." -ForegroundColor Red
    exit 1
}

# ---------------------------------------------------------------------------
# 2. Internal dependencies: PackageReference to a Kootam package built here,
#    or a ProjectReference to a packable project.
# ---------------------------------------------------------------------------

$deps = @{}   # project path -> sorted package ids

foreach ($project in $projects) {
    $xml = $projectXml[$project]
    $dir = Split-Path $project -Parent
    $found = New-Object System.Collections.Generic.HashSet[string]

    foreach ($m in [regex]::Matches($xml, '<PackageReference[^>]*Include="([^"]+)"')) {
        $ref = $m.Groups[1].Value
        if ($idProject.ContainsKey($ref) -and $ref -ne $projectId[$project]) { [void]$found.Add($ref) }
    }
    foreach ($m in [regex]::Matches($xml, '<ProjectReference[^>]*Include="([^"]+)"')) {
        $path = [System.IO.Path]::GetFullPath((Join-Path $dir $m.Groups[1].Value))
        if ($projectId.ContainsKey($path)) { [void]$found.Add($projectId[$path]) }
    }
    $deps[$project] = @($found | Sort-Object -CaseSensitive)
}

# ---------------------------------------------------------------------------
# 3. Dependency order: level 0 has no Kootam dependency, level n depends only
#    on lower levels. Inside a level projects are sorted by package id.
# ---------------------------------------------------------------------------

$order = New-Object System.Collections.Generic.List[string]
$level = @{}   # package id -> level
$remaining = @($projects)
$current = 0

while ($remaining.Count -gt 0) {
    $ready = @(); $blocked = @()
    foreach ($project in $remaining) {
        $ok = $true
        foreach ($dep in $deps[$project]) { if (-not $level.ContainsKey($dep)) { $ok = $false; break } }
        if ($ok) { $ready += $project } else { $blocked += $project }
    }
    if ($ready.Count -eq 0) {
        Write-Host "ERROR: circular dependency between these projects:" -ForegroundColor Red
        foreach ($project in $blocked) { Write-Host "  $($projectId[$project]) -> $($deps[$project] -join ', ')" }
        exit 1
    }
    $ready = @($ready | Sort-Object { $projectId[$_] } -CaseSensitive)
    foreach ($project in $ready) { $order.Add($project) }
    foreach ($project in $ready) { $level[$projectId[$project]] = $current }
    $remaining = $blocked
    $current++
}

Step "Pack order for version $Version ($($order.Count) packages)"
$i = 0
foreach ($project in $order) {
    $i++
    $id = $projectId[$project]
    $line = "{0,3}. [level {1}] {2,-40}" -f $i, $level[$id], $id
    if ($deps[$project].Count -gt 0) { $line += " <- " + ($deps[$project] -join ', ') }
    Write-Host $line
}

if ($DryRun) { exit 0 }

# ---------------------------------------------------------------------------
# 4. Pack, one project at a time
# ---------------------------------------------------------------------------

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

# ---------------------------------------------------------------------------
# 5. Make the new version the default for IDE builds
# ---------------------------------------------------------------------------

if (Test-Path -LiteralPath $PropsFile) {
    $props = [System.IO.File]::ReadAllText($PropsFile)
    $props = [regex]::Replace($props, '(<KootamVersion\b[^>]*>)[^<]*(</KootamVersion>)', "`${1}$Version`${2}")
    [System.IO.File]::WriteAllText($PropsFile, $props, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ""
    Write-Host "Directory.Build.props: KootamVersion set to $Version."
}

Step "Done: $($order.Count) packages, version $Version, in $OutputDir"
exit 0
