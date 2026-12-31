---
title: Database and schema management
status: accepted
language: en
created: 2026-12-17
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# Database and schema management

## Context

ADR 0001 gave the bank one database, with a module schema for each module that keeps data (`core`, `channels`, `payments`), and three rules about it: a module reads and writes only its own module schema (ADR 0001 point 34); a database transaction never spans two module schemas (ADR 0001 point 35); inside the new core, each table belongs to one core project (ADR 0001 point 20). It left to this ADR the engine, how the schema is built and changed, how tests get a database, where the schema applicator lives, and how those three rules are checked.

Two things were agreed before this ADR (see [../overview.md](../overview.md), sections 4.1 and 6): the schema is a set of numbered SQL scripts in `database/schema/`, applied by a schema applicator, with no EF migrations, `EnsureCreated` or `EnsureDeleted`; and backup, restore and reset touch only the bank's own database.

Six facts shape the decision:

- **Memory on the VPS is short, and a SQL Server instance already runs there** for other systems. A second database server would cost memory the VPS does not have. A database on the existing instance costs almost nothing.
- **The ledger's rules are the ones that must never break.** It only appends, and every posting balances. Code keeps both. The database can also keep the first, if the login the code connects as is not allowed to update or delete a posting.
- **A boundary that nothing checks wears away** (ADR 0001, Context). Points 34 and 35 of ADR 0001 are about the database, so the database is the best place to check them.
- **Use cases are tested against a database** from the first use case on (ADR 0001 point 15). Those tests are only worth having if the database is the one that runs on the VPS: the same engine, the same scripts, the same rights.
- **The VPS is treated as production** ([../overview.md](../overview.md), section 4.7). Its database is never reset. The way back is a backup.
- **Fineract's database is not the bank's.** Nothing in this ADR applies to it. LG1 decides how it is backed up.

This ADR settles the engine and where it runs; the database's name and settings; the logins and their rights; the rules for schema scripts; the schema applicator; how code reaches the database; how tests get a database; how points 20, 34 and 35 of ADR 0001 are checked; and backup, restore and reset.

It does not settle the types for money (ADR 0004) or for dates and times (ADR 0003), any table (specs), or the backup schedule on the VPS (CO1).

## Decision

### Engine

1. The bank's database runs on **SQL Server 2022 or later**. Schema scripts and code use no feature added after SQL Server 2022.
2. They also use no feature that the Express edition lacks, so the edition of an instance does not matter to the bank. In particular there are no SQL Server Agent jobs: scheduled work belongs to `bank-worker` (ADR 0001 point 23).
3. Locally and in tests, SQL Server runs from its official Linux container image. The image is pinned once in the repository to the same major version as the instance on the VPS: `mcr.microsoft.com/mssql/server:2022-latest`, the image that instance runs from.

### Where the database runs

4. The bank has one database, named `MyBank`, both on the local machine and on the VPS. Databases made for tests have other names (point 28).
5. On the VPS, `MyBank` is on the SQL Server instance that already runs there for other systems. The bank does not start, configure or upgrade that instance. It reaches the instance through configured connection strings, like any service it does not own.
6. On any instance, the bank adds its own database and logins (point 9) and nothing else. It changes no setting of the whole instance, and uses no cross-database query, linked server or other object outside its database. So the bank can move to an instance of its own: restore a backup there, provision its logins, and change its connection strings.
7. Locally, the AppHost starts a SQL Server container for the bank alone, with a data volume, so that the local database survives a restart, and with the limit on its memory that a test server has (point 26). No other system uses this container. Before it starts the hosts, the AppHost runs the schema applicator (point 19) to completion, first provisioning and then applying. When it is asked for a reset (point 37), it runs the applicator's reset in their place. The passwords of the container's administrator and of the four logins are made at random on the developer's machine and kept there, outside the repository.

### Database settings

8. These are set when the database is created (point 12), not by schema scripts:
   - **Collation `Latin1_General_100_CI_AS_SC`**, named explicitly so that the database does not take the instance's default. Text is stored as `nvarchar`, except a currency code, which is `char(3)` in the binary collation (ADR 0004 point 12). A column holding an identifier that must match exactly, such as one a client supplies, declares the binary collation `Latin1_General_100_BIN2` in its script. `nvarchar(n)` counts UTF-16 code units, and a character outside the basic plane takes two, so a column for a text of at most n characters, counted as ADR 0006 point 58 counts them, is `nvarchar(2n)`.
   - **`READ_COMMITTED_SNAPSHOT` on.** A read does not wait for a writer: it sees the last committed version of a row. Sometimes code must read the latest row and stop others from changing it until it commits, for example to take the next sequence number. Such code takes an explicit lock (points 39 and 41), and the spec that needs one says so.
   - **`ALLOW_SNAPSHOT_ISOLATION` on.** A read that needs one consistent picture over several statements can then run in a `SNAPSHOT` transaction (point 40).
   - **Recovery model `SIMPLE`.** A restore returns the database to a full backup. There is no restore to a point in time.

### Logins and rights

