---
title: "SK1: Solution, projects and the reference checks"
status: accepted
language: en
created: 2026-12-18
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/sk-solution-skeleton.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# SK1: Solution, projects and the reference checks

The first item of the [SK roadmap](../roadmaps/sk-solution-skeleton.md). It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) and on no other ADR.

## Summary

SK1 turns the repository into a solution that builds, and puts the first guard on the module boundaries.

It adds:

- one solution, and the build files that every project shares;
- the seven module projects of ADR 0001 point 5, empty: `Primitives`, `Core.Ledger`, `Core.Accounts`, `Backends.Port`, `Backends.Fineract`, `Payments`, `Channels`. Each is a project file and nothing else: no source file, no reference, no package;
- `Architecture.Tests`, with the part of the architecture test that reads project files (ADR 0001 point 44, first part);
- CI, and the rule that `master` takes no change CI has not passed;
- a section in the root `README.md` on how to build and test.

When SK1 has landed, the repository looks like this:

```
MyBank.slnx
global.json
Directory.Build.props
Directory.Packages.props
.github/workflows/ci.yml
src/
  Primitives/MyBank.Primitives.csproj
  Core.Ledger/MyBank.Core.Ledger.csproj
  Core.Accounts/MyBank.Core.Accounts.csproj
  Backends.Port/MyBank.Backends.Port.csproj
  Backends.Fineract/MyBank.Backends.Fineract.csproj
  Payments/MyBank.Payments.csproj
  Channels/MyBank.Channels.csproj
tests/
  Architecture.Tests/MyBank.Architecture.Tests.csproj
```

`dotnet test`, run at the root, builds everything and runs every test.

The other five projects that ADR 0001 point 5 marks "Skeleton" are created by SK2 and SK3. The checks that read code are SK4.

## Rules

Two words are used below.

- A **project file** is a `.csproj` file. Folders named `bin` and `obj` are never searched.
- A **shared build file** is a `Directory.Build.props`, `Directory.Build.targets` or `Directory.Packages.props`, at the root or in any folder under `src/`, `tests/` or `legacy/`.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | There is one solution, `MyBank.slnx`, at the root. It lists every project file under `src/` and `tests/`, and nothing else. In particular it lists nothing under `legacy/`. | ADR 0001 points 3 and 47 | Architecture test |
| R2 | A project under `src/` is `src/<short name>/MyBank.<short name>.csproj`, and its short name is a row of the table in ADR 0001 point 5, which has nineteen rows since [MG4](mg4-the-extract.md) (R2). A project under `tests/` is `tests/<name>/MyBank.<name>.csproj`. A folder holds at most one project file, and a project file sits nowhere else under `src/` or `tests/`. No project file of another language (`.fsproj`, `.vbproj`) exists under either. | ADR 0001 points 2, 3, 44 and 46 | Architecture test |
| R3 | `global.json` pins the .NET SDK: the version in use when SK1 is built, with `rollForward` set to `latestFeature`. A later SDK of .NET 10 is accepted; an SDK of a later major release is not. | ADR 0001 point 2 | The build |
| R4 | `Directory.Build.props` at the root sets, for every project: the target framework `net10.0`, nullable reference types on, implicit usings on, and warnings treated as errors. No project file sets a target framework of its own. | ADR 0001 point 2 | The build; the architecture test for the last sentence |
| R5 | Package versions are kept in `Directory.Packages.props` at the root (central package management). A project file names a package without a version. | SK roadmap, section 7 row 6 | The build |
| R6 | A reference is declared in a project file and nowhere else. A shared build file holds no `ProjectReference`, `PackageReference` or `GlobalPackageReference`. A project file under `src/` holds no `Import` and no `Reference` item. A condition does not hide an item: the checks count every item in a file, whatever condition it or its group carries. | Needed by R7 and R8: the test reads the files as XML and does not evaluate them | Architecture test |
| R7 | Every `ProjectReference` in a project under `src/` points to a project that the table of ADR 0001 point 5 allows for it. "Any project above the hosts" means the twelve rows above `BankApi`, with `Core.Products` among them since [PE1](pe1-products.md) (R1), `Core.Eod` since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) (R1) and `Core.Interest` since [PE2](pe2-accrual-and-interest-payment.md) (R1). `Backends.NewCore`, which was in the table from the start, is there as a project since [MG1](mg1-the-new-core-as-the-second-backend.md) (R1), and so is `Migration` since [MG4](mg4-the-extract.md) (R1), which references six of them, `SchemaApplicator` and `Migration.Extract` since [MG5](mg5-load-and-the-migration-reconciliation.md) (R1). `Migration.Extract`, the nineteenth row, is not above the hosts: only `Migration` may reference it, and it may reference `Primitives` alone (MG4 R2). Anything else fails: a project the table does not allow, a test project, `Testing`, a path outside `src/`, a file that does not exist. | ADR 0001 points 5 to 10, 17 and 46 | Architecture test |
| R8 | `Primitives` declares no package. A package whose id begins with `Aspire.`, and an SDK whose name begins with `Aspire.`, appear only in `AppHost` and `ServiceDefaults`. | ADR 0001 points 11 and 43 | Architecture test |
| R9 | No project file or shared build file outside `legacy/` names a path that leads into `legacy/`. No project file or shared build file under `legacy/` names a path that leads into `src/` or `tests/`. A path is looked for in every attribute value, and in the text of every element that has no child element. The value is split at `;`, and each piece is read as a path from the file's own folder, with `/` and `\` both taken as separators. | ADR 0001 points 44 and 48 | Architecture test |
| R10 | A broken rule is reported as a failure that names the file by its path from the root, what was found in it, and the ADR point it breaks. A check reports every failure it finds, not only the first. The architecture test runs every check on the real repository and expects no failure. It finds the root by walking up from its own assembly to the folder that holds `MyBank.slnx`. | ADR 0001 point 44 | Architecture test |
| R11 | CI is one GitHub Actions workflow, `.github/workflows/ci.yml`, on Linux runners. It runs on every pull request, again at each push to its branch, and on every push to `master`, with no filter on paths. A branch with no pull request is not run. The tests are split into groups that run at the same time, one job for each, on a runner of its own. A group's job checks out the commit, installs the SDK that `global.json` names, and runs `tests/run-group.sh` with the group's name, which builds the bank's solution and runs the group's test projects. The group `rest` runs every test project that no other group names, so that a new one is never left out, and then `dotnet test` in `legacy/`, which builds and tests the legacy tooling's own solution (LG1 R5). A group fails when the build warns or a test fails, and does not stop the others. The job `build-and-test` runs after the groups, whatever became of them, and passes only when every group has passed. | SK roadmap, section 7 row 7 | The workflow's own runs |
| R12 | `master` takes no change that CI has not passed. A change is committed on a branch and reaches `master` through a pull request, and the pull request is merged only after `build-and-test` has passed on its last commit. Nothing merges a pull request whose run failed or has not finished. The repository keeps this with a ruleset on `master`: `build-and-test` is a required check, a pull request is required, a force push and a deletion are refused, and no one may bypass it. | SK roadmap, section 7 row 7 | The repository's ruleset, set by the user |

