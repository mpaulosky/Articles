#!/usr/bin/env bash
# Tests for factory/checks.sh. Each case runs a copy of it in a throwaway git repository whose origin/main is its first
# commit, with only the system tools it needs on its PATH, beside stub dotnet, markdownlint-cli2, yamllint and pwsh that record each run in calls.log and a stub test
# discovery script. What the stubs answer comes from environment variables:
#   DISCOVER          the discovered projects, one per line (DISCOVER_STATUS: discovery's exit code)
#   FAIL_TEST         the name of a test project whose dotnet test fails
#   COVERAGE_STATUS   reportgenerator's exit code
#   LINT_STATUS       markdownlint-cli2's and yamllint's exit code
# Usage: factory/tests/checks.test.sh
set -uo pipefail

CHECKS="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/checks.sh"
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$WORK"' EXIT

PASSED=0
FAILED=0

stub() {
	printf '#!/bin/sh\necho "%s $*" >> "%s/calls.log"\n%s\n' "$1" "$WORK" "${2:-exit 0}" >"$WORK/bin/$1"
	chmod +x "$WORK/bin/$1"
}

# The copy sees only the stubs and the system tools it needs, so a pwsh or dotnet on this machine never runs.
mkdir -p "$WORK/bin" "$WORK/sys"
for tool in basename bash cat dirname env find git grep mkdir python3 rm sed sh tr; do
	ln -s "$(command -v "$tool")" "$WORK/sys/$tool"
done
# shellcheck disable=SC2016 # each stub expands its variables when it runs, not here
{
	stub dotnet 'case "$*" in *"$FAIL_TEST"*) [ -n "$FAIL_TEST" ] && exit 1 ;; esac; case "$*" in *reportgenerator*) exit "${COVERAGE_STATUS:-0}" ;; esac; exit 0'
	stub markdownlint-cli2 'exit "${LINT_STATUS:-0}"'
	stub yamllint 'exit "${LINT_STATUS:-0}"'
	stub pwsh
}

# new_repo: a repository whose origin/main is a commit with README.md and ci.yml, and HEAD adds docs/a.md, b.yml,
# docs/blogs/post.md and pnpm-lock.yaml.
new_repo() {
	rm -rf "$WORK/repo" "$WORK/calls.log"
	mkdir -p "$WORK/repo/factory" "$WORK/repo/.github/scripts" "$WORK/repo/docs/blogs"
	cd "$WORK/repo" || exit 1
	git init -q -b main
	cp "$CHECKS" factory/checks.sh
	# shellcheck disable=SC2016 # the stub expands its variables when it runs
	printf 'import os, sys\nsys.stdout.write(os.environ.get("DISCOVER", ""))\nsys.exit(int(os.environ.get("DISCOVER_STATUS", "0")))\n' \
		>.github/scripts/discover_tests.py
	echo "# Readme" >README.md
	echo "a: 1" >ci.yml
	git add -A && git -c user.name=t -c user.email=t@example.com commit -qm base
	git update-ref refs/remotes/origin/main HEAD
	echo "# A" >docs/a.md
	echo "b: 1" >b.yml
	echo "# Post" >docs/blogs/post.md
	echo "lock: 1" >pnpm-lock.yaml
	git add -A && git -c user.name=t -c user.email=t@example.com commit -qm change
	cd - >/dev/null || exit 1
}

# run_checks <arguments...>: runs the copy, leaving its exit code in $status and its output in $WORK/out.
run_checks() {
	(cd "$WORK/repo" && env -i PATH="$WORK/bin:$WORK/sys" HOME="$WORK" DISCOVER="${DISCOVER-tests/Web.Tests/Web.Tests.csproj}" \
		DISCOVER_STATUS="${DISCOVER_STATUS:-0}" FAIL_TEST="${FAIL_TEST:-}" COVERAGE_STATUS="${COVERAGE_STATUS:-0}" \
		LINT_STATUS="${LINT_STATUS:-0}" "$WORK/sys/bash" factory/checks.sh "$@") >"$WORK/out" 2>&1
	status=$?
}

# expect <description> <condition...>: passes when the condition (a command) succeeds.
expect() {
	local description="$1"
	shift
	if "$@"; then
		PASSED=$((PASSED + 1))
		echo "ok   - $description"
	else
		FAILED=$((FAILED + 1))
		echo "FAIL - $description (exit $status)"
		sed 's/^/       /' "$WORK/out"
	fi
}