9. The bank has four logins on an instance. Their names are fixed. Their passwords are configuration and never enter git. `mybank_owner` is the **owner login**. The other three are **module logins**.

   | Login | Who connects as it | Rights |
   |---|---|---|
   | `mybank_owner` | The schema applicator, backup and restore | Owner of `MyBank`. No right in any other database, and no server role. |
   | `mybank_core` | The new core | Read and write in the `core` module schema only, and read the schema journal (point 21). |
   | `mybank_channels` | The channel layer | Read and write in the `channels` module schema only, and read the schema journal (point 21). |
   | `mybank_payments` | The payments module | Read and write in the `payments` module schema only, and read the schema journal (point 21). |

10. A module connects only as its own module login, with a connection string of its own. So a host or a command has one connection string for each module it composes. Both hosts compose the same modules (ADR 0001 point 23), so both hold the same three, from the solution skeleton on: until a module is composed, its connection string serves the start-up check (point 21) and the host's health check. A module login cannot create, alter or drop anything. Neither a host nor the migration tool has the owner login's password or an administrator's: a host that finds either connection string in its configuration does not start.
11. Rights are granted by schema scripts, to one database role per module schema, and each module login is a member of its module's role. A role may read and write anywhere in its module schema. A schema script names roles, never logins, and a script owned by a project grants and denies only to its own module's role. One more role may read the schema journal and nothing else in `dbo`, and every module login is a member of it (point 21). That is the only right a module login has outside its own module schema.
12. **Provisioning** creates the database with the settings of point 8, creates the four logins, and makes the owner login the owner of the database. It creates only what is missing: it drops and replaces nothing. A database that already exists is checked and not changed: if a setting of point 8 or its owner differs, provisioning stops and says which. It is the only step that needs an administrator of the instance. Locally and in tests it runs automatically, with the container's administrator. On the VPS it is run once, by hand, with an administrator credential that the bank does not keep in its configuration. The steps are in the CO1 runbook.
13. Some tables are append-only by their spec: postings, posting lines, statement entries, and the records of what a payment instruction was and what it was answered (ADR 0005 point 50), for example. The script that creates such a table also denies update and delete on it to its module's role (`DENY`). So the ledger only appends because the database refuses anything else, not only because no code tries.

### Schema scripts

14. Schema scripts are in `database/schema/`, named `NNNN_short_title.sql`: a number of four digits, then a short title in lower case with underscores. Numbers start at `0001` and have no gaps and no repeats. A new script takes the next free number. If two branches take the same number, the branch that reaches `master` second renumbers its script before it merges.
15. A script on `master` never changes. Its text, name and number stay as they are, and it is never deleted. A mistake in it is put right by a new script. Before a script reaches `master` it may change; a local database that applied the earlier text is then reset (point 37).
16. The first line of a script names its owner: `-- owner: <owner>`. The owner is either the project whose tables the script creates or changes (`Core.Ledger`, `Core.Accounts`, `Channels`, `Payments`), or `database` for the objects that belong to no project: the module schemas and their roles. A script touches only its owner's objects. A table's owner never changes.
17. In a script:
    - Every name is qualified by its schema. No module object is in `dbo`. `dbo` holds only the schema journal (point 20).
    - Tables and columns are named in PascalCase, and table names are singular (`core.PostingLine`). Every constraint and index is named explicitly, by its kind, its table and what it covers (`PK_PostingLine`, `FK_PostingLine_Posting`, `IX_PostingLine_AccountId`), so that a later script can refer to it by name.
    - No foreign key crosses module schemas (ADR 0001 point 34). Inside `core`, a foreign key follows the direction of ADR 0001 point 17: it may point from a table of `Core.Accounts` to a table of `Core.Ledger`, never the other way.
    - There are no stored procedures, functions or triggers. Business rules are code (ADR 0001 point 14). The database helps keep them only through keys, constraints and rights. A view reads only its owner's tables.
    - No default, computed column or other expression reads the server's clock (`GETDATE()`, `SYSUTCDATETIME()` and the like). Dates and times come from the clock (ADR 0003), as values the code passes in.
    - `IDENTITY` and `SEQUENCE` can leave gaps, so neither is used for a number that must have none, such as a sequence number.
    - There is no `USE`, no database or instance setting, and no statement that SQL Server refuses inside a transaction.
    - There is no `EXECUTE`, because SQL built at run time hides from the script tests (point 31). There is no `BEGIN TRANSACTION`, `COMMIT` or `ROLLBACK`, because the transaction belongs to the schema applicator (point 20).
    - A script may insert the reference data that code needs in order to run. It never inserts, changes or deletes business data: postings, accounts, statement entries, payment instructions. Only the module that owns business data writes it.
18. There are no down scripts. A schema change is undone by a new script, or by restoring the backup taken before the change was applied (point 36).

### The schema applicator

