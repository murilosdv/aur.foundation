-include .env

# Git Bash would turn the /k: and /d: arguments of the scanner into paths
export MSYS2_ARG_CONV_EXCL := *

# Project
SOLUTION := Foundation.slnx
ARTIFACTS := artifacts
TEST_RESULTS := $(ARTIFACTS)/test-results
COVERAGE_DIR := $(ARTIFACTS)/coverage-report
COVERAGE_REPORT := $(COVERAGE_DIR)/index.html

# Coverage report (ReportGenerator, a local tool: .config/dotnet-tools.json); generated code and the test projects are left out
# No merged coverage file (--no-artifact-post-processing): the merge would leave an empty TestResults folder in the root
COBERTURA_COVERAGE := --coverage --coverage-output-format cobertura --no-artifact-post-processing
REPORT_ASSEMBLY_FILTERS := -Aurore.Foundation.Tests.*
REPORT_CLASS_FILTERS := -Microsoft.AspNetCore.OpenApi.Generated;-System.Runtime.CompilerServices;-System.Text.RegularExpressions.Generated;-Microsoft.Extensions.Logging.Generated
REPORTGENERATOR := dotnet tool run reportgenerator "-reports:$(TEST_RESULTS)/*.cobertura.xml" "-targetdir:$(COVERAGE_DIR)" "-reporttypes:Html;TextSummary" "-assemblyfilters:$(REPORT_ASSEMBLY_FILTERS)" "-classfilters:$(REPORT_CLASS_FILTERS)"

# devsbx
SBX_DIR ?= ../aur.devsbx
SBX := $(MAKE) -C $(SBX_DIR)

# WSL: a target run in Linux, where Smart App Control does not block the test binaries; from Windows through wsl, from WSL directly.
# It runs on a copy in the Linux file system (~/.cache/aur/<repo>: no bin and obj shared with Windows, and faster than /mnt/d).
# Afterwards artifacts/ comes back, and so do the files the target changed (dotnet format, a new migration); a file edited here
# during the run is newer and stays (rsync --update). A file the target deletes is not deleted here.
WSL_DIR := ~/.cache/aur/$(notdir $(CURDIR))
WSL_SHELL := $(if $(filter Linux,$(shell uname -s)),bash -c,wsl --cd "$(CURDIR)" -e bash -lc)
WSL_SYNC := mkdir -p $(WSL_DIR) && rsync -a --delete --exclude bin/ --exclude obj/ --exclude $(ARTIFACTS)/ ./ $(WSL_DIR)/
WSL_BACK := rsync -a --update --exclude bin/ --exclude obj/ --exclude $(ARTIFACTS)/ --exclude .git/ $(WSL_DIR)/ ./
WSL_ARTIFACTS := rm -rf $(ARTIFACTS) && { [ ! -d $(WSL_DIR)/$(ARTIFACTS) ] || cp -r $(WSL_DIR)/$(ARTIFACTS) .; }
wsl = $(WSL_SHELL) '$(WSL_SYNC) && make -C $(WSL_DIR) $(1) SBX_DIR="$$(pwd)/$(SBX_DIR)"; status=$$?; $(WSL_BACK); $(WSL_ARTIFACTS); exit $$status'

# SonarQube (SONAR_TOKEN is a secret: .env)
SONAR_HOST ?= http://127.0.0.1:9000
SONAR_PROJECT_NAME ?= aur.foundation
SONAR_COVERAGE := $(TEST_RESULTS)/*.xml
SONAR_BEGIN := dotnet sonarscanner begin /k:"$(SONAR_PROJECT_NAME)" /d:sonar.host.url="$(SONAR_HOST)" /d:sonar.token="$(SONAR_TOKEN)" /d:sonar.cs.vscoveragexml.reportsPaths="$(SONAR_COVERAGE)"
SONAR_END := dotnet sonarscanner end /d:sonar.token="$(SONAR_TOKEN)"
XML_COVERAGE := --coverage --coverage-output-format xml --no-artifact-post-processing

.PHONY: tools tools-update sbx-up sbx-down sonar format test wsl-test coverage report clean

## Tools: the .NET tools of .config/dotnet-tools.json; tools-update moves them all to their latest version (commit the manifest) ##

tools:
	dotnet tool restore

tools-update:
	dotnet tool update --all --local

## devsbx ##

sbx-up:
	$(SBX) docker-up

sbx-down:
	$(SBX) docker-down

## SonarQube: starts the devsbx with SonarQube and leaves it running; make sonar-down (devsbx) removes it ##

sonar: tools
	$(SBX) docker-up PROFILE=sonar
	rm -rf $(TEST_RESULTS)
	@$(SONAR_BEGIN)
	dotnet build $(SOLUTION) --no-incremental
	dotnet test --solution $(SOLUTION) $(XML_COVERAGE)
	@$(SONAR_END)

## Tests: formats, starts the devsbx (nothing happens when it is already up), runs everything with coverage, then the report ##

format:
	dotnet format $(SOLUTION)

test: format coverage

coverage: tools sbx-up
	rm -rf $(TEST_RESULTS) $(COVERAGE_DIR)
	dotnet test --solution $(SOLUTION) $(COBERTURA_COVERAGE)
	$(REPORTGENERATOR)
	cat $(COVERAGE_DIR)/Summary.txt

report:
	cmd.exe /c start $(subst /,\,$(COVERAGE_REPORT))

## WSL: a target of this Makefile, run in WSL; wsl-<target> runs <target> ##

wsl-test:
	$(call wsl,test)

## Clean ##

clean:
	rm -rf $(ARTIFACTS)
	find . -path './.git' -prune -o -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
