#!/usr/bin/env bash
#
# Kootam build (Linux / macOS)
#
# Builds every library project of the repository in dependency order: a
# project is built only after every Kootam package it references, and the
# first failure stops the run. Kootam.* dependencies are restored from
# <repo>/nugets.
#
# When <repo>/nugets has no package of this version for a project yet (for
# example on a fresh clone), the project is packed there right after its
# build, so the projects that depend on it can restore it. Packages that
# already exist are left as they are: run script/linux/dotnet_pack.sh to
# recreate them from the current code.
#
# Sample projects (*.Sample) and test projects (*.UnitTest, *.Tests, tests/)
# are not built.
#
# Usage:
#   script/linux/dotnet_build.sh [<version>] [--dry-run]
#
#   <version>   KootamVersion of the Kootam.* packages to build against.
#               Default: the KootamVersion in Directory.Build.props.
#   --dry-run   Only print the dependency order, do not build.
#
# Keep this script behaviourally equivalent to script/win/dotnet_build.ps1.

set -euo pipefail

usage() { sed -n '2,26p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }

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

# shellcheck source=../common/kootam-projects.sh
source "$(dirname "${BASH_SOURCE[0]}")/../common/kootam-projects.sh"
[[ -n "$VERSION" ]] || VERSION="$(props_version)"
require_version "$VERSION"

step "Build order for version $VERSION (${#ORDER[@]} projects)"
print_order
[[ $DRY_RUN -eq 0 ]] || exit 0

command -v dotnet >/dev/null 2>&1 || { echo "ERROR: dotnet SDK not found on PATH." >&2; exit 1; }
mkdir -p "$OUTPUT_DIR"
GLOBAL_PACKAGES="$(global_packages_dir)"
PACKED=0

i=0
for project in "${ORDER[@]}"; do
    i=$((i + 1))
    id="${PROJECT_ID[$project]}"
    step "[$i/${#ORDER[@]}] $id"
    echo "Project: ${project#"$REPO_ROOT"/}"

    if ! dotnet build "$project" -c "$CONFIGURATION" "-p:KootamVersion=$VERSION"; then
        echo
        echo "FAILED: $id. Projects that depend on it were not built." >&2
        exit 1
    fi

    if [[ ! -f "$OUTPUT_DIR/$id.$VERSION.nupkg" ]]; then
        echo "Packing $id $VERSION into nugets (no package of this version yet)..."
        drop_package "$id" "$VERSION"
        if ! dotnet pack "$project" -c "$CONFIGURATION" -o "$OUTPUT_DIR" --no-build --no-restore \
                "-p:KootamVersion=$VERSION"; then
            echo
            echo "FAILED: pack of $id. Projects that depend on it were not built." >&2
            exit 1
        fi
        PACKED=$((PACKED + 1))
    fi
done

step "Done: ${#ORDER[@]} projects built ($CONFIGURATION, KootamVersion $VERSION), $PACKED missing packages added to nugets"