The allow-list of R7 and the lists of R8 are written out in `Architecture.Tests` as data, one entry for each row of ADR 0001 point 5, all nineteen rows. A project that does not exist yet is in the data all the same, so that the change which creates it needs no change to the test. A change to the table is made in ADR 0001 and in that data in the same change (ADR 0001 point 6).

The checks are code in `Architecture.Tests`. No project under `src/` holds them.

What these checks do not see:

- A path built from an MSBuild property (`$(…)`) is not followed by R7 or R9. Only review catches it.
- A file that a project compiles by a pattern reaching outside its own folder is caught by R9 only when the path leads into or out of `legacy/`. Between two projects under `src/`, R6 and R7 look at references, not at shared source files.
- R8 knows an Aspire package by its id. A package that brings Aspire in under another name passes.
- R12 is a setting outside git. No test in the repository can show that it is on.

## Test list

**Cases.** A check is proved against a case made to break it (SK roadmap, principle 4). A case is a small repository tree that the test writes into a temporary folder: a solution file and project files of a few lines each. No case is kept in the repository as a project file, where the build and R1 would meet it.

Every case starts from **the full tree**: all nineteen projects of ADR 0001 point 5, each declaring every reference the table allows it, `Architecture.Tests` and `Testing` under `tests/`, the three shared build files at the root, and a solution that lists them all. In the full tree `ServiceDefaults` and `AppHost` declare a package whose id begins with `Aspire.`, and `AppHost` uses an SDK whose name does. A case changes one thing in the full tree. Its test expects exactly the failures listed for it, and no other.

### R1 The solution

- The full tree has no failure.
- A project file under `src/` that the solution does not list is a failure that names it.
- The same for a project file under `tests/`.
- A solution that lists a project under `legacy/` is a failure that names it.
- A project file inside a `bin` or `obj` folder is not looked at.

### R2 Where a project sits and what it is called

- `src/Reporting/MyBank.Reporting.csproj`, a short name that is not in the table, is a failure that names the project.
- `src/Channels/Channels.csproj`, a file name that does not match its folder, is a failure.
- A second project file in the folder of `Channels` is a failure.
- `src/Channels/Parts/MyBank.Channels.Parts.csproj`, a project file below a project's folder, is a failure.
- `tests/Ledger.Tests/Ledger.csproj` is a failure.
- `src/Payments/MyBank.Payments.fsproj` is a failure.