19. The schema applicator is a project of its own, `SchemaApplicator`. It is a command that runs and exits, like the migration tool. Its assembly carries the scripts of `database/schema/`, so a build applies exactly the scripts it was built with. It references nothing under `src/`.
20. It does two jobs: provisioning (point 12), with an administrator's connection string; and applying, as the owner login. Applying works as follows:
    - It keeps a **schema journal**: a table in `dbo` with one row for each script applied, holding the number, the name, a hash of the text, and when the script was applied. Line endings do not count toward the hash.
    - Before it applies anything, it compares the scripts with the journal. It stops, having applied nothing, if a number repeats or is missing, if the journal names a script that the build does not have, or if a script's hash differs from the one in the journal.
    - It applies each new script in order, in one transaction together with the script's journal row. A script is split into batches at each line that holds only `GO`. If a script fails, its transaction rolls back, no later script runs, and the command exits with an error.
    - It holds a lock in the database while it works, so two runs cannot interleave.
    - When no script is new it changes nothing, so it is safe to run at any time.
    - Last, it makes sure that each module login has a user in the database, and that the user is a member of its module's role and of the role that may read the schema journal.
21. Only the schema applicator changes the schema: not a host, not the migration tool, not a test. The hosts do not run the applicator when they start. On the VPS a deploy stops both hosts, takes a backup, runs the applicator, and starts the new build. So a script has to work only with the build it ships in, not with the build before it. While the hosts are stopped the bank is unavailable, and a consumer treats that as a normal state. Each host, and the migration tool, makes a **start-up check**: before it starts, it compares the schema journal with the scripts its build carries, and it does not start unless the journal names exactly those scripts, with the same hashes. The check is part of `SchemaApplicator`, which knows the journal and carries the scripts. A host references `SchemaApplicator` for this check and uses nothing else of it. The check reads the journal as each module login the host holds (point 10), and changes nothing.

### How code reaches the database

22. Modules reach the database through EF Core, on `Microsoft.Data.SqlClient`. Each project that owns tables (point 16) has one `DbContext`, which maps only that project's tables, in its module schema. The model describes the tables that the schema scripts create; it never creates or changes them. There are no EF migrations, and neither `EnsureCreated` nor `EnsureDeleted` is called.
23. Reads and writes use LINQ. An update or delete of many rows at once uses `ExecuteUpdate` or `ExecuteDelete`. SQL is written by hand only where LINQ cannot say what is needed: a read that takes an explicit lock (taking the next sequence number, for example), an application lock (`sp_getapplock`) that keeps one piece of work from running twice at once, or a query that LINQ translates badly. It is run through EF Core (`FromSql`, `SqlQuery`, `ExecuteSql`). Business rules stay in code even in work over many rows: EOD over every account, for example, reads accounts in pages, computes in domain code and writes in batches. A rule is never moved into SQL for speed. Hand-written SQL is a constant string in the code that runs it, beside the use case it serves (ADR 0001 point 13). Values are always passed as parameters. A schema, table or column name is never built at run time. Lazy loading is off: a query loads what it needs.
24. The plumbing is in `Platform`: opening a connection as a module login, and carrying one connection and one transaction from one core project's `DbContext` to the next (ADR 0001 point 21). A transaction belongs to one connection. The bank uses no distributed transaction.

### How tests get a database

25. A test that needs a database gets SQL Server, of the pinned version, provisioned and with every schema script applied by the schema applicator. No other engine, in-memory provider or stand-in for the database is used.
26. A test project uses the SQL Server named by the environment variable `MYBANK_TEST_SQLSERVER`: a connection string, with an administrator's credential, to a SQL Server used only for tests. CI starts one such server for the whole run and sets the variable, so that all test projects share it. On a developer's machine the variable names a test server that is kept running between runs, so that a run does not wait for SQL Server to start. When the variable is not set, a test project starts one SQL Server container for its own run, with Testcontainers.
    - On a developer's machine the test server may keep all its files on tmpfs, in memory, so that test runs do not write their databases to the disk. SQL Server opens its files with `O_DIRECT`, which tmpfs refuses, so this needs an image of its own: the pinned image (point 3) with a small library, kept under `tests/`, that removes the flag from the calls that open files. Microsoft does not support this. It is chosen by an environment variable, holds only test data, and is never used in CI or for a database that is kept.
    - The test server runs with a limit on its memory (`MSSQL_MEMORY_LIMIT_MB`, 4096 to start with) and, on tmpfs, a limit on the size of the tmpfs (8 GB to start with). Both are adjusted by measurement.
27. The code for this is in `Testing` (`MyBank.Testing`), a library under `tests/` that test projects reference. It is not a test project and holds no tests.
28. Each test project's run gets a database of its own, named with the prefix `MyBankTest_` and a unique suffix. Its tests create their own data with fresh ids and look only at that data, so they can run in any order and at the same time. A test that needs a database to itself (one that acts on every account, or moves the business date) asks for a fresh one, which is dropped as soon as the test ends.
29. Tests connect as the module logins, as the hosts do. Only the test fixtures and the schema applicator connect as the owner login. On a test server the passwords of the four logins are worked out from the administrator's password, so that every run on that server uses the same ones and none is stored. No rows are deleted between tests, and no test wraps a use case in a transaction that is rolled back afterwards.
30. When a run ends, the databases it created are dropped, and a container it started is removed. A run that is killed leaves its databases behind. On a test server that is kept they stay until the server is removed and made again.
31. The scripts have tests of their own. One applies every script to an empty database, then runs the applicator again and expects no change. Another reads the script files, without a database, and checks the rules of points 14 to 17 and the column types for dates and instants (ADR 0003 points 8 and 14). A third compares each `DbContext`'s model with the database the scripts built: every mapped table and column exists, with a matching type, length and nullability. The script tests also make the checks on amounts of ADR 0004 point 40.

