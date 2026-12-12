# Shared by script/linux/dotnet_pack.sh and script/linux/dotnet_build.sh.
# Source it; do not run it.
#
# Finds every library project of the repository (samples and test projects
# excluded) and sorts them in dependency order: a project comes after every
# Kootam package it references. After sourcing, these are set:
#
#   REPO_ROOT    repository root
#   OUTPUT_DIR   <repo>/nugets, the local package feed
#   ORDER        project paths in dependency order
#   PROJECT_ID   project path -> package id
#   LEVEL        package id   -> dependency level (0 = no Kootam dependency)
#   DEPS         project path -> space separated Kootam package ids
#
# Keep this file behaviourally equivalent to script/common/kootam-projects.ps1.

KOOTAM_COMMON_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$KOOTAM_COMMON_DIR/../.." && pwd)"
OUTPUT_DIR="$REPO_ROOT/nugets"
CONFIGURATION="Release"

step() {
    echo
    echo "=================================================="
    echo "$1"
    echo "=================================================="
}

# Exit with an error unless $1 is a valid package version.
require_version() {
    if [[ ! "$1" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
        echo "ERROR: '$1' is not a valid package version (expected x.y.z or x.y.z-suffix)." >&2
        exit 2
    fi
}

# KootamVersion currently set in Directory.Build.props.
props_version() {
    sed -n 's:.*<KootamVersion\b[^>]*>[[:space:]]*\([^<]*[^<[:space:]]\)[[:space:]]*</KootamVersion>.*:\1:p' "$REPO_ROOT/Directory.Build.props" | head -n 1
}

# NuGet global packages folder (empty if unknown). Needs dotnet on PATH.
global_packages_dir() {
    dotnet nuget locals global-packages --list | sed -E 's/^[^:]*global-packages:[[:space:]]*//' | tail -n 1
}

# Remove <id> <version> from <repo>/nugets and from the global packages
# folder $GLOBAL_PACKAGES, so the next restore uses the package built now
# instead of an older copy with the same version.
drop_package() {
    local id="$1" version="$2" lower_id
    rm -f "$OUTPUT_DIR/$id.$version.nupkg" "$OUTPUT_DIR/$id.$version.snupkg"
    lower_id="$(tr '[:upper:]' '[:lower:]' <<< "$id")"
    if [[ -n "${GLOBAL_PACKAGES:-}" && -d "$GLOBAL_PACKAGES/$lower_id/$version" ]]; then
        rm -rf "${GLOBAL_PACKAGES:?}/$lower_id/$version"
    fi
}

# Print the dependency order.
print_order() {
    local i=0 project id deps
    for project in "${ORDER[@]}"; do
        i=$((i + 1))
        id="${PROJECT_ID[$project]}"
        deps="${DEPS[$project]% }"
        printf '%3d. [level %d] %-40s %s\n' "$i" "${LEVEL[$id]}" "$id" "${deps:+<- ${deps// /, }}"
    done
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