### R4 The target framework

- A project file under `src/` that sets `TargetFramework` is a failure. So is one that sets `TargetFrameworks`.
- The same for a project file under `tests/`.

### R6 Where a reference is declared

- A `Directory.Build.props` under `src/` that holds a `ProjectReference` is a failure. So is one that holds a `PackageReference`.
- A `Directory.Packages.props` that holds a `GlobalPackageReference` is a failure.
- A project file under `src/` that holds an `Import` is a failure. So is one that holds a `Reference` item.

### R7 Allowed references

- The full tree has no failure. This is the test that every reference of the table is allowed.
- Each of these, added to the full tree, is a failure that names both projects and ADR 0001 point 5:
  - `Core.Ledger` → `Channels` (ADR 0001 point 7);
  - `Core.Ledger` → `Core.Accounts` (point 17);
  - `Core.Accounts` → `Backends.Port` (point 7);
  - `Channels` → `Core.Ledger` (point 8);
  - `Payments` → `Channels` (point 38);
  - `Payments` → `Backends.Fineract` (point 9);
  - `Backends.Fineract` → `Core.Ledger`;
  - `Backends.Port` → `Platform`;
  - `Primitives` → `Platform`;
  - `Channels` → `BankApi` (point 10);
  - `BankApi` → `BankWorker` (point 10);
  - `SchemaApplicator` → `Primitives`;
  - `ServiceDefaults` → `Primitives`;
  - `AppHost` → `BankApi`, `AppHost` → `BankWorker` and `AppHost` → `SchemaApplicator` (point 5: the AppHost runs them by path).
- `Channels` → `tests/Testing` is a failure. So is `Channels` → `tests/Architecture.Tests`.
- A reference to a project file that does not exist is a failure.
- A reference written with `\` and the same reference written with `/` are read alike.
- Two references in one `Include`, separated by `;`, are both read.
- A forbidden reference under a condition that is false is still a failure (R6).

### R8 Packages

- A `PackageReference` in `Primitives` is a failure, whatever the package.
- `Aspire.Microsoft.Data.SqlClient` in `Channels` is a failure, and so is the same package in `BankApi` or in `BankWorker`. The same package in `ServiceDefaults` or in `AppHost` is not.
- A package whose id does not begin with `Aspire.` in `Channels` is not a failure.
- `Payments` with an SDK whose name begins with `Aspire.` is a failure.

### R9 `legacy/`

- A project under `src/` that compiles a file from `legacy/` (`<Compile Include="..\..\legacy\Shared\Seed.cs" />`) is a failure.
- A project under `tests/` with a `ProjectReference` into `legacy/` is a failure.
- A `Directory.Build.props` at the root with a path into `legacy/` is a failure.
- A project under `legacy/` with a `ProjectReference` to `src/Primitives` is a failure. So is one with a reference to `tests/Testing`.
- A project under `legacy/` that references another project under `legacy/`, both in a `legacy/src/` folder of their own, is not a failure.
- A tree with no `legacy/` folder has no failure.

### R10 Failures and the real repository

- A case with two broken rules reports both failures.
- Each test above checks the failure's three parts: the file, what was found, the ADR point.
- The real repository has no failure.

### R3, R5, R11, R12

No automated test. R3 and R5 are kept by the build itself. R11 is shown by the workflow's first run and by the closing demo of the roadmap. R12 is shown once, by a pull request whose run fails and cannot be merged.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one.

1. **Wiring: the solution.** `MyBank.slnx`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, the build output added to `.gitignore`, the seven empty module projects, and `Architecture.Tests` with NUnit and no test.
2. **The shape of the repository** (R1, R2, R4, R10). The full tree, the cases of R1, R2 and R4, and the test of the real repository. Red, then green.
3. **References** (R6, R7). Red, then green.
4. **Packages** (R8). Red, then green.
5. **`legacy/`** (R9). Red, then green.
6. **Wiring: CI** (R11). The workflow, on a pull request, with a run that passes.
7. **Wiring: how to work.** The root `README.md` says how to build and test, and its status line no longer says there is no code. `CLAUDE.md` gets the working rule of R12: work on a branch, and `master` only through a pull request that CI has passed.
8. **Outside git: the ruleset** (R12). The user switches it on after the workflow has passed once on `master`.

Packages used: `NUnit`, `NUnit3TestAdapter`, `NUnit.Analyzers` and `Microsoft.NET.Test.Sdk`, each at its latest stable release when step 1 is committed.

When SK1 lands, the tracking table of the SK roadmap and "Current work" in [../README.md](../README.md) are updated in the same change.
