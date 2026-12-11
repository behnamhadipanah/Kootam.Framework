#!/usr/bin/env bash
#
# Kootam NuGet Pack
#
# Updates the NuGet packages of every packable project in the repository and
# packs each project into <repo>/nugets, one project at a time, in dependency
# order: projects with no internal (Kootam) dependencies first, the projects
# that depend on them after. Every project restores its Kootam.* dependencies
# from <repo>/nugets, so it always consumes the packages built a moment ago.
#
# Usage:
#   ./PackExecute.sh [--version <x.y.z>] [--skip-update] [--dry-run]
#
#   --version <x.y.z>  Pack every project with this version and point every
#                      Kootam.* PackageReference at it. Without it the version
#                      already in each project (default 1.0.0) is kept.
#   --skip-update      Do not run "dotnet package update" on the projects.
#   --dry-run          Only print the pack order, then exit.
#
# Keep this script behaviourally equivalent to script/win/PackExecute.ps1.

set -uo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
OUTPUT_DIR="$REPO_ROOT/nugets"
CONFIGURATION="Release"

VERSION=""
SKIP_UPDATE=0
DRY_RUN=0

usage() {
    sed -n '2,20p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        -v|--version)
            [[ $# -ge 2 ]] || { echo "ERROR: $1 needs a value." >&2; exit 2; }
            VERSION="$2"; shift 2 ;;
        --skip-update) SKIP_UPDATE=1; shift ;;
        --dry-run) DRY_RUN=1; shift ;;
        -h|--help) usage; exit 0 ;;
        *) echo "ERROR: unknown argument '$1'." >&2; usage; exit 2 ;;
    esac
done

