---
title: "MG7: The mock run by one command"
status: accepted
language: en
created: 2027-01-01
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/operator-routes.md
  - docs/roadmaps/mg-migration.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/pe1-products.md
  - docs/features/lg5-control-reports.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/guides/migration-tool.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/guides/build-and-test.md
  - docs/guides/pe-closing-demo.md
---

# MG7: The mock run by one command

The eighth item of the [MG roadmap](../roadmaps/mg-migration.md), and the one that makes a migration a command. It stands on [MG5](mg5-load-and-the-migration-reconciliation.md) R2, R3, R13, R14, R19, R20, R25 and R34 for the two verbs of the bank's side and what each exit status says; on [MG9](mg9-transform-and-package.md) R1, R3, R4 and R14 for the verb `package` and the products that a package names; on [MG4](mg4-the-extract.md) R5, R8 and R26 to R28 for the verb `extract` and the folder of an extract; on [MG2](mg2-data-profiling-and-the-mapping-spec.md) R32 and R38 for the reference data of a core that is loaded and for what stops a transform; on [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R36 and [LG5](lg5-control-reports.md) R4 and R18 for the control report; on [SK2](sk2-schema-applicator-and-test-database.md) R21 and [SK3](sk3-hosts-and-the-local-run.md) R15 to R19 for the reset and for the local run; on [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) points 14, 16 and 45; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 10 and 37; and on [ADR 0001](../adr/0001-modules-and-hosts.md) points 47 and 48.

This spec was written on 2027-01-01, when MG5 had landed, was accepted on that day, and has landed.

## Summary

Until now a migration is six commands, which a hand runs in the right order, with the right files and settings, and between them a reset and some twenty requests of an operator. MG7 makes them one command. A **mock run** takes the legacy bank as Fineract holds it and the local bank as it runs, and leaves a loaded core, a folder with the files of every part, and an exit status that says whether the migration reconciliation passed. It can be run again and again.

It adds:

- the script `mock-run.sh`, at the root of the repository. It runs eight parts in order: the control report, the extract, the data profile, the package, the reset of the local bank's database, the reference data, the load and the migration reconciliation;
- the folder of a mock run, which holds what each part wrote, and a log;
- the word `from=<part>`, by which a run begins at a later part, with the files of a folder as they lie. Steps 7 and 8 of the closing demo need it;
- tests of the script that need neither a Fineract nor a database: they put stand-in tools in the place of the commands that the script calls, and hold what it asks for, in which order, and what it does with each exit status;
- one legacy-bank check, which makes two mock runs of the bank that Fineract holds, and holds the second to the first;
- the guide of the closing demo of MG, but for its step 10, which is MG8's.

It adds no project, no verb of the migration tool or of the legacy tooling, no route, no schema script, no setting of a host and no health check, and nothing under `docs/contracts/`. It changes no code under `src/` or `legacy/`. When MG7 has landed, the repository has one new file at its root:

```
mock-run.sh
```

It makes the choices the roadmap and the specs before it left to it.

| Left by | Choice | Rule |
|---|---|---|
| Row 26; ADR 0001 points 47 and 48 | **One command is a script**, in `bash`, at the root. It belongs to neither solution and shares no code with either. It calls the legacy tooling once, for the control report, and the migration tool for its five verbs. | R1, R3 |
| Row 26: "It does not rebuild the legacy bank unless it is asked to" | **A mock run only reads the legacy bank.** It is never asked to rebuild it: a rebuild, a restore and a start are commands of the legacy tooling, which a hand runs first. So the legacy bank is afterwards what it was, and a second mock run of it gives the same files. | R6, R16 |
| Item MG7: "What it starts from" | A legacy bank that is up, quiet and whose last advance was asked for the interest; and the local bank, running. The run looks for the second before its first part, and the parts `report` and `extract` refuse a legacy bank that is not the first. | R5 |
| Row 26; item MG7: "what it does to the local bank's database" | **The target is the local bank's database, and no other.** The run resets it, by the verb `reset` of the schema applicator, with both hosts stopped for that, and asks no question. Every address is written in the script, and no variable names another. | R6, R10 |
| MG2, MG9 and MG5, "leaves these to later items"; ADR 0010 point 14 | **The first business date and the reference data are made by operator routes**, as an operator makes them: the day after `D`, in fast-forward, the chart of MG2 R32, and the products that the package names, each at the rate that the package gives. The load then holds what was made to the package (MG5 R14). | R11, R12 |
| MG9, the same | **The batch number is `1`**, in every mock run: the core of a mock run is new each time. | R9 |
| MG4, MG9 and MG5, the same | **The folder of a mock run** holds the control report, the extract, the data profile, the package, the reconciliation report and a log. The script deletes nothing and writes over nothing: a run has a folder of its own, and a hand deletes old ones. | R7, R8 |
| MG5 R20 and R25; MG6 R36 | A control report whose checks differ, and a load that ends with a migration transit account away from zero, let the run go on: `package` and `reconcile` say what each is worth. The exit status of the run is that of the reconciliation. | R14 |
| Closing demo, step 4 | The run says how long each part took, in whole seconds. Both solutions are built before the first part, so no time holds a build. | R15 |
| MG4, MG9 and MG5, the same; closing demo, steps 7 and 8 | **A run goes on from a folder that a hand changed**, by `from=<part>`. Step 8 is shown in three ways, because the transform stops an extract that lacks an account with money before a package is made (MG2 R38). | R4, R17 |
| Item MG7 | **A legacy-bank check** runs the script twice and holds the files of the second run to those of the first, byte for byte. It runs only when a variable of its own says that the local bank may be reset. | R19 |
| Item MG7; section 9 | **The guide of the closing demo** is written with MG7 for the steps 1 to 9, 11 and 12. MG8 adds step 10. | R21 |

Six of these differ from what the roadmap suggested, or go further than it asked. The user accepted them with this spec, on 2027-01-01.

1. **The mock run never rebuilds the legacy bank** (R6). Row 26 suggested that it does when it is asked to. A rebuild takes half an hour and removes a bank without a question, and a restore of a backup does the same in two minutes: either is one command of the legacy tooling, and the guide says which.
2. **The mock run resets the local bank whenever it is run, and stops and starts both hosts for that** (R10). It needs the local bank running, and `aspire` on the `PATH`. The other way was a run that is refused unless the core is empty, with the reset left to a start of the AppHost with `--reset`.
3. **`from=<part>`** (R4). The roadmap has the mock run "go on from there" in step 8 and a load that is "started again" in step 7, and names no way.
4. **Step 8 of the closing demo is shown in three ways** (R17), and its text in the roadmap changed when this spec was accepted.
5. **The script is tested in CI, with stand-in tools** (R18). A script is wiring elsewhere in this repository (SK2 R28). This one decides which exit status lets a run go on, and what a run is refused for, and that is held by tests.
6. **The mock run asks for no proof run** (R6). Step 5 of the closing demo has one: it is one request of the guide, after the run.

