---
title: "SK: Solution skeleton"
status: note
language: en
created: 2026-12-18
updated: 2026-12-22
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/overview.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
---

# SK: Solution skeleton

**Closed on 2026-12-19.** Every item has landed, bootstrap is done, and the next roadmap to open is the Legacy bank (LG).

The last step of bootstrap, planned as a roadmap. It builds what the first business spec needs before it can write its first test: a solution that builds, the checks that guard the module boundaries, a database for tests, and two hosts that start.

The rows of section 7 marked "Open" are small choices. Each is made in the spec the row names.

## 1. Assessment

**Is this one piece of work?** Yes. Each part is needed by every later roadmap and by none more than another, and none of it is business behaviour. It ends in one demonstration (section 3). It is small: four items.

**Why a roadmap and not a plain step of bootstrap.** The skeleton holds code with logic: the schema applicator, the architecture test, the library that gives tests a database, the check a host makes when it starts. That code is built test-first, and test-first work is built from an `accepted` spec. A spec belongs to an item, and an item to a roadmap. The foundation ADRs say what the skeleton must contain. They do not say where one piece stops and the next begins, in what order, or which tests prove it.

**Are the prerequisites in place?** Yes.

- The six foundation ADRs are `accepted`. A spec is not `accepted` before the ADRs it relies on (section 7, row 2). SK1 relies on ADR 0001; SK2 on ADR 0001 and ADR 0002, and on ADR 0003 point 8 and ADR 0004 point 14 for the column types its script tests forbid; SK3 on ADR 0001 and ADR 0002; SK4 on ADR 0001, ADR 0003 and ADR 0004, and on ADR 0002 points 17 and 23 for the SQL its check of literals is about. Nothing here relies on ADR 0005 or ADR 0006.
- What a spec finds wrong in an ADR is put right in the ADR's own text. Until SK closes that holds for an `accepted` ADR (section 7, row 18).
- A machine that builds and tests the skeleton needs the .NET SDK of ADR 0001 point 2 and Docker, and nothing else.

## 2. Starting point

- The repository holds documents only: `docs/`, `CLAUDE.md`, the root `README.md`. There is no solution, no project, no schema script, no test and no CI.
- ADR 0001 point 5 names the twelve projects that exist "at the skeleton". ADR 0001 points 44 to 46 describe the architecture test and the test projects. ADR 0002 points 12 and 19 to 21 describe provisioning and the schema applicator, and points 25 to 31 how tests get a database.
- No ADR names a CI system, a local port, or the build files the projects share.

## 3. Goal

At the end, a spec of the next roadmap can start with a failing test and nothing else: the project it belongs to exists, its test project can ask for a database, and a boundary it breaks by mistake turns a test red.

**The closing demo.** On a fresh clone, on a machine with the .NET SDK and Docker and nothing else prepared:

1. One command builds the solution and runs every test project. All pass. No SQL Server was started by hand.
2. CI shows the same run passing for the same commit.
3. One command starts the AppHost. It starts a SQL Server container, the schema applicator provisions the database and applies every schema script, and then `bank-api` and `bank-worker` start and report healthy.
4. The schema applicator is run a second time and changes nothing.
5. Four mistakes are made, one at a time, and each is refused:
   - A project reference that ADR 0001 point 5 does not allow is added. The architecture test fails and names the reference.
   - A line that reads the operating system's clock is added to a module's project. The architecture test fails and names the line's member.
   - The text of an applied schema script is changed. The schema applicator stops and applies nothing, and a host does not start.
   - A statement that creates a table is run as a module login. The database refuses it.

## 4. Principles

