#!/usr/bin/env bash
# Inputs (environment): TEST_PROJECT (a test project folder, or a .slnx for all of them), CONFIGURATION, COVERAGE (true: Cobertura files in artifacts/test-results).
set -euo pipefail

if [[ "$TEST_PROJECT" == *.slnx ]]; then
  TARGET=(--solution "$TEST_PROJECT")
elif [ -n "$TEST_PROJECT" ] && ls "$TEST_PROJECT"/*.csproj > /dev/null 2>&1; then
  TARGET=(--project "$TEST_PROJECT")
else
  echo "::notice::No test project to run."
  exit 0
fi

ARGS=()
if [ "$COVERAGE" = "true" ]; then
  # One file per test project and no merged one, which would count everything twice in the summary.
  ARGS+=(--coverage --coverage-output-format cobertura --no-artifact-post-processing)
fi

dotnet test "${TARGET[@]}" --configuration "$CONFIGURATION" "${ARGS[@]}"
