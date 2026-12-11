#!/usr/bin/env bash
# The Workshop's checks for this repository: what gate.cs runs on a job's commits before it pushes them.
#
#   factory/checks.sh          fast tier: restore, build with warnings as errors, the fast test projects
#   factory/checks.sh --merge  adds the slow tier: AppHost.Tests and Web.E2E.Tests
#   factory/checks.sh --in DIR checks the tree at DIR (a job's worktree) with this copy of the checks
#
# gate.cs reads three things from it: the exit code, the test count (each test run's "total: <n>" line) and the merged
# line coverage in TestResults/coverage/Cobertura.xml. It lints the Markdown and YAML the branch changes, as
# scripts/gate.sh does; a job can't change the workflows, scripts or hooks gate.sh's other lints cover. gate.cs pushes
# past the pre-push hook (gate.pushWithoutHook in config.json), so these are the checks a job's push gets before CI.
# Web.Integration.Tests start MongoDB in Docker, so Docker must be running; --merge installs Playwright's Chromium.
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

failed=()

# The Markdown and YAML the branch changes since it left origin/main, linted with the repository's settings.
echo "== lint"
if base="$(git merge-base HEAD origin/main 2>/dev/null)"; then
	changed="$(git diff --name-only --diff-filter=ACMR "$base" HEAD)"
else
	changed="$(git ls-files)"
fi
mapfile -t markdown < <(grep -E '\.md$' <<<"$changed" | grep -Ev '^docs/blogs/' || true)
mapfile -t yaml < <(grep -E '\.ya?ml$' <<<"$changed" | grep -Ev '(^|/)pnpm-lock\.yaml$' || true)
if ((${#markdown[@]} > 0)); then
	if command -v markdownlint-cli2 >/dev/null; then
		markdownlint-cli2 "${markdown[@]}" || failed+=("markdownlint")
	else
		pnpm dlx markdownlint-cli2@0.23.3 "${markdown[@]}" || failed+=("markdownlint")
	fi
fi
if ((${#yaml[@]} > 0)); then
	yamllint -c .yamllint.yml "${yaml[@]}" || failed+=("yamllint")
fi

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

# Discovery's failure, or an empty list, fails the checks: otherwise no test project would run and they'd pass.
if ! projects="$(python3 .github/scripts/discover_tests.py --list)" || [[ -z "$projects" ]]; then
	echo "checks.sh: test discovery failed or found no test project" >&2
	exit 1
fi

if $merge; then
	echo "== Playwright Chromium for Web.E2E.Tests"
	# find fails when the project wasn't built at all; that's the same "no playwright.ps1" as an empty answer.
	playwright="$(find tests/Web.E2E.Tests/bin/Release -name playwright.ps1 -print -quit 2>/dev/null || true)"
	if [[ -z "$playwright" ]]; then
		echo "checks.sh: no playwright.ps1 under tests/Web.E2E.Tests/bin/Release" >&2
		exit 1
	fi
	if ! command -v pwsh >/dev/null; then
		echo "checks.sh: --merge needs pwsh (PowerShell) to install Playwright's Chromium" >&2
		exit 1
	fi
	pwsh "$playwright" install chromium
fi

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
done <<<"$projects"

# The Workshop's own tests, apart from the solution: factory/ builds on its own settings.
echo "== Workshop.Tests.Unit"
if ! dotnet test --project factory/tests/Workshop.Tests.Unit/Workshop.Tests.Unit.csproj; then
	failed+=("Workshop.Tests.Unit")
fi

# A coverage failure is listed with the others, not the end of the run, so the failed test projects still get named.
echo "== coverage"
if ! (cd "$factory" && dotnet tool restore && dotnet tool run reportgenerator -- \
	"-reports:$results/*.cobertura.xml" "-targetdir:$results/coverage" "-reporttypes:Cobertura;TextSummary"); then
	failed+=("coverage")
fi
sed -n '1,12p' "$results/coverage/Summary.txt" 2>/dev/null || true

if ((${#failed[@]} > 0)); then
	echo "checks.sh: failed: ${failed[*]}" >&2
	exit 1
fi
echo "checks.sh: passed"
