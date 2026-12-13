#!/usr/bin/env bash
# Inputs (environment): NAME, CLASS_FILTERS. Reads every Cobertura file in artifacts/test-results.
set -euo pipefail

FILES="$(find artifacts/test-results -name '*.cobertura.xml' 2>/dev/null | paste -sd ';' -)"
if [ -z "$FILES" ]; then
  echo "No coverage file produced for $NAME." >> "$GITHUB_STEP_SUMMARY"
  exit 0
fi

# The version is the one of the tool manifest (.config/dotnet-tools.json), the same as make test.
dotnet tool restore > /dev/null
dotnet tool run reportgenerator "-reports:$FILES" "-targetdir:artifacts/coverage-report" -reporttypes:MarkdownSummaryGithub "-assemblyfilters:-Aurore.Foundation.Tests.*" "-classfilters:$CLASS_FILTERS"

{
  echo "### $NAME coverage (informational)"
  cat artifacts/coverage-report/SummaryGithub.md
} >> "$GITHUB_STEP_SUMMARY"