MG7 leaves these to later items:

- the parallel run, its command, and step 10 of the closing demo, which [MG8](mg8-the-parallel-run.md) has built (rows 27 and 28): the script `parallel-run.sh`, which goes on from the folder of a mock run that came to its reconciliation (MG8 R1 to R8);
- whether a close compares interest and tax (row 30);
- a way back from a load other than a reset: a backup of the local bank's database before a load, and its restore (CO1, CO3);
- the runbook, the freeze window, the delta and the go/no-go checkpoints (CO3). The script is the order of a rehearsal on one machine, and no runbook;
- copying a package to another machine, and a load on the VPS (CO5). The parts `load` and `reconcile` of a mock run are the two commands that the VPS will be given;
- a second batch, and a mock run into a core that holds business (CX4);
- a mock run on a machine that has no `bash`. Nothing in this repository runs there today.

### What was found while this spec was written

No code was changed for this spec, and no bank was read or written. What follows was read from the code and the guides on 2027-01-01.

- **A migration by hand is six commands, a reset and some twenty requests.** `report`, `extract`, `profile` and `package`; a reset; one request for the first business date, two for the currencies, fourteen for the chart, and four or five for the products; and `load` and `reconcile`. MG5 R38 was shown by hand, in that order.
- **The reset of the schema applicator ends every connection to the database and drops it** (SK2 R21). A host that runs meanwhile loses its connections, and what it holds in memory is of a database that is gone. So the hosts are stopped first (R10). The Aspire CLI that the guides use has `aspire resource <name> stop` and `start` ([../guides/local-run.md](../guides/local-run.md), "One host by itself").
- **The SQL Server of the local run is up only while the AppHost is.** So a mock run needs the AppHost running, whichever way the reference data is made.
- **`/health` of a host answers `200` when a check is `degraded`.** After a reset the core has no business date, and `channels:backend` of a bank on the new core is `degraded`. So the script can wait for `200` (R10).
- **The migration tool refuses to run with `ConnectionStrings__Owner` or `ConnectionStrings__Admin` set** (MG5 R3), and the reset needs both. So the script gives each command its own environment (R10, R13).
- **`products.jsonl` of a package names a rate for the savings products, and none for the corporate ones** (MG9 R14). The script has the two rates of the local bank's corporate products from MG2 R32, and every other rate from the package (R12).
- **The transform stops before a package is made** when an extract lacks an account that holds money: the accounts no longer add up to the extract's own GL (MG2 R38, `accounts-not-gl`). So the roadmap's step 8, an account taken out of an extract and a reconciliation that fails, holds as it is written only for an account with a balance of zero (R17). MG9 found this, and left the step to MG7.
- **`extract` and `package` take a folder that is not there or is empty, and `profile` and `reconcile` a file that is not there** (MG4 R27; MG9 R3; MG5 R34). So a run cannot write into the folder of an earlier run, and nothing has to be deleted (R7).
- **After a mock run, a bank on the new core and a bank beside Fineract show the same business date**, the day after `D`. Nothing that a host answers says which backend it has. The script does not ask (see "What these rules do not see").
- **A control report of the migration bank takes about two minutes, and an extract about two** (MG roadmap, section 7, rows 11 and 13). With a load of half a minute, a mock run of the migration bank is expected to take about six minutes. R20 measures it.

## Rules

The words of MG4, MG2, MG9 and MG5 hold here: the migration tool, the legacy side, an extract, the manifest, a data profile, a package, the control file, the name of a package, a control report, a control total, `D`, a batch number, the business date of the load, the record of a batch, a layer, the reconciliation report. The words of SK3 and of [../guides/local-run.md](../guides/local-run.md) hold for the local run: the AppHost, the operator listener, the operator credential `local`, a reset. Words added below.

- **The script** is the file `mock-run.sh` at the root of the repository. **A mock run**, or **a run**, is one run of it.
- **A part** is one step of a mock run, with a name (R3). A part is **carried out**, or it **stops** the run.
- **The legacy side** of a mock run is its first four parts, and **the bank's side** its last four.
- **The folder of a mock run** is the folder that a run is given (R7).
- **The local bank** is the bank of the local run: the database `MyBank` on the SQL Server at `127.0.0.1`, port `14433`, and the hosts `bank-api` and `bank-worker` that the AppHost started.
- **A stand-in tool** is an executable file of a test that has the name of a command that the script calls, and stands first on the `PATH` of that test (R18).

