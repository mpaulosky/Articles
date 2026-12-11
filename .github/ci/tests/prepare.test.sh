#!/usr/bin/env bash
# Tests that .github/ci/prepare.sh runs expose-dnx.sh in both of its CI jobs, so every job that builds the AppHost can
# set up the Aspire CLI bundle, and fails the job when expose-dnx.sh fails. Each case runs a copy of prepare.sh beside a
# stub expose-dnx.sh, which exits with EXPOSE_DNX_STATUS (0 by default), with stub corepack and pnpm, and a stub dotnet
# that records each run and exits with DOTNET_STATUS (0 by default). The copy has no git history at first, so it counts
# as changing factory/; the last cases give it a history whose origin/main is its first commit.
# Usage: .github/ci/tests/prepare.test.sh
set -uo pipefail

PREPARE="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/prepare.sh"
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$WORK"' EXIT

PASSED=0
FAILED=0

mkdir -p "$WORK/ci" "$WORK/bin" "$WORK/src/Web" "$WORK/factory/tests"
cp "$PREPARE" "$WORK/ci/prepare.sh"
# shellcheck disable=SC2016 # the stub expands EXPOSE_DNX_STATUS when it runs, not here
printf '#!/bin/sh\necho ran >> "%s/expose-dnx.ran"\nexit "${EXPOSE_DNX_STATUS:-0}"\n' "$WORK" > "$WORK/ci/expose-dnx.sh"
printf '#!/bin/sh\nexit 0\n' > "$WORK/bin/pnpm"
cp "$WORK/bin/pnpm" "$WORK/bin/corepack"
# shellcheck disable=SC2016 # the stub expands DOTNET_STATUS when it runs, not here
printf '#!/bin/sh\necho "$*" >> "%s/dotnet.ran"\nexit "${DOTNET_STATUS:-0}"\n' "$WORK" > "$WORK/bin/dotnet"
# shellcheck disable=SC2016 # the stub expands CHECKS_TEST_STATUS when it runs, not here
printf '#!/bin/sh\necho checks.test.sh >> "%s/dotnet.ran"\nexit "${CHECKS_TEST_STATUS:-0}"\n' "$WORK" > "$WORK/factory/tests/checks.test.sh"
chmod +x "$WORK/bin/pnpm" "$WORK/bin/corepack" "$WORK/bin/dotnet"

# check <description> <expected exit> <expected expose-dnx.sh runs> -- <prepare.sh arguments...>
check() {
  local description="$1" want_status="$2" want_runs="$3" status runs
  shift 4
  rm -f "$WORK/expose-dnx.ran" "$WORK/dotnet.ran"
  (cd "$WORK" && env -i PATH="$WORK/bin:/usr/bin:/bin" EXPOSE_DNX_STATUS="${EXPOSE_DNX_STATUS:-0}" \
    DOTNET_STATUS="${DOTNET_STATUS:-0}" /bin/bash "$WORK/ci/prepare.sh" "$@") >/dev/null 2>&1
  status=$?
  runs=0
  [[ -f "$WORK/expose-dnx.ran" ]] && runs="$(wc -l < "$WORK/expose-dnx.ran" | tr -d ' ')"
  if [[ $status -eq $want_status && "$runs" == "$want_runs" ]]; then
    PASSED=$((PASSED + 1))
    echo "ok   - $description"
  else
    FAILED=$((FAILED + 1))
    echo "FAIL - $description: exit $status (want $want_status), expose-dnx.sh ran $runs time(s) (want $want_runs)"
  fi
}

check "the build job runs expose-dnx.sh" 0 1 -- build
check "a test job runs expose-dnx.sh" 0 1 -- test Web.Tests
check "an unknown job fails without running expose-dnx.sh" 2 0 -- deploy
EXPOSE_DNX_STATUS=1 check "the build job fails when expose-dnx.sh fails" 1 1 -- build
EXPOSE_DNX_STATUS=1 check "a test job fails when expose-dnx.sh fails" 1 1 -- test Web.Tests

# check_workshop <description> <expected exit> <expected Workshop test runs> -- <prepare.sh arguments...>
check_workshop() {
  local description="$1" want_status="$2" want_runs="$3" status runs
  shift 4
  rm -f "$WORK/dotnet.ran"
  (cd "$WORK" && env -i PATH="$WORK/bin:/usr/bin:/bin" DOTNET_STATUS="${DOTNET_STATUS:-0}" \
    CHECKS_TEST_STATUS="${CHECKS_TEST_STATUS:-0}" /bin/bash "$WORK/ci/prepare.sh" "$@") >/dev/null 2>&1
  status=$?
  runs=0
  [[ -f "$WORK/dotnet.ran" ]] && runs="$(grep -c 'Workshop.Tests.Unit' "$WORK/dotnet.ran")"
  if [[ $status -eq $want_status && "$runs" == "$want_runs" ]]; then
    PASSED=$((PASSED + 1))
    echo "ok   - $description"
  else
    FAILED=$((FAILED + 1))
    echo "FAIL - $description: exit $status (want $want_status), Workshop tests ran $runs time(s) (want $want_runs)"
  fi
}

check_workshop "the build job runs the Workshop's tests" 0 1 -- build
check_workshop "a test job doesn't run the Workshop's tests" 0 0 -- test Web.Tests
DOTNET_STATUS=1 check_workshop "the build job fails when the Workshop's tests fail" 1 1 -- build
CHECKS_TEST_STATUS=1 check_workshop "the build job fails when checks.sh's tests fail" 1 1 -- build

git -C "$WORK" init -q -b main
git -C "$WORK" add -A
git -C "$WORK" -c user.name=t -c user.email=t@example.com commit -qm base
git -C "$WORK" update-ref refs/remotes/origin/main HEAD
echo "# Readme" > "$WORK/README.md"
git -C "$WORK" add -A
git -C "$WORK" -c user.name=t -c user.email=t@example.com commit -qm docs
check_workshop "the build job skips the Workshop's tests when factory/ didn't change" 0 0 -- build
mkdir -p "$WORK/factory"
echo "x" > "$WORK/factory/checks.sh"
git -C "$WORK" add -A
git -C "$WORK" -c user.name=t -c user.email=t@example.com commit -qm factory
check_workshop "the build job runs the Workshop's tests when factory/ changed" 0 1 -- build

echo
echo "$PASSED passed, $FAILED failed"
[[ $FAILED -eq 0 ]]