if [[ -n "$VERSION" && ! "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+([.-][0-9A-Za-z.-]+)?$ ]]; then
    echo "ERROR: '$VERSION' is not a valid package version." >&2
    exit 2
fi

step() {
    echo
    echo "=================================================="
    echo "$1"
    echo "=================================================="
}

# ---------------------------------------------------------------------------
# 1. Discover packable projects
# ---------------------------------------------------------------------------

# First value of an MSBuild property in a project file, or empty.
read_property() {
    sed -n "s:.*<$2>[[:space:]]*\([^<]*[^<[:space:]]\)[[:space:]]*</$2>.*:\1:p" "$1" | head -n 1
}

# Project file content with XML comments removed.
strip_comments() {
    perl -0pe 's/<!--.*?-->//gs' "$1"
}

is_packable() {
    local project="$1" name
    name="$(basename "$project" .csproj)"
    case "$project" in
        */tests/*|*/test/*|*/bin/*|*/obj/*) return 1 ;;
    esac
    case "$name" in
        *.Sample|*.Samples|*.UnitTest|*.UnitTests|*.Test|*.Tests|*.IntegrationTest|*.IntegrationTests) return 1 ;;
    esac
    if strip_comments "$project" | grep -qiE '<IsPackable>[[:space:]]*false[[:space:]]*</IsPackable>'; then
        return 1
    fi
    return 0
}

declare -a PROJECTS=()
declare -A PROJECT_ID=()   # project path -> package id
declare -A ID_PROJECT=()   # package id    -> project path

while IFS= read -r project; do
    is_packable "$project" || continue
    id="$(read_property "$project" PackageId)"
    [[ -n "$id" ]] || id="$(read_property "$project" AssemblyName)"
    [[ -n "$id" ]] || id="$(basename "$project" .csproj)"
    PROJECTS+=("$project")
    PROJECT_ID["$project"]="$id"
    ID_PROJECT["$id"]="$project"
done < <(find "$REPO_ROOT" -type f -name '*.csproj' \
            -not -path '*/.*' -not -path '*/bin/*' -not -path '*/obj/*' \
            -not -path "$OUTPUT_DIR/*" | sort)

if [[ ${#PROJECTS[@]} -eq 0 ]]; then
    echo "No packable projects found under $REPO_ROOT." >&2
    exit 1
fi

# ---------------------------------------------------------------------------
# 2. Build the internal dependency graph
#    (ProjectReference to a packable project, or PackageReference to the
#     package id of a packable project)
# ---------------------------------------------------------------------------

declare -A DEPS=()   # project path -> space separated package ids

for project in "${PROJECTS[@]}"; do
    project_dir="$(dirname "$project")"
    deps=""

    while IFS= read -r ref; do
        [[ -n "$ref" ]] || continue
        ref="${ref//\\//}"
        ref_path="$(realpath -m "$project_dir/$ref")"
        if [[ -n "${PROJECT_ID[$ref_path]:-}" ]]; then
            deps+=" ${PROJECT_ID[$ref_path]}"
        fi
    done < <(strip_comments "$project" | grep -oE '<ProjectReference[^>]*Include="[^"]+"' | sed -E 's/.*Include="([^"]+)"/\1/')

    while IFS= read -r ref; do
        [[ -n "$ref" ]] || continue
        if [[ -n "${ID_PROJECT[$ref]:-}" && "$ref" != "${PROJECT_ID[$project]}" ]]; then
            deps+=" $ref"
        fi
    done < <(strip_comments "$project" | grep -oE '<PackageReference[^>]*Include="[^"]+"' | sed -E 's/.*Include="([^"]+)"/\1/')

    DEPS["$project"]="$(tr ' ' '\n' <<< "$deps" | sed '/^$/d' | sort -u | tr '\n' ' ')"
done

# ---------------------------------------------------------------------------
# 3. Order the projects: innermost (no internal dependencies) first
# ---------------------------------------------------------------------------

declare -a ORDER=()
declare -A LEVEL=()      # package id -> level
declare -A DONE_ID=()
remaining=("${PROJECTS[@]}")
level=0

while [[ ${#remaining[@]} -gt 0 ]]; do
    ready=()
    blocked=()
    for project in "${remaining[@]}"; do
        ok=1
        for dep in ${DEPS[$project]}; do
            [[ -n "${DONE_ID[$dep]:-}" ]] || { ok=0; break; }
        done
        if [[ $ok -eq 1 ]]; then ready+=("$project"); else blocked+=("$project"); fi
    done

    if [[ ${#ready[@]} -eq 0 ]]; then
        echo "ERROR: circular dependency between these projects:" >&2
        for project in "${blocked[@]}"; do
            echo "  ${PROJECT_ID[$project]} -> ${DEPS[$project]}" >&2
        done
        exit 1
    fi

    mapfile -t ready < <(for p in "${ready[@]}"; do echo "${PROJECT_ID[$p]}|$p"; done | LC_ALL=C sort -t'|' -k1,1 | cut -d'|' -f2-)
    for project in "${ready[@]}"; do
        ORDER+=("$project")
        LEVEL["${PROJECT_ID[$project]}"]=$level
    done
    for project in "${ready[@]}"; do DONE_ID["${PROJECT_ID[$project]}"]=1; done

    remaining=("${blocked[@]+"${blocked[@]}"}")
    level=$((level + 1))
done

step "Pack order (${#ORDER[@]} projects)"
i=0
for project in "${ORDER[@]}"; do
    i=$((i + 1))
    id="${PROJECT_ID[$project]}"
    deps="${DEPS[$project]% }"
    printf '%3d. [level %d] %s%s\n' "$i" "${LEVEL[$id]}" "$id" "${deps:+  <- ${deps// /, }}"
done

if [[ $DRY_RUN -eq 1 ]]; then
    exit 0
fi

# ---------------------------------------------------------------------------
# 4. Prepare the environment
# ---------------------------------------------------------------------------

command -v dotnet >/dev/null 2>&1 || { echo "ERROR: dotnet SDK not found on PATH." >&2; exit 1; }
mkdir -p "$OUTPUT_DIR"

# Kootam.* packages come only from the local nugets folder; everything else
# comes from nuget.org.
TEMP_NUGET_CONFIG="$(mktemp "${TMPDIR:-/tmp}/Kootam.NuGet.Config.XXXXXX")"
trap 'rm -f "$TEMP_NUGET_CONFIG"' EXIT
cat > "$TEMP_NUGET_CONFIG" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="kootam-local" value="$OUTPUT_DIR" />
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
EOF

# A package version that is rebuilt (for example 1.0.0 again) would otherwise
# be served from the global packages cache, so drop the cached Kootam.* copies.
step "Clearing cached Kootam.* packages"
GLOBAL_PACKAGES="$(dotnet nuget locals global-packages --list | sed -E 's/^[^:]*global-packages:[[:space:]]*//' | tail -n 1)"
if [[ -n "$GLOBAL_PACKAGES" && -d "$GLOBAL_PACKAGES" ]]; then
    find "$GLOBAL_PACKAGES" -mindepth 1 -maxdepth 1 -type d -iname 'kootam.*' -exec rm -rf {} +
    echo "Cleared Kootam.* from $GLOBAL_PACKAGES"
else
    echo "Global packages folder not found, nothing to clear."
fi

VERSION_ARGS=()
if [[ -n "$VERSION" ]]; then
    VERSION_ARGS=("-p:Version=$VERSION")
fi

# Point every Kootam.* PackageReference of a project at $VERSION.
pin_kootam_references() {
    VERSION="$VERSION" perl -0pi -e '
        s{(<PackageReference\b[^>]*?\bInclude="Kootam\.[^"]+"[^>]*?\bVersion=")[^"]*(")}{$1$ENV{VERSION}$2}g;
        s{(<PackageReference\b[^>]*?\bVersion=")[^"]*("[^>]*?\bInclude="Kootam\.[^"]+")}{$1$ENV{VERSION}$2}g;
    ' "$1"
}

# ---------------------------------------------------------------------------
# 5. Update and pack, one project at a time
# ---------------------------------------------------------------------------

declare -A FAILED=()
declare -a SUCCEEDED=() FAILED_LIST=() SKIPPED_LIST=()
i=0

for project in "${ORDER[@]}"; do
    i=$((i + 1))
    id="${PROJECT_ID[$project]}"
    step "[$i/${#ORDER[@]}] $id"
    echo "Project: ${project#"$REPO_ROOT"/}"

    blocked_by=""
    for dep in ${DEPS[$project]}; do
        [[ -n "${FAILED[$dep]:-}" ]] && blocked_by+=" $dep"
    done
    if [[ -n "$blocked_by" ]]; then
        echo "SKIPPED: depends on failed package(s):$blocked_by" >&2
        FAILED["$id"]=1
        SKIPPED_LIST+=("$id")
        continue
    fi

    if [[ $SKIP_UPDATE -eq 0 ]]; then
        # "dotnet package update" has no --configfile option; it reads the
        # repository nuget.config, which already lists ./nugets as a source.
        echo "Updating NuGet packages..."
        if ! dotnet package update --project "$project"; then
            echo "WARNING: package update returned a non-zero exit code, continuing." >&2
        fi
    fi

    if [[ -n "$VERSION" ]]; then
        echo "Setting Kootam.* package references to $VERSION..."
        pin_kootam_references "$project"
    fi

    echo "Restoring..."
    if ! dotnet restore "$project" --configfile "$TEMP_NUGET_CONFIG"; then
        echo "FAILED: restore of $id" >&2
        FAILED["$id"]=1; FAILED_LIST+=("$id"); continue
    fi

    echo "Building ($CONFIGURATION)..."
    if ! dotnet build "$project" -c "$CONFIGURATION" --no-restore "${VERSION_ARGS[@]+"${VERSION_ARGS[@]}"}"; then
        echo "FAILED: build of $id" >&2
        FAILED["$id"]=1; FAILED_LIST+=("$id"); continue
    fi

    echo "Packing..."
    if ! dotnet pack "$project" -c "$CONFIGURATION" --no-build --no-restore -o "$OUTPUT_DIR" "${VERSION_ARGS[@]+"${VERSION_ARGS[@]}"}"; then
        echo "FAILED: pack of $id" >&2
        FAILED["$id"]=1; FAILED_LIST+=("$id"); continue
    fi

    echo "$id packed."
    SUCCEEDED+=("$id")
done

# ---------------------------------------------------------------------------
# 6. Summary
# ---------------------------------------------------------------------------

step "Summary"
echo "Packed : ${#SUCCEEDED[@]}"
echo "Failed : ${#FAILED_LIST[@]}${FAILED_LIST[*]:+  (${FAILED_LIST[*]})}"
echo "Skipped: ${#SKIPPED_LIST[@]}${SKIPPED_LIST[*]:+  (${SKIPPED_LIST[*]})}"
echo "Packages are in: $OUTPUT_DIR"

if [[ ${#FAILED_LIST[@]} -gt 0 || ${#SKIPPED_LIST[@]} -gt 0 ]]; then
    exit 1
fi
exit 0
