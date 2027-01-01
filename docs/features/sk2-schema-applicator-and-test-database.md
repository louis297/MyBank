---
title: "SK2: Schema applicator and the test database"
status: accepted
language: en
created: 2026-12-18
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/sk-solution-skeleton.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/mg7-the-mock-run-by-one-command.md
---

# SK2: Schema applicator and the test database

The second item of the [SK roadmap](../roadmaps/sk-solution-skeleton.md). It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) and [ADR 0002](../adr/0002-database-and-schema-management.md). Two of its rules, R37 and R38, carry out single points of [ADR 0003](../adr/0003-clock-and-business-date.md) and [ADR 0004](../adr/0004-money-currency-and-rounding.md) that ADR 0002 point 31 hands to the script tests.

## Summary

SK2 gives the bank a database and gives tests a way to get one.

It adds:

- `SchemaApplicator`, the command that provisions the database, applies the schema scripts and, on the local machine, resets the database;
- the schema journal, and the first schema script: the module schemas, a role for each, and the role that may read the journal;
- `Testing`, the library through which a test project gets a test server and test databases;
- a script that starts a test server and keeps it running on a developer's machine, with an image that keeps its files in memory;
- the script tests that need no table;
- one more step in CI, which starts a test server for the run.

When SK2 has landed, the repository has these new files and folders:

```
database/
  sqlserver-image
  schema/
    0001_module_schemas_and_roles.sql
src/
  SchemaApplicator/MyBank.SchemaApplicator.csproj
tests/
  Testing/MyBank.Testing.csproj
  SchemaApplicator.Tests/MyBank.SchemaApplicator.Tests.csproj
  Testing.Tests/MyBank.Testing.Tests.csproj
  test-server/
    start.sh
    remove.sh
    tmpfs/Dockerfile
    tmpfs/nodirect.c
```

SK2 adds no table of a module, no `DbContext` and no host. SK3 builds the hosts, the check a host makes of the schema journal when it starts, and the AppHost that runs the command. What SK3 needs from SK2 is the carried set (R2), the verbs (R4) and the role that reads the journal (R19). SK3 adds the start-up check to `SchemaApplicator` as one more public operation (SK3 R1).

## Rules

Words used below.

- **The four logins** are the owner login and the three module logins of ADR 0002 point 9. Their real names are written once, in `SchemaApplicator`. Provisioning, applying and reset take the four names as a value, so that a test can run them under names of its own. The command always uses the real names.
- **The administrator** is a login that may create databases and logins on a server: `sa`, in a container.
- A **script set** is a list of scripts, each a file name and the bytes of the file. The **carried set** is the script set that the assembly of `SchemaApplicator` carries (R2). Provisioning, applying and reset take a script set where they need one. The command always uses the carried set.
- A **report** is what a run gives back: every thing it created or applied, in order. A run that changed nothing gives back an empty report.
- The **picture** of a database is its schemas, objects with the time each was last changed, users, roles, role memberships, permissions, and the rows of its schema journal. Two pictures that are equal mean nothing changed.

### The project and the scripts it carries

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | `SchemaApplicator` is `src/SchemaApplicator/MyBank.SchemaApplicator.csproj`, a console program. It references no project. It uses `Microsoft.Data.SqlClient` and no other package. Its public types are the ones another project needs: the carried set, and provisioning, applying and reset. SK3 R1 adds the start-up check. | ADR 0001 point 5, ADR 0002 point 19 | Architecture test (SK1 R7) for the reference; review for the package |
| R2 | Schema scripts are the files of `database/schema/`. The folder holds nothing else and has no subfolder. The assembly of `SchemaApplicator` carries every one of them as a resource, under its file name and byte for byte. | ADR 0002 points 14 and 19 | Tests |
| R3 | A script's file name is `NNNN_short_title.sql`: four digits, an underscore, then groups of lower-case letters and digits joined by single underscores, and at most 100 characters in all. Its **number** is the four digits read as a number. Its **hash** is the SHA-256 of its bytes, after every CR LF pair has been replaced by LF. A script set is **in order** when every name has this form and the numbers are 1, 2, 3 and so on, with no gap and no repeat. | ADR 0002 points 14 and 20 | Tests |

