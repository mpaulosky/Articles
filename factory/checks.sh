#!/usr/bin/env bash
# The Workshop's checks for this repository: what gate.cs runs on a job's commits before it pushes them.
#
#   factory/checks.sh          fast tier: restore, build with warnings as errors, the fast test projects
#   factory/checks.sh --merge  adds the slow tier: AppHost.Tests and Web.E2E.Tests
#   factory/checks.sh --in DIR checks the tree at DIR (a job's worktree) with this copy of the checks
#
# gate.cs reads three things from it: the exit code, the test count (each test run's "total: <n>" line) and the merged
# line coverage in TestResults/coverage/Cobertura.xml. The lints and the review check stay with scripts/gate.sh, which
# the pre-push hook runs when gate.cs pushes. Web.Integration.Tests start MongoDB in Docker, so Docker must be running.
set -euo pipefail
factory="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
tree="$factory/.."
SOLUTION="Articles.slnx"
SLOW_TESTS=("AppHost.Tests" "Web.E2E.Tests")
merge=false
while (($# > 0)); do
	case "$1" in
	--merge) merge=true ;;
	--in)
		if (($# < 2)); then
			echo "checks.sh: --in needs a directory" >&2
			exit 2
		fi
		tree="$2"
		shift
		;;
	*)
		echo "checks.sh: unknown argument '$1' (only --merge and --in DIR)" >&2
		exit 2
		;;
	esac
	shift
done
cd "$tree"
results="$PWD/TestResults"
rm -rf "$results"
mkdir -p "$results"

echo "== restore and build"
dotnet restore "$SOLUTION"
dotnet build "$SOLUTION" --configuration Release --no-restore -warnaserror

is_slow() {
	local name="$1" slow
	for slow in "${SLOW_TESTS[@]}"; do
		[[ "$name" == "$slow" ]] && return 0
	done
	return 1
}

failed=()
while IFS= read -r project; do
	name="$(basename "$project" .csproj)"
	if is_slow "$name" && ! $merge; then
		echo "== $name: slow tier, skipped (--merge runs it)"
		continue
	fi
	echo "== $name"
	if ! dotnet test --project "$project" --configuration Release --no-build \
		--results-directory "$results" \
		--coverage --coverage-output-format cobertura --coverage-output "$name.cobertura.xml"; then
		failed+=("$name")
	fi
done < <(python3 .github/scripts/discover_tests.py --list)

# The Workshop's own tests, apart from the solution: factory/ builds on its own settings.
echo "== Workshop.Tests.Unit"
if ! dotnet test --project factory/tests/Workshop.Tests.Unit/Workshop.Tests.Unit.csproj; then
	failed+=("Workshop.Tests.Unit")
fi

echo "== coverage"
(cd "$factory" && dotnet tool restore >/dev/null && dotnet tool run reportgenerator -- \
	"-reports:$results/*.cobertura.xml" "-targetdir:$results/coverage" "-reporttypes:Cobertura;TextSummary")
sed -n '1,12p' "$results/coverage/Summary.txt" 2>/dev/null || true

if ((${#failed[@]} > 0)); then
	echo "checks.sh: failed: ${failed[*]}" >&2
	exit 1
fi
echo "checks.sh: passed"