1. **No business behaviour.** The skeleton adds no domain type, no table of business data and no route of the outward contract. The seven module projects are created empty.
2. **A spec cites the ADR and does not repeat it.** A rule in an SK spec names the ADR point it carries out. The spec adds only what the ADR leaves out: where the item stops, the test list, the behaviour commits, and the small choices in section 7.
3. **Test-first where there is logic.** The schema applicator, the architecture test, the test database library and the start-up check are built red, then green. Project files, build files, the AppHost and CI are wiring: they are exempt, and the closing demo shows that they work.
4. **A check is proved against a case made to break it.** The real solution breaks no rule, so it cannot show that a check works. Each check of the architecture test and of the script tests has a small case, kept with the tests, that breaks the rule, and the test of the check expects it to be caught.
5. **Nothing is built before it is needed.** An empty project stays empty. A project declares a reference when code first uses it. `Platform`, the outbox and every type in `Primitives` wait for the item that first needs them.
6. **One path to a database.** Tests, the local run and, later, the VPS all get their database from the same schema applicator and the same scripts (ADR 0002 point 25). The skeleton adds no second way.
7. **A mistake found in an ADR is fixed in the ADR's text**, in the same change as the spec or the code that found it. While SK is open the project is young, and an ADR is changed in its own text whether it is `accepted` or not. Amendments begin when SK closes (section 7, row 18).

## 5. Items

### SK1 Solution, projects and the reference checks

- The repository layout: `src/`, `tests/`, one solution at the root.
- The build files every project shares: the SDK version, the target framework set once (ADR 0001 point 2), the root namespace and project names (ADR 0001 point 3), package versions kept in one place.
- The seven module projects of ADR 0001 point 5, empty: `Primitives`, `Core.Ledger`, `Core.Accounts`, `Backends.Port`, `Backends.Fineract`, `Payments`, `Channels`. The other five projects marked "Skeleton" are created by the item that fills them (SK2, SK3).
- `Architecture.Tests`, with the checks that read project files (ADR 0001 point 44):
  - the references declared under `src/` against the allow-list of ADR 0001 point 5;
  - the package rules of ADR 0001 points 11 and 43;
  - nothing under `src/` or `tests/` refers to `legacy/` (ADR 0001 point 48);
  - nothing under `src/` references a test project or `Testing` (ADR 0001 point 46);
  - a project under `src/` that is not in the table fails the test.
- CI: on every pull request and every push to `master`, build the solution and run every test project.
- The root `README.md` says how to build and how to run the tests.

### SK2 Schema applicator and the test database

- `SchemaApplicator`, a command that runs and exits (ADR 0002 point 19), carrying the scripts of `database/schema/`.
- Provisioning (ADR 0002 points 8, 9 and 12): the database with its settings, the four logins, the owner. It creates only what is missing.
- Applying (ADR 0002 point 20): the schema journal; the checks made before anything is applied; each script in one transaction with its journal row; batches split at `GO`; the lock that keeps two runs apart; no change when no script is new; a user and the role memberships for each module login.
- The first schema script, owned by `database` (ADR 0002 points 11 and 16): the module schemas `core`, `channels` and `payments`, a role for each, and the role that may read the schema journal.
- Reset (ADR 0002 point 37), for the local machine only.
- `Testing` (ADR 0002 points 25 to 30): the server named by `MYBANK_TEST_SQLSERVER`, or a container started with Testcontainers when the variable is not set; a database for each test project's run; a fresh database for a test that asks for one; connections as the module logins; everything dropped when the run ends.
- The test server kept running on a developer's machine, with its memory limit, and the tmpfs image (ADR 0002 point 26).
- The script tests that need no table (ADR 0002 point 31): every script applied to an empty database and then applied again with no change; the rules for script files of ADR 0002 points 14 to 17; the column types that ADR 0003 point 8 and ADR 0004 point 14 forbid.
- CI starts one SQL Server for the run and sets `MYBANK_TEST_SQLSERVER`.

### SK3 Hosts and the local run

