---
title: Build and test
status: note
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/guides/local-run.md
  - docs/guides/migration-tool.md
  - docs/contracts/README.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg8-the-parallel-run.md
  - docs/features/co2-the-change-of-backend.md
---

# Build and test

How to build the bank and run its tests: the everyday run, the opt-in runs against a real Fineract or a running bank, the opt-in runs that measure a migration and make two mock runs, and the test server.

You need the .NET SDK that [`global.json`](../../global.json) names (.NET 10; a later .NET 10 SDK is accepted), and Docker: tests that need a database run against SQL Server in a container. At the repository root:

```sh
dotnet build   # build every project; warnings are errors
dotnet test    # build, then run every test project
```

The contract tests, which check the files of [`docs/contracts/`](../contracts/README.md) and call the bank over HTTP, are a test project of their own:

```sh
dotnet test tests/Contract.Tests
```

One of them compares two descriptions of the contract: `docs/contracts/v1/openapi.yaml`, which a change to the contract edits, and `docs/contracts/v1/openapi.landed.yaml`, which describes what the bank serves now. It writes out every change that would break a client, such as a route or a field that is gone. Below `1.0.0` such a change only needs a new version; from `1.0.0` on it fails the test. The landed description is never edited by hand: the commit that moves "Landed" copies `openapi.yaml` over it.

They start `bank-api` and `bank-worker` as processes, on a test database, and run once for each backend that the bank can have: `fineract`, which is a Fineract stand-in in the test's own process, and `newcore`, which is the bank's new core in the two hosts. A test that needs a state that only one of the two can be put into runs for that one. One class, `ChangeOfBackendTests`, changes the backend of its bank, from `fineract` to `newcore` on one database, and runs once for that change. They set the bank up through operator routes, and pull every feed with the reference consumer, a client that keeps the contract's rules to the letter.

Each end-of-day statement in the tests is held to the schema that ISO 20022 publishes for `camt.053.001.08`. The file is in [`tests/Testing/Iso20022/`](../../tests/Testing/Iso20022), unchanged. Only the tests read it: the bank writes its document by hand.

CI runs every test, and the legacy tooling's, on every pull request and every push to `master` (`.github/workflows/ci.yml`). The migration tool has two test projects: `tests/Migration.Tests` for its command and for the verbs that call the new core, which needs a database, and `tests/Migration.Extract.Tests` for the part that reads the legacy core. The tests of `mock-run.sh` and of `parallel-run.sh` are in `tests/Migration.Tests` too, so a change to either script runs that project. They run the script with `bash` and put stand-ins in the place of `dotnet`, `aspire` and `curl`, which are in its folder `StandIns/`: they need no Fineract, no Docker and no running bank, and reach none. On a machine with no `bash` or no `jq` they are skipped. The tests are split into five groups, `contract`, `hosts`, `interest`, `payments` and `rest`, which run at the same time, each on a runner and a test server of its own. [`tests/run-group.sh`](../../tests/run-group.sh) holds the groups, and runs one of them locally too: `tests/run-group.sh contract`. A new test project is in `rest` until it is named in another group. The job `build-and-test` passes when all five have passed. Changes reach `master` only through a pull request whose `build-and-test` run has passed.

## The legacy-bank checks

No test needs a running Fineract: the Fineract adapter, and the extract of the [migration tool](migration-tool.md), are tested against canned responses and a stand-in. The legacy-bank checks run the two against a real one: those of the adapter are in `tests/Backends.Fineract.Tests` and `tests/Hosts.Tests`, and those of the extract in `tests/Migration.Extract.Tests`. Those that only read run when the first two of these are set, and those that write when all three are; otherwise each is reported as skipped, with a reason that names the variable that is missing:

| Variable | Holds |
|---|---|
| `MYBANK_TEST_FINERACT` | The base address of Fineract's API: `http://127.0.0.1:14480/fineract-provider/api/v1`. |
| `MYBANK_TEST_FINERACT_PASSWORD` | The password of Fineract's user `mifos`. [`legacy/README.md`](../../legacy/README.md) says how to read it. |
| `MYBANK_TEST_FINERACT_WRITES` | `yes`, for the checks that write to Fineract. |

They expect a baseline: a legacy bank that `rebuild` built, or that `restore` put back from a backup of one. Those of the adapter expect the default bank's. Those of the extract only read, take the baseline of either bank, and make two whole extracts and two data profiles of one of them, into a temporary folder that they remove: they take about two minutes on the default bank and about four on the migration bank. A baseline that was built before 2026-12-30 cannot be extracted: its last advance did not ask for the interest of every account.

```sh
dotnet test --filter FullyQualifiedName~LegacyBankChecks
dotnet test tests/Migration.Extract.Tests --filter FullyQualifiedName~LegacyBankChecks   # those of the extract alone, for either bank
MYBANK_TEST_FINERACT_WRITES=yes dotnet test tests/Backends.Fineract.Tests --filter FullyQualifiedName~LegacyBankChecksThatWrite
```

The checks that write book small amounts on the account `99-0001-0000002-000`, and leave its balance as it was. Run them last, and with no bank running beside the legacy bank: a bank stops the feed of an account that has a booking it did not ask for. Afterwards the legacy bank is no longer the baseline, and the way back is `restore` or `rebuild` (see [`legacy/README.md`](../../legacy/README.md)).