### The command

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The script.** `mock-run.sh` lies at the root of the repository and is written for `bash`. It is a project of neither solution, references none, and is referenced by none. It calls commands, and holds no code of theirs: the legacy tooling, for `report`; the migration tool, for `extract`, `profile`, `package`, `load` and `reconcile`; the schema applicator, for `reset`; `aspire`, for the secrets of the local run and to stop and start its two hosts; `curl`, for requests to the operator listener; and `jq`. The call of `report` is the one call of a verb of the legacy tooling from outside `legacy/`. What passes from the legacy tooling to the migration tool is still a file, the control report, and the two still share no code (MG roadmap, principle 1). The script finds the root of the repository by its own path, and can be run from any folder. It reads no configuration file. After cutover a mock run has nothing to read: the script is deleted with `legacy/`, and nothing under `src/` changes for that. | MG roadmap, section 7, row 26, and principle 1; ADR 0001 points 47 and 48 | Review; tests |
| R2 | **The command line.** `./mock-run.sh <folder> [from=<part>]`. `<folder>` is the folder of the mock run (R7). `from=<part>` names the part that the run begins at (R4). The script exits with `0` when every part was carried out and the migration reconciliation passes; with `3` when every part was carried out, the reconciliation report was written, and the reconciliation fails; with `1` when the run was refused before its first part, or a part stopped it; and with `2` when the arguments are wrong, in which case it read nothing, called nothing and wrote nothing. Wrong arguments are: none; more than two; a first that begins with `from=`, because the folder was then left out; a second that is not `from=` and the name of a part. A folder whose name begins so is named by a path, as `./from=x`. Standard error then has the usage, with the eight names. The statuses are those of the migration tool (MG5 R2), so a hand and a check read both in one way. | MG roadmap, item MG7 and closing demo, step 4; MG5 R2; MG4 R5 | Tests |
| R3 | **The parts.** A mock run has the eight parts of the table "The parts" below, in its order. A part begins when the part before it has ended with a status that lets the run go on (R14), and never two at once. The first four are the legacy side: they read the legacy bank and write files. The last four are the bank's side: they read the package and write to the local bank. No part of the bank's side reads the legacy bank, the extract or the control report, so a mock run takes the path that the real migration takes: a package is the only way in (MG roadmap, principle 4). | MG roadmap, item MG7 and principle 4; ADR 0010 point 7 | Tests |
| R4 | **`from=<part>`.** With it, the run begins at the part that is named and goes on to the last. The parts before it are not run, and nothing of them is asked: the run takes the files of the folder as they lie, and each command holds what it reads to its own rules (MG2 R2; MG9 R19 and R20; MG5 R5 to R7). With no such word the run begins at `report`. A run that begins at `load` or at `reconcile` resets nothing and makes no reference data: it meets the core as it is. So a load that stopped is taken up by `from=load`, with the folder of the run that stopped (MG5 R19). `from=report` is a run with no word. | MG roadmap, closing demo, steps 7 and 8; MG5 R19; MG9, "MG9 leaves these to later items" | Tests |
| R5 | **What a mock run needs to find.** Before the first part, the script looks for what the table "What a mock run needs to find" below lists, gathers every lack, writes one line for each to standard error, and exits with `1`. Nothing was called then but `aspire`, for the secrets, and `curl`, for the two reads of `/alive`. It does not ask whether Fineract is up, quiet, or as at the right date: `report` is the first part, is refused within seconds by a Fineract that is not up or not quiet, and `extract` is refused by one whose interest is not as at `D` (LG5 R4; MG4 R10 and R14). | MG roadmap, item MG7: "What it starts from", and closing demo, step 4 | Tests; by hand |
| R6 | **What a mock run does not do.** **It only reads the legacy bank.** `report` and `extract` send Fineract nothing but `GET` requests (LG5 R1; MG4 R8), and the script calls no other verb of the legacy tooling: it never starts, rebuilds, restores, books, advances or corrupts a legacy bank. So the legacy bank is afterwards what it was. **It closes no business date**, asks for no proof run, books nothing, opens no customer and no account, starts no feed and issues no credential: after the reference data, everything that the core holds came by the load. **It reaches no machine but this one.** The address of the legacy bank, of the SQL Server, of the operator listener and of the two hosts are the loopback addresses of the local run, written in the script, and no argument and no variable names another. So no mock run can reset the database on the VPS, or load into it (ADR 0002 point 37; MG roadmap, principle 13). | MG roadmap, principles 10 and 13, and section 7, row 26; ADR 0002 point 37; ADR 0010 point 16; LG5 R1; MG4 R8 | Tests; review |

The parts (R3). "Reads" and "Writes" name entries of the folder of the mock run.

| Part | What it does | Reads | Writes |
|---|---|---|---|
| `report` | Has the legacy tooling write the control report of the business date that Fineract closed last (R9). | | `control-report.txt` |
| `extract` | Has the migration tool make an extract of the legacy bank (R9). | | `extract/` |
| `profile` | Has it write the data profile of that extract (R9). | `extract/` | `profile.txt` |
| `package` | Has it carry out the mapping and the cleansing rules, and write the package of batch `1` (R9). | `extract/`, `control-report.txt` | `package/` |
| `reset` | Stops both hosts, resets the local bank's database, and starts both hosts (R10). | | |
| `reference-data` | Sets the first business date, and makes the chart and the products that the package names, by operator routes (R11, R12). | `package/` | |
| `load` | Has the migration tool load the package into the local bank's core (R13). | `package/` | |
| `reconcile` | Has it make the migration reconciliation (R13). | `package/` | `reconciliation.txt` |

What a mock run needs to find (R5). Every row is looked at, and every lack is listed.

| Of | It needs |
|---|---|
| The machine | `dotnet`, `aspire`, `curl`, `jq` and `sha256sum` on the `PATH`. |
| The folder | What R7 asks of it, for the part that the run begins at. |
| The local bank | `bank-api` answers `GET /alive` at port `14410`, and `bank-worker` at `14411`. |
| The secrets of the local run | `aspire secret get` gives a value for the operator credential `local` and for each of the five passwords of SK3 R18. |
| The password of Fineract's user, when the part `extract` will run | The legacy tooling's password store gives it (R9). |

### The folder of a mock run

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **The folder.** A mock run writes into the folder that it is given, by the table "The folder of a mock run" below, and nowhere else but the local bank's database. **A run with no `from=`** takes a folder that does not exist, or is empty, and makes it. **A run with `from=`** takes a folder that exists, holds every entry that a part of the run reads and no part of the run writes, and holds no entry that a part of the run writes, but for the log. So `from=package` needs `extract/` and `control-report.txt`, and is refused beside a `package/` or a `reconciliation.txt`; and `from=reset` needs `package/`, and is refused beside a `reconciliation.txt`. In both cases the folder lies in no working tree of git: neither it nor a folder above it holds an entry named `.git` (MG4 R27). A folder that is not as this rule says is a refusal of R5, with `1`. The script makes the folder, and each file that it writes itself, for their owner alone, as the verbs do (MG4 R27; MG9 R3; MG5 R34). **The script deletes no entry and writes over none.** It appends to the log. Each run from `report` has a folder of its own. How many are kept is a hand's to say, and a hand deletes them. | MG roadmap, item MG7: "What it leaves behind"; MG4 R27 and "MG4 leaves these to later items"; MG9 R3; MG5 R34 | Tests |
| R8 | **The log.** `mock-run.log` in the folder holds what a run said: one line `run <first part> <instant>`, with the instant of the system time at which the run began, in UTC; for each part one line `== <part>`, and then everything that the commands of the part wrote, to either output, in the order in which it came; and the lines of R15. A second run on the folder appends. What a part writes goes to the terminal too, as it comes: standard output to standard output, and standard error to standard error. The control report is the exception: it is standard output of `report`, and goes to its file alone. What the build of R15 writes is no part's, and goes to the terminal alone: the log has its line `build`. **No secret is written**: not to the log, not to either output, and not into any file of the folder. The script writes no value that it read from a secrets store, and turns on no tracing of its own commands. The five verbs write no name of a customer and no tax number to their outputs (MG2 R8; MG5 R21 and R34), so the log holds none. It holds customer numbers and account numbers, where a verb names a record that it refused. | MG roadmap, item MG7: "kept so that a run can be looked into"; MG5 R21; MG2 R8 | Tests |

The folder of a mock run (R7):

| Entry | Holds | Written by |
|---|---|---|
| `control-report.txt` | The control report, as the legacy tooling wrote it (LG5 R18). | `report` |
| `extract/` | The extract: seven data files and the manifest. It is the archive of MG4 R28. | `extract` |
| `profile.txt` | The data profile. | `profile` |
| `package/` | The package of batch `1`: four data files, the cleansing report and the control file. | `package` |
| `reconciliation.txt` | The reconciliation report. | `reconcile` |
| `mock-run.log` | The log (R8). | The script |

