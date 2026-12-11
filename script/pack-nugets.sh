#!/usr/bin/env bash
#
# Kootam NuGet pack (Linux / macOS)
#
# Packs every library project of the repository into <repo>/nugets with the
# given version, in dependency order: a package is packed only after every
# Kootam package it references has been packed, so each pack restores its
# Kootam.* dependencies from <repo>/nugets (see nuget.config).
#
# Sample projects (*.Sample) and test projects (*.UnitTest, *.Tests, tests/)
# are never packed.
#
# Usage:
#   script/pack-nugets.sh <version> [--dry-run]
#
#   <version>   Package version to create, for example 1.2.0 or 1.2.0-beta.1.
#   --dry-run   Only print the dependency order, do not pack.
#
# After a successful pack the default KootamVersion in Directory.Build.props
# is set to <version>, so IDE builds restore the packages just created.
#
# Keep this script behaviourally equivalent to script/pack-nugets.ps1.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
OUTPUT_DIR="$REPO_ROOT/nugets"
PROPS_FILE="$REPO_ROOT/Directory.Build.props"
CONFIGURATION="Release"

usage() { sed -n '2,23p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }

VERSION=""
DRY_RUN=0
while [[ $# -gt 0 ]]; do
    case "$1" in
        --dry-run) DRY_RUN=1; shift ;;
        -h|--help) usage; exit 0 ;;
        -*) echo "ERROR: unknown option '$1'." >&2; usage >&2; exit 2 ;;
        *)
            [[ -z "$VERSION" ]] || { echo "ERROR: version given twice." >&2; exit 2; }
            VERSION="$1"; shift ;;
    esac
done

if [[ -z "$VERSION" ]]; then
    echo "ERROR: the package version is required, for example: script/pack-nugets.sh 1.2.0" >&2
    exit 2