- `ServiceDefaults`: telemetry sent over OTLP to a configured endpoint, and health checks.
- `BankApi` and `BankWorker`: each starts from plain configuration with no AppHost present (ADR 0001 point 42), and composes no module yet. `bank-worker` serves no route except its health checks (ADR 0001 point 23).
- The start-up check (ADR 0002 point 21): a host does not start unless the schema journal names exactly the scripts its build carries, with the same hashes. The check is an operation of `SchemaApplicator`, which a host calls.
- `AppHost` (ADR 0001 points 42 and 43, ADR 0002 point 7): a SQL Server container with a data volume; the schema applicator run to completion, provisioning and then applying; then the two hosts, under the names `bank-api` and `bank-worker` (ADR 0001 point 4).
- The local ports: a fixed range, written in the root `README.md`.
- The root `README.md` says how to start the bank locally and how to reset its database.
- `ServiceDefaults.Tests`, and `Hosts.Tests`, which starts each host as a process.

### SK4 The code checks of the architecture test

The checks of the architecture test that read code and not project files. They read the compiled assembly of each project, which `Architecture.Tests` builds first. Each is proved against a case made to break it (principle 4): a few source files that the test compiles when it runs.

- The rule for `Domain` namespaces (ADR 0001 point 14): what domain code may name, and that it names nothing of the base class library that does I/O.
- No read of the operating system's clock or the machine's time zone, and no type that derives from `TimeProvider`, in the projects ADR 0003 point 7 names.
- No string literal that names a function of the database server's clock (ADR 0003 point 9).
- No conversion between `decimal` and binary floating point, and no call to a rounding method, outside `Primitives` (ADR 0004 point 39). A conversion of a `decimal` to an integer type counts as rounding.

The lists of members that ADR 0003 point 7 and ADR 0004 point 39 call "kept with the test" are written in the spec, and kept in `Architecture.Tests` as data.

## 6. Not doing

| Left out | Where it goes |
|---|---|
| `Currency`, `Money`, `UnroundedAmount`, rounding | The specs ADR 0004 point 42 names. `Primitives` is empty when SK closes. |
| `BusinessDate` and the new core's business date | CL1 (ADR 0003 point 38), or an earlier spec that needs the type. |
| `Platform` and the outbox | The item that first has content for them (ADR 0001 points 5 and 41). |
| Any table and any `DbContext` | The first spec that needs one. |
| The check that a project maps and names only its own tables (ADR 0002 point 33) | The first spec that adds a table. It needs a table and a `DbContext` to read. See section 7, row 3. |
| The script test that compares a `DbContext`'s model with the database, and the checks on amount columns that need a model (ADR 0002 point 31, ADR 0004 point 40) | The first spec that adds a table. |
| The business date in a host's health check and telemetry (ADR 0003 point 41) | CH2 for Fineract as the backend, CL1 for the new core. |
| `Backends.NewCore`, `Migration` | MG, as ADR 0001 point 5 says. |
| `Contract.Tests` and `docs/contracts/` | CH1. |
| The `legacy/` solution, and anything that runs or reaches Fineract | LG1. |
| Credentials for corporate customers, and operator routes | CH7, and the spec that first needs an operator route. |
| Container images of the hosts, anything on the VPS, backup and restore | CO1. |
| A template database that is restored for each fresh test database (ADR 0002, "What is left open") | When a full test run takes more than a minute or two. |

## 7. Decisions and questions