The folder holds the name, the tax number and the balance of every customer, as an extract does. It is kept outside the repository, and handed to no one.

### The legacy side

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The four parts of the legacy side**, each one command, run at the root of the repository. `report`: `dotnet run --project legacy/src/Tooling -- report`, with standard output into `control-report.txt`. `extract`: `dotnet run --project src/Migration -- extract <folder>/extract`. `profile`: `… -- profile <folder>/extract <folder>/profile.txt`. `package`: `… -- package <folder>/extract <folder>/control-report.txt 1 <folder>/package`. Each is run without a build (R15). **The settings of the extract** are the four variables of MG4 R6. The script gives each the value of the local legacy bank, whatever its own environment has: `Fineract__BaseUrl` as `http://127.0.0.1:14480/fineract-provider/api/v1`, `Fineract__Tenant` as `default`, `Fineract__User` as `mifos`, and `Fineract__Password` as the member `api` of the legacy tooling's password store, `${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json`. The script reads that one member, and nothing else of `legacy/` or of its stores. Until 2027-01-02 it handed on a variable that its environment had. The control report is made by the legacy tooling, which reaches the local legacy bank alone (LG1), so a run in a shell that named another Fineract would have held the extract of one bank to the figures of another. To extract another Fineract, the verb `extract` is run by hand. **The batch number is `1`.** The core of a mock run is reset before each load, so every mock run brings the first batch (ADR 0010 point 45). The data profile decides nothing (MG2 R18), and the run goes on whatever it found: the profile is made so that it is there to be read, in step 6 of the closing demo. The report and the extract are made one after the other of one quiet Fineract. A Fineract that was written to between the two is found by `extract`, when it is no longer quiet, or by `package`, when the two dates differ (MG9 R20). **The script says which report it made.** When `report` has written the file, the script takes the SHA-256 of its bytes and writes one line `control-report <SHA-256>`. It is the figure that the control file and the reconciliation report name (MG9 R25; MG5 R34), so whoever reads the log sees that the report which was reconciled is the one that this run made. | MG roadmap, item MG7; MG4 R5, R6 and R10; MG2 R18; MG9 R1, R20 and R25; ADR 0010 point 45 | Tests; legacy-bank check |

### The bank's side

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **The part `reset`.** (1) It stops `bank-worker` and then `bank-api`, by `aspire resource <name> stop --apphost src/AppHost`, and goes on when neither answers `/alive`. (2) It runs `dotnet run --project src/SchemaApplicator -- reset`, with the five connection strings of SK2 R4 for the database `MyBank` at `127.0.0.1`, port `14433`: those of the administrator `sa`, of the owner login and of the three module logins, each with its password from the secrets store of the AppHost (SK3 R18). The reset drops the database and builds it again from the schema scripts of the build (SK2 R21). (3) It starts `bank-api` and then `bank-worker`, and waits until `GET /health` of each answers `200`, for 120 seconds at most. The wait for the hosts to stop has the same limit. The variable `MYBANK_MOCK_RUN_WAIT` gives another, as a whole number of seconds: it is there for the tests, and for a machine on which the hosts need longer. One that is no such number is a lack of R5. A step that fails stops the run, with `1`. When the part ends before its last step has, the hosts may be left stopped, and a message says so, on standard error and in the log. The script writes it once the part has ended, whatever ended it: a step that failed, or an interrupt (R14). The connection strings of the administrator and of the owner are given to the schema applicator, and to no other command. **The reset asks no question.** It drops everything that the local bank holds: the core, the channel store and the payments module's store. This is the second way to a reset, beside a start of the AppHost with `--reset` (SK3 R17), and both run the same verb. | MG roadmap, section 7, row 26, and item MG7; ADR 0002 points 10 and 37; SK2 R4 and R21; SK3 R17 and R18 | Tests; by hand |
| R11 | **The part `reference-data`: the first business date and the chart.** It reads `asAt` of `package/control.json`. It sends its requests to the operator listener, `http://127.0.0.1:14412`, with the operator credential `local` (CH2 R64), one after the other, in this order. (1) `POST /operator/core/first-business-date`, with the day after `asAt` and the calendar mode `fastForward` (CL1 R10; ADR 0010 point 14). Fast-forward, so that nothing closes the business date of the load but a request, and so that the closing demo and the parallel run can close dates. (2) For `NZD` and then for `USD`: `POST /operator/core/ledger-currencies`, and then seven times `POST /operator/core/gl-accounts`, for the seven GL accounts of MG2 R32, with the numbers, the names, the types and the subledger of its table: `1010`, `2010`, `2020`, `2030`, `2040`, `5010` and `1090`. Both currencies are made whatever the package holds. An answer lets the part go on when it says that the thing is there as it was asked for: `set` or `alreadySet`, `kept` or `alreadyKept`, `opened` or `alreadyOpen`. Any other answer, and a status outside `200` to `299`, stops the run, with `1`: the script writes the path of the request and the answer as it came, which holds no secret. So the part can be run again on a core that it made, by `from=reference-data`, and is refused by a core that has another first business date (`setOtherwise`). | MG2 R31 and R32; MG3 R36; MG5 R14; CL1 R10; CL3 R7 and R9; ADR 0010 point 14; ADR 0003 points 24 and 25 | Tests; by hand |
| R12 | **The part `reference-data`: the products.** For each line of `package/products.jsonl`, in the order of the file, it sends one `POST /operator/core/products`, by the table "The products of a mock run" below. The product code and the currency are the line's. The rate is the line's `rate`, digit for digit, and for a line whose `rate` is `null` the rate of the table. Every product has the day count `actual365` and one tier, from zero. A product code that the table does not have stops the run, with `1`, before any request for a product is sent: the mapping has a product that MG2 R32 does not list, and this rule needs a row first. A line whose currency is not the table's stops it in the same way. An answer of `opened` or `alreadyOpen` lets the part go on, and any other stops the run, as in R11. The script makes no product that the package does not name: a core of a mock run has no `TNZD`, and has `SNZD-OLD` only when `CR5` named an account. **The script is not trusted with this.** The load reads the chart and the products, and refuses, with one line for each lack, a product in another currency, one that pays another rate than the package names, and a GL account of another type (MG5 R14). So a row of the table that is wrong is found by the part `load`, and not by the parallel run. | MG2 R25, R32 and R34; MG9 R14; MG5 R14; PE1 R7; MG roadmap, section 7, rows 16 and 29 | Tests; by hand |
| R13 | **The parts `load` and `reconcile`.** `load`: `dotnet run --project src/Migration -- load <folder>/package`. `reconcile`: `… -- reconcile <folder>/package <folder>/reconciliation.txt`. Both are given the same settings, and no other variable of a connection string: `ConnectionStrings__Core`, the connection string of the module login `mybank_core` to the local bank's database, with its password from the secrets store; `Bank__TimeZone` as `Pacific/Auckland`, which is what the AppHost gives the hosts; and `Migration__TransitAccounts__NZD` and `Migration__TransitAccounts__USD` as `1090-NZD` and `1090-USD` (MG5 R3). `Core__Eod__StartTime` is left out, as the AppHost leaves it out. **The order of ADR 0010 point 16 is kept by what the run does not do.** The core is in fast-forward, so a business date closes only when a request asks for it, and the script sends none. The reconciliation follows the load at once, and nothing is booked between them. | MG5 R2, R3, R13 and R25; ADR 0010 point 16; ADR 0002 point 10; SK3 R16 | Tests; legacy-bank check |