### The command

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | The command takes one argument, a verb: `provision`, `apply` or `reset`. It reads its configuration from five environment variables and from nowhere else: `ConnectionStrings__Admin`, `ConnectionStrings__Owner`, `ConnectionStrings__Core`, `ConnectionStrings__Channels` and `ConnectionStrings__Payments`. `apply` needs `ConnectionStrings__Owner` alone. `provision` and `reset` need all five. No argument carries a connection string or a password. The command works on the carried set, under the real names of the four logins, and reads the time from `TimeProvider.System`. | ADR 0002 points 12, 19 and 20; SK roadmap, section 7 row 10 | Tests |
| R5 | Before it connects, the command checks its configuration. Each of the last four connection strings names its own login as the user (`mybank_owner`, `mybank_core`, `mybank_channels`, `mybank_payments`) and carries a password. All four name the same database, and that database is not `master`, `model`, `msdb` or `tempdb`. The password of a login is the one in its connection string, so what is provisioned is what a host will later connect with. The administrator's connection string names a server; a database it names is not used. | ADR 0002 points 9 and 10 | Tests |
| R6 | The command exits with `0` when the verb was carried out, with `1` when it was refused or failed, and with `2` when the arguments or the configuration are wrong, in which case it connected to nothing. On standard output it writes one line for each entry of the report, or one line saying that nothing was changed. On standard error it writes why it stopped. No password and no connection string is written anywhere, and none is put in the message of an exception. | ADR 0002 points 9 and 19 | Tests |

### Provisioning

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | Provisioning connects as the administrator, to `master`. It creates each of the four logins that the server does not have, with the password it was given. A login that exists is left as it is: its password is neither changed nor checked. Provisioning grants a login nothing on the server and adds it to no server role. | ADR 0002 points 9 and 12 | Tests |
| R8 | If the server has no database of the given name, provisioning creates it with the collation `Latin1_General_100_CI_AS_SC`, sets `READ_COMMITTED_SNAPSHOT` on, `ALLOW_SNAPSHOT_ISOLATION` on and the recovery model `SIMPLE`, and makes the owner login the owner of the database. | ADR 0002 points 8, 9 and 12 | Tests |
| R9 | A database that exists is checked and never changed. If its collation, one of the three settings of R8 or its owner differs, provisioning stops and names each difference. | ADR 0002 point 12 | Tests |
| R10 | Two provisioning runs on one server do not interleave: a run holds a lock on the server for as long as it works, and a second run waits for it, for at most 60 seconds. A run that finds nothing missing changes nothing and gives back an empty report. | ADR 0002 point 12 | Tests |

### Applying

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | Applying connects as the owner login and does all its work on that one connection. It keeps the schema journal, `dbo.SchemaJournal` (see Tables), and creates that table itself when the database has none, after the checks of R12 have passed and before the first script. | ADR 0002 point 20; SK roadmap, section 7 row 9 | Tests |
| R12 | Before it changes anything, applying checks the script set against the journal. A database with no journal table has an empty journal. It stops, having changed nothing, when the script set is not in order (R3), or when the journal is not the beginning of the script set: its rows must be the scripts numbered 1 to k, for some k, each with the same file name and the same hash as the script of that number. Names and hashes are compared exactly, in code. It names every script that differs, with what the journal holds and what the set holds. | ADR 0002 point 20 | Tests |
| R13 | Applying then runs each script whose number is above the journal's highest, in order. A script is split into batches at every line that, apart from spaces and tabs, holds only `GO`, in any letter case, wherever that line stands. A batch with nothing but white space is not sent. A script's batches and its journal row are one transaction. The journal row holds the script's number, file name and hash, and the time read from the `TimeProvider` that applying was given, as a value with offset zero. | ADR 0002 point 20, ADR 0003 points 6, 8 and 9 | Tests |
| R14 | When a batch fails, everything the script did is rolled back, no later script runs, and the scripts applied before it stay applied. The failure names the script, the line on which the batch begins, and SQL Server's error number and message. | ADR 0002 point 20 | Tests |
| R15 | Applying holds an exclusive application lock in the database, owned by its connection, from before the checks of R12 until it has finished. A second run waits for the lock, for at most 60 seconds unless it was given another limit. If the lock is not free by then it stops, having changed nothing. | ADR 0002 point 20 | Tests |
| R16 | When no script is new, applying changes nothing: the picture of the database is the same before and after, and the report is empty. | ADR 0002 point 20 | Tests |
| R17 | Last, applying makes sure that each module login has a user in the database, named as the login, and that this user is a member of its module's role and of `schema_journal_reader` (R19). It creates only what is missing. It does this on every run, whether a script was new or not. If the server has no such login, applying fails and names the login; the scripts already applied stay applied. | ADR 0002 points 11 and 20 | Tests |
| R18 | Applying never connects as the administrator and never creates a login or a database. | ADR 0002 points 12 and 20 | Tests |

### The first script

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | `database/schema/0001_module_schemas_and_roles.sql`, owned by `database`, creates the module schemas `core`, `channels` and `payments`, and four roles. `core_module` may select, insert, update and delete anywhere in `core`; `channels_module` the same in `channels`; `payments_module` the same in `payments`. `schema_journal_reader` may select from `dbo.SchemaJournal` and has no other right. The script names no login and no user. Its text is under Tables. | ADR 0002 points 11 and 16; SK roadmap, section 7 row 9 | Tests |
| R20 | After provisioning and applying, a module login can read and write the tables of its own module schema and can read the schema journal. It can do nothing else: it cannot read or write in another module schema, write to the journal, or create, alter or drop any object. | ADR 0002 points 9 to 11 and 32 | The database; tests |

