<#
.SYNOPSIS
    Kootam NuGet Pack

.DESCRIPTION
    Updates the NuGet packages of every packable project in the repository and
    packs each project into <repo>\nugets, one project at a time, in dependency
    order: projects with no internal (Kootam) dependencies first, the projects
    that depend on them after. Every project restores its Kootam.* dependencies
    from <repo>\nugets, so it always consumes the packages built a moment ago.

    Keep this script behaviourally equivalent to script/linux/PackExecute.sh.

.PARAMETER Version
    Pack every project with this version and point every Kootam.*
    PackageReference at it. Without it the version already in each project
    (default 1.0.0) is kept.

.PARAMETER SkipUpdate
    Do not run "dotnet package update" on the projects.

.PARAMETER DryRun
    Only print the pack order, then exit.

.EXAMPLE
    .\PackExecute.ps1
    .\PackExecute.ps1 -Version 1.2.0
    .\PackExecute.ps1 -DryRun
#>
[CmdletBinding()]
param(
    [string]$Version = "",
    [switch]$SkipUpdate,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version 2

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$OutputDir = Join-Path $RepoRoot "nugets"
$Configuration = "Release"

if ($Version -and $Version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+([.-][0-9A-Za-z.-]+)?$') {
    Write-Host "ERROR: '$Version' is not a valid package version." -ForegroundColor Red
    exit 2
}

function Step([string]$message) {
    Write-Host ""
    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host $message -ForegroundColor Yellow
    Write-Host "==================================================" -ForegroundColor Cyan
}

# ---------------------------------------------------------------------------
# 1. Discover packable projects
# ---------------------------------------------------------------------------

# Project file content with XML comments removed.
function Get-ProjectText([string]$path) {
    $text = [System.IO.File]::ReadAllText($path)
    return [regex]::Replace($text, '(?s)<!--.*?-->', '')
}

# First value of an MSBuild property in a project file, or empty.
function Get-Property([string]$path, [string]$name) {
    $text = [System.IO.File]::ReadAllText($path)
    $m = [regex]::Match($text, "<$name>\s*([^<]*?)\s*</$name>")
    if ($m.Success) { return $m.Groups[1].Value }
    return ""
}

function Test-Packable([string]$path) {
    $normalized = $path.Replace('\', '/')
    if ($normalized -match '/(tests|test|bin|obj)/') { return $false }
    $name = [System.IO.Path]::GetFileNameWithoutExtension($path)
    if ($name -match '\.(Sample|Samples|UnitTest|UnitTests|Test|Tests|IntegrationTest|IntegrationTests)$') { return $false }
    if ((Get-ProjectText $path) -match '(?i)<IsPackable>\s*false\s*</IsPackable>') { return $false }
    return $true
}

$projects = New-Object System.Collections.Generic.List[string]
$projectId = @{}   # project path -> package id
$idProject = @{}   # package id    -> project path

$candidates = Get-ChildItem -Path $RepoRoot -Recurse -File -Filter *.csproj |
    Where-Object {
        $rel = $_.FullName.Substring($RepoRoot.Length).Replace('\', '/')
        $rel -notmatch '/\.' -and $rel -notmatch '/(bin|obj)/' -and $rel -notmatch '^/nugets/'
    } |
    Sort-Object FullName

foreach ($file in $candidates) {
    $path = $file.FullName
    if (-not (Test-Packable $path)) { continue }
    $id = Get-Property $path "PackageId"
    if (-not $id) { $id = Get-Property $path "AssemblyName" }
    if (-not $id) { $id = $file.BaseName }
    $projects.Add($path)
    $projectId[$path] = $id
    $idProject[$id] = $path
}

if ($projects.Count -eq 0) {
    Write-Host "No packable projects found under $RepoRoot." -ForegroundColor Red
    exit 1
}

# ---------------------------------------------------------------------------
# 2. Build the internal dependency graph
#    (ProjectReference to a packable project, or PackageReference to the
#     package id of a packable project)
# ---------------------------------------------------------------------------

$deps = @{}   # project path -> sorted array of package ids

foreach ($path in $projects) {
    $dir = Split-Path $path -Parent
    $text = Get-ProjectText $path
    $set = New-Object System.Collections.Generic.SortedSet[string] ([System.StringComparer]::Ordinal)

    foreach ($m in [regex]::Matches($text, '<ProjectReference[^>]*Include="([^"]+)"')) {
        $ref = $m.Groups[1].Value.Replace('/', [System.IO.Path]::DirectorySeparatorChar).Replace('\', [System.IO.Path]::DirectorySeparatorChar)
        $refPath = [System.IO.Path]::GetFullPath((Join-Path $dir $ref))
        if ($projectId.ContainsKey($refPath)) { [void]$set.Add($projectId[$refPath]) }
    }

    foreach ($m in [regex]::Matches($text, '<PackageReference[^>]*Include="([^"]+)"')) {
        $ref = $m.Groups[1].Value
        if ($idProject.ContainsKey($ref) -and $ref -ne $projectId[$path]) { [void]$set.Add($ref) }
    }

    $deps[$path] = @($set)
}

# ---------------------------------------------------------------------------
# 3. Order the projects: innermost (no internal dependencies) first
# ---------------------------------------------------------------------------

$order = New-Object System.Collections.Generic.List[string]
$level = @{}     # package id -> level
$doneId = @{}
$remaining = @($projects)
$currentLevel = 0

while ($remaining.Count -gt 0) {
    $ready = @()
    $blocked = @()
    foreach ($path in $remaining) {
        $ok = $true
        foreach ($dep in $deps[$path]) {
            if (-not $doneId.ContainsKey($dep)) { $ok = $false; break }
        }
        if ($ok) { $ready += $path } else { $blocked += $path }
    }

    if ($ready.Count -eq 0) {
        Write-Host "ERROR: circular dependency between these projects:" -ForegroundColor Red
        foreach ($path in $blocked) {
            Write-Host "  $($projectId[$path]) -> $($deps[$path] -join ' ')" -ForegroundColor Red
        }
        exit 1
    }

    # Ordinal sort by package id, same as LC_ALL=C sort in the Linux script.
    $sortedIds = [string[]]@($ready | ForEach-Object { $projectId[$_] })
    [System.Array]::Sort($sortedIds, [System.StringComparer]::Ordinal)
    foreach ($id in $sortedIds) {
        $order.Add($idProject[$id])
        $level[$id] = $currentLevel
    }
    foreach ($id in $sortedIds) { $doneId[$id] = $true }

    $remaining = $blocked
    $currentLevel++
}

Step "Pack order ($($order.Count) projects)"
$i = 0
foreach ($path in $order) {
    $i++
    $id = $projectId[$path]
    $line = "{0,3}. [level {1}] {2}" -f $i, $level[$id], $id
    if ($deps[$path].Count -gt 0) { $line += "  <- " + ($deps[$path] -join ", ") }
    Write-Host $line
}

if ($DryRun) { exit 0 }

# ---------------------------------------------------------------------------
# 4. Prepare the environment
# ---------------------------------------------------------------------------

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: dotnet SDK not found on PATH." -ForegroundColor Red
    exit 1
}

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
}

# Kootam.* packages come only from the local nugets folder; everything else
# comes from nuget.org.
$TempNuGetConfig = Join-Path ([System.IO.Path]::GetTempPath()) ("Kootam.NuGet.Config." + [guid]::NewGuid().ToString("N"))
$configXml = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="kootam-local" value="$([System.Security.SecurityElement]::Escape($OutputDir))" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="kootam-local">
      <package pattern="Kootam.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
"@
[System.IO.File]::WriteAllText($TempNuGetConfig, $configXml, (New-Object System.Text.UTF8Encoding($false)))

# Native commands report failure through $LASTEXITCODE; do not let stderr
# output from them stop the script.
$ErrorActionPreference = "Continue"

try {
    # A package version that is rebuilt (for example 1.0.0 again) would otherwise
    # be served from the global packages cache, so drop the cached Kootam.* copies.
    Step "Clearing cached Kootam.* packages"
    $globalPackages = ""
    $localsOutput = & dotnet nuget locals global-packages --list
    foreach ($lineOut in @($localsOutput)) {
        $m = [regex]::Match([string]$lineOut, 'global-packages:\s*(.+)$')
        if ($m.Success) { $globalPackages = $m.Groups[1].Value.Trim() }
    }
    if ($globalPackages -and (Test-Path $globalPackages)) {
        Get-ChildItem -Path $globalPackages -Directory -Filter "kootam.*" |
            ForEach-Object { Remove-Item -Recurse -Force $_.FullName }
        Write-Host "Cleared Kootam.* from $globalPackages"
    }
    else {
        Write-Host "Global packages folder not found, nothing to clear."
    }

    $versionArgs = @()
    if ($Version) { $versionArgs = @("-p:Version=$Version") }

    # Point every Kootam.* PackageReference of a project at $Version.
    function Set-KootamReferenceVersion([string]$path) {
        $bytes = [System.IO.File]::ReadAllBytes($path)
        $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
        $text = [System.IO.File]::ReadAllText($path)
        $new = [regex]::Replace($text, '(<PackageReference\b[^>]*?\bInclude="Kootam\.[^"]+"[^>]*?\bVersion=")[^"]*(")', "`${1}$Version`${2}")
        $new = [regex]::Replace($new, '(<PackageReference\b[^>]*?\bVersion=")[^"]*("[^>]*?\bInclude="Kootam\.[^"]+")', "`${1}$Version`${2}")
        if ($new -ne $text) {
            [System.IO.File]::WriteAllText($path, $new, (New-Object System.Text.UTF8Encoding($hasBom)))
        }
    }

    # -----------------------------------------------------------------------
    # 5. Update and pack, one project at a time
    # -----------------------------------------------------------------------

    $failed = @{}
    $succeeded = New-Object System.Collections.Generic.List[string]
    $failedList = New-Object System.Collections.Generic.List[string]
    $skippedList = New-Object System.Collections.Generic.List[string]
    $i = 0

    foreach ($path in $order) {
        $i++
        $id = $projectId[$path]
        Step "[$i/$($order.Count)] $id"
        Write-Host "Project: $($path.Substring($RepoRoot.Length).TrimStart('\', '/'))"

        $blockedBy = @($deps[$path] | Where-Object { $failed.ContainsKey($_) })
        if ($blockedBy.Count -gt 0) {
            Write-Host "SKIPPED: depends on failed package(s): $($blockedBy -join ' ')" -ForegroundColor Yellow
            $failed[$id] = $true
            $skippedList.Add($id)
            continue
        }

        if (-not $SkipUpdate) {
            # "dotnet package update" has no --configfile option; it reads the
            # repository nuget.config, which already lists ./nugets as a source.
            Write-Host "Updating NuGet packages..."
            & dotnet package update --project $path
            if ($LASTEXITCODE -ne 0) {
                Write-Host "WARNING: package update returned a non-zero exit code, continuing." -ForegroundColor Yellow
            }
        }

        if ($Version) {
            Write-Host "Setting Kootam.* package references to $Version..."
            Set-KootamReferenceVersion $path
        }

        Write-Host "Restoring..."
        & dotnet restore $path --configfile $TempNuGetConfig
        if ($LASTEXITCODE -ne 0) {
            Write-Host "FAILED: restore of $id" -ForegroundColor Red
            $failed[$id] = $true; $failedList.Add($id); continue
        }

        Write-Host "Building ($Configuration)..."
        & dotnet build $path -c $Configuration --no-restore @versionArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Host "FAILED: build of $id" -ForegroundColor Red
            $failed[$id] = $true; $failedList.Add($id); continue
        }

        Write-Host "Packing..."
        & dotnet pack $path -c $Configuration --no-build --no-restore -o $OutputDir @versionArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Host "FAILED: pack of $id" -ForegroundColor Red
            $failed[$id] = $true; $failedList.Add($id); continue
        }

        Write-Host "$id packed." -ForegroundColor Green
        $succeeded.Add($id)
    }
}
finally {
    Remove-Item -Force -ErrorAction SilentlyContinue $TempNuGetConfig
}

# ---------------------------------------------------------------------------
# 6. Summary
# ---------------------------------------------------------------------------

Step "Summary"
$failedText = ""
if ($failedList.Count -gt 0) { $failedText = "  (" + ($failedList -join " ") + ")" }
$skippedText = ""
if ($skippedList.Count -gt 0) { $skippedText = "  (" + ($skippedList -join " ") + ")" }
Write-Host "Packed : $($succeeded.Count)" -ForegroundColor Green
Write-Host "Failed : $($failedList.Count)$failedText"
Write-Host "Skipped: $($skippedList.Count)$skippedText"
Write-Host "Packages are in: $OutputDir"

if ($failedList.Count -gt 0 -or $skippedList.Count -gt 0) { exit 1 }
exit 0