| # | Topic | State |
|---|---|---|
| 1 | The solution skeleton is planned as a roadmap, with the prefix `SK`, though it is part of bootstrap. | Decided 2026-12-18. |
| 2 | **What must be accepted first.** A spec is not `accepted` before each ADR it cites is `accepted`. So ADR 0001 comes before SK1, ADR 0002 before SK2 and SK3, ADR 0003 and ADR 0004 before SK2 and SK4. SK2 cites the last two for single points only (SK2 R37 and R38), and that counts. All six are `accepted`. | Decided 2026-12-18. |
| 3 | **Where each check of the architecture test is built.** ADR 0001 point 44 lists every check and says the test exists "from the solution skeleton on". The checks on project files are built in SK1 and the checks on code in SK4. The check of table ownership (ADR 0002 point 33) is built with the first table, because until then there is no script with a table and no `DbContext`. ADR 0001 point 44 and ADR 0002 point 33 say so. | Decided 2026-12-18. |
| 4 | **SK4 inside SK, or later.** The code checks could wait for the first business code (CH2 or CL1). They are built in SK: ADR 0001 point 44 asks for them from the skeleton on, and the first business spec should not also carry the reading of code. | Decided 2026-12-18. |
| 5 | **References of an empty project.** None. A reference is declared in the change that first uses it, the hosts' references to the modules included. The checks are proved by principle 4, not by the references the real solution happens to have. | Decided 2026-12-18. |
| 6 | **Build files.** The file that pins the SDK, the shared properties (nullable reference types on, warnings as errors), central package versions, and the format of the solution file. | Decided in the SK1 spec: SK1 R1 and R3 to R5. |
| 7 | **CI.** GitHub Actions, since the repository is hosted on GitHub; one workflow, on every pull request and every push to `master`; SQL Server as a container of the job (ADR 0002 point 26). **`master` takes no change that CI has not passed.** That is kept by a setting of the repository, outside git, which the user switches on once SK1's workflow exists. SK1 R11 and R12 say what the workflow runs and what the setting requires. | Decided 2026-12-18. |
| 8 | **How the architecture test reads code.** ADR 0001 says it reads project files for references and assemblies for the `Domain` rule. Every code check reads the compiled assemblies, and none the source: an assembly holds what the compiler bound, so a `using static`, an alias or a query that EF Core translates hides nothing. `Architecture.Tests` builds every project under `src/` before it runs, and a failure names the source file and the line from the symbols. | Decided in the SK4 spec: SK4 R1, R2 and R11. |
| 9 | **The schema journal and the first script.** The schema applicator creates the journal itself, before the first script, and script `0001` creates the module schemas and the roles, the journal reader among them. | Decided 2026-12-18. SK2 R11 and R19 fix the details. |
| 10 | **Reset.** A verb of the schema applicator that needs the administrator's connection string. The VPS configuration never holds one (ADR 0002 point 12), so a reset cannot be run there by a wrong setting alone. | Decided 2026-12-18. SK2 R4 and R21 fix the details. |
| 11 | **The tmpfs image.** It serves only a developer's machine, and the test suite is small until PE. It is built in SK2 all the same, as the last behaviour, because the kept test server is set up there. It can move to a later item without changing the closing demo. | Decided 2026-12-18. SK2 R28 and R29 fix the details. |
| 12 | **Which login a host uses for the start-up check, and what "does not start" looks like** (the exit code, what is logged). A host holds the three module connection strings from SK3 on, though it composes no module yet, and reads the journal as each of the three logins. A host that does not start logs each problem and exits with `1`, or with `2` when its configuration is wrong. | Decided in the SK3 spec: SK3 R2 to R4, R12 and R13. |
| 13 | **What a health check says before there is a backend.** The process is up, and the database answers for each module login the host holds. The business date joins later (ADR 0003 point 41). | Decided 2026-12-18. SK3 R7 and R8 fix the details. |
| 14 | **Local passwords.** The four logins and the container's administrator need passwords on a developer's machine, and none may enter git (ADR 0002 point 9). The AppHost makes them at random on its first start and keeps them in the secrets store Aspire keeps for it, outside the repository. | Decided in the SK3 spec: SK3 R18. |
| 15 | **The range of local ports.** The test server of a developer's machine has a port of its own, `14330` (SK2 R28). The range leaves it out: it is `14400` to `14499`. | Decided in the SK3 spec: SK3 R19. The root `README.md` records it. |
| 16 | **Telemetry.** [overview.md](../overview.md), section 4.1, leaves OTLP to "the first item that needs it". That item is SK3, because `ServiceDefaults` is created there and the Aspire dashboard reads OTLP. | Decided 2026-12-18. |
| 17 | **The `legacy/` solution** is created by LG1, not here. SK1 only checks that nothing under `src/` or `tests/` refers to `legacy/`, and nothing under `legacy/` to them. | Decided 2026-12-18. |
| 18 | **Changing an ADR while SK is open.** The project is young. Until SK closes, a change to an ADR is made in the ADR's own text, whether it is `accepted` or not, and no amendment is written. | Decided 2026-12-18. [../README.md](../README.md) and [../adr/README.md](../adr/README.md) say so. |

