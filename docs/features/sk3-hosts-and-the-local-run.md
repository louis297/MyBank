---
title: "SK3: Hosts and the local run"
status: accepted
language: en
created: 2026-12-19
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/sk-solution-skeleton.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
---

# SK3: Hosts and the local run

The third item of the [SK roadmap](../roadmaps/sk-solution-skeleton.md). It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) and [ADR 0002](../adr/0002-database-and-schema-management.md). It names [ADR 0003](../adr/0003-clock-and-business-date.md) only to say what it leaves out.

## Summary

SK3 gives the bank two hosts that start, and one command that starts the whole bank on a developer's machine.

It adds:

- the start-up check, as one more operation of `SchemaApplicator`: a host does not start unless the schema journal names exactly the scripts its build carries;
- `ServiceDefaults`, with the health checks and the telemetry of a host;
- `BankApi` and `BankWorker`, the hosts `bank-api` and `bank-worker`, which compose no module yet;
- `AppHost`, which starts a SQL Server container, runs the schema applicator, and then starts the two hosts;
- the local ports, the local passwords, and a section in the root `README.md` on how to start the bank and how to reset its database;
- two test projects, `ServiceDefaults.Tests` and `Hosts.Tests`.

When SK3 has landed, the repository has these new projects:

```
src/
  ServiceDefaults/MyBank.ServiceDefaults.csproj
  BankApi/MyBank.BankApi.csproj
  BankWorker/MyBank.BankWorker.csproj
  AppHost/MyBank.AppHost.csproj
tests/
  ServiceDefaults.Tests/MyBank.ServiceDefaults.Tests.csproj
  Hosts.Tests/MyBank.Hosts.Tests.csproj
```

SK3 composes no module into a host, and adds no table and no route of the outward contract. It leaves these to later items:

- the bank's time zone as a configuration value, and the `TimeProvider` a host registers (ADR 0003 points 6 and 11): the first item that composes a module which needs them;
- the business date in a health check and in telemetry (ADR 0003 point 41): [CH9](ch9-the-fineract-adapter-reading.md) for the date of a backend, and CL1;
- container images of the hosts, and anything on the VPS: CO1;
- anything that starts or reaches Fineract: LG1.

## Rules

Words used below.

- A host's **configuration** is what .NET configuration gives it: environment variables, command-line arguments, and the `appsettings.json` of its project. Names are compared as .NET configuration compares them, without regard to letter case.
- The **module connection strings** are the three connection strings a host holds, one for each module login, under the names `Core`, `Channels` and `Payments`. As environment variables they are `ConnectionStrings__Core`, `ConnectionStrings__Channels` and `ConnectionStrings__Payments`, the names the schema applicator uses (SK2 R4).
- A **problem** is one line of text that says one thing that is wrong.
- The **local run** is the bank on a developer's machine, started by the AppHost.
- **The five connection strings** are the ones of SK2 R4: the administrator's, the owner's, and the three module connection strings.

### The start-up check

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | The start-up check is an operation of `SchemaApplicator`, public as provisioning, applying and reset are. It is given the connection strings of a host's configuration, each with its name, and a script set. It gives back one of three outcomes: **passed**; **configuration wrong**, with problems; **refused**, with problems. It works under the real names of the module logins. The command has no verb for it. This adds one public operation to SK2 R1 and changes nothing else in it. Since [MG5](mg5-load-and-the-migration-reconciliation.md) (R4) the check has a second form, for a command that composes the module `core` and no other: it is given that one connection string, and compares the journal in the same way. | ADR 0002 point 21, ADR 0001 point 5 | Tests |
| R2 | **Configuration.** Before it connects to anything, the check looks at the connection strings. Each of these is a problem: one of the three module connection strings is missing or empty; one cannot be read as a connection string; one names a user other than its module's login (`mybank_core`, `mybank_channels`, `mybank_payments`); one carries no password; the three do not name the same database; the database is `master`, `model`, `msdb` or `tempdb`; a connection string named `Owner` or `Admin` is present. A connection string of any other name is not looked at. When there is a problem the outcome is "configuration wrong", with every problem and not only the first, and nothing was connected to. | ADR 0002 points 9, 10 and 12 | Tests |
| R3 | **Reading.** The check then takes the three module logins in turn. As each, it opens a connection with that login's connection string and reads every row of `dbo.SchemaJournal`. When that fails (the server does not answer, the login is refused, the login cannot open the database, the table is not there, the login may not read it), it is a problem that names the login and gives SQL Server's error number and message. | ADR 0002 points 11 and 21 | Tests |
| R4 | **Comparison.** What each login read is compared with the script set. The journal must name exactly the scripts of the set: one row for each script, with the same number, file name and hash, and no other row. Names and hashes are compared exactly, in code, as in SK2 R12. Each of these is a problem that names the script: a script of the set with no row; a row with no script in the set; a row whose file name differs from the script of its number; a row whose hash differs. Every difference is reported, and reported once, however many logins saw it. A script set that is not in order (SK2 R3) is a problem of its own, found before R3: nothing is then connected to. When R3 or R4 gave a problem the outcome is "refused". Otherwise it is "passed". | ADR 0002 point 21 | Tests |
| R5 | The check changes nothing: the picture of the database (SK2, "Words used below") is the same before and after. It connects as no login but the three module logins. No problem holds a password or a connection string. | ADR 0002 points 9, 10 and 21 | Tests |