The products of a mock run (R12). Each is opened as the request of [../guides/using-the-bank.md](../guides/using-the-bank.md) opens the local bank's product of that kind, with these values.

| Product code | Currency | Name | Rate, when the line has none | Dormancy period |
|---|---|---|---|---|
| `SNZD` | `NZD` | `Savings account (NZD)` | The line has one. | 365 |
| `SNZD-OLD` | `NZD` | `Savings account (NZD), earlier rate` | The line has one. | 365 |
| `SUSD` | `USD` | `Savings account (USD)` | The line has one. | 365 |
| `CNZD` | `NZD` | `Corporate account (NZD)` | `1.825` | None |
| `CUSD` | `USD` | `Corporate account (USD)` | `0.73` | None |

Each stands under `2010-<CUR>`, pays interest, and names `5010-<CUR>`, `2020-<CUR>` and `2030-<CUR>` as its GL accounts of interest expense, of interest payable and of tax (MG2 R32).

### What a run says

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **What lets a run go on, and the exit status of the run.** The table "What a part's exit status means" below says, for each part, with which status of its command the run goes on to the next part. With any other the part **stops** the run: no later part is begun, and the script exits with `1`. What the parts before it wrote stays, in the folder and in the local bank. A control report whose checks differ (`3`) lets the run go on: the verb `package` says which checks may differ (MG9 R21), and refuses the report otherwise. A load that ends with a migration transit account away from zero (`3`) lets the run go on: the package was taken on whole, and the reconciliation says by how much each figure differs, and at which layer (MG5 R20). The exit status of a run in which every part was carried out is that of `reconcile`: `0` or `3`. So `0` says one thing, and only that: a legacy bank was read, packaged and loaded, and every layer of the migration reconciliation passes, with both of the core's own comparisons. A run that is interrupted ends the part that is at work, writes the lines of R15, and exits with `1`. | MG roadmap, closing demo, steps 4 and 8; MG5 R20 and R25; MG6 R36; MG9 R21 | Tests |
| R15 | **What the script writes, and the times.** To standard output, and to the log: after the part `report` the line `control-report` of R9; after each part one line `part <name> <exit status> <seconds>`; and last one line `mock-run passes`, `mock-run fails`, or `mock-run stopped <part>`, followed by the seconds of the whole run. The exit status of a part is that of its command, or of the first of its steps that failed. The seconds are whole seconds of the system time, from the beginning of the part to its end. **Before the first part the script builds**, once R5 has found no lack: `dotnet build` of the bank's solution, and of the legacy tooling's when the part `report` will run. It writes one line `build <seconds>`. Every command of a part is then run without a build, so the time of a part is the time of its work. A build that fails is a refusal, with `1`, and no part is begun. The times are in the log and on the terminal, and in no other file: the reconciliation report holds none (MG5 R34). | MG roadmap, closing demo, steps 4 and 11, and section 7, row 26 | Tests |
| R16 | **The same legacy bank gives the same files.** Two mock runs of one legacy bank, with the same build, write the same `control-report.txt`, `extract/`, `profile.txt`, `package/` and `reconciliation.txt`, byte for byte: each is the same for the same input (LG5 R19; MG4 R26; MG2 R4; MG9 R4; MG5 R34), a mock run only reads the legacy bank (R6), the batch number is always `1` (R9), and the core is new each time (R10). So is a mock run of a legacy bank that was built again from the same input words (MG6 R3). The logs differ, by their instants and their times. This is step 11 of the closing demo, and it needs nothing that the rules before it do not give: it is held by the legacy-bank check (R19) and shown by hand (R20). | MG roadmap, principle 5 and closing demo, step 11; MG5 R34; MG9 R4; MG4 R26 | Legacy-bank check; by hand |

What a part's exit status means (R14):

| Part | The run goes on with | The part stops the run with |
|---|---|---|
| `report` | `0`; `3`: a check of the report differs. | Any other. |
| `extract`, `profile`, `package` | `0`. | Any other. |
| `reset`, `reference-data` | Every step and every request done. | A step that failed, or an answer that R11 and R12 do not take. |
| `load` | `0`; `3`: a migration transit account is not at zero. | Any other. |
| `reconcile` | It is the last part. `0`: the run passes. `3`: the run fails. | Any other. |