## 8. Order and tracking

SK1, then SK2, then SK3. SK2 needs the solution of SK1. SK3 needs the schema applicator of SK2. SK4 needs only SK1 and can be built at any point after it; it is placed last.

A spec is written when the item before it is close to landed, except that the SK1 spec is written first and the SK2 spec may be written while SK1 is built.

| Item | Spec | State |
|---|---|---|
| SK1 Solution, projects and the reference checks | [sk1-solution-and-reference-checks.md](../features/sk1-solution-and-reference-checks.md), `accepted` | Landed |
| SK2 Schema applicator and the test database | [sk2-schema-applicator-and-test-database.md](../features/sk2-schema-applicator-and-test-database.md), `accepted` | Landed |
| SK3 Hosts and the local run | [sk3-hosts-and-the-local-run.md](../features/sk3-hosts-and-the-local-run.md), `accepted` | Landed |
| SK4 The code checks of the architecture test | [sk4-code-checks-of-the-architecture-test.md](../features/sk4-code-checks-of-the-architecture-test.md), `accepted` | Landed |

States: not started, spec draft, spec accepted, landed.

SK closed on 2026-12-19. From that date a change to an `accepted` ADR is an amendment (section 7, row 18).

## 9. Documents each item will change

| Item | Document | Change |
|---|---|---|
| SK1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | Point 5, only if a project turns out not to be created here. |
| SK1 | Root `README.md`, `CLAUDE.md` | How to build and how to run the tests. The working rule that `master` is reached only through a pull request CI has passed (SK1 R12). |
| SK2 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | Points 11, 12, 17, 29 and 30, with the spec. Then whatever building the applicator and `Testing` shows to be wrong or missing in points 12, 19 to 21 and 25 to 31. |
| SK2 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | Point 46: `Testing.Tests`. |
| SK2 | Root `README.md` | The test server, `MYBANK_TEST_SQLSERVER`, and the tmpfs image. |
| SK3 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | With the spec: point 5, what a host uses `SchemaApplicator` for; point 23, the health checks of `bank-api`; point 46, `Hosts.Tests`. |
| SK3 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | With the spec: point 7, the local container's memory limit, the reset and the local passwords; point 10, the connection strings a host holds and those it refuses; point 21, the start-up check. Then whatever building the hosts and the AppHost shows to be wrong or missing in points 7, 10 and 21. |
| SK3 | [../overview.md](../overview.md) | Section 4.1, the row on telemetry; section 6, the row on local ports. |
| SK3 | Root `README.md` | How to start the bank locally, the local ports, how to reset the database. |
| SK4 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | With the spec: point 14, a namespace below `Domain`, the `Domain` namespaces of a project's own, and the list of what the base class library offers that domain code may not name; point 44, that the code checks read compiled assemblies. |
| SK4 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md) | With the spec: ADR 0003 point 7, time-outs, and a type that derives from `TimeProvider`; point 9, which projects are checked and what EF Core does with a clock read in a query; ADR 0004 point 39, `Half`, and the conversion of a `decimal` to an integer type. Then points 7 and 9, and point 39, whenever a list kept with the test moves away from what those points say (SK4 R10). |
| Each item | [../README.md](../README.md), this file | "Current work", and the table of section 8, when a spec is accepted and when it lands. |
| Each item | [../glossary.md](../glossary.md) | Any term a spec needs and the glossary lacks. |
| Closing | [../README.md](../README.md), [README.md](README.md), [../adr/README.md](../adr/README.md) | SK is closed; bootstrap is done; LG is next. |