### Reset

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | Reset drops the database and builds it again: under the lock of R10 it ends every connection to the database and drops it, if it exists; then it provisions; then it applies. It drops no login. It needs the administrator's connection string, and without one it does nothing. It is for the local machine only: a configuration for the VPS never holds an administrator's connection string. Two things ask for it: the AppHost, when it is started with `--reset` (SK3 R17), and a mock run, which stops both hosts first ([MG7](mg7-the-mock-run-by-one-command.md) R10). | ADR 0002 points 12 and 37; SK roadmap, section 7 row 10 | Tests; the VPS configuration |

### `Testing`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | `Testing` is `tests/Testing/MyBank.Testing.csproj`, a library with no tests. It references `SchemaApplicator`, and provisions and applies through it, in process, with the carried set and the real names of the four logins. It depends on no test framework. | ADR 0001 point 46, ADR 0002 points 25 and 27 | Review |
| R23 | A test project's run has one **test server**. When the environment variable `MYBANK_TEST_SQLSERVER` holds a connection string, that is the server, and `Testing` starts nothing. When the variable is not set or is empty, `Testing` starts one SQL Server container for the run with Testcontainers: the image that `database/sqlserver-image` names, an administrator's password made at random for that run, and `MSSQL_MEMORY_LIMIT_MB` set to `4096`. Either way `Testing` waits until the server answers, for at most 120 seconds. | ADR 0002 points 3, 25 and 26 | Tests |
| R24 | `database/sqlserver-image` is one line of text: `mcr.microsoft.com/mssql/server:2022-latest`. It is the only place where the image is named. `Testing`, the scripts of R28 and R29, and the AppHost (SK3 R16) read it. | ADR 0002 point 3 | Tests; review |
| R25 | On a test server the passwords of the four logins are worked out from the administrator's password, by a fixed calculation that gives a password SQL Server's policy accepts. Every run on one server therefore uses the same four, and none is stored anywhere. A connection string that `Testing` hands out is the administrator's with the user, the password and the database replaced, and every other setting kept. | ADR 0002 points 9, 26 and 29 | Tests |
| R26 | `Testing` hands out **test databases**. Each is named `MyBankTest_` and a random suffix, is provisioned, and has the carried set applied. A run has one shared test database, made when it is first asked for and the same every time after. A test may ask for a fresh one, which is dropped as soon as the test lets it go. A fresh one may be asked for empty: provisioned, with no script applied. Every other test database of a run, the shared one too, is a copy of one **template database**: when the first is asked for, `Testing` provisions a database, applies the carried set to it, backs it up once to the server's data folder under its own name with `.bak` after it, and drops it; each test database is then restored from that backup under its own name, and given back to the owner login. A copy differs from a database that was provisioned and applied to in nothing that provisioning or applying looks at. For a test database `Testing` gives a connection string for each module login and one for the owner login. Tests connect as the module logins; the owner's is for fixtures and for running the applicator. | ADR 0002 points 25, 28 and 29 | Tests |
| R27 | When a run ends, `Testing` drops every database it made that still exists, deletes the backup of its template, and removes a container it started. The test project ends the run from a fixture of its own that runs once, after its last test. `Testing` also gives fixtures the administrator's connection string, for a test that has to make and drop names of its own. | ADR 0002 point 30 | Tests |

### The test server and CI

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R28 | `tests/test-server/start.sh` gives a developer's machine a test server that stays up between runs. It makes the container `mybank-test-sqlserver` if there is none: the image of R24, an administrator's password made at random when the container is made, `MSSQL_MEMORY_LIMIT_MB` set to `4096`, or to `16384` on tmpfs (R29), the port published on `127.0.0.1` only, at `14330` or at the value of `MYBANK_TEST_SQLSERVER_PORT`, and a restart policy that brings it back after a reboot. If the container exists, the script starts it when it is stopped and changes nothing else. It writes the server's connection string, and nothing else, to standard output: the value for `MYBANK_TEST_SQLSERVER`. `tests/test-server/remove.sh` removes the container and every database in it. | ADR 0002 point 26; SK roadmap, section 7 row 11 | By hand; CI's runs (R30) |
| R29 | When `MYBANK_TEST_SQLSERVER_TMPFS` is `1` as the container is made, `start.sh` builds and runs an image of its own in place of the pinned one: the pinned image with a small library, `tests/test-server/tmpfs/nodirect.c`, loaded before every other, that takes the `O_DIRECT` flag off each call that opens a file and changes nothing else. All of the server's files are then on a tmpfs of at most 8 GB, and SQL Server may use 16 GB beside it: one such server carries every test project of a run at the same time. The library is written in this repository. Microsoft does not support this. It holds test data only, and it is never used in CI or for a database that is kept. | ADR 0002 point 26; SK roadmap, section 7 row 11 | By hand |
| R30 | In CI the job of each group of tests (SK1 R11) starts one test server before it runs them, by running `start.sh`, and puts what the script writes into `MYBANK_TEST_SQLSERVER` for the steps that follow, masked in the job's log. It never sets `MYBANK_TEST_SQLSERVER_TMPFS`. This adds a step to SK1 R11 and changes nothing else in it. | ADR 0002 point 26; SK roadmap, section 5 | The workflow's own runs |

