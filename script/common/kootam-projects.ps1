# Shared by script/win/dotnet_pack.ps1 and script/win/dotnet_build.ps1.
# Dot-source it; do not run it.
#
# Finds every library project of the repository (samples and test projects
# excluded) and sorts them in dependency order: a project comes after every
# Kootam package it references. After dot-sourcing, these are set:
#
#   $RepoRoot    repository root
#   $OutputDir   <repo>\nugets, the local package feed
#   $order       project paths in dependency order
#   $projectId   project path -> package id
#   $level       package id   -> dependency level (0 = no Kootam dependency)
#   $deps        project path -> Kootam package ids
#
# Keep this file behaviourally equivalent to script/common/kootam-projects.sh.

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$OutputDir = Join-Path $RepoRoot "nugets"
$Configuration = "Release"

function Step([string]$message) {
    Write-Host ""
    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host $message -ForegroundColor Yellow
    Write-Host "==================================================" -ForegroundColor Cyan
}

# Exit with an error unless $value is a valid package version.
function Assert-Version([string]$value) {
    if ($value -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$') {
        Write-Host "ERROR: '$value' is not a valid package version (expected x.y.z or x.y.z-suffix)." -ForegroundColor Red
        exit 2
    }
}

# KootamVersion currently set in Directory.Build.props.
function Get-PropsVersion {
    $props = [System.IO.File]::ReadAllText((Join-Path $RepoRoot "Directory.Build.props"))
    $m = [regex]::Match($props, '<KootamVersion\b[^>]*>\s*([^<]*?)\s*</KootamVersion>')
    if ($m.Success) { return $m.Groups[1].Value }
    return ""
}

# NuGet global packages folder (empty if unknown). Needs dotnet on PATH.
function Get-GlobalPackagesDir {
    $line = (& dotnet nuget locals global-packages --list) | Select-Object -Last 1
    if ($line -match 'global-packages:\s*(.+)$') { return $Matches[1].Trim() }
    return ""
}

# Remove $id $version from <repo>\nugets and from the global packages folder
# $globalPackages, so the next restore uses the package built now instead of
# an older copy with the same version.
function Remove-Package([string]$id, [string]$version) {
    foreach ($ext in @('nupkg', 'snupkg')) {
        $old = Join-Path $OutputDir "$id.$version.$ext"
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force }
    }
    if ($globalPackages) {
        $cached = Join-Path (Join-Path $globalPackages $id.ToLowerInvariant()) $version
        if (Test-Path -LiteralPath $cached) { Remove-Item -LiteralPath $cached -Recurse -Force }
    }
}

# Print the dependency order.
function Write-Order {
    $i = 0
    foreach ($project in $order) {
        $i++
        $id = $projectId[$project]
        $line = "{0,3}. [level {1}] {2,-40}" -f $i, $level[$id], $id
        if ($deps[$project].Count -gt 0) { $line += " <- " + ($deps[$project] -join ', ') }
        Write-Host $line
    }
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
