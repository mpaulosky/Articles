#!/usr/bin/env bash
# Tests that .github/ci/gate-checks.sh runs each repo-specific check only when its paths changed since the merge base,
# and every check when there is none. Each case runs a copy of gate-checks.sh in a throwaway git repository whose first
# commit is the merge base, beside stub dotnet and pnpm that record each run in calls.log and exit with DOTNET_STATUS
# and PNPM_STATUS (0 by default), and stub test scripts that record their own runs.
# Usage: .github/ci/tests/gate-checks.test.sh
set -uo pipefail

GATE_CHECKS="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/gate-checks.sh"
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$WORK"' EXIT

PASSED=0
FAILED=0

mkdir -p "$WORK/bin"
# shellcheck disable=SC2016 # the stubs expand their variables when they run, not here
{
  printf '#!/bin/sh\necho "dotnet $*" >> "%s/calls.log"\nexit "${DOTNET_STATUS:-0}"\n' "$WORK" >"$WORK/bin/dotnet"
  printf '#!/bin/sh\necho "pnpm $*" >> "%s/calls.log"\nexit "${PNPM_STATUS:-0}"\n' "$WORK" >"$WORK/bin/pnpm"
}
chmod +x "$WORK/bin/dotnet" "$WORK/bin/pnpm"

# new_repo <path changed after the base...>: a repository whose first commit is the base, then one commit changing
# each named path. Leaves the base's hash in $base.
new_repo() {
  local path
  rm -rf "$WORK/repo" "$WORK/calls.log"
  mkdir -p "$WORK/repo/.github/ci/tests" "$WORK/repo/factory/tests"
  cd "$WORK/repo" || exit 1
  git init -q -b main
  cp "$GATE_CHECKS" .github/ci/gate-checks.sh
  for script in .github/ci/tests/expose-dnx .github/ci/tests/prepare .github/ci/tests/gate-checks factory/tests/checks; do
    printf '#!/bin/sh\necho "%s.test.sh" >> "%s/calls.log"\n' "$(basename "$script")" "$WORK" >"$script.test.sh"
  done
  echo "# Readme" >README.md
  git add -A && git -c user.name=t -c user.email=t@example.com commit -qm base
  base="$(git rev-parse HEAD)"
  for path in "$@"; do
    mkdir -p "$(dirname "$path")"
    echo "changed" >>"$path"
  done
  git add -A && git -c user.name=t -c user.email=t@example.com commit -qm change --allow-empty
  cd - >/dev/null || exit 1
}

# check <description> <expected exit> <expected calls, space-separated> -- <gate-checks.sh base argument>
check() {
  local description="$1" want_status="$2" want_calls="$3" status calls
  shift 4
  (cd "$WORK/repo" && env -i PATH="$WORK/bin:/usr/bin:/bin" DOTNET_STATUS="${DOTNET_STATUS:-0}" \
    PNPM_STATUS="${PNPM_STATUS:-0}" /bin/bash .github/ci/gate-checks.sh "$@") >/dev/null 2>&1
  status=$?
  calls=""
  [[ -f "$WORK/calls.log" ]] && calls="$(grep -oE 'Workshop.Tests.Unit.csproj|check:sandcastle|[a-z-]+.test.sh' "$WORK/calls.log" | tr '\n' ' ' | sed 's/ $//')"
  if [[ $status -eq $want_status && "$calls" == "$want_calls" ]]; then
    PASSED=$((PASSED + 1))
    echo "ok   - $description"
  else
    FAILED=$((FAILED + 1))
    echo "FAIL - $description: exit $status (want $want_status), ran [$calls] (want [$want_calls])"
  fi
}

new_repo README.md
check "a change to nothing it covers runs no check" 0 "" -- "$base"

new_repo factory/checks.sh
check "a change to factory/ runs the Workshop's tests and checks.sh's only" 0 "Workshop.Tests.Unit.csproj checks.test.sh" -- "$base"

new_repo factory/src/Workshop/Gates/Gate.cs
DOTNET_STATUS=1 check "the Workshop's failing tests fail the gate" 1 "Workshop.Tests.Unit.csproj" -- "$base"

new_repo .sandcastle/main.ts
check "a change to .sandcastle/ runs Sandcastle's checks only" 0 "check:sandcastle" -- "$base"

new_repo .github/ci/prepare.sh
check "a change to prepare.sh runs the CI script tests" 0 "expose-dnx.test.sh prepare.test.sh gate-checks.test.sh" -- "$base"

new_repo .github/ci/gate-checks.sh
check "a change to gate-checks.sh runs its own tests" 0 "expose-dnx.test.sh prepare.test.sh gate-checks.test.sh" -- "$base"

new_repo README.md
check "with no merge base it runs every check" 0 "check:sandcastle Workshop.Tests.Unit.csproj checks.test.sh expose-dnx.test.sh prepare.test.sh gate-checks.test.sh" -- ""

echo
echo "$PASSED passed, $FAILED failed"
[[ $FAILED -eq 0 ]]