### Script tests

The script tests read the files of a folder of scripts without a database. They read SQL with Microsoft's parser for Transact-SQL (`Microsoft.SqlServer.TransactSql.ScriptDom`), in its SQL Server 2022 form, and not by matching text.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R31 | A broken rule is reported as a failure that names the script file, the line, what was found, and the ADR point it breaks. A check reports every failure it finds, not only the first. A script the parser cannot read is a failure. The script tests run every check of R32 to R38 on `database/schema/` and expect no failure. | ADR 0002 point 31 | Script tests |
| R32 | **Files.** The folder is in order (R3) and holds only schema scripts (R2). The first line of a script is `-- owner: <owner>`, and the owner is `Core.Ledger`, `Core.Products` (since [PE1](pe1-products.md) R2), `Core.Accounts`, `Core.Interest` (since [PE2](pe2-accrual-and-interest-payment.md) R5), `Core.Eod` (since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R2), `Channels`, `Payments` or `database`. | ADR 0002 points 14 and 16 | Script tests |
| R33 | **Statements a script does not hold.** No statement creates, alters or drops a stored procedure, a function or a trigger. There is no `USE`, no statement that creates, alters or drops a database, and no `BACKUP` or `RESTORE`. There is no `EXECUTE`: SQL built at run time would hide from every check here. There is no `BEGIN TRANSACTION`, `COMMIT` or `ROLLBACK`: the transaction belongs to the applicator (R13). No statement creates or alters a login or a user or changes who is a member of a role, and none of the four real login names appears anywhere in a script. | ADR 0002 points 11 and 17 | Script tests |
| R34 | **Names.** Every table, view or other object in a schema is named with its schema. No script names anything in `dbo`, except that a script of `database` may grant a right on `dbo.SchemaJournal`. The name of a table, of a view and of a column begins with a capital letter and holds only letters and digits. Every constraint and every index has a name. A primary key is `PK_<Table>`. The others begin with their kind and their table, and then say what they cover: `FK_<Table>_`, `UQ_<Table>_`, `CK_<Table>_`, `DF_<Table>_`, `IX_<Table>_`. | ADR 0002 point 17 | Script tests |
| R35 | **Ownership.** A script of `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Interest` or `Core.Eod` names objects in `core` only, a script of `Channels` in `channels` only, a script of `Payments` in `payments` only. Only a script of `database` creates a schema or a role, and such a script creates no table and no view. A table belongs to the owner of the script that creates it. Every table a script names, in any statement, belongs to that script's owner. The two exceptions are the table a foreign key points to (R36), and `dbo.SchemaJournal` in a grant of a script of `database` (R34). A script of a project grants and denies only to its own module's role. | ADR 0001 point 20, ADR 0002 points 11, 16 and 17 | Script tests |
| R36 | **Foreign keys.** A foreign key points to a table in the schema of its own table. Inside `core`, it points to a table of its own project, or of a project that its own may reference by ADR 0001 point 5: from `Core.Products` to `Core.Ledger`, from `Core.Accounts` to `Core.Products` and to `Core.Ledger`, from `Core.Interest` to each of the three, and from `Core.Eod` to each of the four. Every other direction is a failure (as [PE1](pe1-products.md) R2, [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R2 and [PE2](pe2-accrual-and-interest-payment.md) R5 have it; before them there were two projects, and one direction). | ADR 0001 points 17 and 34, ADR 0002 points 17 and 34 | Script tests |
| R37 | **Types.** No script names the types `datetime`, `datetime2`, `smalldatetime`, `float`, `real`, `money` or `smallmoney`, for a column or anywhere else. Beside this rule, [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R12 checks text columns, and CH2 R13 checks each model against the database. | ADR 0003 point 8, ADR 0004 point 14, ADR 0002 point 31 | Script tests |
| R38 | **The server's clock.** No script calls `GETDATE`, `GETUTCDATE`, `SYSDATETIME`, `SYSUTCDATETIME` or `SYSDATETIMEOFFSET`, or names `CURRENT_TIMESTAMP` or `CURRENT_DATE`, in a default, a computed column or anywhere else. This list is kept with the test. SK4 R6 keeps the same list for literals in code, in `Architecture.Tests`; a change to one list is a change to the other, in the same change. | ADR 0002 point 17, ADR 0003 point 9 | Script tests |
| R39 | The carried set, applied to an empty test database, gives a database whose journal names every script of the set. Applied again, it changes nothing (R16). | ADR 0002 point 31 | Script tests |

The checks are code in `SchemaApplicator.Tests`. No project under `src/` holds them, and `SchemaApplicator` itself does not use the parser.

What these rules do not see:

- **A script changed after it reached `master`** (ADR 0002 point 15). A fresh database takes the changed text without complaint, so no test here and no run of CI notices. The first database that had applied the earlier text refuses it (R12): a developer's local database, and the VPS.
- **Meaning.** That a table name is singular, that a constraint's name says what it really covers, that a number which must have no gaps is not an `IDENTITY` or a `SEQUENCE`, and that a script inserts reference data and never business data (ADR 0002 point 17) are for review.
- **Text columns.** That text is `nvarchar` and a currency code `char(3)` in the binary collation (ADR 0002 point 8, ADR 0004 point 12) is checked by CH2 R12, in the same script tests.
- **Which core project owns a table** is read here from the scripts alone. That a project's code maps and names only its own tables is the check of ADR 0002 point 33: CH2 R13 checks what each `DbContext` maps, in these script tests, and CH2 R14 checks the literals of code, in the architecture test.
- **A `GO` line inside a comment or a string.** The applicator splits there (R13) and the parser does not. Such a script fails when R39 applies it.
- **A database left behind by a run that was killed.** It stays on a test server that is kept, until `remove.sh` is run. A server on tmpfs loses everything when its container stops.
- **Whether a login of another name can reach the database.** R20 is about the four logins. An administrator of the instance can read everything (ADR 0002, Consequences).

## Tables

### `dbo.SchemaJournal`

Created by the schema applicator, not by a script (R11). One row for each script applied.

| Column | Type | Null | Holds |
|---|---|---|---|
| `Number` | `int` | No | The script's number. The primary key, `PK_SchemaJournal`. |
| `Name` | `nvarchar(100)` | No | The script's file name, with `.sql`. |
| `Hash` | `binary(32)` | No | The script's hash (R3). |
| `AppliedAt` | `datetimeoffset` | No | When the script was applied: the applicator's own time, passed in as a value, with offset zero. |

No row is ever updated or deleted. Only the applicator writes to the table. A module login reads it through `schema_journal_reader`; that is how a host will check it when it starts (SK3).

### `0001_module_schemas_and_roles.sql`

```sql
-- owner: database
-- The module schemas, a role for each, and the role that may read the schema journal
-- (ADR 0002 points 11 and 16).

CREATE SCHEMA core AUTHORIZATION dbo;
GO
CREATE SCHEMA channels AUTHORIZATION dbo;
GO
CREATE SCHEMA payments AUTHORIZATION dbo;
GO

CREATE ROLE core_module AUTHORIZATION dbo;
CREATE ROLE channels_module AUTHORIZATION dbo;
CREATE ROLE payments_module AUTHORIZATION dbo;
CREATE ROLE schema_journal_reader AUTHORIZATION dbo;

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::core TO core_module;
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::channels TO channels_module;
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::payments TO payments_module;

GRANT SELECT ON dbo.SchemaJournal TO schema_journal_reader;
```

`CREATE SCHEMA` has to be the first statement of its batch, so the script needs its `GO` lines. The journal table exists before this script runs (R11), so the last grant has something to name.

| Login | User in the database | Member of |
|---|---|---|
| `mybank_owner` | `dbo`, as the owner of the database | Nothing more |
| `mybank_core` | `mybank_core` | `core_module`, `schema_journal_reader` |
| `mybank_channels` | `mybank_channels` | `channels_module`, `schema_journal_reader` |
| `mybank_payments` | `mybank_payments` | `payments_module`, `schema_journal_reader` |

The users and the memberships are made by applying (R17), not by a script.

## Test list

Tests are in two projects. `SchemaApplicator.Tests` holds the tests of the applicator and the script tests; from SK3 on it also holds the tests of the start-up check. `Testing.Tests` holds the tests of `Testing`. Both get their server from `Testing` (R23), as does every later test project that needs a database, `Hosts.Tests` among them.

**Names of a test's own.** The four real logins exist once on a server, and every run on that server shares them. So a test of provisioning, applying or reset does not touch them. It makes names of its own: a database `MyBankTest_<suffix>` and four logins named `mybanktest_<suffix>_owner`, `_core`, `_channels` and `_payments`, with passwords of its own. It works as the administrator, whose connection string `Testing` gives it, and drops whatever exists under those names when it ends. The tests that use the real logins are those of the command (R4 to R6), of `Testing`, and those that work in a database `Testing` gives (R26), such as the test of the real scripts (R39) and, from SK3 on, the tests of the start-up check and of the hosts. They only ever find the real logins or create them, and never change or drop them.

**Case sets.** A check is proved against a case made to break it (SK roadmap, principle 4). A case is a script set that the test writes in code or keeps as files beside the tests. No case is kept in `database/schema/`.

- **The small set**: three scripts, each creating one table. The tests of applying use it and change it. It creates no role, and applying gives each module login its role memberships (R17), so a test that applies it first creates the four roles of R19 as the owner login.
- **The full set**: five scripts that break no rule of R32 to R38 and use everything those rules allow. `0001` is the text of the real first script. `0002`, owned by `Core.Ledger`, creates a table with a primary key, a unique constraint, a check, a default and an index, and columns of the types `date`, `datetimeoffset` and `decimal`. `0003`, owned by `Core.Accounts`, creates a table with a foreign key to the table of `0002`, and a view over its own table. `0004`, owned by `Channels`, creates a table and denies update and delete on it to `channels_module`. `0005`, owned by `Payments`, creates a table and inserts two rows of reference data. A case of the script tests changes one thing in the full set, and its test expects exactly the failures listed for it and no other.

### R2, R3 Scripts and script sets

- The carried set holds the files of `database/schema/`: the same names, the same bytes, and nothing more.
- `0001_a.sql`, `0002_a_b2.sql` are names of the right form. `1_a.sql`, `0001-a.sql`, `0001_A.sql`, `0001_a__b.sql`, `0001_.sql`, `0001_a.SQL`, `0001_a.txt` and a name of 101 characters are not.
- The same text with LF and with CR LF has one hash. A changed character gives another hash. So does a line added at the end.
- A set numbered 1, 2, 3 is in order. A set numbered 1, 3 is not, and the failure names the missing number. A set with two scripts numbered 2 is not, and the failure names both files. A set that starts at 2 is not. An empty set is in order.

### R7 to R10 Provisioning

- On a server with none of the four logins and no such database, provisioning creates all five. The report lists them.
- Each login can then log in with its password. The owner login is the owner of the database. No login is a member of a server role.
- The database has the collation of R8, `READ_COMMITTED_SNAPSHOT` on, `ALLOW_SNAPSHOT_ISOLATION` on and the recovery model `SIMPLE`.
- A password that holds a single quote and a closing bracket works.
- A second run gives back an empty report and changes nothing.
- A login that exists is left alone: provisioning again with another password for it, the old password still logs in and the new one does not.
- A database that exists with another collation is refused; the failure names the collation; the database is as it was. The same for `READ_COMMITTED_SNAPSHOT` off, for `ALLOW_SNAPSHOT_ISOLATION` off, for another recovery model, and for another owner.
- A database with two differences is refused with both named.
- Two runs started together, for the same names, both succeed, and each thing was created once.
- No password appears in a report or in a failure.

### R11 to R16 Applying

Each test starts from a database provisioned under names of the test's own.

- On a database with no journal, applying the small set creates `dbo.SchemaJournal` with the columns under Tables, and applies the three scripts in order. Each journal row holds the number, the file name, the hash, and the time of the test's `TimeProvider` with offset zero. The report lists the three scripts.
- With a fourth script added to the set, a second run applies only the fourth. The first three rows are as they were.
- **Batches.** A script whose second batch must be first in its batch (`CREATE SCHEMA` after a `GO` line) is applied. `go`, `Go` and a `GO` line with spaces and tabs around it split. A script that ends with a `GO` line, and one with two `GO` lines in a row, are applied. A line that holds `GO` and more (`GOTO`, `-- GO`, `GO 2`) does not split.
- **Refusals (R12).** Each of these stops the run with nothing changed: the picture is the same, and a new script in the set was not applied.
  - The set is not in order.
  - The journal holds a script numbered above the last of the set.
  - A script's file name differs from the journal's for its number.
  - A script's hash differs from the journal's. The failure names the script.
  - A row is missing from the middle of the journal.
  - Two scripts differ. Both are named.
- A set that is not in order, applied to a database with no journal, creates no journal.
- **A script that fails (R14).** In a set of three, the second script has two batches and its second batch fails. The first script stays applied. Nothing of the second script exists, its first batch included, and it has no journal row. The third script was not run. The failure names the second script, the line on which its second batch begins, and SQL Server's error number.
- **The lock (R15).** While the test holds the lock on another connection, a run with a limit of one second stops with nothing changed, and its failure says the lock is held. Two runs started together on a database with no journal both succeed, and the journal holds each script once.
- **No new script (R16).** A second run with the same set gives back an empty report, and the picture is the same.

### R17, R18 Users and memberships

Each test applies the full set to a database provisioned under names of the test's own.

- After applying, each module login has a user named as the login. Each user is a member of its module's role and of `schema_journal_reader`, and of no other role. The report lists the three users and the six memberships.
- A user that exists without one of its memberships gets it. Nothing else changes.
- A second run adds nothing.
- When one module login does not exist on the server, applying fails and names it. The five scripts stay applied.
- Applying succeeds when it is given the owner's connection string and nothing else (R18).

### R19, R20 The first script and what a module login can do

On the full set, applied under names of the test's own, and connected as each module login in turn:

- The three module schemas and the four roles exist.
- The login can insert into, select from, update and delete from the table of its own module. For `channels` the update and the delete are refused, because the case denies them; the insert and the select work.
- A select from a table of another module schema is refused. So is an insert into one.
- A select from `dbo.SchemaJournal` works. An insert into it, an update of it and a delete from it are refused.
- `CREATE TABLE` in its own module schema is refused. So are `ALTER TABLE` and `DROP TABLE` on its own module's table, and `CREATE SCHEMA`.
- `core_module` has the same rights for the tables of both core projects.

### R21 Reset

- A database whose journal the set would refuse (a changed hash) is reset. Afterwards the journal is the script set, and a table that existed only in the old database is gone.
- Reset succeeds while another connection is open on the database. That connection is ended.
- Reset of a database that does not exist builds it.
- The four logins are the same before and after: none was dropped or made again.

### R4 to R6 The command

The tests call the command's entry point in process, with arguments, an environment and two writers of their own. Where a database is needed they use a fresh test database from `Testing`, so the real logins already exist.

- No argument, two arguments and an unknown verb each exit with `2`, with the three verbs named on standard error.
- `apply` without `ConnectionStrings__Owner` exits with `2` and names the variable. So does `provision` without any one of the five, and `reset` without `ConnectionStrings__Admin`.
- Each of these exits with `2`: a connection string for `mybank_core` whose user is another name; one with no password; four connection strings that name two databases; the database `master`.
- `apply` on an empty test database exits with `0` and writes one line for each script. A second `apply` exits with `0` and writes that nothing was changed.
- `apply` on a database whose journal is refused exits with `1`, and standard error names the script.
- `provision` on a test database exits with `0` and writes that nothing was changed.
- `reset` on a test database exits with `0`, and the database is built again.
- In every test above, neither writer holds a password or a connection string.

### R22 to R27 `Testing`

- Given a connection string as the value of the variable, `Testing` uses that server and starts no container.
- Given no value, and given an empty one, `Testing` starts a container. It runs the image that `database/sqlserver-image` names, with `MSSQL_MEMORY_LIMIT_MB` at `4096`, and it answers. When the run is ended the container is gone. This test starts a server of its own only when the run's own server came from the variable; otherwise it looks at the run's own.
- A server that does not answer within the limit is a failure that says so, and holds no password.
- The four passwords worked out from one administrator's password are the same every time. Another administrator's password gives four others. No two of the four are equal.
- A connection string handed out keeps the settings of the administrator's (`TrustServerCertificate`, for one) and differs in the user, the password and the database.
- The shared test database is named `MyBankTest_` and a suffix. It has the settings of R8, and its journal is the carried set. Asked for twice, it is the same database.
- A fresh test database is another database than the shared one. Two fresh ones differ. When the test lets one go, it no longer exists on the server.
- A fresh test database asked for empty has no journal table and no module schema.
- A connection as each module login to a test database works, and the server reports that login as the one connected. `CREATE TABLE` is refused on it.
- Two test databases on one server share the four logins: the second is made without creating one.
- The shared test database and two fresh ones, asked for at the same time, are copies of one template: their journals say that each script was applied at the same instant.
- A fresh test database has the settings and the owner of R8. Provisioning it again and applying the carried set again both give back an empty report.
- When a run is ended, every database it made is gone from the server, and so is the backup of its template. A database that a test had already dropped is not an error.

### R31 to R38 Script tests

The full set has no failure. Each case below changes one thing in it. Every test checks the failure's four parts: the file, the line, what was found, the ADR point.

- **R31.** A case with two broken rules reports both. A script with a syntax error is a failure that names its line. `database/schema/` has no failure.
- **R32 Files.** A file named `0006-extra.sql`. Two scripts numbered `0003`. No script numbered `0004`. A file `notes.txt` in the folder. A subfolder. A script with no owner line. An owner line on the second line. The owner `Reporting`. The owner `Core.Tax`. The owner `core.ledger`.
- **R33 Statements.** `CREATE PROCEDURE`. `CREATE FUNCTION`. `CREATE TRIGGER`. `USE`. `ALTER DATABASE CURRENT SET RECOVERY FULL`. `EXEC sp_rename`. `EXECUTE` of a string. `BEGIN TRANSACTION` with `COMMIT`. `CREATE USER`. `ALTER ROLE core_module ADD MEMBER`. A grant to `mybank_core`.
- **R34 Names.** `CREATE TABLE Thing`, with no schema. A foreign key to a table named without its schema. `CREATE TABLE dbo.Thing`. A table `core.posting_line`. A column `account_id`. A primary key with no name. A primary key named `PK_Other`. A default with no name. A foreign key named `FK_Posting`. An index named `Index1`. In a script of `Core.Ledger`, a grant on `dbo.SchemaJournal`.
- **R35 Ownership.** A script of `Channels` that creates `payments.Thing`. A script of `Core.Ledger` that creates a schema. A script of `Payments` that creates a role. A script of `database` that creates a table. A script of `Core.Accounts` that adds a column to the table of `Core.Ledger`. A script of `Core.Accounts` that inserts into that table. A view of `Core.Accounts` that reads that table. A script that alters a table no script creates. A script of `Channels` that grants on its own table to `core_module`. Of `Core.Products` (PE1 R2): a script that creates a table in `core` is not a failure; one that creates a table in `channels`, and one that denies a right to `channels_module`, are. Of `Core.Eod` (PE3 R2): a script that creates a table in `core` is not a failure, and one that creates a table in `channels` is. Of `Core.Interest` (PE2 R5): the same three as of `Core.Products`.
- **R36 Foreign keys.** A foreign key from the `channels` table to the `payments` table. A foreign key from the table of `Core.Ledger` to the table of `Core.Accounts`. The foreign key of the full set, from `Core.Accounts` to `Core.Ledger`, is not a failure. Nor is one from `Core.Products` to `Core.Ledger`, or from `Core.Accounts` to `Core.Products`; one from `Core.Products` to `Core.Accounts`, and one from `Core.Ledger` to `Core.Products`, are (PE1 R2). One from `Core.Eod` to each core project below it is not, and one from `Core.Ledger` or `Core.Accounts` to `Core.Eod` is (PE3 R2). One from `Core.Interest` to each core project below it, and one from `Core.Eod` to `Core.Interest`, are not; one from `Core.Ledger` or `Core.Accounts` to `Core.Interest` is (PE2 R5).
- **R37 Types.** A column of each of the seven types, one case each. A `CAST` to `float` in a check constraint.
- **R38 The server's clock.** A default of `SYSUTCDATETIME()`. A computed column that calls `GETDATE()`. A default of `CURRENT_TIMESTAMP`. An insert of reference data with `SYSDATETIMEOFFSET()`. A column named `GetDateOfBirth` is not a failure.

### R39 The real scripts

- The carried set, applied to an empty test database from `Testing`, leaves a journal that is the carried set. A second run gives back an empty report, and the picture is the same.

### R1, R24, R28 to R30

No automated test beyond those above. R1's reference is kept by SK1 R7. R28 and R29 are shown by hand, once on a developer's machine: the test suite passes against a server made by `start.sh`, and again against one made with `MYBANK_TEST_SQLSERVER_TMPFS=1`. R30 is shown by the workflow's first run after its step is added, and by the closing demo of the roadmap.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one. Until step 16, CI has no test server of its own, and its test projects each start a container (R23).

1. **Wiring: the projects.** `SchemaApplicator` with an entry point that exits with `2`, `Testing`, `SchemaApplicator.Tests` and `Testing.Tests` with no test, their packages, the solution, and `database/sqlserver-image`.
2. **The test server** (R23, R24, and R27 for a container). Red, then green.
3. **Scripts and script sets** (R3). Red, then green.
4. **Provisioning** (R7 to R10). Red, then green.
5. **Applying new scripts** (R11, R13, R14, R16). Red, then green.
6. **What applying refuses** (R12). Red, then green.
7. **The lock** (R15). Red, then green.
8. **The first script, users and memberships** (R2, R17 to R20). The script `0001`, the full set, and the tests of what a module login can do. Red, then green.
9. **Reset** (R21). Red, then green.
10. **Test databases** (R25, R26, and the rest of R27). Red, then green.
11. **The command** (R4 to R6). Red, then green.
12. **The real scripts** (R39). The test is written and passes at once: it is the script tests' test of the real folder, as SK1 has one of the real repository.
13. **Script tests: files and statements** (R31 to R33). Red, then green.
14. **Script tests: names, ownership and foreign keys** (R34 to R36). Red, then green.
15. **Script tests: types and the server's clock** (R37, R38). Red, then green.
16. **Wiring: the test server on a developer's machine, and CI** (R28, R30). `start.sh`, `remove.sh`, and the new step of the workflow, with a run that passes.
17. **Wiring: the tmpfs image** (R29). The image and its library, shown by hand.
18. **Wiring: how to work.** The root `README.md` says that the tests need Docker, how to start and remove the test server, what `MYBANK_TEST_SQLSERVER` and `MYBANK_TEST_SQLSERVER_TMPFS` do, and that a full run without the variable starts one SQL Server container for each test project that needs a database.

Packages used: `Microsoft.Data.SqlClient` in `SchemaApplicator` and `Testing`; `Testcontainers.MsSql` in `Testing`; `Microsoft.SqlServer.TransactSql.ScriptDom` in `SchemaApplicator.Tests`; and the four test packages of SK1 in both test projects. Each is at its latest stable release when step 1 is committed.

When SK2 lands, the tracking table of the SK roadmap and "Current work" in [../README.md](../README.md) are updated in the same change.