CI sets none of the three variables.

## The reference consumer against a running bank

One contract test pulls the feeds of a bank that is already running, such as the [local run](local-run.md), asks for the end-of-day statement of each booking date in them, and holds both to the rules of the contract. It sends only `GET` requests. It runs when all three of these are set; otherwise it is reported as skipped, with a reason that names the variable that is missing:

| Variable | Holds |
|---|---|
| `MYBANK_TEST_BANK` | The address at which `bank-api` serves the outward contract: `http://localhost:14410` for the local run. |
| `MYBANK_TEST_BANK_CREDENTIAL` | The secret of a credential that an operator of that bank issued. |
| `MYBANK_TEST_BANK_ACCOUNTS` | The account numbers to pull, with commas between them. The credential's corporate customer must have been given each. |

```sh
export MYBANK_TEST_BANK=http://localhost:14410 MYBANK_TEST_BANK_ACCOUNTS=99-0001-0000002-000
export MYBANK_TEST_BANK_CREDENTIAL="$secret"   # the secret that the bank gave when the credential was issued (see "Credentials" in using-the-bank.md)
dotnet test tests/Contract.Tests --filter FullyQualifiedName~RunningBankTests --logger "console;verbosity=detailed"
```

It writes one line for each account: how many pages and entries, the last statement balance, when the bank last checked the feed, how many end-of-day statements it read, and for how many dates there is none yet. CI sets none of the three.

## What a migration costs

One test measures what a load, a reconciliation and the first closes take with a bank of 50,000 customers and 100,000 accounts, which it makes up (MG5 R39). It runs only when `MYBANK_TEST_MIGRATION_COST` holds `yes`, because it is expected to take hours: about 80 minutes for the load, and more than 100 for the close of the first day of a month. It is also expected to need about 4 GB of the test server. None of this was measured at that size. The test was run with a tenth of the customers and the accounts, by a change of the constants at the top of `CostTests.cs` that was not kept, and its four timed parts took 19 minutes together. It writes the times to its output, and tests none of them. Run it alone, with a test server whose files are in memory (see below):

```sh
MYBANK_TEST_SQLSERVER="$(tests/test-server/start.sh)" MYBANK_TEST_MIGRATION_COST=yes \
  dotnet test tests/Migration.Tests --filter FullyQualifiedName~CostTests --logger "console;verbosity=detailed"
```

The figures that were seen are in row 31 of section 7 of the [MG roadmap](../roadmaps/mg-migration.md).

## Two mock runs

One check makes two [mock runs](migration-tool.md) of the legacy bank that the local Fineract holds, with the real commands, and holds the files of the second to those of the first, byte for byte (MG7 R19). **It resets the local bank twice, and leaves it loaded**, so it runs only when `MYBANK_TEST_MOCK_RUN` holds `yes`. Whoever sets it says that the local legacy bank is up and holds a baseline, of either bank, that the local bank runs, and that it may be reset:

```sh
MYBANK_TEST_MOCK_RUN=yes dotnet test tests/Migration.Tests --filter FullyQualifiedName~MockRunChecks --logger "console;verbosity=detailed"
```

It took 5 minutes 45 seconds with the default bank. A mock run of the migration bank takes about twice as long as one of the default bank. CI does not set the variable.

There is no such check of a [parallel run](migration-tool.md). It writes a month of business into the legacy bank, which is no baseline afterwards, and is shown by hand (MG8 R31).

## The test server

Tests get SQL Server from the environment variable `MYBANK_TEST_SQLSERVER`, a connection string with an administrator's credential, to a server used only for tests. When it is not set, each test project that needs a database starts one SQL Server container of its own for its run, and removes it at the end: a full run then starts more than one container and waits for each to start.

To keep one test server running between runs instead:

```sh
export MYBANK_TEST_SQLSERVER="$(tests/test-server/start.sh)"   # make or start it; prints its connection string
dotnet test
tests/test-server/remove.sh                                      # remove it, and every database in it
```

`start.sh` makes the container `mybank-test-sqlserver` the first time, with a random administrator's password, and publishes it on `127.0.0.1` at port `14330`, or at `MYBANK_TEST_SQLSERVER_PORT` if that is set. It comes back after a reboot. Run `start.sh` again in a new shell to get the same connection string. A run that is killed leaves its `MyBankTest_` databases, and the backup of its template database, behind until the server is removed.

With `MYBANK_TEST_SQLSERVER_TMPFS=1` set when the container is made, `start.sh` builds an image of its own that keeps all of the server's files in memory, on a tmpfs of at most 8 GB, so that tests do not write their databases to the disk. SQL Server may then use up to 16 GB beside the tmpfs, in place of 4 GB. Both are limits: the memory is taken only as a run needs it. A container that was made before keeps its limits until it is removed and made again. Microsoft does not support this: it is for test data on a developer's machine only, and everything in it is lost when the container stops. CI never uses it.

The SQL Server image is named once, in [`database/sqlserver-image`](../../database/sqlserver-image). The schema scripts are in [`database/schema/`](../../database/schema).
