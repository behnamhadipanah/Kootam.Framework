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
#   script/linux/dotnet_pack.sh <version> [--dry-run]
#
#   <version>   Package version to create, for example 1.2.0 or 1.2.0-beta.1.
#   --dry-run   Only print the dependency order, do not pack.
#
# After a successful pack the default KootamVersion in Directory.Build.props
# is set to <version>, so IDE builds restore the packages just created.
#
# Keep this script behaviourally equivalent to script/win/dotnet_pack.ps1.

set -euo pipefail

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
    echo "ERROR: the package version is required, for example: script/linux/dotnet_pack.sh 1.2.0" >&2
    exit 2
fi

# shellcheck source=../common/kootam-projects.sh
source "$(dirname "${BASH_SOURCE[0]}")/../common/kootam-projects.sh"
require_version "$VERSION"

OUTPUT_DIR="$REPO_ROOT/nugets"
PROPS_FILE="$REPO_ROOT/Directory.Build.props"

step "Pack order for version $VERSION (${#ORDER[@]} packages)"
print_order
[[ $DRY_RUN -eq 0 ]] || exit 0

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

# Make the new version the default for IDE builds.
if [[ -f "$PROPS_FILE" ]]; then
    VERSION="$VERSION" perl -pi -e 's{(<KootamVersion\b[^>]*>)[^<]*(</KootamVersion>)}{$1$ENV{VERSION}$2}' "$PROPS_FILE"
    echo
    echo "Directory.Build.props: KootamVersion set to $VERSION."
fi

step "Done: ${#ORDER[@]} packages, version $VERSION, in $OUTPUT_DIR"