### How the module boundaries are checked

32. The database keeps points 34 and 35 of ADR 0001. A module login has no right outside its own module schema but to read the schema journal (point 11), so a query that reaches into another module schema fails. A transaction cannot span two module schemas, because that would need two logins, and so two connections (point 24). Every test against a database checks this, because tests connect as module logins (point 29).
33. The architecture test checks ADR 0001 point 20. It reads from the schema scripts which project owns each table (point 16). It then fails when a project's `DbContext` maps a table that the project does not own, or when a string literal in the project's source names one in hand-written SQL. Because names in SQL are qualified by their schema (point 17) and hand-written SQL is constant (point 23), the second part is a match on text. Both parts also catch a reference across module schemas in code that no test runs. The check is built by the first spec that adds a table: before that there is no table and no `DbContext` to read (ADR 0001 point 44).
34. The script tests of point 31 check the foreign-key rules of point 17.

### Backup, restore and reset

35. Backup and restore act on the whole of `MyBank` at once. They never act on one module schema alone, on another database, or on the instance. They connect as the owner login, which, as the owner of `MyBank`, can back up and restore it and no other database.
36. On the VPS, a full backup is taken before every deploy (point 21) and before the real migration. Rollback is a restore of that backup ([../overview.md](../overview.md), section 4.7). The backup schedule, how long backups are kept, and where they are stored are decided in CO1.
37. A **reset** drops `MyBank` and builds it again by provisioning and applying. It is done only on the local machine. The database on the VPS is never reset.

### Transactions and locks