fi
if [[ ! "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
    echo "ERROR: '$VERSION' is not a valid package version (expected x.y.z or x.y.z-suffix)." >&2
    exit 2
fi

step() {
    echo
    echo "=================================================="
    echo "$1"
    echo "=================================================="
}

# ---------------------------------------------------------------------------
# 1. Find the packable projects
# ---------------------------------------------------------------------------

# Project file without XML comments.
project_xml() { perl -0pe 's/<!--.*?-->//gs' "$1"; }

# First value of an MSBuild property, or empty.
read_property() {
    project_xml "$1" | sed -n "s:.*<$2>[[:space:]]*\([^<]*[^<[:space:]]\)[[:space:]]*</$2>.*:\1:p" | head -n 1
}

is_packable() {
    local project="$1" name
    name="$(basename "$project" .csproj)"
    case "$project" in */tests/*|*/test/*) return 1 ;; esac
    case "$name" in
        *.Sample|*.Samples|*.UnitTest|*.UnitTests|*.Test|*.Tests|*.IntegrationTest|*.IntegrationTests) return 1 ;;
    esac
    ! project_xml "$project" | grep -qiE '<IsPackable>[[:space:]]*false[[:space:]]*</IsPackable>'
}

declare -a PROJECTS=()
declare -A PROJECT_ID=()   # project path -> package id
declare -A ID_PROJECT=()   # package id   -> project path

while IFS= read -r project; do
    is_packable "$project" || continue
    id="$(read_property "$project" PackageId)"
    [[ -n "$id" ]] || id="$(read_property "$project" AssemblyName)"
    [[ -n "$id" ]] || id="$(basename "$project" .csproj)"
    if [[ -n "${ID_PROJECT[$id]:-}" ]]; then
        echo "ERROR: package id '$id' is produced by two projects:" >&2
        echo "  ${ID_PROJECT[$id]}" >&2
        echo "  $project" >&2
        exit 1
    fi
    PROJECTS+=("$project")
    PROJECT_ID["$project"]="$id"
    ID_PROJECT["$id"]="$project"
done < <(find "$REPO_ROOT" -mindepth 1 \( -name '.*' -o -name bin -o -name obj -o -name nugets \) -prune \
            -o -type f -name '*.csproj' -print | LC_ALL=C sort)

[[ ${#PROJECTS[@]} -gt 0 ]] || { echo "ERROR: no packable projects found under $REPO_ROOT." >&2; exit 1; }

# ---------------------------------------------------------------------------
# 2. Internal dependencies: PackageReference to a Kootam package built here,
#    or a ProjectReference to a packable project.
# ---------------------------------------------------------------------------

declare -A DEPS=()   # project path -> space separated package ids

for project in "${PROJECTS[@]}"; do
    dir="$(dirname "$project")"
    deps=""
    while IFS= read -r ref; do
        [[ -n "$ref" ]] || continue
        if [[ -n "${ID_PROJECT[$ref]:-}" && "$ref" != "${PROJECT_ID[$project]}" ]]; then
            deps+=" $ref"
        fi
    done < <(project_xml "$project" | grep -oE '<PackageReference[^>]*Include="[^"]+"' | sed -E 's/.*Include="([^"]+)"/\1/')
    while IFS= read -r ref; do
        [[ -n "$ref" ]] || continue
        path="$(realpath -m "$dir/${ref//\\//}")"
        if [[ -n "${PROJECT_ID[$path]:-}" ]]; then
            deps+=" ${PROJECT_ID[$path]}"
        fi
    done < <(project_xml "$project" | grep -oE '<ProjectReference[^>]*Include="[^"]+"' | sed -E 's/.*Include="([^"]+)"/\1/')
    DEPS["$project"]="$(tr ' ' '\n' <<< "$deps" | sed '/^$/d' | LC_ALL=C sort -u | tr '\n' ' ')"
done

# ---------------------------------------------------------------------------
# 3. Dependency order: level 0 has no Kootam dependency, level n depends only
#    on lower levels. Inside a level projects are sorted by package id.
# ---------------------------------------------------------------------------

declare -a ORDER=()
declare -A LEVEL=()   # package id -> level
remaining=("${PROJECTS[@]}")
level=0

while [[ ${#remaining[@]} -gt 0 ]]; do
    ready=(); blocked=()
    for project in "${remaining[@]}"; do
        ok=1
        for dep in ${DEPS[$project]}; do
            [[ -n "${LEVEL[$dep]:-}" ]] || { ok=0; break; }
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
    for project in "${ready[@]}"; do ORDER+=("$project"); done
    for project in "${ready[@]}"; do LEVEL["${PROJECT_ID[$project]}"]=$level; done
    remaining=("${blocked[@]+"${blocked[@]}"}")
    level=$((level + 1))
done

step "Pack order for version $VERSION (${#ORDER[@]} packages)"
i=0
for project in "${ORDER[@]}"; do
    i=$((i + 1))
    id="${PROJECT_ID[$project]}"
    deps="${DEPS[$project]% }"
    printf '%3d. [level %d] %-40s %s\n' "$i" "${LEVEL[$id]}" "$id" "${deps:+<- ${deps// /, }}"
done

[[ $DRY_RUN -eq 0 ]] || exit 0

# ---------------------------------------------------------------------------
# 4. Pack, one project at a time
# ---------------------------------------------------------------------------

command -v dotnet >/dev/null 2>&1 || { echo "ERROR: dotnet SDK not found on PATH." >&2; exit 1; }
mkdir -p "$OUTPUT_DIR"

# A rebuilt version (for example 1.2.0 packed again) would otherwise be served
# from the global packages cache, so drop the cached copy of this version.
GLOBAL_PACKAGES="$(dotnet nuget locals global-packages --list | sed -E 's/^[^:]*global-packages:[[:space:]]*//' | tail -n 1)"

i=0
for project in "${ORDER[@]}"; do
    i=$((i + 1))
    id="${PROJECT_ID[$project]}"
    step "[$i/${#ORDER[@]}] $id $VERSION"
    echo "Project: ${project#"$REPO_ROOT"/}"

    rm -f "$OUTPUT_DIR/$id.$VERSION.nupkg" "$OUTPUT_DIR/$id.$VERSION.snupkg"
    lower_id="$(tr '[:upper:]' '[:lower:]' <<< "$id")"
    if [[ -n "$GLOBAL_PACKAGES" && -d "$GLOBAL_PACKAGES/$lower_id/$VERSION" ]]; then
        rm -rf "${GLOBAL_PACKAGES:?}/$lower_id/$VERSION"
    fi

    if ! dotnet pack "$project" -c "$CONFIGURATION" -o "$OUTPUT_DIR" --force \
            "-p:KootamVersion=$VERSION"; then
        echo
        echo "FAILED: $id. Packages that depend on it were not packed." >&2
        exit 1
    fi
done

# ---------------------------------------------------------------------------
# 5. Make the new version the default for IDE builds
# ---------------------------------------------------------------------------

if [[ -f "$PROPS_FILE" ]]; then
    VERSION="$VERSION" perl -pi -e 's{(<KootamVersion\b[^>]*>)[^<]*(</KootamVersion>)}{$1$ENV{VERSION}$2}' "$PROPS_FILE"
    echo
    echo "Directory.Build.props: KootamVersion set to $VERSION."
fi

step "Done: ${#ORDER[@]} packages, version $VERSION, in $OUTPUT_DIR"
