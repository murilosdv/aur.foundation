[Home](../../README.md) · [Documentation](../README.md)

# Testing

## What we test

Our own logic, never the framework or a package: a test that would pass with our code deleted is not worth keeping.

- Explicit `// Arrange`, `// Act`, `// Assert` sections (`// Arrange & Act` when they merge) and a `DisplayName` that reads as a rule.
- Scenario sets use `TheoryData` with `MemberData`, not long `InlineData` lists.
- Test folders mirror the source folders. `--filter-trait "Feature=Idempotency"` runs one feature.
- A helper used only inside one test file stays in it; a stub, sample or fixture that several tests use is its own file ([code style](./code-style.md)).

| Project | Holds |
|---|---|
| `Tests.Core`, `Tests.AspNetCore`, `Tests.Telemetry` | Unit tests. `Tests.AspNetCore` also runs the request pipeline and JWT authentication on an in-memory host. |
| `Tests.OpenApi`, `.Scalar` | Documents and the UI, each on an in-memory host. |
| `Tests.EntityFrameworkCore` | The tests every provider must pass (soft delete, timestamps, paging, conventions), written once as abstract classes, plus provider-independent ones. |
| `Tests.EntityFrameworkCore.Postgres` | Runs those tests on a real PostgreSQL, and tests what is specific to it. A new provider gets the whole set by adding a fixture and one small class per test. |
| `Tests.Shared` | Stubs and the in-memory host (`TestApp`). No tests. |

Real Keycloak tokens are tested in the [archetype](https://github.com/murilosdv/aur.archetypes.api), which has the host and identity provider they need.

## Database servers

Tests that need a server are marked `[Trait("Category", "Integration")]`, the others `Unit`. Run without servers with `--filter-not-trait "Category=Integration"`.

They use a real server because a fake only proves the fake works (SQL translation of sorting and keyset conditions, real unique violations):

| Server | Address | Login |
|---|---|---|
| PostgreSQL | `127.0.0.1:5432` | `postgres` / `postgres` |

The machine's devsbx (`aur.devsbx`) provides it. `make test` starts it first (nothing happens when it is already up); `dotnet test` on its own needs it running: `make sbx-up` starts it, `make sbx-down` removes its containers. Each test class creates its own database and drops it afterwards. `TEST_POSTGRES_HOST` changes the host.
Without a server the tests fail with a message that says so; they never skip, since a silent skip hides regressions.

Use `127.0.0.1`, not `localhost`: `localhost` resolves to `::1` first, and Docker in WSL does not forward IPv6.

In CI, the jobs of the two EF packages start their server with the [`start-services`](./shared-actions.md) action, using the same ports and passwords.

## Running

```
dotnet test --solution Foundation.slnx                                            # everything
dotnet test --project tests/Tests.Core/Tests.Core.csproj                          # one project
dotnet test --solution Foundation.slnx --filter-not-trait "Category=Integration"  # no servers needed
make test                                                                         # starts the devsbx, formats, everything with coverage and the report
make wsl-test                                                                     # the same, with the tests in WSL
```

`make test` runs `dotnet format` first, then every test project with coverage, then the coverage report (`artifacts/coverage-report/index.html`, with its summary printed). `make` also has `report` (opens the coverage report), `clean`, `sbx-up` / `sbx-down` for the devsbx and `sonar` (starts the devsbx with SonarQube, begin, build, tests with coverage, end, and leaves SonarQube running so the result can be read (`make sonar-down` in the devsbx removes it); the token is `SONAR_TOKEN` in `.env`). Results go to `artifacts/test-results`.
`make wsl-test` does the same in WSL, for when Windows blocks the test binaries (Smart App Control), from Windows or from a WSL shell: it copies the repository to `~/.cache/aur/<repo>` in the Linux file system (no `bin` and `obj` shared with Windows, and faster than `/mnt/d`), runs the tests there and brings back `artifacts/` (so `make report` works as usual) and the files the run changed, such as the ones `dotnet format` fixed. WSL needs the .NET SDK of `global.json`, `make` and `rsync`.
The .NET tools (ReportGenerator and the SonarQube scanner) are local tools in `.config/dotnet-tools.json`, at fixed versions: `make test` and `make sonar` restore them first, `make tools` does only that, and `make tools-update` moves every one to its latest version (commit the manifest it rewrites).

## Coverage

The reference is **80% line coverage per package**, measured by `make test` without the test projects. It is not a gate: platform-specific code only counts on its platform, and we do not write tests to move the number.
A package well below it is missing tests of real logic or carries code that should be excluded.

Exclude with `[ExcludeFromCodeCoverage]` what holds no logic:

- Records or classes that only hold settings or data (`*Options`).
- Methods that only chain framework calls to register something, with no decision, loop or computed value. Tag the method, not the class, when a sibling has logic.
- Attributes that only name a type.

Anything with a decision, computed value or error handling is tested, even wiring: a registration that depends on a setting is logic. Generated code is filtered out of the report (`REPORT_CLASS_FILTERS` in the `Makefile`).