38. A transaction holds only reads, writes and calculation, and is kept short. Nothing inside it calls another system, the backend port or the network, or waits for anything else (ADR 0001 point 32). Work that crosses to another system is done in steps, each in its own transaction and each safe to repeat: record what is to be done; make the call, with a key that makes it idempotent; record the outcome.
39. Transactions run at `READ COMMITTED`, which point 8 turns into reads of the last committed version. Code that reads a row in order to write on the strength of what it read takes an update lock (`UPDLOCK`) on that row in the same transaction, so that a second writer waits until the first has committed. The check of an account's available balance and the debit it allows are made this way (ADR 0001 point 19): two debits to one account are made one after the other, and they cannot both pass a check against the same balance. Debits to different accounts do not wait for each other. Taking the next sequence number is another such case.
40. A read that needs one consistent picture across several statements, such as the trial balance or the comparison of the subledger with the GL, is one statement or runs in a `SNAPSHOT` transaction.
41. Locks are taken in one order: the business date lock (ADR 0003 point 22) first, then accounts in ascending order of their ids, then anything else. Two transfers in opposite directions between the same two accounts then wait for each other and do not deadlock.
42. When SQL Server ends a transaction as the victim of a deadlock, or a lock is not granted within its time-out, the use case is run again from its start, up to a small fixed number of times. That is safe because nothing in the transaction reached outside the database (point 38) and nothing was committed. If it still fails, the caller gets an answer that means "try again later". This is part of the plumbing in `Platform` (point 24).
43. Work over many accounts, EOD above all, is not one transaction. It works in pages, each in its own transaction, and what a page writes has a unique key (an account and a business date, for a day's interest), so that a run that stops and starts again does nothing twice. PE3 fixes the steps.

## Consequences

What this gives:

- The database itself keeps three of the rules that matter most: no module touches another's tables (ADR 0001 point 34), no transaction spans two modules (ADR 0001 point 35), and no append-only table is updated or deleted. Code that breaks one of them fails in a test against the database, as it would on the VPS.
- Tests run the same database as the VPS: the same engine and version, the same scripts applied by the same applicator, and the same logins.
- The journal shows which scripts a database has. Because each script's hash is in the journal, a changed script cannot slip through.
- One backup covers every module schema at the same moment, so a restore is consistent across modules.
- The bank can leave the shared instance with a backup, a restore and new connection strings (point 6).
- The schema is reviewed as SQL: the same SQL that runs.
- Ordinary reads and writes need no hand-written SQL and no hand-written mapping. The ownership check of point 33 reads the EF Core model, not text, for everything but hand-written SQL.

What it costs:

- Two debits to one account wait for each other (point 39). A deadlock or a lock time-out costs a second run of the use case (point 42).
- Four logins on the instance, and one connection string per module in each host and command. Provisioning needs an administrator of the instance, once per instance.
- SQL Server is heavy for tests. The image is large, a container needs 2 GB of memory or more, and it takes seconds to start. If several test projects run at the same time without a shared server (point 26), each starts its own container, which can use up a machine's memory. With a shared server and the limits of point 26, a run is expected to need 3 to 6 GB of memory at its peak: an estimate, to be measured once the PE tests exist.
- Each table is described twice: in its schema script and in the EF Core model. The two are kept in step by hand, and the test of point 31 finds where they differ.
- A mistake in hand-written SQL shows only when a test runs it against the database.
- Work over every account, EOD above all, has to be paged and batched in code and able to resume after a failure. Rows travel between the database and the host instead of being worked on where they lie. At this bank's size that costs little; at a real bank's size it is where speed is lost.
- A mistake in a script on `master` stays in history as two scripts: the mistake and its correction.
- A deploy stops the bank while the backup and the scripts run.
- On the shared instance the bank competes with other systems for memory, disk and `tempdb`. It stops whenever the instance is restarted or upgraded. An administrator of the instance can read the bank's data. EOD is best run away from the other systems' busy times; when EOD runs is for ADR 0003.
- `tempdb` uses the instance's collation, which may differ from the database's. A temporary table therefore states the collation of its text columns (`COLLATE DATABASE_DEFAULT`).
- With the `SIMPLE` recovery model, a failed disk loses everything since the last full backup.

What is left open or is weaker than it looks:

- For hand-written SQL, the check of ADR 0001 point 20 reads text. It holds only because that SQL is constant (point 23). Code that breaks that rule escapes the check, and only review catches it.
- Rights cannot keep core projects apart, because they share one login and one transaction (ADR 0001 point 21). Only the check of point 33 keeps point 20 of ADR 0001.
- The instance on the VPS runs from `mcr.microsoft.com/mssql/server:2022-latest`, so it is SQL Server 2022. Its edition is not checked; point 2 makes it not matter. The tag follows the cumulative updates of SQL Server 2022, so a test may run on a later update than the VPS. Nothing in the bank depends on an update within 2022.
- Where backup files are kept is for CO1. On a shared instance the instance writes them into its own file system, so they have to be copied out.
- Suggestion: if a full run grows past a minute or two, a run makes one template database with every script applied, backs it up once, and restores it under a new name for each fresh database, in place of provisioning and applying each time. To be decided when it is needed.
- The MG roadmap decides how the migration tool's load records which batches it has seen.

## Alternatives considered

- **PostgreSQL.** It is lighter than SQL Server (about 100 to 300 MB of memory against about 2 GB), quicker to start in tests, and runs all DDL in transactions, and a fresh test database can be copied from a template in a moment. On the VPS, though, it would be a second database server beside the SQL Server instance already there, with its own memory, upgrades and backups. SQL Server is also the engine already known. Rejected. What PostgreSQL would have saved is listed under Consequences.
- **An instance of the bank's own on the VPS.** The cleanest separation: nothing shared, and no one else's maintenance. It costs about 1.5 to 2 GB more memory, which the VPS does not have. Rejected for now. Point 6 keeps the move possible.
- **One login for all modules.** Fewer passwords, and one connection string. But nothing in the database would stop a query that crosses module schemas, a transaction that spans two, or an update to a posting. Only a scan of the source would, and only of the code it can read. Rejected.
- **Contained database users instead of logins.** They put no object on the instance at all. But they need a setting on the whole instance (contained database authentication), and the bank does not own the instance. Rejected.
- **A schema of its own for each core project.** Rights would not keep them apart either: core projects share a transaction (ADR 0001 point 21), so they share a connection and a login. ADR 0001 point 16 gives the new core one module schema. Not pursued.
- **Business logic in stored procedures.** Common in cores of earlier generations, mostly so that batch work such as EOD runs where the data lies. Logic in SQL cannot be tested as domain code is, ties the bank to one engine, and runs on the part of the system that is hardest to scale. It is also what a migration first has to dig out and understand. Newer cores, Fineract among them, keep their logic in the application, and at this bank's size batch speed does not call for anything else. Rejected.
- **Hand-written SQL everywhere, mapped by Dapper.** There would be no table mapping to keep in step with the scripts. But every query, down to the simplest read or insert, would be written by hand, and its results still need types to land in: a model of the tables in all but name. What Dapper saves is only the mapping of tables and columns, and the test of point 31 checks that. Rejected.
- **Plain ADO.NET, with no library.** No package, and full control. All the mapping between rows and types would be written by hand. Rejected.
- **EF Core migrations or `EnsureCreated`.** The schema would follow a C# model. The DDL would be generated, not written and reviewed, and there would be no place for rights. Ruled out before this ADR.
- **DbUp, Flyway or another ready-made applicator.** DbUp does most of point 20, but it records a script by its name only, so a changed script goes unnoticed, and it does no provisioning. Flyway checks hashes, but it is a Java tool: a second toolchain for one job. The applicator is small enough to write here. Rejected.
- **Applying scripts when a host starts.** One step fewer in a deploy. But every host would need the right to change the schema, which undoes point 13, and two hosts starting at once would race. Rejected.
- **Down scripts.** They are seldom run, so they are seldom right, and a down script that drops a column loses its data. Restoring the backup taken before the deploy is the tested way back. Rejected.
- **Schema changes that old and new builds can both run with (expand and contract).** These are needed when two builds run at once, for a deploy without downtime. Here a deploy stops both hosts, and a consumer treats an unavailable bank as normal. Expand and contract would cost two scripts and two deploys for many changes. Rejected for now.
- **SQLite or an in-memory provider in tests.** Faster, but they have no module schemas, no rights, a different dialect of SQL and different locking. Tests would pass against something that never runs. Rejected.
- **One test database, cleaned between tests** by deleting rows or with a tool such as Respawn. Cleaning needs the right to delete from append-only tables, tests would have to run one at a time, and it hides what a use case left behind. Rejected.
- **Each test inside a transaction that is rolled back.** Use cases commit their own transactions, and modules connect as different logins, so there is no single transaction to roll back. It would also hide what a commit does. Rejected.
- **The full recovery model, with log backups.** It allows a restore to any point in time. But it needs log backups on a schedule, or the log grows until the disk is full. A demo with no real money needs only the backup taken before a deploy or a migration. Rejected for now.

## Amendments

- **2026-12-19, Context** ([LG1](../features/lg1-fineract-running-locally.md) R29 to R32). How Fineract's database is backed up is decided: a command of the legacy tooling dumps both of Fineract's databases whole, with a manifest, and restores them whole. A schedule of backups comes with the item that first needs one.
- **2026-12-22, points 22 and 24** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R6 and R15). A project's `DbContext` is made through `Platform`, from its module connection string, with no lazy loading and none of EF Core's own retrying. The architecture test fails on a call to `EnsureCreated`, `EnsureDeleted` or `Migrate`, or to the asynchronous form of one, in any project under `src/`.
- **2026-12-22, point 31** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R12 and R13). The script tests also check text columns: no `varchar`, `nchar`, `text` or `ntext`, and a `char` column only as `char(3)` in the binary collation. The third test finds every `DbContext` by itself. Beyond what the point lists, it fails on a column of a mapped table that the model lacks, on a model's key that is not the table's primary key, and on a `DbContext` that maps a table its project does not own.
- **2026-12-22, point 33** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R13 and R14). The first half of the check, what a `DbContext` maps, is made by the script test of point 31. The architecture test makes the second half, and reads the literals of each project's assembly, not its source, as its other checks on code do (SK4 R1).
- **2026-12-22, point 42** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R6 and R9). A use case is run at most three times in all. It is run again on SQL Server's errors 1205, a deadlock, and 1222, a lock that was not granted in time. Every connection that `Platform` opens has a lock time-out of 5 seconds.
- **2026-12-24, point 13** ([CL1](../features/cl1-business-date-and-clock.md) R6). The first tables of `core` that are written once are `core.FirstBusinessDate` and `core.BusinessDateChange`: `core_module` is denied `UPDATE` and `DELETE` on both. It is denied `DELETE` on `core.BusinessDateCloseRequest`, whose rows come to an outcome.
- **2026-12-24, point 24** ([CL1](../features/cl1-business-date-and-clock.md) R3). Beside the run of a use case with one context, `Platform` has the module transaction, which the contexts of several projects of one module join.
- **2026-12-24, point 42** ([CL1](../features/cl1-business-date-and-clock.md) R4). An application lock that is not granted within the lock time-out, or whose transaction lost a deadlock while it waited, runs the use case again, as errors 1222 and 1205 do. `sp_getapplock` tells both by its answer. A lock that is asked for with a wait of the caller's own is not run again: the caller is told that it was not granted.
- **2026-12-24, point 13** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R4). Four more tables of `core` are written once: `core.LedgerCurrency`, `core.GlAccount`, `core.Posting` and `core.PostingLine`. `core_module` is denied `UPDATE` and `DELETE` on each.
- **2026-12-24, points 24 and 42** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R1). A module transaction can be run in a second way, for a use case that reads the record it is about to write. When a unique key refuses what it wrote, SQL Server's errors 2627 and 2601, nothing of the run stays, and the use case is run once more, from its start, in a fresh module transaction. The run of point 42 is as it was, and runs nothing again for a lost key.
- **2026-12-24, point 13** ([CL2](../features/cl2-customers-and-accounts.md) R2). Two more tables of `core` are written once: `core.Customer` and `core.Account`. `core_module` is denied `UPDATE` and `DELETE` on both. It is denied `INSERT` and `DELETE` on `core.NumberSeries`, whose two rows it only moves on.
- **2026-12-24, point 17** ([CL2](../features/cl2-customers-and-accounts.md) R1 and R3). The first foreign key from a table of `Core.Accounts` to a table of `Core.Ledger` keeps an account to its GL account. The key that it points to is added by a script of `Core.Ledger`. The first rows that a schema script inserts are the two of `core.NumberSeries`: the code locks them, and they hold no business data.
- **2026-12-24, points 39 and 41** ([CL2](../features/cl2-customers-and-accounts.md) R12 and R14). The next customer number and the next account number are taken from a count, under an update lock on the row of its series. That lock is "anything else" in the order of point 41: after the business date lock, and after the lock on an account.
- **2026-12-24, points 25, 28 and 30, and "What is left open"** ([SK2](../features/sk2-schema-applicator-and-test-database.md) R26 and R27). The suggestion of a template database is taken up. The schema applicator provisions and builds one database for each test project's run. It is backed up once, and each test database that is not asked for empty is restored from that backup, in place of being provisioned and applied to by itself. The backup and the restores are made with the administrator's credential of the test server. When a run ends, the backup is deleted with the run's databases; a run that is killed leaves both behind. Points 35 and 36, on the backup and restore of `MyBank`, are as they were.
- **2026-12-24, point 13** ([CL7](../features/cl7-postings-to-an-account.md) R3). `core.AccountBalance` is the one table of the new core's books that is updated in place. `core_module` is denied `DELETE` on it.
- **2026-12-24, point 17** ([CL7](../features/cl7-postings-to-an-account.md) R2). A schema script inserts one row for each row that another table holds when it is applied: a balance row of zero for each account that was there before the table was.
- **2026-12-24, points 39 and 41, as first used for an account** ([CL7](../features/cl7-postings-to-an-account.md) R9). The update lock on an account is taken on its balance row, by one statement for each account, in ascending order of the account ids, after the business date lock. No row of `core.Account` is locked.
- **2026-12-24, points 24 and 40** ([CL7](../features/cl7-postings-to-an-account.md) R1). `Platform` runs a picture for a read over the tables of more than one project: a module transaction at `SNAPSHOT`, which is run once and always rolled back.
- **2026-12-25, point 26** ([SK2](../features/sk2-schema-applicator-and-test-database.md) R28 and R29). The memory limit of a test server on tmpfs is 16384, and no longer 4096. A server with the first limit, shared by the test projects of a full run, ran out of memory on 2026-12-24 and answered nothing until it was started again. The process had used the whole limit, of which SQL Server's own memory manager held 659 MB. What held the rest is not known. With the new limit, the process held 4,228 MB after a run of four test projects, when every test database was gone: more than the first limit. How far that grows over many runs is not measured. A server that is not on tmpfs, as in CI, and one that a test project starts for itself keep 4096.
- **2026-12-25, point 13** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R2 and R3). Five more tables of `core` are written once: `core.Hold`, `core.HoldRelease`, `core.AccountFreeze`, `core.AccountFreezeLift` and `core.AccountStateChange`. A hold is released, an account freeze is lifted and a state is changed by a new row. `core.AccountBalance` is still updated in place, and a check of the database keeps a row that says `closed` to a kept balance of zero, nothing on hold and no account freeze.
- **2026-12-25, point 17** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R1). A script that adds a column which is never empty to a table that holds rows gives the column its value by a named default, and drops the default again. No column has a default when the script has ended.
- **2026-12-25, points 39 and 41** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R6). A use case that posts nothing and decides by what an account is takes the lock on that account, after the business date lock. One that names a record by its id reads that record first, which never changes, to learn its account, and then takes the lock.
- **2026-12-25, point 13** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R2). One more table of `core` is written once: `core.ProofRun`. A check of the database keeps its word, that the books agree or differ, to its three counts.
- **2026-12-25, point 40, as first used by the bank itself** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R4 and R7). The trial balance and the comparison of the subledger with the GL each run in a picture, a `SNAPSHOT` transaction that is rolled back. A read that is given the transaction of a picture is part of that picture.
- **2026-12-25, point 38** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R10). A proof run is two transactions: a picture that reads the books, and then the write of its row. The second takes the business date lock, and the first takes no lock.
- **2026-12-25, point 38, corrected** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R10). A proof run is three transactions, and not two as the amendment before this one says: the look for the request id is a picture of its own, before the picture that reads the books and the write of the row. Neither picture takes a lock, and the write alone takes the business date lock.
- **2026-12-25, points 16 and 17** ([PE1](../features/pe1-products.md) R2). `Core.Products` is one more owner that a script may name. A script of it touches objects of the module schema `core` only, and grants and denies only to `core_module`. Inside `core`, a foreign key points to a table of its own project or of a project that its own may reference (ADR 0001 points 5 and 17): from `Core.Products` to `Core.Ledger`, and from `Core.Accounts` to `Core.Products` and to `Core.Ledger`. Every other direction is refused.
- **2026-12-25, point 13** ([PE1](../features/pe1-products.md) R3). Three more tables of `core` are written once: `core.Product`, `core.RateSet` and `core.RateTier`. A change of the rates of a product is a new rate set beside those that are there, also when it replaces one.
- **2026-12-25, point 17** ([PE1](../features/pe1-products.md) R4). The first foreign key from a table of `Core.Products` to a table of `Core.Ledger` keeps a product to its GL account, in the product's currency and with a subledger. It points to the key that CL2 added for an account.
- **2026-12-25, point 17** ([PE1](../features/pe1-products.md) R4). The first foreign key from a table of `Core.Accounts` to a table of `Core.Products` keeps an account that has a product in the product's currency and under its GL account. The column that names the product may be empty, for the accounts that were opened before there were products, and SQL Server holds no such row to the foreign key.
- **2026-12-25, points 16 and 17** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R2). `Core.Eod` is one more owner that a script may name. A script of it touches objects of the module schema `core` only, and grants and denies only to `core_module`. Inside `core`, a table of `Core.Eod` may have a foreign key to a table of `Core.Ledger`, of `Core.Products` and of `Core.Accounts`, and no table of theirs may have one to a table of `Core.Eod`.
- **2026-12-25, point 13** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R3 and R12). Two more tables of `core` are written once: `core.EodStepBegun` and `core.EodStepEnded`, the record of a run of EOD. That a step ended is a row beside the one that says that it began, and no row says that it failed.
- **2026-12-25, point 17** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R3). The first foreign key from a table of `Core.Eod` to a table of `Core.Ledger` keeps a step to a business date whose close has started: it points to the row of the history that says so.
- **2026-12-25, point 43** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R10 and R12 to R14). The steps as built. A run of EOD for a business date takes the steps of one list in order, and each step works in pages. A step that has ended for a date has two rows of the record, and is not run again. One that began and did not end is run again from its start, and the key of each page, which names the business date, finds what is done. A page takes the closing date first, so it writes for the date that the run is closing and for no other.
- **2026-12-25, point 41** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R16). The EOD lock is in no order of locks: a session owns it, on a connection of its own, and it is asked for without waiting, so no transaction waits for it and it is in no deadlock. The transactions of EOD take the business date lock first, as every other does.
- **2026-12-26, points 16 and 17** ([PE2](../features/pe2-accrual-and-interest-payment.md) R5). `Core.Interest` is one more owner that a script may name. A script of it touches objects of the module schema `core` only, and grants and denies only to `core_module`. Inside `core`, a table of `Core.Interest` may have a foreign key to a table of `Core.Ledger`, of `Core.Products` and of `Core.Accounts`, and of the other projects only a table of `Core.Eod` may have one to a table of `Core.Interest`.
- **2026-12-26, point 13** ([PE2](../features/pe2-accrual-and-interest-payment.md) R6). Two more tables of `core` are written once: `core.Accrual` and `core.InterestPayment`. `core.AccruedInterest`, the interest row of an account, is moved in place as `core.AccountBalance` is, and no row of it is ever removed.
- **2026-12-26, point 43** ([PE2](../features/pe2-accrual-and-interest-payment.md) R20 and R23). The keys that let a page of interest be run again: an accrual has its account and its business date, an interest payment the same and its posting, and every posting of interest its reference. A page that committed is found done by them, and one that did not wrote nothing.
- **2026-12-26, point 13** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R2). Three more tables of `core` are written once: `core.InterestAdjustment`, `core.InterestAdjustmentDay` and `core.InterestWriteOff`. `core_module` is denied `UPDATE` and `DELETE` on each. What a back-dated posting changes of interest is a row of its own, and no accrual and no interest payment of the past is touched for it.
- **2026-12-26, point 13, two more tables that are written once** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R2). `core.CustomerTaxData` and `core.Withholding` are denied `UPDATE` and `DELETE` to `core_module`. A change of a customer's tax data is a new record, and tax that was withheld is never made anew.
- **2026-12-27, Consequences, the memory that a run of the tests needs** ([PE2](../features/pe2-accrual-and-interest-payment.md) R38; PE roadmap, section 7, row 31). It was looked at on 2026-12-26, with the tests of PE2. The test server on tmpfs held 12.4 GB at the peak of a full run, of which 3.0 GB were the files of the test databases. That is more than the 3 to 6 GB that were expected, and below the limit of 16 GB that point 26 has since 2026-12-25. But the server had been up for a day and held 10.9 GB before the run began, so the figure is what a server comes to hold over many runs. What one run needs, on a server that was just started, is still not measured.
- **2026-12-30, Consequences, how a load records a batch** ([ADR 0010](0010-what-a-migration-brings-into-the-new-core.md) points 42 to 44). What was left to the MG roadmap is settled as a direction. A batch is one package, with a batch number, and a batch number loads once. That a batch was begun is a record in the database that it is loaded into, written in the transaction of the first thing that the batch writes. So the record and what was loaded are backed up, restored and reset together (points 36 and 37). A load that stopped is run again with the same package and goes on: a page that was written is found by keys that the new core already has (point 43). The same batch number with another package is refused. Which table holds the record, and in which module schema, is MG5's to say.
- **2026-12-31, point 13, three more tables that are written once** ([MG3](../features/mg3-the-load-path-in-the-new-core.md) R1 and R2). The take-on record of a customer, the take-on record of an account and the opening accrued interest of an account are append-only by their spec, and their scripts deny update and delete to the module's role. The database also keeps that an account was taken on as at the day before its opening date, by a computed column of the take-on record in a foreign key to the account.
- **2027-01-01, points 10 and 21, the login and the start-up check of the migration tool** ([MG5](../features/mg5-load-and-the-migration-reconciliation.md) R1, R3 and R4). The two verbs of the bank's side, `load` and `reconcile`, compose the module `core` and no other, so the tool is given one module connection string, that of the module login of `core`, and is refused when it finds the owner's or an administrator's. Before either verb reads a package, it compares the schema journal with the scripts of its build, as that login, and reads nothing when they differ. The verbs of the legacy side connect to no database and make no check.
- **2027-01-01, point 13, two more tables that are written once** ([MG5](../features/mg5-load-and-the-migration-reconciliation.md) R9). The record that a batch was begun and the record that it ended are append-only by their spec, and their script denies update and delete to the module's role. The database also keeps that a batch ended only when it was begun, and on the business date on which it was begun, by a computed column in a foreign key.
- **2027-01-01, Consequences, how a load records a batch** ([MG5](../features/mg5-load-and-the-migration-reconciliation.md) R9 to R12). What was left to MG5 is settled: the record is the two tables `core.BatchBegun` and `core.BatchEnded` of `Core.Ledger`. The migration tool has no schema and owns no table.