### The closing demo, tests and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **A folder that a hand changed.** Steps 7 and 8 of the closing demo are shown with `from=`, each in a new folder that a hand fills with copies from the folder of step 4 and then changes. The guide gives the commands (R21). **A batch that comes twice** (step 7), first, while the core of step 4 stands: `package/` is copied into a new folder, since the folder of step 4 holds a `reconciliation.txt` (R7). `from=load` stops at `load`, with `batchLoaded`. **A byte that was changed** (step 7): in another copy of `package/`, one byte of `accounts.jsonl` is changed. `from=reset` stops at `load`, which names the file and has written nothing (MG5 R5). **A load that stops** (step 7): a run with `from=reset` on a third copy is interrupted while it loads, and `from=load` on the same folder goes on: `batch going-on`, and the reconciliation passes. **Step 8 is shown in three ways**, because an account cannot be taken out of an extract in one way alone. (a) An account that holds money is taken out of a copy of `extract/`, with its transactions and with the two lines of the manifest made anew. `from=profile` stops at `package`: the transform stops with `accounts-not-gl`, and names the three figures. No package is made of an extract that does not add up to its own GL, and the local bank is as it was. (b) An active account with a balance of zero is taken out in the same way. `from=profile` goes on to the end and exits with `3`: the package balances, every migration transit account holds zero, and the layer `counts` fails, by one account and by the SHA-256 of the account numbers. So does the layer `accrued-interest`, when the account had earned interest. Only the control totals find this account, and they came by another path. (c) The account of (a) is taken out of a copy of `package/`, with its line of the control file made anew. `from=reset` goes on to the end and exits with `3`: `load` says `3` and a migration transit account that is not at zero, and the layers `counts`, `totals` and `trial-balance` fail, by one account and by its balance, and `accrued-interest` by what the account had earned. What (a) to (c) give was worked out from MG2 R38 and MG5 R27 to R32 when this spec was written. **Shown on 2027-01-01**, when the script was built, and nothing was corrected: every exit status, every layer and every difference is as this rule says. The account of (a) and (c) was `99-0001-0000213-001`, with 16,342.88 USD and 4.09 earned, and that of (b) `99-0001-0002200-001`. Every account of the migration bank with a balance of zero has earned nothing, so in (b) the layer `counts` fails alone. | MG roadmap, closing demo, steps 7 and 8, and principle 1; MG2 R38; MG9, "What was found while this spec was written"; MG5 R5, R8, R19 and R20 | By hand |
| R18 | **Tests with stand-in tools.** The script is tested in `tests/Migration.Tests`, by tests that run it with `bash` and need no Fineract, no Docker and no database. Each test has a folder of its own with **stand-in tools**: executable files named `dotnet`, `aspire` and `curl`, which stand first on the `PATH` that the test gives the script. A stand-in writes down its arguments and the variables of its environment that begin with `ConnectionStrings__`, `Fineract__`, `Bank__`, `Core__` or `Migration__`, with their values, which the test made up, writes the files that the real command would write, as the test says, and exits with the status that the test gave it for that call. The stand-in `curl` answers each path with the answer that the test gave it. `jq` and `sha256sum` are the real ones. The `PATH` reaches the stand-ins and the few programs of the system that the script uses, and nothing else: no test can call the real `aspire` or `dotnet`, and reset the local bank of whoever runs it. So the tests hold what the script asks for, in which order, with which settings, and what it does with each answer. They do not hold what the real commands do with what they are asked: the tests of those commands do, and the legacy-bank check does for the whole (R19). The requests of R11 and R12 are held from both sides: they lie in a file, `OperatorRequests/of-a-mock-run.txt`, which the tests of the script compare with what it sends, and which a test of `Hosts.Tests` sends to the routes of a real `bank-api`. A test is skipped, with a reason, on a machine that has no `bash` or no `jq`. | MG roadmap, principle 11; SK2 R28, as what this is not | Tests |
| R19 | **The legacy-bank check.** `tests/Migration.Tests` has one check that runs only when `MYBANK_TEST_MOCK_RUN` holds `yes`, and is skipped otherwise, with a reason that names the variable. Whoever sets it says three things: the local legacy bank is up and holds a baseline, of either bank; the local bank runs; and the local bank may be reset. The check runs the script twice, each time with a new folder under the system's folder for temporary files, and deletes both folders when it ends. It holds: each run exits with `0`; each writes the eight `part` lines and `mock-run passes`; each folder holds the six entries of R7; the lines `package`, `extract` and `control-report` of `reconciliation.txt` are the SHA-256 of `package/control.json`, of `extract/extract.json` and of `control-report.txt`; and the five entries of R16 of the second folder are those of the first, byte for byte. It holds no figure of a bank. It resets the local bank twice, and leaves it loaded. CI does not set the variable. | MG roadmap, item MG7: "A legacy-bank check that runs it, for whoever asks", and principle 11; MG4 R31, as the pattern | Legacy-bank check |
| R20 | **Shown by hand, and measured.** When the script is built, a mock run is made of each baseline, the default bank first (MG roadmap, section 7, row 4), and then the showings of R17 with the migration bank. For each baseline: the run exits with `0`; the name of its package is the one that MG5 R38 was confirmed with, which for the migration bank begins `38b389fdbdb73ca6`; and every line of what `load` says and every figure of `reconciliation.txt` is what MG5's section "What a load and a reconciliation of the two banks hold" gives. Where one differs, the script, this spec or that section is wrong, and is corrected in the same change. The times of the parts of each baseline, on a developer's machine, are written into row 26 of section 7 of the roadmap and into the guide. None is tested. **Done on 2027-01-01**: both banks are as this rule asks, and nothing was corrected. | MG5 R38, as the pattern; MG roadmap, section 7, rows 4 and 26 | By hand |
| R21 | **The guide of the closing demo.** `docs/guides/mg-closing-demo.md` says how each step of the roadmap's section 3 is shown, with the step's number, as [../guides/pe-closing-demo.md](../guides/pe-closing-demo.md) does for PE. Steps 1 and 2: the bank on the new core, by the requests of [../guides/using-the-bank.md](../guides/using-the-bank.md), before the first mock run, since a mock run resets what they made. Step 3: `rebuild migration`, or the restore of a backup of that baseline, with `dirt`. Step 4: the mock run. Step 5: the lines of the reconciliation report, and one request for a proof run. Step 6: the data profile beside the cleansing report and the `stated` lines. Steps 7 and 8: the showings of R17, with the commands that copy and change a folder, and those that make a line of a manifest and of a control file anew. Step 9: reads of six accounts of the loaded core by operator routes, one close of the business date, and what the run of EOD counted, with the accounts that it made dormant. Step 11: a rebuild or a restore of the legacy bank, a second mock run, and `cmp` of the files of R16. Step 12: the tests. Step 10, the parallel run, was added by [MG8](mg8-the-parallel-run.md) (R33). The guide says at its top that it resets the local bank many times, and by which runs: a start with `--reset`, and every mock run that begins at the part `reset` or at one before it. | MG roadmap, item MG7 and section 9 | Review |
| R22 | **Documents.** [../guides/migration-tool.md](../guides/migration-tool.md) says at its top that one command runs the five verbs in order, and gets a section on the mock run: what it needs, the parts, the folder, `from=`, the exit statuses, and what to do when a part stops. [../guides/local-run.md](../guides/local-run.md) says, under "Reset", that a mock run resets the local bank too, and that it stops and starts both hosts. [../guides/build-and-test.md](../guides/build-and-test.md) gets the variable of R19, and that a change to the script runs `Migration.Tests`. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

What these rules do not see:

- **A local bank that someone needs.** The part `reset` drops it without a question, as `--reset` and the legacy tooling's `rebuild` do. The guides say so at their tops.
- **A local bank beside Fineract, or with no backend.** The script does not ask which backend the hosts have, and a mock run passes with any. The guide starts the bank with `--newcore`, which is what steps 1, 2 and 9 of the closing demo need. A bank that was started with `--fineract` is then a bank whose channel store was reset under a backend that still holds its bookings ([../guides/local-run.md](../guides/local-run.md), "Once the bank has paid").
- **Hosts of another build.** The reset applies the schema scripts of the working tree, and the hosts were built when the AppHost started. When a schema script came in between, the hosts do not pass their start-up check, the part `reset` waits for 120 seconds, and stops the run. Start the AppHost again.
- **A request of an operator while a mock run is at work.** A close of the business date between the load and the reconciliation has `reconcile` refused (MG5 R25), and business that is booked there makes layers fail (MG5, "What these rules do not see"). Nothing keeps an operator out.
- **Two mock runs at once.** Each resets the database under the other. Nothing keeps a second out: there is no lock.
- **A legacy bank that is written to while it is read.** `extract` refuses it when it sees it (MG4 R11). A bank whose backend this Fineract is, and that pays meanwhile, is the hand's to stop.
- **A folder that a hand changed and did not say so.** `from=` takes the files as they lie (R4). The package names its extract and its control report by their SHA-256, and the reconciliation report repeats them, so a report says which files it is of. Nothing says who changed one.
- **The password store of the legacy tooling in another place.** The script reads it where LG1 puts it. On a machine where it lies elsewhere, `XDG_CONFIG_HOME` says where, as it does to the legacy tooling.
- **A mapping with a sixth product.** The table of R12 has the five of MG2 R32. A change of the mapping that adds one changes this spec too.
- **How long a mock run of a large bank takes.** Row 31 of the roadmap says what a load costs for each account. A mock run adds nothing to that but the time of the other parts.
- **A disk that is full.** Each verb leaves a folder without its manifest or its control file, which is not an extract or not a package (MG4 R27; MG9 R3). The run stops there, and the folder of the mock run is deleted by hand.

## Test list

The tests of the script are in `tests/Migration.Tests`. Every test but the check of R19 uses stand-in tools (R18), a folder of its own for the mock run, outside any working tree, and stand-ins that exit with `0` and write what their commands would write, unless the test says otherwise. The R of each heading is the rule that the tests hold.

### R1, R2 The script and the command line

- The script is run from another folder than the root: the stand-in `dotnet` is called with the paths of the repository.
- With no argument; with three; with `from=` and nothing after it; with `from=transform`; with `reset` as the second argument: each exits with `2`, standard error has the usage and the eight names of the parts, and no stand-in was called.
- A run in which every stand-in exits with `0`: the script exits with `0`.

### R3, R9, R13 The parts, in their order

- A run with no word calls, in this order: the build of both solutions; `report` of the legacy tooling; `extract`, `profile` and `package` of the migration tool; the stops, the reset and the starts of R10; the requests of R11 and R12; `load`; and `reconcile`. No call begins before the one before it ended.
- Each command has the arguments of R9 and R13: `extract` the folder `extract` under the folder of the run; `profile` that folder and `profile.txt`; `package` that folder, `control-report.txt`, `1` and the folder `package`; `load` the folder `package`; `reconcile` that folder and `reconciliation.txt`.
- `control-report.txt` holds what the stand-in of `report` wrote to standard output, and the log does not. The line `control-report` has the SHA-256 of those bytes. A run with `from=extract` writes no such line.
- **The settings of the extract.** With no `Fineract__` variable set, and a password store of the test's own under `XDG_CONFIG_HOME`: `extract` is given the four variables. With the four set to other values: it is given the same as without. No other command of the run is given a `Fineract__` variable.
- **The settings of `load` and `reconcile`.** Each is given `ConnectionStrings__Core`, `Bank__TimeZone`, `Migration__TransitAccounts__NZD` and `Migration__TransitAccounts__USD`, and no `ConnectionStrings__Owner`, `ConnectionStrings__Admin`, `ConnectionStrings__Channels` or `ConnectionStrings__Payments`, also when the environment of the script has them.
- No command of a part is run with a build: each `dotnet run` has `--no-build`.

### R4, R7 `from=`, and the folder

- **No word.** A folder that is not there is made, for its owner alone. An empty folder is taken. A folder that holds one file is refused, with `1`, and so is one under a folder that holds an entry `.git`. No stand-in but `aspire` and `curl` was called.
- **`from=package`**, with `extract/` and `control-report.txt`: the run begins at `package`, and neither `report` nor `extract` nor `profile` is called. Without `extract/`: refused. Beside a `package/`: refused. Beside a `profile.txt`: taken.
- **`from=reset`**, with `package/`: the run begins at the stops of R10. Beside a `reconciliation.txt`: refused.
- **`from=load`**, with `package/`: no stop, no reset, no request, and `load` and `reconcile` are called. The legacy tooling's solution is not built.
- **`from=reconcile`**: `reconcile` alone is called.
- **`from=report`** is a run with no word.
- A folder that does not exist, with `from=profile`: refused.
- **Nothing is deleted and nothing is written over.** After each run above, every entry that the folder held before is there with the bytes that it had, but for the log, which is longer.

### R5 What a mock run needs to find

- Each of these, alone, exits with `1`, names what it lacks, and calls no `dotnet`: a `PATH` with no `aspire`; a stand-in `curl` that answers `/alive` of `bank-worker` with no connection; a stand-in `aspire` that gives no value for `Parameters:mybank-core-password`; no password store, also when `Fineract__Password` is set.
- **Every lack is listed.** With no `bank-api`, no secret of the operator credential and a folder that holds a file: three lines.
- With `from=load` and no password of Fineract: the run goes on.

### R6 What a mock run does not do

- In a whole run, the legacy tooling is called once after the build, with `report` and no other word. No call of `curl` is a `POST` to a path other than the four of R11 and R12. No call names a host other than `127.0.0.1`.

### R8, R15 The log, and what the script writes

- After a whole run the log has one line `run report` with an instant in UTC, eight lines `== <part>` in their order, under each what the stand-in wrote to both outputs, the line `build`, eight lines `part <name> 0 <seconds>`, and last `mock-run passes` with the seconds. Standard output of the script has the `part` lines and the last line too.
- What a stand-in wrote to standard error is on standard error of the script, and what it wrote to standard output on standard output.
- A second run on the folder, with `from=load`, appends: the log has two `run` lines.
- **No secret.** With secrets that the test made up, in the stand-in `aspire` and in the password store: neither the log, nor either output of the script, nor any file of the folder holds one of them.
- A build that fails: `1`, the line `build` is there, and no part was begun.

### R10 The part `reset`

- The calls are, in this order: `aspire resource bank-worker stop`, `aspire resource bank-api stop`, reads of `/alive` until neither answers, `dotnet run --project src/SchemaApplicator -- reset`, `aspire resource bank-api start`, `aspire resource bank-worker start`, and reads of `/health` of both until each answers `200`.
- The schema applicator is given the five connection strings, each for the database `MyBank` at `127.0.0.1,14433`, and each with the password that the stand-in `aspire` gave for its login. No other command of the run is given `ConnectionStrings__Admin` or `ConnectionStrings__Owner`.
- A schema applicator that exits with `1`: the run stops, `part reset 1`, the message says that the hosts may be stopped, and no request of R11 was sent.
- A `bank-api` that never answers `/health` with `200`, with the wait made short for the test: the run stops in the same way.
- A `/health` that answers `200` with a check that is `degraded`: the part goes on.