ran() { grep -q -- "$1" "$WORK/calls.log" 2>/dev/null; }
said() { grep -q -- "$1" "$WORK/out"; }

new_repo
run_checks
expect "a clean run passes" [ "$status" -eq 0 ]
expect "it lints the Markdown the branch changes" ran "markdownlint-cli2 docs/a.md"
expect "it leaves out Markdown the branch didn't change" bash -c "! grep -q 'README.md' '$WORK/calls.log'"
expect "it leaves out the release blog posts" bash -c "! grep -q 'docs/blogs' '$WORK/calls.log'"
expect "it lints the YAML the branch changes, without pnpm's lock file" \
	bash -c "grep -q 'yamllint -c .yamllint.yml b.yml\$' '$WORK/calls.log'"
expect "it runs a discovered fast test project" ran "test --project tests/Web.Tests/Web.Tests.csproj"
expect "it runs the Workshop's own tests" ran "Workshop.Tests.Unit.csproj"
expect "the fast tier installs no browser" bash -c "! grep -q '^pwsh' '$WORK/calls.log'"

new_repo
git -C "$WORK/repo" update-ref -d refs/remotes/origin/main
run_checks
expect "without origin/main it lints every tracked file" ran "markdownlint-cli2 README.md"

new_repo
LINT_STATUS=1 run_checks
expect "a lint failure fails the checks and is named" bash -c "[ $status -eq 1 ] && grep -q 'failed: markdownlint yamllint' '$WORK/out'"
expect "a lint failure still runs the tests" ran "Web.Tests.csproj"

new_repo
DISCOVER="" run_checks
expect "discovery that finds no project fails the checks" \
	bash -c "[ $status -eq 1 ] && grep -q 'found no test project' '$WORK/out'"

new_repo
DISCOVER_STATUS=1 run_checks
expect "discovery that fails fails the checks" bash -c "[ $status -eq 1 ] && grep -q 'test discovery failed' '$WORK/out'"

new_repo
DISCOVER=$'tests/Web.Tests/Web.Tests.csproj\ntests/Domain.Tests/Domain.Tests.csproj' FAIL_TEST=Web.Tests run_checks
expect "a failed test project fails the checks and is named" \
	bash -c "[ $status -eq 1 ] && grep -q 'failed: Web.Tests\$' '$WORK/out'"
expect "a failed test project doesn't stop the next one" ran "Domain.Tests.csproj"

new_repo
COVERAGE_STATUS=1 run_checks
expect "a coverage failure fails the checks and is named" bash -c "[ $status -eq 1 ] && grep -q 'failed: coverage' '$WORK/out'"

new_repo
DISCOVER=$'tests/Web.Tests/Web.Tests.csproj\ntests/Web.E2E.Tests/Web.E2E.Tests.csproj' run_checks
expect "the fast tier skips a slow test project" bash -c "! grep -q 'Web.E2E.Tests.csproj' '$WORK/calls.log'"

new_repo
mkdir -p "$WORK/repo/tests/Web.E2E.Tests/bin/Release/net10.0"
touch "$WORK/repo/tests/Web.E2E.Tests/bin/Release/net10.0/playwright.ps1"
DISCOVER=$'tests/Web.E2E.Tests/Web.E2E.Tests.csproj' run_checks --merge
expect "--merge installs Playwright's Chromium" ran "pwsh tests/Web.E2E.Tests/bin/Release/net10.0/playwright.ps1 install chromium"
expect "--merge runs a slow test project" ran "Web.E2E.Tests.csproj"

new_repo
run_checks --merge
expect "--merge without a built playwright.ps1 fails and says so" \
	bash -c "[ $status -eq 1 ] && grep -q 'no playwright.ps1 under tests/Web.E2E.Tests/bin/Release' '$WORK/out'"

new_repo
mkdir -p "$WORK/repo/tests/Web.E2E.Tests/bin/Release"
touch "$WORK/repo/tests/Web.E2E.Tests/bin/Release/playwright.ps1"
mv "$WORK/bin/pwsh" "$WORK/pwsh.off"
run_checks --merge
mv "$WORK/pwsh.off" "$WORK/bin/pwsh"
expect "--merge without pwsh fails and names it" bash -c "[ $status -eq 1 ] && grep -q 'needs pwsh' '$WORK/out'"

new_repo
run_checks --bogus
expect "an unknown argument exits 2" [ "$status" -eq 2 ]

echo
echo "$PASSED passed, $FAILED failed"
[[ $FAILED -eq 0 ]]