### `ServiceDefaults`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | `ServiceDefaults` is `src/ServiceDefaults/MyBank.ServiceDefaults.csproj`, a library. It references no project. It holds what both hosts do alike and what needs no module: the health checks (R7, R8) and the telemetry (R9). It uses the OpenTelemetry packages and `Microsoft.Data.SqlClient`. It adds no service discovery: the bank reaches a system it does not own by explicit configuration. | ADR 0001 points 5 and 43; [../README.md](../README.md), "Working with outside systems", rule 4 | Architecture test (SK1 R7) for the reference; review |
| R7 | **Health checks.** A host serves two health checks, `GET /alive` and `GET /health`. `/alive` runs no check: it answers `200` whenever the host is listening. `/health` runs every check of R8, and the checks a composed module adds, such as `core:business-date`, which says how the new core's business date stands ([CL1](cl1-business-date-and-clock.md) R24), `core:books`, which says what the last proof run of the new core's books found ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R14), `core:eod`, which says whether the new core is closing its business date, and at which step ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R25), `channels:feeds` ([CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R47) and, in a host that has a backend, `channels:backend`, which carries the business date and two times ([CH9](ch9-the-fineract-adapter-reading.md) R28), and `payments:waiting`, which says how much work waits too long ([CH7](ch7-credentials-and-what-the-bank-reports.md) R32). The checks are in this order: the three of R8, `core:business-date`, `core:books`, `core:eod`, `channels:feeds`, `channels:backend`, `payments:waiting` ([CH7](ch7-credentials-and-what-the-bank-reports.md) R35). A check is `healthy`, `degraded` or `unhealthy`. A check may carry a field of its own beside its status (CH9 R28). The whole is `unhealthy` when a check is, and otherwise `degraded` when a check is. `/health` answers `200` when the whole is `healthy` or `degraded`, and `503` when it is `unhealthy`: a degraded check, such as a stopped feed, does not stop the host from doing its other work. Both answer with the body under "Routes and wire shapes" and with `Cache-Control: no-store`. Neither asks for a credential. | SK roadmap, section 7 row 13; ADR 0001 point 23 | Tests |
| R8 | **The database checks.** There is one check for each module connection string, named `database:core`, `database:channels` and `database:payments`. A check opens a connection with its connection string and runs a statement that gives back one value. It is healthy when that succeeded within 5 seconds, and unhealthy otherwise. Why a check failed is written to the log, at level `Warning`. It is not part of the answer. | SK roadmap, section 7 row 13 | Tests; review for the limit |
| R9 | **Telemetry.** When the host's configuration holds `OTEL_EXPORTER_OTLP_ENDPOINT`, the host sends its telemetry there over OTLP, and it honours `OTEL_EXPORTER_OTLP_PROTOCOL` and `OTEL_EXPORTER_OTLP_HEADERS`. It sends logs: every entry the host logs. It sends metrics: those of the ASP.NET Core server and of the .NET runtime, and those of every meter whose name begins with `MyBank.` ([CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R46). It sends traces: one for each request the host serves, except a request to `/alive` or `/health`. A caller's `traceparent` header gives the trace its id and does not decide whether there is one: a request whose header says that the caller does not record the trace is sent as every other is. The service name is the host's name (R10). When the variable is missing or empty the host sends nothing and starts all the same. | [../overview.md](../overview.md), section 4.1; SK roadmap, section 7 row 16; ADR 0001 point 4 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | `BankApi` is `src/BankApi/MyBank.BankApi.csproj` and `BankWorker` is `src/BankWorker/MyBank.BankWorker.csproj`. Each is a web program. Each references `ServiceDefaults` and `SchemaApplicator`. A module is referenced by the change that first composes it (SK roadmap, section 7 row 5): `BankApi` also references `Channels`, which CH1 composes ([CH1](ch1-the-frame-of-the-outward-contract.md) R13), and `BankWorker` references `Channels`, whose store and intake CH2 composes ([CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R48). Both reference `Backends.Fineract` and `Backends.NewCore`, of which each composes the one that its configuration names, or none ([CH9](ch9-the-fineract-adapter-reading.md) R1 and R4; [MG1](mg1-the-new-core-as-the-second-backend.md) R4 and R6), and both reference `Payments`: `BankWorker` composes its store and completion, and `BankApi` its store and the taking of a payment instruction ([CH4](ch4-payment-instructions.md) R47). Each registers the system's `TimeProvider` when it composes `Channels`. Neither references any other project. Neither declares a package. The name of the first host is `bank-api` and of the second `bank-worker`. A host's name is written once, in its own project. | ADR 0001 points 4, 5 and 24 | Architecture test (SK1 R7) for the references the table allows, and (SK1 R8) for Aspire packages; review for "no other project" and "no package", which the table allows a host; tests for the name |
| R11 | **Plain configuration.** A host starts from its configuration alone. It needs no AppHost, uses no Aspire package, and reads no file outside its own build output. It listens where its configuration says (`ASPNETCORE_URLS`), over plain HTTP, and its code names no port. Both hosts need the bank's time zone, `Bank:TimeZone`, which has no default, and take the EOD start time, `Core:Eod:StartTime` ([CL1](cl1-business-date-and-clock.md) R28). Nothing in a host or in `ServiceDefaults` asks for the name of the environment (`Development`, `Production`): a host does the same work under every name. No `appsettings.json` in git holds a connection string or a password. | ADR 0001 points 42 and 43 | Tests (they start a host with no AppHost); review |
| R12 | **The order of a start.** A host reads its configuration, then makes the start-up check on its connection strings and the carried set (SK2 R2). Only when the check has passed does it begin to listen, and only then does it start anything a module provides. Until then it listens on no port, so it answers no health check. The check is made once, at the start. When it has passed, the host logs that the schema journal matches, with the number of scripts. | ADR 0002 point 21, ADR 0001 point 24 | Tests |
| R13 | **A host that does not start.** When the outcome is not "passed", the host logs each problem as one entry of level `Critical`, and one more that says the host did not start. Then the process exits: with `2` when the configuration is wrong, in which case it connected to nothing, and with `1` when it was refused. Any other failure to start, a port already in use for one, is logged and ends the process with `1`. A host does not wait for a database and does not try again: whatever started it starts it again. A host that is asked to stop (`SIGTERM`, or Ctrl+C) stops and exits with `0`. These are the codes of SK2 R6. No log entry holds a password or a connection string. | ADR 0002 point 21; SK roadmap, section 7 row 12 | Tests |
| R14 | **Routes.** A host serves its two health checks, at every address it listens at. `bank-api` also answers every contract path, as [CH1](ch1-the-frame-of-the-outward-contract.md) R14 says, and at its operator listener every operator path, as [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R55 says: at the operator listener a contract path answers `404` with no body, and at every other address an operator path does. Every other path answers `404` with no body. For `bank-worker` this stays so: it answers no contract path and no operator path, and has no operator listener. | ADR 0001 point 23; CH1 R14 | Tests |

### The AppHost and the local run

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | `AppHost` is `src/AppHost/MyBank.AppHost.csproj`. It is a program on `Microsoft.NET.Sdk` that uses the packages `Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet` and `Aspire.Hosting.SqlServer`, all of one Aspire release. It runs `BankApi`, `BankWorker` and `SchemaApplicator`, which it names by the paths of their project files; it holds no project reference to them. The AppHost is started with `dotnet run --project src/AppHost`, which needs the .NET SDK and Docker. `dotnet run` hands the AppHost to the Aspire CLI, which brings the dashboard and the orchestrator. It uses an `aspire` on the `PATH` of the same release when there is one, and otherwise the build fetches that release through `dnx`. The CLI reads the AppHost's file `aspire.config.json`, which is in git. It serves the local run only: it is never published or deployed, and it describes no deployment. | ADR 0001 points 5, 42 and 43 | Architecture test (SK1 R7 and R8); the build |
| R16 | **What the AppHost starts**, in this order, under these names. (1) `sqlserver`: a SQL Server container from the image that `database/sqlserver-image` names (SK2 R24), with the administrator `sa`, `MSSQL_MEMORY_LIMIT_MB` set to `4096`, and the data volume `mybank-sqlserver-data`. The container is removed when the AppHost stops; the volume stays. (2) `schema-provision`: the schema applicator's command with the verb `provision` and the five connection strings, once the server answers. (3) `schema-apply`: the command with the verb `apply` and the owner's connection string alone, once `schema-provision` has exited with `0`. (4) `bank-api` and `bank-worker`: each with the three module connection strings, and with neither the owner's nor the administrator's, once `schema-apply` has exited with `0`. The AppHost watches each host through `/health`. When a step exits with another code, nothing after it is started. All five connection strings name the database `MyBank`. | ADR 0002 points 4, 7, 10 and 12; ADR 0001 point 4 | By hand; the closing demo |
| R17 | **Reset.** Started with the argument `--reset` (`dotnet run --project src/AppHost -- --reset`), the AppHost runs one step in place of `schema-provision` and `schema-apply`. It is `schema-reset`: the command with the verb `reset` and the five connection strings. The hosts start once it has exited with `0`. Without the argument the AppHost never resets. Since [MG7](mg7-the-mock-run-by-one-command.md) (R10) a mock run resets the same database while the AppHost runs, by the same verb: it stops both hosts by the Aspire CLI, runs the schema applicator, and starts them again. A reset keeps the volume, the logins and the passwords. To throw those away as well, the AppHost is stopped and the volume removed; the next start provisions an empty server. | ADR 0002 point 37; SK2 R21 | By hand |
| R18 | **Local passwords.** The local run has five passwords: the administrator's and those of the four logins. None is in git. The AppHost makes each at random the first time it needs it, keeps it in the secrets store that Aspire keeps for the AppHost on the developer's machine (`~/.aspire/secrets/<id>/Development.json`), outside the repository, and uses the same one on every later start. A password has at least 22 characters: upper-case letters, lower-case letters and digits, at least one of each and nothing else. SQL Server's policy accepts it, and a connection string holds it without quoting. The AppHost builds the five connection strings from them. The project file holds the id of the store (`UserSecretsId`), which is not a secret. The AppHost runs under the environment name `Development`, which is the store the Aspire CLI reads (`aspire secret get`). No launch settings file, `appsettings.json` or document holds a password. | ADR 0002 point 9; SK roadmap, section 7 row 14 | By hand; review |
| R19 | **Local ports.** What this repository starts on a developer's machine, other than the test server (SK2 R28), listens in the range `14400` to `14499`, on the loopback interface only, over plain HTTP where it speaks HTTP. So a developer's machine needs no trusted certificate. The ports in use are in the table below. A port is written once, in the `AppHost` project, and repeated in the root `README.md`. Fineract's port is the exception: it is written once, in the legacy tooling's `Tooling` project, and not in the `AppHost` project, which never starts Fineract (LG1 R9, R11). The rest of the range is free: a later item that adds something to a developer's machine takes its port from it. A port that Aspire picks for its own use, and that nobody connects to by hand, is not fixed. | SK roadmap, section 7 row 15; [../overview.md](../overview.md), section 6 | By hand |
| R20 | The root `README.md` says: how to start the bank locally, and what that needs; the table of R19; where the dashboard is and how to sign in to it; how to reset the database (R17), and how to remove the volume; where the local passwords are kept, how to read one, and that a lost store is put right by removing the volume; and which variables a host needs when it is started without the AppHost. | SK roadmap, section 5 | Review |

The ports of R19:

| Port | Who listens |
|---|---|
| `14400` | The Aspire dashboard |
| `14401` | The dashboard's OTLP endpoint, where the hosts of the local run send their telemetry |
| `14402` | The AppHost's resource service, which the dashboard reads |
| `14410` | `bank-api` |
| `14411` | `bank-worker` |
| `14412` | the operator listener of `bank-api` ([CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R64) |
| `14433` | The SQL Server of the local run |
| `14480` | Fineract's API, started by the legacy tooling (LG1 R9) |

The start-up check is code in `SchemaApplicator`, because that project knows the journal and carries the scripts. A host calls it, logs what it gave back, and turns the outcome into an exit code. That is all a host does with `SchemaApplicator`.

What these rules do not see:

- **A schema script applied while a host runs.** The start-up check is made once. A deploy stops both hosts before it runs the applicator (ADR 0002 point 21), and the AppHost starts the hosts only after the schema steps.
- **The rights of a login.** A health check shows that a module login can connect and run a statement. That the login has the rights of SK2 R20 and no others is shown by the tests of SK2.
- **Two servers.** R2 compares the names of the databases, not of the servers. Three connection strings that name `MyBank` on three servers pass R2. Each of the three journals is then read and compared (R3, R4).
- **The environment's name, a port in code, a secret in a file.** R11 and R18 are kept by review for these.
- **A telemetry endpoint that does not answer.** The OpenTelemetry packages drop what they cannot send, and the host goes on. No test shows it.
- **The AppHost itself.** It has no automated test, and CI builds it but does not start it. A change that breaks the local run shows when someone starts the bank.
- **Who can reach a health check.** The health checks ask for no credential. What stands in front of a host on the VPS, and which paths it lets through, is for CO1.

## Routes and wire shapes

The health checks are not part of the outward contract. They have no version and no contract test, and they are described here and not in `docs/contracts/`.

Both answer with a JSON body of this shape, as `application/json`:

```json
{
  "status": "unhealthy",
  "checks": [
    { "name": "database:core", "status": "healthy" },
    { "name": "database:channels", "status": "healthy" },
    { "name": "database:payments", "status": "unhealthy" },
    { "name": "core:business-date", "status": "healthy", "state": "none" },
    { "name": "core:books", "status": "healthy", "books": "notProved" },
    { "name": "core:eod", "status": "healthy", "run": "none" }
  ]
}
```

| Field | Holds |
|---|---|
| `status` | `healthy`, `degraded` or `unhealthy`. At the top it is `unhealthy` when any check is, and otherwise `degraded` when any check is. |
| `checks` | One entry for each check that was run: the three of R8, in their order, and then each check of a composed module. |
| `checks[].name` | The name of the check. |
| `checks[].status` | `healthy`, `degraded` or `unhealthy`. |
| Any other field of a check | The check's own, as text, after `status`: what the spec of that check says. A check that has none has `name` and `status` alone. |

| Route | Status | Body |
|---|---|---|
| `GET /alive` | `200` | `status` is `healthy`, and `checks` is empty. |
| `GET /health` | `200` when no check is `unhealthy`, `503` when one is | `status`, the three checks of R8, and then the checks of the composed modules: `channels:feeds` for a host that composes `Channels` (CH2 R47), and then `channels:backend` for one that has a backend (CH9 R28), with the business date, when the backend last answered, and since when it has not ([CH7](ch7-credentials-and-what-the-bank-reports.md) R26), and last `payments:waiting`, for a host that composes the store of `Payments` ([CH7](ch7-credentials-and-what-the-bank-reports.md) R32). |

A later spec may add a check, and may add a field to the body or to a check (ADR 0003 point 41). It does not rename or remove what is here.

## Test list

Tests are in three projects.

- `SchemaApplicator.Tests` holds the tests of the start-up check. They get their databases from `Testing` (SK2 R26), where the real logins exist.
- `ServiceDefaults.Tests` holds the tests of the health checks and of telemetry. A test builds a small web program of its own, with `ServiceDefaults` and a name the test gives it, and calls it in process.
- `Hosts.Tests` starts each host as a process of its own: the host's built assembly, with an environment that the test writes and nothing else of the developer's environment that a host reads. The test reads the exit code and everything the process wrote, and calls the host over HTTP, at a port on the loopback interface that the test picked. No AppHost and no Aspire take part. Every test of `Hosts.Tests` runs once for `bank-api` and once for `bank-worker`.

A test that needs a journal that differs from the script set makes the difference itself. In `SchemaApplicator.Tests` it hands the check a script set that differs from what was applied. In `Hosts.Tests` the host always has the carried set, so the test changes a fresh test database as the owner login: it applies one script more, or changes a row of the journal.

### R1, R4, R5 The start-up check: outcomes

Each test uses a fresh test database, which has the carried set applied.

- With the three module connection strings and the carried set, the outcome is "passed", with no problem. The picture of the database is the same before and after.
- **A script with no row.** The set is the carried set and one script more. The outcome is "refused", and the problem names the added script.
- **A row with no script.** The test applies one script more to the database, and hands the check the carried set. Refused; the problem names the script of the row.
- **A file name that differs.** The set holds script 1 under another name. Refused; the problem names both names.
- **A hash that differs.** The set holds script 1 with one character changed. Refused; the problem names the script.
- **Two differences** are both reported.
- A difference is reported once, not three times.
- A script set that is not in order is refused, and the problem says which number is missing.

### R2 The start-up check: configuration

In each test the connection strings name a server that does not exist, and the outcome comes back all the same: nothing was connected to.

- Without `Core`, the outcome is "configuration wrong", and the problem names `ConnectionStrings__Core`. The same for `Channels` and for `Payments`. An empty value counts as missing.
- A value that cannot be read as a connection string is a problem that names its variable and does not repeat the value.
- `Core` with the user `mybank_channels` is a problem. So is `Core` with the user `mybank_owner`.
- A connection string with no password is a problem.
- Three connection strings that name two databases are a problem. So is the database `master`.
- A connection string named `Owner` is a problem that names it. So is one named `Admin`, and one named `owner`.
- A connection string named `Reporting` is not a problem.
- Three things wrong at once give three problems.

### R3 The start-up check: reading

- **A database with nothing applied.** On a fresh test database asked for empty, the outcome is "refused", with one problem for each module login, each with SQL Server's error number.
- **A login that is refused.** With a wrong password in the connection string of `Payments`, the outcome is "refused". The problem names `mybank_payments` and the error number. The other two logins give no problem.
- **A login that may not read the journal.** The test takes `mybank_core` out of `schema_journal_reader` in its fresh test database. Refused; the problem names `mybank_core`.
- **A server that does not answer.** The three connection strings name a port on the loopback interface where nothing listens. Refused, with a problem for each login.
- No problem in any test above holds a password or a connection string, the wrong password included.

### R7, R8 Health checks

The small web program is given the module connection strings of a test database.

- `GET /health` answers `200`. The body has `status` `healthy` and three checks, named and ordered as in R8, each `healthy`. The content type is `application/json`, and `Cache-Control` is `no-store`.
- `GET /alive` answers `200`, with `status` `healthy` and no check.
- With a wrong password in the connection string of `Payments`: `/health` answers `503`; `status` is `unhealthy`; `database:payments` is `unhealthy` and the other two are `healthy`. The body holds nothing else: no error text, no login name and no password. A log entry of level `Warning` names the check and SQL Server's error number.
- With three connection strings that name a port where nothing listens: `/health` answers `503` with three `unhealthy` checks, and `/alive` still answers `200`.

### R9 Telemetry

The test listens on a port of the loopback interface as an OTLP endpoint over HTTP, and keeps what it is sent.

- The small web program, given that endpoint and the name `test-host`, is started, answers one request to `/nothing` with `404`, and is stopped. The test was sent logs, metrics and traces. Each names the service `test-host`. One span is for the request to `/nothing`.
- After a request to `/alive` and one to `/health`, and a stop, the test was sent no span for either.
- A request with a `traceparent` that ends in `01`, and one with a `traceparent` that ends in `00`, each gets one span, with the trace id of the header.
- Given no endpoint, the program starts and answers. The tests of R7 and R8 run this way.

### R10 to R14 The hosts

Unless a test says otherwise, the host is given the three module connection strings of a fresh test database, and no endpoint for telemetry.

- **A host that starts.** The host listens. `/health` answers `200` with the three checks, and `/alive` answers `200`. What the process wrote says that the schema journal matches, with the number of scripts of the carried set.
- **Routes.** `GET /` answers `404` with no body, for both hosts. `GET /v1/accounts` answers `404` with no body for `bank-worker`, and `401` with an error body for `bank-api` (CH1 R14).
- **A stop.** Sent `SIGTERM`, the process exits with `0`.
- **The name.** Given the test's OTLP endpoint, started and then stopped, the host has sent log records under the service name `bank-api`, or `bank-worker`.
- **A journal that is ahead.** The test applies one script more to the database. The process exits with `1`. What it wrote names the script and says that the host did not start. No request to `/alive` was ever answered.
- **A changed script.** The test changes the hash in the journal's row for script 1. The process exits with `1`, and what it wrote names the script.
- **A database with nothing applied.** On a fresh test database asked for empty, the process exits with `1`.
- **A server that does not answer.** The process exits with `1`.
- **Configuration.** Without `ConnectionStrings__Payments` the process exits with `2`, and what it wrote names the variable. With `ConnectionStrings__Owner` set as well as the three, it exits with `2` and names that variable. In both tests the connection strings name a server that does not exist.
- **A port in use.** Given a port that the test itself is listening on, the process exits with `1`.
- **A database that goes away.** The host starts, and the test then drops the database. `/health` answers `503` with three `unhealthy` checks, and `/alive` answers `200`.
- In every test above, what the process wrote holds no password and no connection string.

### R6, R15 to R20

No automated test. R6's and R15's references are kept by SK1 R7: `ServiceDefaults` and `AppHost` may reference no project. That only `AppHost` and `ServiceDefaults` use an Aspire package is kept by SK1 R8. R6's other packages, that R15's packages are all of one Aspire release, and R20 are for review.

R16 to R19 are shown by hand, once, on a developer's machine with no volume `mybank-sqlserver-data` and an empty secrets store, and again by the closing demo of the roadmap:

1. `dotnet run --project src/AppHost` starts the bank. The dashboard answers at `14400`. It shows `sqlserver` running, `schema-provision` and `schema-apply` finished, and `bank-api` and `bank-worker` healthy. It shows log entries and metrics from both hosts.
2. `bank-api` answers `/health` at `14410` and `bank-worker` at `14411`. SQL Server takes a connection at `14433`.
3. Stopped and started again, the two schema steps say that nothing was changed, and both hosts start. The passwords are the same.
4. Started with `--reset`, `schema-reset` drops the database and builds it again, and both hosts start.
5. With the text of `0001` changed in the working tree, `schema-apply` exits with `1`, and neither host is started. With the change undone, the next start is as in step 3.
6. With the volume removed, the next start is as in step 1.
7. After all of this, `git status` shows no new file, and no file of the repository holds one of the five passwords.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one.

1. **Wiring: the projects.** `ServiceDefaults` with nothing in it. `BankApi` and `BankWorker`, each with an entry point that exits with `2` and with no reference yet. `ServiceDefaults.Tests` and `Hosts.Tests` with no test. The packages, and the solution.
2. **The start-up check: configuration** (R1, R2, and R5 for what a problem holds). Red, then green.
3. **The start-up check: the journal** (R3, R4, and the rest of R5). Red, then green.
4. **Health checks** (R7, R8). Red, then green.
5. **Telemetry** (R9). Red, then green.
6. **A host starts, or does not** (R10 to R14). The hosts get their two references here. The tests run for both hosts, and one green commit makes both pass. Red, then green.
7. **Wiring: the AppHost** (R15 to R19). The project, the packages, the solution, and the seven steps shown by hand.
8. **Wiring: how to work** (R20). The root `README.md`, and its status line.

Packages used: `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Runtime` and `Microsoft.Data.SqlClient` in `ServiceDefaults`; `Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet` and `Aspire.Hosting.SqlServer` in `AppHost`; and the four test packages of SK1 in both test projects. A test project adds what it needs to read what an OTLP endpoint is sent. Each is at its latest stable release when it is first committed.

When SK3 lands, the tracking table of the SK roadmap and "Current work" in [../README.md](../README.md) are updated in the same change.