### R11, R12 The part `reference-data`

- With a package as at 2026-12-05 whose `products.jsonl` has the five lines of the migration bank: the requests are, in this order, the first business date `2026-12-06` with `fastForward`; `NZD` and its seven GL accounts; `USD` and its seven; and five products. Each GL account has the number, the name, the type and the subledger of MG2 R32. Each request has the operator credential.
- The products: `SNZD` at `4.38` and `SNZD-OLD` at `3.65`, each with the dormancy period 365; `SUSD` at `1.825`; `CNZD` at `1.825` and `CUSD` at `0.73`, each with no dormancy period. Each names `2010`, `5010`, `2020` and `2030` of its currency, `actual365`, and one tier from zero.
- The requests for the migration bank are, letter for letter, those of `OperatorRequests/of-a-mock-run.txt`. Sent to `bank-api` over a new core, in `Hosts.Tests`, each is answered `200` with `set`, `kept` or `opened`, and sent again with `alreadySet`, `alreadyKept` or `alreadyOpen`.
- With the four lines of the default bank, and `SNZD` at `3.65`: four products, and no `SNZD-OLD`.
- A package as at 2026-12-31: the first business date is `2027-01-01`. As at 2028-02-28: `2028-02-29`.
- A rate of `1.8250` in the line is sent as `1.8250`.
- **Sent again.** Answers of `alreadySet`, `alreadyKept` and `alreadyOpen`: the part goes on.
- **An answer that stops.** `setOtherwise` to the first request; `openOtherwise` to a GL account; `refused` to a product; a status of `401`; a status of `503`: each stops the run, with `part reference-data 1`, the path and the answer are on standard error, and no later request and no `load` was made.
- **A product that the table does not have.** A line with `TNZD`: the run stops before any request for a product, and names the code. A line with `SUSD` in `NZD`: the same.

### R14 What lets a run go on

- `report` exits with `3`: the run goes on, and ends with `0`. With `1`: `mock-run stopped report`, the script exits with `1`, and `extract` was not called.
- `extract`, `profile` and `package`, each with `1` in a test of its own: the run stops at that part, and no stop of a host was asked for.
- `load` exits with `3`, and `reconcile` with `3`: the last line is `mock-run fails`, and the script exits with `3`. `load` with `1`: `reconcile` is not called.
- `load` exits with `0`, and `reconcile` with `3`: `3`. `reconcile` with `1`: `mock-run stopped reconcile`, and `1`.
- After a stop, the folder holds what the parts before wrote.
- A run that is sent an interrupt while the stand-in of `load` waits: the script exits with `1`, and the log has `part load` and `mock-run stopped load`.

### R16, R19 The legacy-bank check

- The check of R19, as the rule has it. Without `MYBANK_TEST_MOCK_RUN` it is skipped, and the reason names the variable.

### R17, R20 to R22

No automated test. They are shown by hand, in the last step of the build, with the legacy bank restored from a backup of each baseline, or built again:

1. The default bank. The local bank is started with `--newcore`. `./mock-run.sh <folder>` exits with `0`. The name of the package, what `load` said and the figures of the report are set against MG5's section (R20).
2. A second mock run, into a second folder: the five entries of R16 are the same, by `cmp`.
3. The migration bank, in the same two steps. The times of its parts are noted.
4. The three showings of step 7, and the three of step 8, by R17. What each run says is set against R17.
5. An account of the loaded core that brought a hold is read, by its operator route. The business date is closed by one request, and the run of EOD is read.
6. The check of R19 is run, with `MYBANK_TEST_MOCK_RUN=yes`.
7. Whatever differs is corrected as R17 and R20 say.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The red commit of step 1 adds the script as a file that exits with `0` and does nothing, so that its tests fail on an assertion. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `src/`, `legacy/`, `database/` or `docs/contracts/`.

1. **The command line, `from=` and the folder** (R1, R2, R4 and R7, as far as a refusal goes). The helper that makes stand-in tools comes with the red commit. Red, then green.
2. **What a mock run needs to find** (R5). Red, then green.
3. **The legacy side, the build, the log and the times** (R3, R8, R9, R15, and R14 for the first four parts). Red, then green.
4. **The part `reset`** (R10). Red, then green.
5. **The part `reference-data`** (R11, R12). Red, then green.
6. **The parts `load` and `reconcile`, the exit status of the run, and a run that begins at a later part** (R13, R14, and the rest of R4 and of R6). Red, then green.
7. **The legacy-bank check** (R19). The check, which is skipped in every run that does not ask for it, and is run by hand in step 8.
8. **Wiring: how to work** (R17, R20 to R22). The guide of the closing demo and the other guides, the seven steps shown by hand, and the times.

Packages used: none. The tests use what `Migration.Tests` has.

MG7 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, row 26: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments, and [../adr/README.md](../adr/README.md) | ADR 0002 points 10 and 37: a mock run as the second thing that asks for a reset of the local database, and that its script gives the administrator's and the owner's connection strings to the schema applicator alone. ADR 0010 points 14 and 16: how a mock run sets the first business date, and that it keeps the order by fast-forward and by sending no close. ADR 0003 point 24 and Consequences: that a mock run sets the date by the operator route, in fast-forward. ADR 0001 points 47 and 48: a script at the root that calls both solutions and shares code with neither. |
| When this spec is accepted | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 3, step 8 of the closing demo, as R17 shows it. Section 7, row 26, as decided. The tracking table. "Current work". |
| Step 6 | [mg5-load-and-the-migration-reconciliation.md](mg5-load-and-the-migration-reconciliation.md), [mg9-transform-and-package.md](mg9-transform-and-package.md), [mg4-the-extract.md](mg4-the-extract.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md) | "Leaves these to later items" of each: the mock run, as built. MG5, "What these rules do not see": how the mock run keeps the order. MG2 R32: that a mock run makes the reference data, and by which requests. |
| Step 6 | [sk2-schema-applicator-and-test-database.md](sk2-schema-applicator-and-test-database.md), [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | SK2 R21 and SK3 R17: the second caller of the verb `reset`. |
| Step 8 | `docs/guides/mg-closing-demo.md`, [../guides/migration-tool.md](../guides/migration-tool.md), [../guides/local-run.md](../guides/local-run.md), [../guides/build-and-test.md](../guides/build-and-test.md), [../README.md](../README.md) | What R21 and R22 list. The new guide in the list of guides. |
| When MG7 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | "Mock run" and "Migration tool", as built. Sections 4.6 and 4.7 of the overview: that a mock run is one command. |
| When MG7 lands | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 7, row 26, with what was built and the times that were measured. The tracking table, and "Current work". |
