---
title: "CH2: The channel store, the backend port and intake"
status: accepted
language: en
created: 2026-12-21
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/co2-the-change-of-backend.md
---

# CH2: The channel store, the backend port and intake

The second item of the [CH roadmap](../roadmaps/ch-channel-layer.md). It relies on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for what a feed, intake and the backend balance check are, on [ADR 0001](../adr/0001-modules-and-hosts.md) and [ADR 0002](../adr/0002-database-and-schema-management.md) for where its code and its tables live, and on [ADR 0003](../adr/0003-clock-and-business-date.md) and [ADR 0004](../adr/0004-money-currency-and-rounding.md) for the types of a date and of an amount.

## Summary

CH2 gives the bank its first business code: the record of what an account's feed holds, and the work that fills it from a backend.

It adds:

- `Currency`, `Money` and `BusinessDate`, in `Primitives`;
- `Platform`, with its first content: how a module makes its `DbContext`, how an amount, a currency, a business date and an instant become columns, and the running again of a use case that lost a deadlock;
- the first tables, in the `channels` module schema, and the first `DbContext`. With them come the checks that had nothing to read until now: the model against the database, who owns a table, and that a module login may not update or delete a statement entry;
- the reading side of the backend port, in `Backends.Port`: an account's activity after a position, in pages, with the backend's balance at the end; and the backend's business date;
- the channel store: feeds and statement entries, with their entry ids, sequence numbers and statement balances, their source references, the intake position, the serving limit, and the result of every backend balance check;
- intake, the first scheduled work of `bank-worker`; the backend balance check; the serving limit; the stopped feed, and the alert that a stop raises;
- the start of a feed, by an operator, through the first operator route; and with it what every operator route shares ([ADR 0007](../adr/0007-operator-routes.md) point 53): the operator frame in `Platform`, the operator listener of `bank-api`, operator credentials, and the note that lists the routes;
- three test projects, `Primitives.Tests`, `Platform.Tests` and `Backends.Port.Tests`, and more tests in `Channels.Tests`.

When CH2 has landed, the repository has these new files and projects:

```
database/schema/
  0002_channel_store.sql
docs/
  operator-routes.md
src/
  Platform/MyBank.Platform.csproj
tests/
  Primitives.Tests/MyBank.Primitives.Tests.csproj
  Platform.Tests/MyBank.Platform.Tests.csproj
  Backends.Port.Tests/MyBank.Backends.Port.Tests.csproj
```

Nothing in CH2 knows Fineract. Every test of intake runs against a canned backend: an implementation of the port, in the tests, that gives the activity a test wrote. No host is given a backend before CH9, so in a running `bank-worker` intake has nothing to read yet.

CH2 makes no contract change. The contract stays at `0.1.0`, and `bank-api` serves no route of the outward contract yet.

It leaves these to later items:

- the Fineract adapter, the configuration that names a backend, and the business date in a health check: CH9;
- serving the feed, cursors, and the corporate customer whose feed it is: CH3;
- the booking side of the backend port, the booking reference on a movement, and what intake copies from the payments module onto an entry: CH4;
- what the bank reports for each feed, beyond the alert of a stop: CH7;
- reading an amount from text: CH4, whose R8 reads one from a request (ADR 0004 point 36). CH9 reads a backend's number (ADR 0004 point 38);
- `UnroundedAmount`, rounding, the split of an amount, and the bank's time zone as a type: the first item that needs each (ADR 0004 point 42, ADR 0003 point 13);
- a request id, and a request that is recorded for `bank-worker` (ADR 0007 points 31 to 37): the first operator route that needs each, which is expected in CH5.

### What ADR 0007 left to this spec

A feed is started by an operator route (R28, R62). [ADR 0007](../adr/0007-operator-routes.md) says what an operator route is, and its point 53 gives CH2 everything that such routes share. It left these to this spec.

| Left | Decided | Rule |
|---|---|---|
| The setting of the operator listener | `Operator:Url`, in the configuration of `bank-api`: one `http` URL. A request is told apart by the port it arrived at. | R54 |
| The setting of an operator credential | `Operator:Credentials:<name>`, whose name and secret each have a form. | R56 |
| The local port | `14412`, on the loopback interface. | R64 |
| How a request is read | The frame reads the body of a `POST` as one JSON object of at most 65,536 bytes, and holds it against the fields that the route names. | R58 |
| Where the list of routes is checked | One test finds every module's table of operator routes by itself, and compares it with `docs/operator-routes.md`. | R61, R63 |

### The choices the roadmap left

The CH roadmap left these choices to this spec (section 7, rows 11 to 13, and row 2 for the first).

| Choice | Decided | Rule |
|---|---|---|
| How a feed is started, and by whom | By an operator, through an operator route of `bank-api`, `POST /operator/channels/feeds`. The route writes the feed, and intake in `bank-worker` finds it at its next tick. A repeat is harmless. Configuration was the other way: a list of accounts given to `bank-worker`. A feed is kept for ever, and a setting that can be taken away again is a poor way to say something that cannot. | R28, R62 |
| Where a feed starts | At the account's first activity, with a starting balance of zero, always. A feed that starts partway is not built, and the store has no column for a starting balance. | R27 |
| Which accounts have a feed | The ones an operator started a feed for. CH3 adds whose each feed is. | R27, R28 |
| The entry that corrects a fault of the store | This spec says what it is and who may append one. None is built. It is built by the item that first meets a fault that needs one. The CH10 spec decides whether that is CH10. | R51 |
| How an alert is raised | A log entry of level `Error` and a metric when a feed stops, and the health check `channels:feeds` degraded for as long as one is stopped. No message is sent to anyone. | R46, R47 |
| How often intake runs | Every minute, unless the configuration says otherwise. | R32 |
| What a host does with no backend | It starts. `bank-worker` runs no intake and says so once, as a warning. | R49 |

### What was found while this spec was written

Each of these was said in an ADR in another way, or was left open there. The ADR was amended when this spec was accepted (see the table at the end).

- **A page with an item that cannot be taken in.** ADR 0005 point 19 takes a page in whole or not at all, and point 21 stops the run at the item. This spec reads the two together: nothing of that page is taken in, not even the items before the one that stopped it (R39). They are not lost. They are read again by every later run.
- **More items stop a feed than ADR 0005 point 21 lists.** An undoing of an undoing, a second undoing of one movement, and a source reference that comes again with other content are things an adapter got wrong. By the rule of point 21, intake does not skip them (R39).
- **Who checks what a `DbContext` maps.** ADR 0001 point 44 and ADR 0002 point 33 give the architecture test both halves of the check of who owns a table. The architecture test reads assemblies without running them (SK4 R1), and a model can only be read by building it. So the half about what a `DbContext` maps is made by the script test that builds every model in any case (R13), and the architecture test keeps the half about literals (R14). That half reads the literals of an assembly, as SK4 does, where ADR 0002 point 33 says "source".
- **What the driver does with too many decimal places** (ADR 0004, "What is left open"). Tried on SQL Server 2022 with `Microsoft.Data.SqlClient` 8.0.0: a `decimal` with five decimal places, sent as a parameter into a `decimal(19,4)` column, is rounded half away from zero, with no error. `1.00005` was stored as `1.0001`, `-1.00005` as `-1.0001` and `1.00004` as `1.0000`, with the parameter's type declared and without. So the database does not keep such an amount out, and neither does the driver. Only the types do (R7, R8).
- **An application lock of a session ends with its connection.** Tried on the same server: a lock taken with the owner `Session` was gone when the pooled connection was closed and opened again. So a run of intake that dies leaves no lock behind (R33).
- **`Platform` holds two more mappings** than ADR 0001 point 5 names: a business date to a `date` column, and an instant to a `datetimeoffset` column (R7).

One check is added that the roadmap does not list: no code under `src/` calls the members of EF Core that create or drop a database or apply an EF migration (R15). ADR 0002 point 22 forbids them, and until now there was no `DbContext` to call them on.

## Rules

Words used below.

- **Activity** is what a backend has recorded for one account, as the backend port gives it: a list of items that only grows. An **item** is a movement, an undoing, or an unreadable item (R19).
- A **movement** is money that came into the account or left it. An **undoing** takes back one earlier movement.
- A **page** is one answer of the port to "the activity after this position": some items, and the position after them. The **last page** is the one that reaches the end of the activity.
- A **run** is one pass of intake over one feed. A **tick** is the moment at which `bank-worker` asks for a run for each feed. A feed whose run has not ended is **passed over** ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R2).
- An item **cannot be taken in** when R39 says so.
- The **feed's last balance** is the statement balance of the feed's last entry, or zero in the feed's currency while the feed has no entry.
- The **canned backend** is an implementation of the reading side of the port that lives in `Channels.Tests`. A test writes its activity, its balance and what it answers.
- A **problem** is one line of text that says one thing that is wrong, as in SK3.
- **The projects above the hosts** are the nine of SK4.
- An **operator path** is a path whose first segment is `operator`: `/operator`, `/operator/anything`. Segments are compared as ASP.NET Core compares them, without regard to letter case.
- The **operator listener** is the address of R54, and the **operator frame** is the code of R53. An **operator's name** is the name of the operator credential that a request presented (ADR 0007 point 18).

### `Primitives`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **`Currency`.** A `Currency` carries a code and the number of decimal places of its minor unit. One is made only from a code of the table that `Primitives` holds in code: `NZD` with 2, `USD` with 2, `JPY` with 0, `KWD` with 3. The code is matched exactly: `nzd`, ` NZD` and `XXX` make none. There is no `Currency` without a code: no value of the type stands for "no currency". Two are equal when their codes are. | ADR 0004 points 1 to 4 | Tests |
| R2 | **`Money`.** A `Money` is an amount, as a `decimal`, and a `Currency`. Making one fails when the amount has more decimal places than the currency, zeros at the end aside, and when it has more than 15 digits before the point. It never rounds. It may be negative, zero or positive. Two are equal when their currencies and their values are: `10.5000` and `10.50` of NZD are the same money. Money can be added to, subtracted from and compared with money of the same currency, and negated. Each of these across two currencies throws. A result with more than 15 digits before the point fails. There is no conversion between `Money` and `decimal`, in either direction, and no multiplication or division. The amount is read through a property. | ADR 0004 points 6 to 10 | Tests |
| R3 | **Money as text.** `Primitives` writes the amount of a `Money` in the one form of ADR 0004 point 34, in the invariant culture: `10.50`, `-0.01`, `1050` for JPY, `0.000` for KWD, and zero never with a sign. For a log entry it writes the amount, a space and the code: `10.50 NZD`. Reading an amount from text is [CH4](ch4-payment-instructions.md) R8. | ADR 0004 points 11 and 34 | Tests |
| R4 | **`BusinessDate`.** A `BusinessDate` is one calendar date. It is made from a year, a month and a day, or from a `DateOnly`, and a date that does not exist makes none. It cannot be made from a clock: no member of it takes a `TimeProvider`, a `DateTime` or a `DateTimeOffset`, and none reads one. It can be compared, moved by a number of days, and written as `yyyy-MM-dd`. | ADR 0003 point 14 | Tests |

### `Platform`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The project.** `Platform` is `src/Platform/MyBank.Platform.csproj`, a library. It references `Primitives` and no other project. It declares one package, `Microsoft.EntityFrameworkCore.SqlServer`. It uses the ASP.NET Core framework, for the operator frame (R53), for how scheduled work waits for its host to start and ends when the host is asked to stop ([CL1](cl1-business-date-and-clock.md)), and for nothing else. `Channels` goes on declaring none (CH1 R13): EF Core reaches it through its reference to `Platform`. `Platform` holds no business rule and names no table. | ADR 0001 point 5; ADR 0002 points 22 and 24; ADR 0007 point 42 | Architecture test (SK1 R7) for the reference; review |
| R6 | **How a module makes its `DbContext`.** A project that owns tables has one `DbContext`, which maps that project's tables and no other, each named with its module schema. It is made through `Platform`, from the module connection string of its module (`ConnectionStrings:Channels` for `Channels`), and in no other way. What `Platform` sets is the same for every module: the SQL Server provider; no lazy loading; no retrying of EF Core's own, since R9 runs a use case again; and a lock time-out of 5 seconds on every connection, set each time the connection is opened. A test may give another time-out. | ADR 0002 points 10, 22 to 24, 39 and 42 | Tests; review |
| R7 | **The mapping.** `Platform` holds, once, how four types become columns, and every `DbContext` uses it. A `Currency` is a `char(3)` column in the binary collation, and a code that the table of R1 lacks fails when it is read. An amount is a `decimal(19,4)` column, written from a `Money` and read back into one with the currency of its row, so a stored amount that its currency cannot hold fails when it is read. One currency column may serve several amounts of a row. A `BusinessDate` is a `date` column. An instant is a `datetimeoffset` column, and writing one whose offset is not zero fails. The mapping marks each such column in the model, so that R13 can find it. | ADR 0004 points 12, 13 and 15; ADR 0003 points 8 and 14 | Tests; script tests (R13) |
| R8 | **Too many decimal places.** No amount reaches the driver but out of a `Money`, and no currency of R1 has more than four decimal places. So the driver is never given an amount it would round. A test holds what the driver was seen to do when it is given one all the same: it rounds half away from zero, with no error. If a later release of the driver does otherwise, that test fails and this rule is read again. | ADR 0004 point 15 and "What is left open" | Tests |
| R9 | **Running a use case again.** `Platform` runs a use case that is given to it as one function: the function gets a fresh `DbContext`, and does its reads and writes in one transaction. When SQL Server ends that transaction as the victim of a deadlock (error 1205), or a lock is not granted within the time-out (error 1222), or an application lock that was asked for with no wait of its own is not granted, which `sp_getapplock` tells by its answer ([CL1](cl1-business-date-and-clock.md) R4), the function is run again from its start, with a fresh `DbContext`, at most three times in all. After the third the caller gets an outcome that means "try again later". Any other failure goes to the caller as it is, and nothing is run again. Nothing of a run that failed stays in the database. | ADR 0002 point 42 | Tests |

### The database and its checks

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **The script.** `database/schema/0002_channel_store.sql`, owned by `Channels`, creates the three tables under "Tables": `channels.Feed`, `channels.StatementEntry` and `channels.BackendBalanceCheck`. `Channels` gets its `DbContext`, which maps those three. | ADR 0002 points 14 to 17 and 22 | Script tests (SK2 R31 to R39); R13 |
| R11 | **Append-only by rights.** The script denies `UPDATE` and `DELETE` on `channels.StatementEntry` and on `channels.BackendBalanceCheck` to `channels_module`, and `DELETE` on `channels.Feed`. So the module login can insert a statement entry and a check, and can never change or remove one, and can never remove a feed. | ADR 0002 point 13; ADR 0005 points 13 and 58 | The database; tests |
| R12 | **Text columns in a script.** No script names the types `varchar`, `nchar`, `text` or `ntext`. A `char` column is `char(3)` and declares the collation `Latin1_General_100_BIN2`: it holds a currency code. Every other text is `nvarchar`. This adds one check to the script tests of SK2, beside SK2 R37. | ADR 0002 point 8; ADR 0004 point 12; SK2, "What these rules do not see" | Script tests |
| R13 | **Each model against the database.** A script test finds every `DbContext` in the assemblies of the projects above the hosts, builds its model, and compares it with a test database that the carried set built. For every table a model maps: the table exists in the schema the model names; every mapped column exists, with the same type, length, precision and scale, and the same nullability; the table has no column that the model lacks; and the model's key is the table's primary key. Every column that R7 marks has the type R7 gives it, and a currency column has the binary collation. And the project that holds the `DbContext` owns every table it maps: the script that creates the table names that project as its owner (ADR 0002 point 16). A failure names the `DbContext`, the table, the column, and what the two sides hold. The check is code in `SchemaApplicator.Tests`, which references the projects above the hosts by a pattern, so a new `DbContext` needs no change to the test. A `DbContext` that the test cannot make is a failure. | ADR 0002 points 31 and 33; ADR 0004 point 40; ADR 0001 point 20 | Script tests |
| R14 | **No project names a table it does not own.** The architecture test reads from the schema scripts which project owns each table: the owner of the script that creates it. In every project under `src/`, a literal (SK4, "Words used below") that names a table of another project is a failure. A literal names a table when it holds the schema, a point and the table's name, as whole words by SK4 R6, with or without square brackets, in any letter case: `channels.StatementEntry`, `[channels].[StatementEntry]`. The failure is reported as SK4 R11 says, with ADR 0002 point 33. | ADR 0001 points 20, 34 and 44; ADR 0002 points 23 and 33 | Architecture test |
| R15 | **Only the schema applicator changes the schema.** In every project under `src/`, code names none of these members of EF Core: `EnsureCreated`, `EnsureCreatedAsync`, `EnsureDeleted` and `EnsureDeletedAsync` of `DatabaseFacade`; `Migrate` and `MigrateAsync` of `RelationalDatabaseFacadeExtensions`. The list is data in `Architecture.Tests`, like the lists of SK4 R10. The failure names ADR 0002 point 22. | ADR 0002 points 21 and 22 | Architecture test |

### The backend port: reading

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **Where it is.** The reading side of the port is two interfaces in `Backends.Port`, one for an account's activity and one for the business date, and the types they carry. The types are under "Domain types". They are domain code of `Backends.Port`, in the namespace `MyBank.Backends.Port.Domain`, so that the domain code of `Channels` and of `Payments` may name them (SK4 R3). No name on the port is Fineract's, and no type of it has behaviour beyond keeping its own form. `Backends.Port` declares no package. | ADR 0001 points 29 to 32 | Architecture test (SK1 R7, SK4 R3); review |
| R17 | **An account on the port** is named by its account number, in the one spelling of the contract: `BB-bbbb-AAAAAAA-SSS`. Text in another form makes no `AccountNumber`. Its check digits are not looked at: CH4 decides whether the bank checks them (CH roadmap, section 7, row 21). The new core checks its account numbers in `Core.Accounts`, by its account number rule ([CL2](cl2-customers-and-accounts.md) R9 and R10), which shares no type with the port: the new-core adapter gives the port's text to that rule, and a text that the rule does not read is the number of no account ([MG1](mg1-the-new-core-as-the-second-backend.md) R8). | CH1 R8; ADR 0001 point 31 | Tests |
| R18 | **Activity is read in pages.** A caller asks for the activity of one account after an intake position, or from the account's first activity when it has no position. The answer is a page: at most 200 items, in the order in which the backend recorded them, and the position after the last of them. A page says whether it is the last. A page that is not the last has a position other than the one that was asked after. An intake position is made by the adapter and is text of 1 to 200 characters. Nobody else reads it. | ADR 0005 point 18 | Tests of the port's types; each adapter's own tests |
| R19 | **An item and its source reference.** An item is a movement (R20), an undoing (R21) or an unreadable item (R22). Each movement and each undoing has a source reference: the name of the backend, which is 1 to 20 lower-case letters and digits and is the same for every item of one adapter, and the backend's own id for the activity, which is 1 to 100 characters, each a letter, a digit or one of `-`, `.`, `_` and `:`. Both parts are matched exactly. | ADR 0005 point 6 | Tests |
| R20 | **A movement carries** its source reference; its direction, credit or debit; its amount, a `Money` greater than zero; its booking date and its value date, as the backend recorded them; and its kind: `ordinary`, `interest` or `tax`. `ordinary` is money that was paid in or paid out. `interest` is interest that the core paid or charged, and `tax` is tax that the core withheld. When the bank asked for the booking that made it, it also carries the booking reference of that booking, and otherwise none ([CH4](ch4-payment-instructions.md) R34). It carries nothing else. | ADR 0005 points 5, 24, 25 and 47; ADR 0004 points 7 and 10; ADR 0003 point 17 | Tests |
| R21 | **An undoing carries** a source reference of its own; the source reference of the movement it undoes; and its booking date and its value date, as the backend recorded them. It carries no amount and no direction: they are those of the movement, turned round. It names a movement, never another undoing, and one movement is undone at most once. | ADR 0005 points 22 and 23 | Tests |
| R22 | **An unreadable item** stands where the backend has activity that the adapter cannot give as a movement or an undoing: an amount that `Money` refuses, a currency that R1 lacks, a kind that R20 lacks. It carries a reason, as text for a log entry, and the source reference when the adapter could make one. The adapter does not repair such an item and does not leave it out. | ADR 0004 point 17; ADR 0005 point 21 | Tests |
| R23 | **The balance at the end.** The last page comes with the backend's balance for the account, as a `Money`: the sum of everything the backend has recorded for the account, whatever the value date, with no hold taken off. It is the balance as at that page: the page and the balance are one picture. | ADR 0005 points 27 and 28 | Each adapter's own tests |
| R24 | **The business date.** The port gives the backend's current business date, as a `BusinessDate`. It has two callers: the backend watch, which reports the date ([CH9](ch9-the-fineract-adapter-reading.md) R27, ADR 0003 point 41), and intake, which asks for it at each tick (R32, [CH8](ch8-the-end-of-day-statement-as-camt-053.md) R12). | ADR 0003 points 16 and 17 | Tests of the port's types |
| R25 | **The answers.** A read of activity has one of three answers: a page; **unknown account**, when the backend has no such account; or **unreachable**, when the backend gave no answer that can be used now. Unreachable covers a backend that did not answer in time, refused the connection or failed, and one whose activity and balance would not hold still for one picture. It carries a reason for a log entry, and the same question may be answered later. A read of the business date has two: the date, or unreachable. A read is never refused for a business reason, and a core that is closing its day still answers one (ADR 0003 point 34), so the reading side has no "try again later" but unreachable. An exception that leaves a call to the port is a fault of the adapter, not an answer. | ADR 0003 point 35; ADR 0001 point 32; ADR 0005 point 26 | Tests |
| R26 | **What every adapter keeps.** An item that was once given is given again the same, at the same place in the order, for as long as the backend exists. No two pieces of one account's activity have one source reference. An undoing comes after the movement it undoes. A hold is not activity. The balance of R23 is one picture with its page. A business date never moves back, and an item's booking date is the business date that the backend had when it recorded the item ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R18). These are the duties of ADR 0005 points 18, 22 and 28. How an adapter gets them from its backend is its own spec's: CH9 for Fineract, and [MG1](mg1-the-new-core-as-the-second-backend.md) R10 to R18 for the new core. | ADR 0005 points 18, 22 and 28; [CH8](ch8-the-end-of-day-statement-as-camt-053.md) R18 | Each adapter's own tests; R38, R39 and R42 find where one is broken. A booking date that breaks its duty is found by nothing, and stops nothing |

The port is shaped by what intake needs, and names nothing of a backend. That the first backend can keep it is LG6's: Fineract books a deposit, a withdrawal, an interest posting and a tax as transactions of their own (LG6 R41); a transaction has the date it was sent with and the business date on which it was booked (LG6 R11); an undoing shows in the journal as new entries, dated the transaction's date and submitted on the business date of the undoing (LG6 R34); a hold has no journal entry (LG6 R40, R41); and the balance of an account is in its summary, not beside its transactions (LG6 R61). How the Fineract adapter reads these, keeps its position safe and gets one picture is CH9's (CH roadmap, section 7, row 14).

### The channel store

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **A feed.** An account has at most one live feed, which is one that is not withdrawn, and keys keep it so ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R26). A feed has the account's number and one currency, which never change. It starts at the account's first activity: it has no intake position, no entry, a last balance of zero and a serving limit of zero. There is no feed that starts partway, and no starting balance but zero. It is in one backend, whose name is in its row, or in none until a run has written to the row; only a carry-over gives it another ([CO2](co2-the-change-of-backend.md) R2 and R11). A feed is never removed. One that has never agreed with the backend can be withdrawn, by a record of its own, and another then replaces it ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R24 to R27): this spec says "the feed" of an account for its live feed. | ADR 0005 point 9; CH roadmap, section 7, row 11 | The database; tests |
| R28 | **Starting a feed.** `Channels` has a use case that starts a feed for an account number and a currency, in one transaction of the `channels` module schema. It is given the operator's name, and reads the system time from the `TimeProvider`. For an account that has no live feed it writes one, with that name and that time, and answers **started**: when the account's last feed is withdrawn, the new one replaces it ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R26). For an account that has a live feed in the same currency it changes nothing, and answers **already started**: a repeat is harmless. For an account that has a live feed in another currency it changes nothing, and answers **currency differs**. Text that is no account number, and a code that is no currency of R1, are refused before anything is read. Of two requests at once for one account, one writes the feed and the other is answered as a repeat. The use case does not ask a backend: `bank-api` needs none for it, and intake finds out whether the backend has the account (R40). An operator reaches it through the route of R62. | ADR 0005 point 9; ADR 0001 points 23 and 25; ADR 0007 points 31 and 38; CH roadmap, section 7, rows 2 and 11 | Tests |
| R29 | **A statement entry** has the fields of the table "The fields of a statement entry", under "Tables". Everything that will be served about it is copied into it when it is appended. | ADR 0005 points 11 and 24 | Tests |
| R30 | **The entry id** is 32 hexadecimal digits in lower case, made from 16 bytes of the operating system's random number generator when the entry is appended. It is made from nothing else. A unique key over all feeds keeps it unique. Two equal ids are not expected in the life of the bank. If they happened, the page's transaction would fail, and the next run would take the page in with new ids. The form is within ADR 0006 point 50, and no client may rely on it (ADR 0006 point 18). | ADR 0005 point 6; ADR 0006 point 50 | The database; tests |
| R31 | **The sequence number and the statement balance.** The transaction that appends an entry first takes an update lock on the feed's row (`UPDLOCK`), and reads from it the feed's last sequence number and last balance. The entry takes the next number, and its statement balance is the last balance plus its amount for a credit, or less its amount for a debit. The same transaction writes both back to the feed's row. So the first number is 1, there is no gap, and the row always holds the number and the balance of the feed's last entry. A statement balance may be negative. | ADR 0005 points 10 and 12; ADR 0002 points 8, 17 and 39 | The database (the primary key); tests |

### Intake

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R32 | **Ticks.** Intake runs in `bank-worker` and nowhere else. The first tick is when the host has started. The next tick begins one interval after the one before it has ended. The interval is `Channels:Intake:Interval`, and is one minute when the configuration gives none. At a tick, intake reads the live feeds of the store ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R27), asks the port for the business date once ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R12), decides whether the bank takes it as right ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R32), and then asks for one run for each feed, a stopped feed included. A feed that is in another backend than the host's gets no run, and while there is one the tick asks for no business date and its runs get none ([CO2](co2-the-change-of-backend.md) R4). Then the tick has ended: it waits for no run. A feed whose run this worker asked for at an earlier tick, and that has not ended, is passed over with one log entry of level `Warning`, and has its next run at the first tick after that one has ended ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R1, R2 and R5). At most `Channels:Intake:MaxConcurrentRuns` runs of a worker go on at once, whichever ticks asked for them, which is 4 when the configuration gives none. The others wait, and go on in the order in which they were asked for ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R3). That number is a limit on what is asked of the backend at once, not a lock. A business date that the backend does not give, or that is a jump, is logged, and the runs go on without one. A run that fails ends neither a tick, nor another run, nor the host. Every wait goes through the `TimeProvider`. When the host is asked to stop, no tick begins and a run that waits is not started; a run that goes on ends at the end of its step, or its transaction is rolled back; and intake has stopped when every run has ended ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R6). A failure of a tick once the host was asked to stop, which is not the cancellation itself, is logged at level `Error` as it is at any other time, and intake ends as a stop ends it, with no fault of its own: a read of the store that the stop cuts off is such a failure, and so is a backend that throws as its question is cut off. | ADR 0005 points 17 and 35; ADR 0001 point 23; ADR 0003 point 6 | Tests |
| R33 | **One run for a feed at a time.** A run opens one connection and takes an exclusive application lock (`sp_getapplock`) named for the feed, owned by the session, without waiting. When the lock is not free the run ends at once and has changed nothing. Every transaction of the run is made on that connection, and R9 gives each a fresh `DbContext` on it. The lock is released when the run ends, and SQL Server releases it when the connection ends, however that happens. Runs of two feeds share no lock. | ADR 0005 point 17; ADR 0001 point 26; ADR 0002 point 23 | Tests |
| R34 | **The steps of a run.** A run is given the business date of its tick, or none, and does not ask for one itself ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R12). (1) Take the lock of R33. (2) Read the feed's intake position, and the backend that it is in: when that is another than the adapter's, the run ends, and has asked for nothing ([CO2](co2-the-change-of-backend.md) R3). (3) Ask the port for the account's activity after that position, with no transaction open. When the page has a movement that carries a booking reference, ask the payments module what it knows of each, also with no transaction open ([CH4](ch4-payment-instructions.md) R43). (4) Take the page in (R35). When it was not the last page, go to step 3 with the position after it. (5) With the last page, in the same transaction, make the backend balance check (R42 to R45). (6) Release the lock. Steps 4 and 5 are each one transaction, run by R9. A run has no step that undoes anything. | ADR 0005 points 18, 19, 26 and 27; ADR 0002 point 38 | Tests |
| R35 | **Taking a page in** is one transaction in the `channels` module schema. It takes the lock of R31 and reads the feed's row. If the row's intake position is not the one the page was asked after, the feed has moved under the run: the transaction writes nothing and the run ends. So it does when the row names another backend than the adapter's; a row that names none is given the adapter's name ([CO2](co2-the-change-of-backend.md) R3). Otherwise it turns each item into an entry, in the page's order (R36 to R38), appends the entries, and writes to the feed's row the position after the page, with the last number and the last balance of R31. All of it commits together or none of it does. Every entry of a page has the same system time, read once from the `TimeProvider`. | ADR 0005 points 16, 19 and 24 | Tests |
| R36 | **A movement becomes one entry**: made from a movement, with the movement's direction, amount, booking date, value date, kind and source reference, a new entry id, and no return of, unless its booking returns another ([CH5](ch5-simulated-clearing.md) R29). | ADR 0005 points 20 and 24; ADR 0003 point 17; CH5 R29 | Tests |
| R37 | **An undoing becomes one entry.** Intake finds the entry of the same feed that was made from the movement the undoing names: in the store, or earlier in the same page. The new entry is made from an undoing. Its direction is the other one. Its amount and its kind are that entry's. Its return of is that entry's entry id. Its booking date, value date and source reference are the undoing's own. A movement with a value date in the past, and an undoing, are new last entries like any other: no earlier entry, sequence number or statement balance changes. A movement has been undone when an entry made from an undoing returns its entry. The entry of a payment that came back is made from a movement, and undoes nothing ([CH5](ch5-simulated-clearing.md) R31). | ADR 0005 points 14, 15, 22 and 23; CH5 R31 | Tests |
| R38 | **Each piece of activity once.** A movement or an undoing whose source reference the feed already has is passed over when it has the same content as the entry that carries the reference: nothing is appended for it. The content of a movement is its direction, amount, booking date, value date, kind and booking reference ([CH4](ch4-payment-instructions.md) R34). The content of an undoing is the movement it names and its two dates. With other content, the item cannot be taken in. A unique key on the feed and the source reference stands behind this rule. | ADR 0005 points 6 and 20 | The database; tests |
| R39 | **An item that cannot be taken in.** These are: an unreadable item (`itemUnreadable`); a movement in another currency than the feed's (`itemCurrency`); an undoing that names a source reference the feed does not have (`itemUndoesUnknown`); one that names an entry made from an undoing (`itemUndoesUndoing`); one that names a movement the feed has already undone (`itemUndoneTwice`); a source reference the feed has, with other content (`itemChanged`); a movement that would take the statement balance past what `Money` holds (`itemBalanceRange`); the three of [CH4](ch4-payment-instructions.md) R45, on the booking reference of a movement (`itemBookingUnknown`, `itemBookingDiffers`, `itemBookingTwice`); and the one of [CH5](ch5-simulated-clearing.md) R30, on the booking that such a movement returns (`itemReturnsUnknown`). When a page has such an item, nothing of the page is taken in and the position does not move. The transaction of R35 writes one thing in their place: that the feed is stopped (R44), with the reason in brackets above and the item's source reference. Intake never skips an item, and never takes in what follows one. | ADR 0005 points 19 and 21; ADR 0004 points 16 and 17 | Tests |
| R40 | **When there is no page.** *Unreachable*: the run ends and has changed nothing. It logs one entry of level `Warning` with the account number and the port's reason. The feed is not stopped: it is only behind. *Unknown account*: the feed is stopped, with the reason `unknownAccount`, in one transaction that checks the position and the backend as R35 does, and gives a feed with no backend the adapter's name. *A fault*: an exception from the port, or a page that breaks R18 or R19 (not the last, and its position has not moved; no position, when it was asked after one; an item whose source reference names another backend than the adapter's). The run ends and has changed nothing, and logs one entry of level `Error` with the exception or what was wrong. The feed is not stopped: a fault of the adapter says nothing about the money. So does a transaction that R9 gave up on, at level `Warning`. The next tick starts a new run in every case. | ADR 0005 points 26, 30 and 35 | Tests |
| R41 | **A run that stops partway leaves nothing to undo.** The table "A run that stops" says what the store holds after a stop at each place, and what the next run does. | ADR 0005 point 26; CH roadmap, principle 3 | Tests |

A run that stops (R41):

| The run stops | The store then holds | The next run |
|---|---|---|
| Before the port has answered, or after its answer and before the page's transaction | What it held | Asks after the same position, and gets the same items, perhaps with more after them. |
| Inside the transaction of a page | What it held: the transaction is rolled back | The same. |
| After a page that was not the last | The page's entries, and the position after the page. The serving limit has not moved, so none of them is served. | Asks after the new position. |
| After the last page | The entries, the position, the result of the check, and the serving limit or the stop | Finds nothing new, and checks again. |

In every row the lock of R33 is free once the run's connection has ended.

### The backend balance check, the serving limit and the stopped feed

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R42 | **The backend balance check** is made in the transaction that takes the last page in, after the page's entries, whether or not the page had any. It compares the feed's last balance with the backend's balance of R23. They agree when they are the same money. There is no tolerance. It is the transaction of R35, which has held the feed to its backend by then ([CO2](co2-the-change-of-backend.md) R3). It writes the result as one row: the feed, its last sequence number, the two balances, the system time, and the business date that the run was given, or null when it was given none ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R13). A backend balance in another currency than the feed's is no comparison: no row is written, and the feed is stopped with the reason `balanceCurrency`. | ADR 0005 points 27, 28 and 30; ADR 0004, Consequences | Tests |
| R43 | **The serving limit.** When the check agrees, the same transaction moves the feed's serving limit to the feed's last sequence number, and writes the time of the check to the feed's row, as the feed's last check that agreed ([CH3](ch3-the-statement-feed.md) R26). Nothing else moves the limit or writes that time. After that, when the run was given a business date, the same transaction ends the feed's business dates before it, and writes a statement day for each ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R14). The limit never moves back: the database refuses a limit above the last sequence number, and no code lowers one. When the check does not agree, the limit stays, and the entries after it are in the store and are not served. | ADR 0005 point 29 | The database; tests |
| R44 | **A stopped feed.** A feed is stopped while its row holds the instant since which it is. A run stops a feed when the check does not agree (`balanceDiffers`), when R42 finds another currency (`balanceCurrency`), when an item cannot be taken in (R39), and when the backend does not have the account (`unknownAccount`). The row holds the instant, the reason, and the item's source reference when an item was the reason. A run that finds a feed already stopped leaves the instant as it is, and writes the reason it found itself. Intake goes on running for a stopped feed, and takes in what it can. | ADR 0005 points 30 and 31 | Tests |
| R45 | **A feed starts again** by one thing only: a check that agrees. The transaction that moves the serving limit also takes the stop off the row. No route, no operator and no other code declares a stopped feed sound. | ADR 0005 point 31 | Tests |
| R46 | **The alert.** Each worker remembers, for each feed, the reason of the stop that it has told of ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R16). A run that leaves a feed stopped for a reason that its worker has not told of logs one entry of level `Error`, after its transaction has committed, whether the run stopped the feed itself or found it stopped. The entry has the account number, the reason, and the item's source reference when an item was the reason; it has the adapter's text, or the two balances of a check that did not agree, when the run itself met them. It adds 1 to the counter `mybank.channels.feed.stops`, of the meter `MyBank.Channels`, with the reason as an attribute, when the feed was not stopped before. A run that leaves a feed stopped for a reason that its worker has told of logs one entry of level `Warning`. A run that starts a feed again logs one of level `Information`, and the worker forgets the reason. So a worker that starts tells once of every feed that is stopped, and an alert that was lost with a worker is made up for. The hosts send the metrics of every meter whose name begins with `MyBank.`, which is a change to SK3 R9. At the end of each run, however it ended, intake also records two gauges with the account number of the feed: whether it is stopped, `mybank.channels.feed.stopped`, and how many seconds ago its check last agreed, `mybank.channels.feed.last_agreed_check.age` ([CH7](ch7-credentials-and-what-the-bank-reports.md) R29). A jump of the backend's business date is an alert too, with a log entry of level `Error` and the counter `mybank.channels.business_date.jumps` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R33). No message is sent to anyone. | ADR 0005 point 30; CH roadmap, section 7, row 13 | Tests |
| R47 | **The health check `channels:feeds`.** A host that composes `Channels` has one more check in `/health`. It reads the store. It is about the live feeds alone: a withdrawn one is not counted ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R27). It is `healthy` when none of them is stopped, `degraded` when one or more are, while the bank is held at a jump of the business date ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R33), or while one of them is in another backend than the host's ([CO2](co2-the-change-of-backend.md) R20), and `unhealthy` when the store did not answer within 5 seconds. It carries five fields of its own: how many feeds there are, how many are stopped, how many have had no check that agreed, the oldest of the last checks that agreed ([CH7](ch7-credentials-and-what-the-bank-reports.md) R28), and the business date that the bank is held at, which is left out when it is held at none. In a host that has a backend it carries a sixth, `inAnotherBackend`: how many of them are in another backend ([CO2](co2-the-change-of-backend.md) R20). It names no account, and a feed that is behind changes no status. `degraded` is a new status of a check and of the whole answer. The whole answer is `unhealthy` when a check is, and otherwise `degraded` when a check is. `/health` answers `200` when the whole is `healthy` or `degraded`, and `503` when it is `unhealthy`: a stopped feed is the feed of one account, and the host still does its work for every other. This is a change to SK3 R7 and to its wire shape. | CH roadmap, section 7, row 13; ADR 0005 point 34; SK3 R7 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R48 | **Composing.** `BankWorker` references `Channels`, and `bank-worker` composes it: the store, intake, and the check of R47. It maps no route of `Channels`. `bank-api` composes the store, the check of R47 and, through the operator frame, the operator routes of `Channels` (R61), beside the frame of CH1, and runs no intake. Each host also composes the backend that its configuration names ([CH9](ch9-the-fineract-adapter-reading.md) R1 and R4), and `bank-worker` gives it to intake. Each host registers `TimeProvider.System` when it composes, and that is the only place where `Channels` is given a clock. | ADR 0001 points 5, 23 and 24; ADR 0003 point 6; CH1 R13 | Architecture test (SK1 R7, SK4 R5); tests |
| R49 | **A host with no backend.** A host gives `Channels` the implementation of the port when it composes it: the one that `Backend:Name` names, in the configuration of both hosts ([CH9](ch9-the-fineract-adapter-reading.md) R1). With no name a host has none to give. A `bank-worker` that has none starts, runs no tick, and logs one entry of level `Warning` that says so. Its health checks answer as R47 says. `bank-api` needs no backend for anything in CH2, and starts without one too. | ADR 0001 points 24 and 28; CH roadmap, item CH2 | Tests |
| R50 | **Configuration.** `Channels:Intake:Interval` is a time span as .NET reads one (`hh:mm:ss`), from 1 second to 1 hour. `Channels:Intake:MaxConcurrentRuns` is a whole number from 1 to 32. `Channels:Intake:BusinessDateJumpLimit` is a whole number of days from 1 to 366 ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R31). A value outside its form is a problem that names the variable. With a problem `bank-worker` does not start: it logs each, connects to nothing and exits with `2`, as SK3 R13 says. `bank-api` reads none of them. | SK3 R13; CH1 R20 | Tests |
| R51 | **The correcting entry.** An entry that corrects a fault of the store itself is appended by an operator, through an operator route, and never by a client. It is appended only to a feed that is stopped. It has a direction, an amount, a booking date and a value date that the operator gives, a text that says why, and the name of who appended it. It has no source reference, and it is marked as made from a correction. It is the next entry of the feed, by R31, and changes no earlier one. It does not start the feed again: the next check that agrees does. **CH2 builds none of this**: no route, no column and no value for it. The item that first meets a fault that needs one builds it, and changes the table by a new script. | ADR 0005 points 14 and 16; CH roadmap, section 7, row 12 | Review |
| R52 | **Documents.** The root `README.md` says: the two settings of R50; that `bank-worker` runs no intake until a backend is configured; the settings of R54 and R56, where the local operator listener is and how to read the local operator credential; that `docs/operator-routes.md` lists what an operator can do; and what `degraded` means in `/health`. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9 | Review |

### Operator routes

What ADR 0007 asks of every operator route is built here once, with the first route.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R53 | **The operator frame** is code of `Platform`. Every request to an operator path that arrives at the operator listener is answered by the frame or by a route in it, whatever its method. The frame does these in order, and stops at the first that answers: (1) it checks the operator credential (R56); (2) it looks for the route (R57); (3) for a `POST`, it reads the body (R58); (4) it calls the route. Every response carries `Cache-Control: no-store`, and none carries `MyBank-Contract-Version`. A result is written with the status `200` and the media type `application/json`. An error has the media type `application/problem+json` and a body with `status`, `kind`, `title` and `traceId`, and with `detail` when the frame or the route gave one, and no other member. `title` is a fixed text for the kind, written once in `Platform`. `traceId` is the trace id of CH1 R24. The kinds and their statuses are in the table under "Routes and wire shapes". | ADR 0007 points 22, 25, 27 and 42 | Tests |
| R54 | **The operator listener.** `Operator:Url`, in the configuration of `bank-api`, is one URL: the scheme `http`, a host, a port from 1 to 65535, and nothing after it. With it the host listens there as well as where `ASPNETCORE_URLS` says, and a request has arrived at the operator listener when the local port of its connection is that port. Each of these is a problem: a value outside that form, and a port that an address of `ASPNETCORE_URLS` has too. With a problem `bank-api` does not start: it logs each, connects to nothing and exits with `2` (SK3 R13). With no value the host starts, serves no operator route, and logs one entry of level `Information` that says so. `bank-worker` does not read the setting. No code names a port. | ADR 0007 points 10 and 12 to 14; SK3 R11 and R13 | Tests |
| R55 | **Which address serves what.** At the operator listener: an operator path goes to the operator frame; `/alive` and `/health` answer as at every address; every other path answers `404` with no body, a contract path included, and the frame of CH1 does not touch it. At every other address: an operator path answers `404` with no body, with or without a credential, and all else is as before. This is a change to CH1 R14 and to SK3 R14. | ADR 0007 point 11 | Tests |
| R56 | **Operator credentials** are configuration of `bank-api`, under `Operator:Credentials`: each has a name, which is its key, and a secret, which is its value. A name is 1 to 35 characters, each a letter, a digit or a hyphen. A secret is 32 to 128 characters, each a letter, a digit, or one of `-`, `.`, `_` and `~`. Each of these is a problem, which names the variable and never holds a secret: a name or a secret outside its form; two names with the same secret; and, since 2026-12-29, a name that the bank records for itself, in any letter case. There is one, `eod`: it is the name of who asks for whatever EOD does ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R6), and an operator who had it could not be told from EOD in any record. `bank-api` hands the reserved names to the check, which itself knows none. With a problem `bank-api` does not start, as in R54. A request has a good operator credential when it has exactly one `Authorization` header, whose value is the scheme `Bearer`, one space and the secret of an operator credential, compared exactly, in a way whose time does not depend on where two secrets differ. The scheme is compared without regard to letter case. Any other request to an operator path at the operator listener is answered `401`, `unauthenticated`, with the header `WWW-Authenticate: Bearer` and no `detail`, before the path is matched and before a byte of the body is read. With an operator listener and no operator credential the host starts, logs one entry of level `Warning` that says so, and answers every operator path so. A credential of a corporate customer is no operator credential: the two sets are kept in two places, and nothing compares them ([CH7](ch7-credentials-and-what-the-bank-reports.md) R22). No operator secret is in git, in a log entry, in a response or in a record. | ADR 0007 points 15 to 21 | Tests |
| R57 | **A path that is no route.** With a good credential, a request whose path matches no route of the tables is answered `404`, `unknownRoute`. One whose path matches a route, with a method that no route of that path has, is answered `405`, `unknownRoute`, with an `Allow` header that lists the methods the path has. A path is matched whole and a method exactly, as in the frame of CH1 ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R13 and R14): an operator path with an empty segment, or with a `/` at its end, is no route. | ADR 0007 point 25 | Tests |
| R58 | **Reading a request.** A route names the fields of its body: for each, its name, whether it must be there, and whether it is a string, a whole number, a true-or-false, an object or, since [CL3](cl3-the-gl-and-the-posting-engine.md) R2, a list. Of a list the frame checks that it is one, and the route reads what is in it. The body of a `POST` is one JSON object in UTF-8, of at most 65,536 bytes, sent as `application/json`. The frame answers `400`, `invalidRequest`, with a `detail` that says what was wrong, without calling the route, for: another media type; a body that is no such object, or is larger; a body that cannot be read to its end, such as one sent in chunks that are not well formed; a field whose name is not text, and a string that is not text, such as `"\ud800"`, half of a surrogate pair; a field that the route did not name; a field that is there twice; a field that must be there and is not; a `null`; and a value of another JSON type than the route named. A request with a query parameter that the route did not name is answered the same way, and no route of CH2 names one. A route refuses a value outside its form the same way, before it records anything. The body of a `GET` is not read. | ADR 0007 points 22 and 24 | Tests |
| R59 | **A fault, and "try again later".** An exception that leaves a route, or the frame itself, is answered `500`, `internalError`, with no `detail`. The frame logs it once, at level `Error`, with the exception and the trace id. Nothing of the exception is in the response. When the response had already begun, the frame logs the same and ends the connection. A client that ends its request before it is answered makes no fault, as CH1 R22 says: nothing is written, and the entry of R60 says so. A route whose use case gave "try again later" (R9) is answered `503`, `unavailable`. | ADR 0007 points 25 and 26; CH1 R22 | Tests |
| R60 | **What is logged.** For every request to an operator path at the operator listener, the frame logs one entry of level `Information` when it has answered: the operator's name, the method, the path, the status and the trace id. For a request with no good credential the entry has no name. For a request that its client ended before it was answered, the entry says that in place of a status, and has the exception. No entry holds a body, a query string or a header. | ADR 0007 point 39 | Tests |
| R61 | **The tables of operator routes.** `Platform` has the type of an operator route: its method, its path, the fields of R58, and what answers it. What answers is given the operator's name, the fields and the values of the path's parameters, each the segment of the path as the server gives it, which has decoded it once ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R12), and gives back a result, or `invalidRequest` with a `detail`, or "request id reused", or "try again later". The frame writes "request id reused" as `409`, `requestIdReused`, with no `detail` ([CH5](ch5-simulated-clearing.md) R24). A project above the hosts that has operator routes gives them in one public table. `Channels` has one, which holds the route of R62, and `Payments` has one from CH5 on. `bank-api` hands the frame the tables of the modules it composes, and `bank-worker` hands it none. No module maps an operator route itself. One test finds every such table in the assemblies of the projects above the hosts, so a new table needs no change to the test, and fails on: a path that is not under `/operator/channels/` for a table of `Channels`, `/operator/payments/` for one of `Payments`, or `/operator/core/` for one of a core project; a method other than `GET` and `POST`; a literal segment that is not in lower case with hyphens, or a parameter that is not a word in lowerCamelCase; two routes with one method and one path; and a difference from the note of R63. | ADR 0007 points 7 to 9, 43 to 45 and 52 | Tests |
| R62 | **The route that starts a feed** is `POST /operator/channels/feeds`. Its body has two fields, both strings that must be there: `accountNumber` and `currency`. It calls the use case of R28 with the operator's name, and does nothing else. It answers as the table under "Routes and wire shapes" says. The request names a state, so a repeat is harmless by what it asks for, and it has no request id. | ADR 0007 points 23, 31 and 41; R28 | Tests |
| R63 | **The note.** `docs/operator-routes.md` carries the front matter of [../README.md](../README.md), with the status `note`. It has one table whose columns are "Method", "Path", "What it does" and "Spec", with one row for each operator route that the bank serves, and under the table one `curl` request for each route, which a person can copy. It is created in the commit that adds the route of R62, with that route's row. The test of R61 reads the method and the path of each row: every route of every table has a row, and no row is without a route. | ADR 0007 point 48 | Tests; review for the texts |
| R64 | **The local run.** The AppHost gives `bank-api` the operator listener `http://127.0.0.1:14412`, and one operator credential, named `local`. It makes the secret at random the first time it needs it, 32 characters of letters and digits, and keeps it in its secrets store, as it keeps the local passwords (SK3 R18). It gives `bank-worker` neither. `14412` joins the table of SK3 R19. | ADR 0007 points 13 and 21; SK3 R18 and R19 | By hand |

What these rules do not see:

- **A wrong counterparty or a wrong text.** The check compares amounts (ADR 0005, "What is left open"). Two faults that cancel pass it.
- **An adapter that breaks R26 in a way that adds up.** An item that is given again under another source reference becomes a second entry, and the check then stops the feed. An item that the adapter never gives, with a balance that leaves it out too, is seen by nobody.
- **A feed for an account that no backend will ever have.** It is stopped with `unknownAccount` and stays so, and `channels:feeds` stays `degraded`, until an operator withdraws the feed ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R24): it has never agreed.
- **A feed that is far behind.** A backend that is out of reach for a day stops no feed and raises no alert: the run logs a warning each tick. The bank reports it and does not judge it: `channels:feeds` gives the oldest of the feeds' last checks that agreed, and each feed has a gauge of its own ([CH7](ch7-credentials-and-what-the-bank-reports.md) R28 and R29).
- **A feed whose run goes on for a long time.** It is passed over at each tick, and holds one slot. It keeps no other feed waiting while a slot is free: as many slow feeds as there are slots do ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md), "What these rules do not see"). The bank logs a warning at each tick, and no status changes.
- **Two movements undone at once in the database.** That one movement is undone at most once (R39) is kept by code, inside the lock of R31. No key keeps it.
- **The growth of `channels.BackendBalanceCheck`.** Every check is a row (ADR 0005 point 30): at the interval of one minute, 1,440 rows a day for each feed, whether or not anything happened. At this bank's size that costs little. A shorter interval costs more rows.
- **A literal that is not SQL.** R14 cannot tell, as SK4 R6 cannot. `dbo.SchemaJournal` belongs to no project by a script, and R14 does not look for it.
- **A table that no `DbContext` maps.** R13 compares what is mapped. A table that only hand-written SQL reads is checked by R14 alone.
- **A member of EF Core reached another way**: by reflection, or through a library. R15 finds named members, as SK4 does.
- **Who can reach the operator listener.** The host listens where `Operator:Url` says, and cannot tell a loopback address from one that the internet reaches. That the listener is published no further than the machine is CO1's to do and to check (ADR 0007 point 13).
- **Two frames.** The frame of CH1 and the operator frame do like things in two places. Whether they share code is a refactoring that changes no rule.
- **A route that reads its fields loosely.** R58 keeps out what the route did not name. That a route refuses a value outside its form, and records nothing before it has, is for that route's own tests.

## Domain types

### In `Primitives`

| Type | Holds | Keeps |
|---|---|---|
| `Currency` | A code and its decimal places | R1 |
| `Money` | An amount and a `Currency` | R2, R3 |
| `BusinessDate` | One calendar date | R4 |

### In `Backends.Port`

The interfaces are in the namespace `MyBank.Backends.Port`. The types they carry are in `MyBank.Backends.Port.Domain`.

| Type | Holds | Keeps |
|---|---|---|
| `IBackendActivity` | The name of the backend, as R19 has it in a source reference. One operation: the activity of an account after a position. Its answer is an `ActivityAnswer`. | R18, R25 |
| `IBackendBusinessDate` | One operation: the backend's business date, or unreachable. | R24, R25 |
| `AccountNumber` | The text of an account number | R17 |
| `IntakePosition` | The text an adapter made | R18 |
| `SourceReference` | The backend's name and the backend's id | R19 |
| `Movement` | What R20 lists | Its amount is above zero |
| `Undoing` | What R21 lists | Its two source references differ |
| `UnreadableItem` | A reason, and a source reference or none | R22 |
| `ActivityPage` | The items, the position after them or none, and the balance when the page is the last | At most 200 items. The balance is there exactly when the page is the last. The position is none only when the page is the last and has no item |
| `ActivityAnswer` | A page, unknown account, or unreachable with its reason | R25 |
| `Direction` | `Credit` or `Debit` | |
| `MovementKind` | `Ordinary`, `Interest` or `Tax` | |

The booking side of the port, `IBackendBooking`, and its types, `BookingRequest`, `BookingReference`, `BookingAnswer` and `RefusalReason`, are CH4 R30 to R33.

A type that keeps a form refuses to be made out of it: a test cannot build a movement of zero or a source reference with a space. What a page cannot keep by itself, such as a position that has not moved, is R40's.

### In `Platform`

| Type | Holds | Keeps |
|---|---|---|
| `OperatorRoute` | A method, a path, the fields of its body, and what answers it | The method is `GET` or `POST`. The path begins with `/operator/` |
| `OperatorField` | A name, whether it must be there, and its JSON type | The name is a word in lowerCamelCase |
| `OperatorAnswer` | A result, `invalidRequest` with a `detail`, "request id reused", or "try again later" | R58, R59, R61 |

These are not domain code: they are in no `Domain` namespace, and domain code does not name them (SK4 R3). What `Platform` gives for a `DbContext`, for the mapping and for R9 is under R6 to R9.

### In `Channels`

The calculation of intake is domain code, in a namespace `Domain` of `Channels`. It is given values and gives values back, and reaches no database and no port (ADR 0001 point 14).

| What | Given | Gives back |
|---|---|---|
| Taking a page in | The feed's account, currency, last sequence number and last balance; the page; for every source reference the page names, the entry of the feed that carries it, if there is one; for each such entry that was made from a movement, whether the feed has undone it; for every booking reference the page's movements carry, what the payments module knows of it, and whether an entry carries it already (CH4 R43 and R45); a new entry id for each item; the system time | The entries to append, with their sequence numbers and statement balances, and the feed's new last number and balance. Or the first item that cannot be taken in, with its reason (R36 to R39, CH4 R44 and R45) |
| The check | The feed's last balance and the backend's balance | Agreed, differs, or another currency (R42) |

The use cases of `Channels` that reach the database are not domain code: starting a feed, a run, the transactions of R35 and R42, and the read of R47. Each is tested against a database (ADR 0001 point 15).

## Tables

`0002_channel_store.sql` creates three tables in `channels`. All text is matched exactly, in the binary collation. No column has a default.

### `channels.Feed`

One row for each feed. It is the only one of the three whose rows change.

| Column | Type | Null | Holds |
|---|---|---|---|
| `FeedId` | `int`, `IDENTITY` | No | The store's own id for the feed. The primary key, `PK_Feed`. A gap in it means nothing. |
| `AccountNumber` | `nvarchar(19)` | No | The account's number (R17). Unique, `UQ_Feed_AccountNumber`, until `0012_withdrawals_and_business_dates.sql`: from then on unique with `Replaces`, `UQ_Feed_AccountNumber_Replaces` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R42). |
| `Currency` | `char(3)` | No | The feed's currency, and the currency of `LastStatementBalance`. |
| `StartedAt` | `datetimeoffset` | No | The system time at which the feed was started. It decides nothing. |
| `StartedBy` | `nvarchar(35)` | No | The name of the operator who started the feed (ADR 0007 point 38). |
| `IntakePosition` | `nvarchar(200)` | Yes | The intake position, as the adapter made it. Null until the first page is taken in. |
| `LastSequenceNumber` | `bigint` | No | The sequence number of the feed's last entry, or 0. |
| `LastStatementBalance` | `decimal(19,4)` | No | The feed's last balance. |
| `ServingLimit` | `bigint` | No | The serving limit, or 0. `CK_Feed_ServingLimit`: from 0 to `LastSequenceNumber`. |
| `StoppedSince` | `datetimeoffset` | Yes | The system time at which the feed stopped. Null while it is not stopped. |
| `StopReason` | `nvarchar(30)` | Yes | One of the reasons of R39, R42 and R44. |
| `StopItemBackend` | `nvarchar(20)` | Yes | The backend's name in the source reference of the item that stopped the feed, when there is one. |
| `StopItemId` | `nvarchar(100)` | Yes | The backend's id in that source reference. |
| `LastAgreedCheckAt` | `datetimeoffset` | Yes | The system time of the feed's last backend balance check that agreed (R43). Null until one has. `0003_corporate_customers.sql` adds it ([CH3](ch3-the-statement-feed.md) R27). |
| `NextStatementDate` | `date` | Yes | The first business date that has not ended for the feed. Null until the feed's first check that agreed in a tick that had a business date. `0010_statement_days.sql` adds it ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R11). |
| `Replaces` | `int` | Yes | The withdrawn feed of the same account that this feed replaces. Null for the first feed of an account. `0012_withdrawals_and_business_dates.sql` adds it (CH10 R26 and R42). |
| `Backend` | `nvarchar(20)` | Yes | The backend that the feed is in. Null until a run has written to the row. `CK_Feed_Backend` keeps it from being empty. `0034_feed_backend_and_carry_overs.sql` adds it ([CO2](co2-the-change-of-backend.md) R2 and R28). |

`CK_Feed_Stop`: `StopReason` is there exactly when `StoppedSince` is, and the two item columns only then.

### `channels.StatementEntry`

One row for each statement entry. Append-only (R11). The primary key, `PK_StatementEntry`, is `FeedId` and `SequenceNumber`.

| Column | Type | Null | Holds |
|---|---|---|---|
| `FeedId` | `int` | No | The feed. `FK_StatementEntry_Feed`. |
| `SequenceNumber` | `bigint` | No | The sequence number, from 1 (R31). |
| `EntryId` | `nvarchar(35)` | No | The entry id (R30). Unique over all feeds, `UQ_StatementEntry_EntryId`. |
| `MadeFrom` | `nvarchar(10)` | No | `movement` or `undoing`. |
| `Direction` | `nvarchar(6)` | No | `credit` or `debit`. |
| `Amount` | `decimal(19,4)` | No | The amount, above zero. |
| `Currency` | `char(3)` | No | The currency of `Amount` and of `StatementBalance`. It is the feed's. |
| `StatementBalance` | `decimal(19,4)` | No | The statement balance as at this entry (R31). |
| `BookingDate` | `date` | No | The booking date, as the backend recorded it. |
| `ValueDate` | `date` | No | The value date, as the backend recorded it. |
| `Kind` | `nvarchar(20)` | No | `ordinary`, `interest` or `tax`. |
| `SourceBackend` | `nvarchar(20)` | No | The backend's name in the source reference. |
| `SourceId` | `nvarchar(100)` | No | The backend's id in the source reference. Unique with `FeedId` and `SourceBackend`, `UQ_StatementEntry_Source`. |
| `ReturnOf` | `nvarchar(35)` | Yes | The entry id of the entry this one returns. `FK_StatementEntry_ReturnOf` points to an entry of the same feed. |
| `AppendedAt` | `datetimeoffset` | No | The system time at which the entry was appended. It decides nothing. |
| `BookingReference`, `EndToEndId`, `CounterpartyName`, `CounterpartyAccount`, `Reference` | | Yes | What the entry carries of the payment behind it: [CH4](ch4-payment-instructions.md) R29 and R44. `0005_entry_payment_details.sql` adds them. |
| `ReturnReason` | `nvarchar(4)` | Yes | Why a payment came back, on the entry of the credit that sent it back: [CH5](ch5-simulated-clearing.md) R28 and R29. `0007_entry_return_reason.sql` adds it. |

Check constraints keep the three sets of words, an amount above zero, a sequence number from 1, a return of that is not the entry itself, and a return of on every entry made from an undoing.

### `channels.BackendBalanceCheck`

One row for each backend balance check. Append-only (R11).

| Column | Type | Null | Holds |
|---|---|---|---|
| `CheckId` | `bigint`, `IDENTITY` | No | The order of the checks. The primary key, `PK_BackendBalanceCheck`. A gap in it means nothing. |
| `FeedId` | `int` | No | The feed. `FK_BackendBalanceCheck_Feed`. |
| `SequenceNumber` | `bigint` | No | The feed's last sequence number at the check, or 0. |
| `StatementBalance` | `decimal(19,4)` | No | The feed's last balance at the check. |
| `BackendBalance` | `decimal(19,4)` | No | The backend's balance. |
| `Currency` | `char(3)` | No | The currency of both. |
| `CheckedAt` | `datetimeoffset` | No | The system time of the check. |
| `BusinessDate` | `date` | Yes | The business date that the backend gave before the run of the check read any activity, or null when it gave none. Null in a row from before this column. `0010_statement_days.sql` adds it ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R13). |

The check agreed when the two balances are equal. No column repeats that. `IX_BackendBalanceCheck_FeedId` is over `FeedId` and `CheckId`, for the latest check of a feed.

### The script

```sql
-- owner: Channels
-- The channel store: feeds, statement entries and the results of the backend balance checks (CH2).

CREATE TABLE channels.Feed
(
    FeedId int IDENTITY(1,1) NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    StartedAt datetimeoffset NOT NULL,
    StartedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    IntakePosition nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL,
    LastSequenceNumber bigint NOT NULL,
    LastStatementBalance decimal(19,4) NOT NULL,
    ServingLimit bigint NOT NULL,
    StoppedSince datetimeoffset NULL,
    StopReason nvarchar(30) COLLATE Latin1_General_100_BIN2 NULL,
    StopItemBackend nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    StopItemId nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_Feed PRIMARY KEY (FeedId),
    CONSTRAINT UQ_Feed_AccountNumber UNIQUE (AccountNumber),
    CONSTRAINT CK_Feed_LastSequenceNumber CHECK (LastSequenceNumber >= 0),
    CONSTRAINT CK_Feed_ServingLimit CHECK (ServingLimit >= 0 AND ServingLimit <= LastSequenceNumber),
    CONSTRAINT CK_Feed_Stop CHECK (
        (StoppedSince IS NULL AND StopReason IS NULL AND StopItemBackend IS NULL AND StopItemId IS NULL)
        OR (StoppedSince IS NOT NULL AND StopReason IS NOT NULL))
);

CREATE TABLE channels.StatementEntry
(
    FeedId int NOT NULL,
    SequenceNumber bigint NOT NULL,
    EntryId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    MadeFrom nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Direction nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    StatementBalance decimal(19,4) NOT NULL,
    BookingDate date NOT NULL,
    ValueDate date NOT NULL,
    Kind nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SourceBackend nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SourceId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ReturnOf nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    AppendedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_StatementEntry PRIMARY KEY (FeedId, SequenceNumber),
    CONSTRAINT FK_StatementEntry_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT UQ_StatementEntry_EntryId UNIQUE (EntryId),
    CONSTRAINT UQ_StatementEntry_FeedId_EntryId UNIQUE (FeedId, EntryId),
    CONSTRAINT UQ_StatementEntry_Source UNIQUE (FeedId, SourceBackend, SourceId),
    CONSTRAINT FK_StatementEntry_ReturnOf FOREIGN KEY (FeedId, ReturnOf)
        REFERENCES channels.StatementEntry (FeedId, EntryId),
    CONSTRAINT CK_StatementEntry_SequenceNumber CHECK (SequenceNumber >= 1),
    CONSTRAINT CK_StatementEntry_Amount CHECK (Amount > 0),
    CONSTRAINT CK_StatementEntry_MadeFrom CHECK (MadeFrom IN (N'movement', N'undoing')),
    CONSTRAINT CK_StatementEntry_Direction CHECK (Direction IN (N'credit', N'debit')),
    CONSTRAINT CK_StatementEntry_Kind CHECK (Kind IN (N'ordinary', N'interest', N'tax')),
    CONSTRAINT CK_StatementEntry_ReturnOf CHECK (
        (ReturnOf IS NULL OR ReturnOf <> EntryId)
        AND (MadeFrom <> N'undoing' OR ReturnOf IS NOT NULL))
);

CREATE TABLE channels.BackendBalanceCheck
(
    CheckId bigint IDENTITY(1,1) NOT NULL,
    FeedId int NOT NULL,
    SequenceNumber bigint NOT NULL,
    StatementBalance decimal(19,4) NOT NULL,
    BackendBalance decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CheckedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BackendBalanceCheck PRIMARY KEY (CheckId),
    CONSTRAINT FK_BackendBalanceCheck_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT CK_BackendBalanceCheck_SequenceNumber CHECK (SequenceNumber >= 0)
);

CREATE INDEX IX_BackendBalanceCheck_FeedId ON channels.BackendBalanceCheck (FeedId, CheckId);

DENY UPDATE, DELETE ON channels.StatementEntry TO channels_module;
DENY UPDATE, DELETE ON channels.BackendBalanceCheck TO channels_module;
DENY DELETE ON channels.Feed TO channels_module;
```

`UQ_StatementEntry_FeedId_EntryId` says nothing that `UQ_StatementEntry_EntryId` does not. It is there for `FK_StatementEntry_ReturnOf` to point to, so that the database itself keeps a return of inside its feed. Neither `IDENTITY` numbers a thing that must have no gap (ADR 0002 point 17).

### The fields of a statement entry

ADR 0005 leaves the fields of a statement entry to this spec. These are all of them. CH2 builds the ones it can fill. The others are added as columns that may be null, by the script of the item that first fills them. CH4 adds five of them ([CH4](ch4-payment-instructions.md) R29): their greatest lengths come from the contract change of CH3, and the form of a booking reference from CH4 R16.

| Field | Comes from | Built by |
|---|---|---|
| Entry id | The channel layer (R30) | CH2 |
| Sequence number, statement balance | The channel layer (R31) | CH2 |
| Made from: a movement or an undoing | The item | CH2. A correction is R51's. |
| Direction, amount and currency | The movement. For an undoing, the entry it undoes, turned round | CH2 |
| Booking date, value date | The backend, unchanged | CH2 |
| Kind | The movement. For an undoing, the entry it undoes | CH2. What a client is shown of it is CH3's (CH roadmap, section 7, row 19). |
| Source reference | The adapter | CH2 |
| Return of | For an undoing, the entry it undoes. For a booking that returns an earlier one, the entry that carries the earlier booking reference (ADR 0005 point 25) | CH2 for an undoing; CH5 for a payment that came back, on a credit entry; CH6 for an inward payment that went back, on a debit entry ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R33) |
| The system time of appending | The `TimeProvider` | CH2 |
| Booking reference | The movement | CH4 |
| End-to-end id, counterparty name, counterparty account, reference text | The payments module, by the booking reference. From CH6 on a debit entry may have a payer as its counterparty | CH4, CH5 and CH6 |
| Return reason | The payments module. What an undoing shows as its reason is CH3's | CH5, on a credit entry; CH6, on a debit entry |

## Routes and wire shapes

CH2 adds no route to the outward contract.

### The health check

The body of SK3 gets one more status, `degraded`, and a host that composes `Channels` one more check. [CH7](ch7-credentials-and-what-the-bank-reports.md) gives that check fields of its own (R28), and a host that composes the store of `Payments` one check more, `payments:waiting` (R32). In a host with no backend:

```json
{
  "status": "degraded",
  "checks": [
    { "name": "database:core", "status": "healthy" },
    { "name": "database:channels", "status": "healthy" },
    { "name": "database:payments", "status": "healthy" },
    { "name": "channels:feeds", "status": "degraded", "feeds": "6", "stopped": "1", "unchecked": "0", "oldestCheckedDateTime": "2026-12-23T01:02:03Z" },
    { "name": "payments:waiting", "status": "healthy", "instructions": "0", "recalls": "0", "clearingBookings": "0" }
  ]
}
```

| Route | Status | Body |
|---|---|---|
| `GET /alive` | `200` | As before. |
| `GET /health` | `200` when no check is `unhealthy`, `503` when one is | `status`, the three checks of SK3 R8, then `channels:feeds`, and last `payments:waiting`. A host that has a backend has `channels:backend` between the two, with fields of its own ([CH9](ch9-the-fineract-adapter-reading.md) R28; [CH7](ch7-credentials-and-what-the-bank-reports.md) R26 and R35). |

### Operator routes

An operator route is not part of the outward contract: the contract description does not have it, and its path does not begin with `/v<major>/`. This section is its description (ADR 0007 point 46).

What every operator route answers, at the operator listener:

| Request to an operator path | Status | Kind | Extra header |
|---|---|---|---|
| With no good operator credential | `401` | `unauthenticated` | `WWW-Authenticate: Bearer` |
| A path that is no route | `404` | `unknownRoute` | |
| A method that the path does not have | `405` | `unknownRoute` | `Allow` |
| A body or a field that R58 refuses | `400` | `invalidRequest` | |
| A request id used before with other content | `409` | `requestIdReused` | |
| A fault | `500` | `internalError` | |
| "Try again later" | `503` | `unavailable` | |

`requestIdReused` is in the frame's list from CH2 on. The first route that has a request id serves it.

The body of an error, as `application/problem+json`:

```json
{
  "status": 400,
  "kind": "invalidRequest",
  "title": "The request is not one that this route takes.",
  "detail": "The field 'curency' is not a field of this route.",
  "traceId": "0af7651916cd43dd8448eb211c80319c"
}
```

### Starting a feed

```
POST /operator/channels/feeds
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "accountNumber": "99-0001-0000045-000", "currency": "NZD" }
```

| Field | Holds |
|---|---|
| `accountNumber` | The account's number, in the one spelling of R17. |
| `currency` | The code of the account's currency, one of R1. |

The result is an object with one field, `outcome`:

| The use case answers | The route answers |
|---|---|
| Started | `200`, `{ "outcome": "started" }` |
| Already started | `200`, `{ "outcome": "alreadyStarted" }` |
| Currency differs | `200`, `{ "outcome": "currencyDiffers" }`: an answer about the bank's business is a result (ADR 0007 point 23) |
| Text that is no account number, or a code that is no currency | `400`, `invalidRequest`, with a `detail` that names the field |
| "Try again later" (R9) | `503`, `unavailable` |

### Configuration

What CH2 adds to `bank-worker`:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Channels:Intake:Interval` | `Channels__Intake__Interval` | The wait between two ticks (R32, R50). | `00:01:00` |
| `Channels:Intake:MaxConcurrentRuns` | `Channels__Intake__MaxConcurrentRuns` | How many runs of one worker go on at once, across ticks (R32, R50). | `4` |
| `Channels:Intake:BusinessDateJumpLimit` | `Channels__Intake__BusinessDateJumpLimit` | By how many days the backend's business date may move on before the move is a jump ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R31). | `5` |

What CH2 adds to `bank-api`:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Operator:Url` | `Operator__Url` | The address of the operator listener (R54). | No operator route is served. |
| `Operator:Credentials:<name>` | `Operator__Credentials__<name>` | The secret of the operator credential of that name (R56). | Every operator route answers `unauthenticated`. |

Both hosts already hold `ConnectionStrings:Channels` (SK3). With CH2 it is first used for more than the start-up check and a health check.

## Test list

Tests are in these projects.

- `Primitives.Tests`, `Backends.Port.Tests`: tests of types, with no database.
- `Platform.Tests`: tests against a test database. Where one needs a table, it uses `channels.Feed`, connected as `mybank_channels`. It also holds the tests of the operator frame. Such a test builds a small web program of its own that listens at two loopback ports, with the frame at one of them, a table of routes that the test gives it and the operator credentials that the test gives it, and calls it over HTTP. The made-up routes are: `GET /operator/test/things`, which gives back a small object with the operator's name; `POST /operator/test/things`, with a field `name`, a string that must be there, and a field `count`, a whole number that may be left out; `GET /operator/test/faults`, which throws; and `POST /operator/test/busy`, which gives "try again later".
- `Channels.Tests`: the domain code of intake, with no database; and the use cases, against a test database and the canned backend, with a `TimeProvider` that the test controls. Each test starts feeds of its own, under account numbers that no other test uses (ADR 0002 point 28). A test that reads every feed of the store, as a tick and the check of R47 do, asks for a fresh database.
- `SchemaApplicator.Tests`: the script tests.
- `Architecture.Tests`: R14 and R15, each proved against a case made to break it, as in SK4.
- `ServiceDefaults.Tests` and `Hosts.Tests`: the health check's new status, and the hosts.

A test of a rule about amounts uses JPY and KWD as well as NZD (ADR 0004 point 41).

### R1 to R4 `Currency`, `Money` and `BusinessDate`

- `NZD`, `USD`, `JPY` and `KWD` each make a currency with 2, 2, 0 and 3 decimal places. `nzd`, `NZD ` with a space, `XXX`, the empty text and no text make none.
- Two currencies made from `NZD` are equal. `NZD` and `USD` are not.
- `10.50` NZD, `10.5` NZD and `10.5000` NZD are made, and are equal. `10.505` NZD is not made. `1050` JPY is made, and `10.5` JPY is not. `1.234` KWD is made, and `1.2345` KWD is not.
- Zero and `-0.01` NZD are made.
- `999999999999999.99` NZD is made. `1000000000000000.00` NZD is not. The first plus `0.01` NZD fails.
- `10.50` plus `0.25` is `10.75`. `10.50` less `20.00` is `-9.50`. `10.50` negated is `-10.50`. `10.50` is below `10.51`.
- `10.50` NZD plus `1.00` USD throws. So do the subtraction and the comparison. `10.50` NZD and `10.50` USD are not equal, and asking that does not throw.
- No public member of `Money` multiplies or divides, and none converts to or from `decimal`: read from the type by reflection.
- As text: `10.50`; `-0.01`; `0.00`, also for an amount made from `-0.00`; `1050` for JPY; `0.000` for KWD; `1234567.89` with no separator. For a log entry, `10.50 NZD`. Under a culture with a decimal comma the text is the same.
- A business date of 2026-12-21 is written `2026-12-21`. Moved by 11 days it is 2027-01-01, and by -21 it is 2026-11-30. 2026-12-21 is before 2026-12-22.
- 2026-02-30 makes no business date.
- No public member of `BusinessDate` takes a `TimeProvider`, a `DateTime` or a `DateTimeOffset`: read by reflection.

### R6 to R8 The `DbContext` and the mapping

- A feed written with the currency `KWD` and a last balance of `1.234` is read back as that money.
- A feed's `StartedAt` written as an instant with offset zero is read back the same. Writing one with the offset `+13:00` fails, and no row is written.
- A statement entry's booking date of 2026-12-05 is read back as that business date.
- A row whose `Currency` was set to `XXX` past the types, by the test's fixture as the owner login, fails when it is read. So does a row of NZD whose amount was set to `1.005`.
- **The driver.** `1.00005`, sent as a parameter of the type `decimal(19,4)` into `LastStatementBalance`, is stored as `1.0001`. `-1.00005` is stored as `-1.0001`, and `1.00004` as `1.0000`. None is an error.
- A connection that `Platform` opened has a lock time-out of 5000 milliseconds, read with `@@LOCK_TIMEOUT`. Opened a second time from the pool, it has it still.

### R9 Running a use case again

- A use case that succeeds is run once.
- **A deadlock.** Two use cases each take an update lock on one of two feeds and then on the other, in opposite orders, held apart by the test until both have their first lock. Both end well. One of the two functions was run twice.
- **A lock that is not granted.** A transaction of the test holds an update lock on a feed. A use case that asks for the same lock, with a time-out of 200 milliseconds, is run three times and then gives "try again later". The feed's row is as it was.
- The same, and the test lets go of the lock after the first run: the use case ends well on its second.
- A use case that throws an exception of its own is run once, and the exception reaches the caller.
- A use case that failed on its first run after a write, and succeeded on its second, left one row and not two.

### R10 to R12 The script, the rights and the text columns

- The real scripts pass every script test. Applied to an empty database, the carried set gives the three tables, and applied again it changes nothing (SK2 R39).
- As `mybank_channels`: a feed, a statement entry and a check are inserted. An `UPDATE` of the entry is refused with SQL Server's error 229, and so is a `DELETE` of it. The same for the check. A `DELETE` of the feed is refused. An `UPDATE` of the feed's `ServingLimit` succeeds.
- As `mybank_payments`: a `SELECT` from `channels.StatementEntry` is refused.
- The database refuses: a second feed for one account number; a second entry with the same feed and sequence number; an entry id that another feed's entry has; a second entry of a feed with the same source reference; an amount of zero; a `Direction` of `Credit` with a capital; a return of that names an entry of another feed; a return of that names the entry itself; an entry made from an undoing with no return of; a serving limit above the last sequence number; a stop reason with no `StoppedSince`.
- **Text columns.** Each of these, in a script of a made-up folder, is a failure that names the script and the line: a column `varchar(10)`; `nchar(3)`; `text`; `char(2)`; `char(3)` with no collation; `char(3)` with the collation `Latin1_General_100_CI_AS_SC`.

### R13 Each model against the database

- The real `DbContext` of `Channels` passes.
- The test finds that `DbContext` by itself: the list of what it found holds it.
- Each of these is a failure that names the `DbContext`, the table and the column. Each is a `DbContext` that the test wrote, over `channels.Feed`: a column `Missing` that the table lacks; `Currency` mapped as `nvarchar(3)`; `AccountNumber` mapped as `nvarchar(20)`; `IntakePosition` mapped as not null; `LastStatementBalance` mapped as `decimal(18,2)`; a model that leaves `ServingLimit` out; a key on `AccountNumber`.
- A `DbContext` that maps a table `channels.Nothing` is a failure.
- A column that the mapping marks as an amount, mapped onto `LastSequenceNumber`, is a failure that names ADR 0004 point 12. So is a column marked as a currency onto `AccountNumber`.
- **Ownership.** With a made-up script set in which `Payments` owns `channels.Feed`, the `DbContext` of `Channels` is a failure that names the table and both projects.
- A `DbContext` with no constructor that the test can use is a failure, not a pass.

### R14, R15 The architecture test

- The real repository passes both.
- A case project `Payments` with the literal `SELECT * FROM channels.StatementEntry` is a failure that names the type, the table, its owner and ADR 0002 point 33. So is `[channels].[statemententry]`, and the name as the argument of an attribute.
- The same literal in a case project `Channels` is no failure.
- `channels.StatementEntryArchive` and `mychannels.StatementEntry` are no failure: not whole words.
- A case project that calls `Database.EnsureCreated()` is a failure that names the type, the member and ADR 0002 point 22. So is `EnsureDeletedAsync`, `Migrate`, and `EnsureCreated` inside a lambda.
- A case project that calls `Database.CanConnect()` is no failure.

### R17 to R25 The port's types

- `99-0001-0000045-000` makes an account number. `9900010000045000`, `99-0001-0000045-00` and the text with a space after it make none.
- A source reference `fineract` and `1234` is made. So is one whose id is `S:1234-a.b_c`. None is made from a backend's name `Fineract`, from an empty one, from one of 21 characters, from an empty id, from an id of 101 characters, or from an id with a space.
- Two source references are equal when both parts are. `a` and `A` as ids are two.
- A movement of `0.00` NZD is not made, and neither is one of `-1.00`.
- An undoing whose own source reference is the one it undoes is not made.
- A page of 201 items is not made. A page that is the last with no balance is not made, and neither is one that is not the last with a balance.
- An intake position of 201 characters is not made, and neither is an empty one.
- The canned backend gives the business date a test set, and unreachable when the test says so.

### R27, R28 Starting a feed

- For an account with no feed: the answer is started, and the store holds a feed with the account number, the currency, the operator's name that the test gave, the test's system time, no position, a last sequence number of 0, a last balance of zero, a serving limit of 0, and no stop.
- The same request again, under another operator's name: already started. The feed's row is the same, `StartedAt` and `StartedBy` included.
- The same account with `USD`: currency differs, and the row is the same.
- `XXX` as a currency, and `9900010000045000` as an account number: refused, and the store holds no feed for them.
- Twenty requests at once for one account: one is answered started, nineteen already started, and the store holds one feed.
- A feed in `JPY` and one in `KWD` are started.

### R29 to R31, R35, R36 Taking a page in

The domain code is tested with values. The use case is tested against the database, with a run of the canned backend. Unless a test says otherwise, the feed is in NZD and the backend's balance is what its activity adds up to.

- A page of a credit of `100.00`, a debit of `30.00` and a credit of `5.50` gives three entries: sequence numbers 1, 2 and 3, and statement balances `100.00`, `70.00` and `75.50`. Each has the movement's direction, amount, dates, kind and source reference, is made from a movement, and has no return of.
- The feed's row then holds the position after the page, a last sequence number of 3 and a last balance of `75.50`.
- A second page of a debit of `100.00` gives entry 4, with the statement balance `-24.50`.
- **The invariants**, asserted after every test of intake that appends: the sequence numbers of a feed are 1 to n with no gap; each statement balance is the one before it plus or less the entry's amount; the feed's row holds the number and the balance of its last entry; no entry id occurs twice in the store; no source reference occurs twice in a feed.
- An entry id is 32 hexadecimal digits in lower case, and a thousand of them are a thousand different ones.
- The three entries of one page have the same `AppendedAt`, which is the test's system time.
- A feed in JPY: credits of `1050` and `1` give the balances `1050` and `1051`. A feed in KWD: `1.234` and `0.001` give `1.234` and `1.235`.
- A movement of the kind interest, and one of the kind tax, give entries of those kinds.
- **Whole or not at all.** A page of three movements whose third breaks a key of the database, set up by the test, appends nothing, and the position does not move.
- **The feed moved under the run.** The test moves the feed's position between the port's answer and the transaction. Nothing is appended, and the run ends.
- An entry appended to one feed changes nothing of another feed.

### R37 An undoing, and a movement dated in the past

- After a credit of `100.00` (entry 1) and a debit of `30.00` (entry 2), an undoing of the credit gives entry 3: a debit of `100.00`, made from an undoing, of the kind of entry 1, with the return of of entry 1's id, the undoing's own dates and source reference, and the statement balance `-30.00`. Entries 1 and 2 are the same rows as before, byte for byte.
- An undoing of a debit gives a credit.
- An undoing in the same page as its movement, after it, is taken in: two entries.
- An undoing of an interest movement gives an entry of the kind interest.
- A movement with a booking date of 2026-12-06 and a value date of 2026-12-03, after entries with later value dates, is the feed's new last entry, with those two dates. No earlier row changed.
- **A posting made anew**: an undoing of an interest credit of `38.00`, and then a new interest credit of `28.00`, give two entries, and the last balance is `10.00` lower than before.

### R38 Each piece of activity once

- **A page that arrives twice.** The canned backend gives the same three movements again after the position of their own page. The second page appends nothing, the position moves to the one it gave, and the feed has three entries.
- A page of five movements, of which the feed has the first three, appends two.
- An undoing that the feed already has, given again, appends nothing.
- A movement given again with another amount cannot be taken in (R39). So with another direction, another booking date, another value date and another kind.
- An undoing given again that names another movement cannot be taken in.

### R39 An item that cannot be taken in

For each case: nothing of the page is appended, the items before the bad one included; the position has not moved; the feed is stopped with the reason named, and with the item's source reference where it has one; the serving limit has not moved; and no check was written.

- An unreadable item, with a source reference and without one: `itemUnreadable`.
- A movement of `1.00` USD on a feed of NZD: `itemCurrency`.
- An undoing that names a source reference the feed does not have: `itemUndoesUnknown`. So when the movement it names comes after it in the same page.
- An undoing that names the source reference of an entry made from an undoing: `itemUndoesUndoing`.
- A second undoing of one movement, with a source reference of its own: `itemUndoneTwice`.
- A source reference the feed has, with another amount: `itemChanged`.
- A credit that takes the balance past 15 digits: `itemBalanceRange`.
- A page with the bad item in second place of three: the first is not appended either.
- **It is read again.** The next run gets the same page and stops at the same item. `StoppedSince` is the instant of the first run.
- **It is put right.** The canned backend then gives the item as a movement it can take in. The next run appends the whole page, and when its check agrees the feed is no longer stopped.

### R33, R34, R40, R41 A run

- **To the end.** With five pages of two movements each, one run appends ten entries, moves the position five times, and ends with one check.
- **Nothing new.** A second run appends nothing, and writes a second check.
- **An account with no activity.** A run appends nothing and writes one check, of zero against zero. The serving limit stays 0.
- **Unreachable.** A run changes nothing: no entry, no check, the same position, no stop. The log has one entry of level `Warning` with the account number and the canned backend's reason.
- **Unreachable at the third page.** Two pages are in the store and the position is after the second. No check was written, and the serving limit has not moved. The next run, with the backend back, takes in the rest and checks.
- **Unknown account.** The feed is stopped with `unknownAccount`. A later run that gets a page whose check agrees starts it again.
- **A fault.** Each of these changes nothing, stops no feed and logs one entry of level `Error`: the canned backend throws; a page that is not the last comes with the position it was asked after; an item's source reference names another backend.
- **Stopped after each step** (R41). The test ends the run, by cancelling it, at each row of the table "A run that stops". After each, the store holds what the table says, the invariants hold, and a new run brings the feed to the same entries, the same balance and the same serving limit as a run that was never stopped.
- **One run at a time.** While a run waits inside the canned backend, a second run for the same feed ends at once and has changed nothing. A run for another feed goes to its end meanwhile.
- **The lock ends with the connection.** A run whose connection the test closes leaves a lock that the next run gets.
- No transaction is open while the canned backend is asked: the backend, when it is called, reads the feed's row from a connection of its own, with an update lock, and is not kept waiting.

### R42 to R45 The check, the serving limit and the stop

- **It agrees.** After a run over three movements, the serving limit is 3. The check's row holds the feed, the sequence number 3, the two balances, both `75.50`, and the test's system time.
- **It differs by a cent.** With a backend balance of `75.49`, the three entries are in the store, the serving limit is 0, the feed is stopped with `balanceDiffers`, and the check's row holds `75.50` and `75.49`.
- **Stopped later.** A feed with a serving limit of 3 takes in two more entries, and the check differs. The serving limit is still 3, the last sequence number is 5, and the feed is stopped.
- **Intake goes on for a stopped feed.** The next run takes in a sixth entry. Its check still differs: the limit is 3, `StoppedSince` is unchanged, and a third check's row is written.
- **It starts again.** The canned backend's balance is put right. The next run's check agrees: the serving limit is 6, and the row holds no stop.
- **The limit never moves back.** No test in the project ends with a serving limit lower than one it had.
- **Another currency.** A backend balance in USD for a feed of NZD stops the feed with `balanceCurrency`, and writes no check's row.
- **The reason changes.** A feed stopped with `balanceDiffers` whose next run meets an unreadable item is stopped with `itemUnreadable`, since the same instant.
- A feed that is stopped does not stop another: a run for a second feed moves its own serving limit.

### R46 The alert

- A run that stops a feed logs one entry of level `Error`. For `balanceDiffers` it holds the account number, the reason and both balances, as `75.50 NZD` and `75.49 NZD`. For `itemUnreadable` it holds the source reference and the canned backend's text.
- The counter `mybank.channels.feed.stops` went up by 1, with the reason as its attribute. The test listens to the meter `MyBank.Channels`.
- The next run, with the same reason, logs one entry of level `Warning` and none of level `Error`. The counter is as it was.
- A run that finds another reason logs one of level `Error`. The counter is as it was.
- A run that starts the feed again logs one of level `Information`.
- No entry is logged for a stop when the transaction that would have written it was rolled back.
- In `ServiceDefaults.Tests`, with the test's OTLP endpoint: a host that records on a meter named `MyBank.Test` sends that metric, and one that records on a meter named `Other.Test` does not.

### R47 The health check

In `ServiceDefaults.Tests`:

- With one check `degraded` and none `unhealthy`: `/health` answers `200`, the whole is `degraded`, and the check is `degraded`.
- With one `degraded` and one `unhealthy`: `503`, and the whole is `unhealthy`.
- With all `healthy`: as before.

In `Channels.Tests`, each on a fresh database:

- With no feed, and with two feeds that are not stopped, `channels:feeds` is `healthy`.
- With one of the two stopped it is `degraded`. When that feed has started again it is `healthy`.
- With a connection string that names a server that does not answer, it is `unhealthy`.

### R32, R48 to R50 Ticks, and the hosts

In `Channels.Tests`, with the work of `Channels` composed into a small host of the test's, the canned backend and the test's `TimeProvider`:

- **The first tick** comes when the host has started: each of three feeds has had one run.
- **The next tick** comes when the test has moved the time on by the interval, and not before. With an interval of 5 seconds, 4 seconds bring no run.
- A feed started between two ticks has its first run at the next tick.
- A stopped feed has a run at every tick.
- **At most so many at once.** With `MaxConcurrentRuns` of 2 and five feeds whose runs wait inside the canned backend, two runs are waiting. When the test lets one go, a third begins.
- A run that throws does not end the tick: the other feeds have their runs, and the next tick comes.
- **Stopping.** A host asked to stop while a run waits inside the canned backend stops, and the store holds what the table of R41 says.
- **A failure as the host stops.** Three times, the host is asked to stop while a tick waits: inside the canned backend for the business date, which then throws an exception that is no cancellation; where it reads the feeds, at a table that the test holds; and where it decides about the business date, at a table that the test holds. Each time the host stops, the work of intake ended with no fault, and the log has one entry of level `Error`, that of the failure.
- **No backend.** With no implementation of the port, the host starts, no tick comes, and the log has one entry of level `Warning` that says so.
- **The configuration.** No problem: no value; `00:00:05`; `01:00:00`; `1`; `32`. A problem that names the variable: `00:00:00`; `01:00:01`; `soon`; `0`; `33`; `2.5`.

In `Hosts.Tests`:

- `bank-worker` with `Channels__Intake__Interval` of `soon` exits with `2`, and what it wrote names the variable. The connection strings named a server that does not exist.
- `bank-worker` starts, and what it wrote says at level `Warning` that it has no backend and runs no intake. `GET /health` answers `200`, its check after `core:business-date` is `channels:feeds`, `healthy`, and its last is `payments:waiting`.
- `GET /health` of `bank-api` has the same five checks.
- With a feed that the test's fixture marked as stopped, `GET /health` of both hosts answers `200`, with the whole `degraded`.
- `GET /v1/accounts` answers as CH1 says for both hosts: `bank-worker` serves no contract path.

### R53, R55, R57 The operator frame: what it answers

Unless a test says otherwise, a request goes to the operator listener and has a good operator credential.

- `GET /operator/test/things` answers `200`, with `application/json`, the small object with the name of the credential that was presented, and `Cache-Control: no-store`. It has no `MyBank-Contract-Version` header.
- `GET /operator/test/nothing` answers `404`. The media type is `application/problem+json`. The body has `status` `404`, `kind` `unknownRoute`, a `title` and a `traceId`, and no other member.
- `GET /operator` and `GET /operator/` answer `404`, `unknownRoute`.
- `PUT /operator/test/things` answers `405`, `unknownRoute`, and `Allow` holds `GET` and `POST` and no other method.
- `GET /OPERATOR/test/things` is answered by the frame.
- **The other address.** At the program's other port, `GET /operator/test/things` answers `404` with no body, with a good credential and without one. So does `GET /operator/test/nothing`.
- At the operator listener, `GET /things` answers `404` with no body.

### R56 The operator credential

- Each of these answers `401`, `unauthenticated`, with `WWW-Authenticate: Bearer`, `Cache-Control: no-store` and a body with no `detail`: no `Authorization` header; `Bearer` with nothing after it; a secret that is not configured; a configured secret with one character changed; the scheme `Basic`; two `Authorization` headers, the first of them good.
- `bearer` and `BEARER`, with a good secret, are good.
- With two operator credentials, each is good, and the object of `GET /operator/test/things` names the one that was presented.
- **The credential comes first.** With no good credential, each of these answers `401` and nothing else: `GET /operator/test/nothing`; `PUT /operator/test/things`; `GET /operator/test/faults`, whose route was not called; and `POST /operator/test/things` with a body of ten megabytes that is not JSON, of which the test saw no byte read.
- With no operator credential configured, every request above answers `401`.
- No response holds a secret that was sent or one that is configured.
- **The configuration.** No problem: one credential `local` with a secret of 32 letters and digits. A problem that names `Operator__Credentials__<name>` and does not repeat the secret: a secret of 31 characters; one of 129; one with a space; a name of 36 characters. Two names with one secret are a problem that names both. The names `eod` and `EOD` are each a problem when `eod` is reserved, and `eod-1` is none. In `Hosts.Tests`: `bank-api` with an operator credential of the name `eod` exits with `2`.

### R54 The operator listener

- No problem: no value; `http://127.0.0.1:14412`; `http://localhost:14412`; `http://0.0.0.0:14412`.
- A problem that names `Operator__Url`: `https://127.0.0.1:14412`; `http://127.0.0.1`, with no port; `http://127.0.0.1:0`; `http://127.0.0.1:14412/operator`; `14412`; two URLs with `;` between them.
- With `ASPNETCORE_URLS` of `http://127.0.0.1:14410`, the value `http://127.0.0.1:14410` is a problem, and so is `http://localhost:14410`.

### R58 Reading a request

- `POST /operator/test/things` with `{ "name": "a" }` answers `200`. So does `{ "name": "a", "count": 2 }`, and the same with white space and in another order.
- Each of these answers `400`, `invalidRequest`, with a `detail`, and the route was not called: the media type `text/plain`; no body; `[]`; `"a"`; JSON that breaks off; a body of 65,537 bytes; `{ "name": "a", "nmae": "b" }`, whose `detail` names `nmae`; `{ "name": "a", "name": "b" }`; `{ "count": 2 }`, whose `detail` names `name`; `{ "name": null }`; `{ "name": 7 }`; `{ "name": "a", "count": "2" }`; `{ "name": "a", "count": 2.5 }`; `{ "name": "\ud800" }`, whose `detail` names `name`; a field named `\ud800`; bytes that are not UTF-8; and a body sent in chunks, the first of which has a length that is no number.
- `POST /operator/test/things?force=true` answers `400`, `invalidRequest`. So does `GET /operator/test/things?x=1`.
- `GET /operator/test/things` with a body answers `200`.
- Every body above is an object with `status`, `kind`, `title`, `traceId` and `detail`, and no other member.

### R59, R60 A fault, "try again later", and the log

- `GET /operator/test/faults` answers `500`, `internalError`, with no `detail`. The body holds neither the text nor the type of the exception. The log has one entry of level `Error` for it, with the exception and the `traceId` of the body.
- `POST /operator/test/busy` answers `503`, `unavailable`.
- A client that ends its request while the route is at work: the log has no entry of level `Error`, and one of level `Information` that names the operator, the method, the path and a trace id, says that the client ended the request, and has no status.
- For `POST /operator/test/things` with `{ "name": "Te Whānau" }`, the log has one entry of level `Information` with the operator's name, `POST`, the path, `200` and the trace id. No entry of the test holds `Te Whānau`, and none holds the secret.
- For a request with no good credential, the log has one such entry, with `401` and no name.
- The `traceId` of an error is 32 hexadecimal digits in lower case, and a request with a well-formed `traceparent` header keeps the trace id of that header.

### R61, R63 The tables and the note

- The real tables and the real note pass. The test found the table of `Channels` by itself.
- **Proved on made-up tables and notes.** Each is a failure that names the route: a table of `Channels` with `POST /operator/payments/things`; with `POST /operators/channels/things`; with `DELETE /operator/channels/things`; with `POST /operator/channels/My_Things`; with a parameter `{account_number}`; with the same method and path twice.
- A route with no row in the note is a failure that names the route. A row with no route is a failure that names the row. `GET` in the note against `POST` in the table is a failure.
- A note without front matter is a failure.

### R62 The route that starts a feed

In `Channels.Tests`, with the table of `Channels` in the frame and a test database:

- `POST /operator/channels/feeds` with `99-0001-0000045-000` and `NZD` answers `200`, `{ "outcome": "started" }`. The feed's `StartedBy` is the name of the credential.
- The same request again answers `200`, `{ "outcome": "alreadyStarted" }`, and the store holds one feed.
- The same account with `USD` answers `200`, `{ "outcome": "currencyDiffers" }`.
- Each of these answers `400`, `invalidRequest`, with a `detail` that names the field, and the store holds no feed for it: `accountNumber` `9900010000045000`; `currency` `XXX`; `currency` `nzd`.
- With no good credential the request answers `401`, and the store holds no feed for it.

In `Hosts.Tests`, with `bank-api` started with an operator listener and one operator credential:

- At the operator listener, the request above answers `200`, `{ "outcome": "started" }`.
- At the contract's address, the same request answers `404` with no body, and the store holds no feed for its account.
- At the operator listener, `GET /v1/accounts` answers `404` with no body and no `MyBank-Contract-Version` header. `GET /health` answers `200` at both addresses.
- The secret of an issued credential on `POST /operator/channels/feeds` answers `401` (CH7 R22). The operator credential on `GET /v1/accounts`, at the contract's address, answers `401`.
- With `Operator__Url` at the port of `ASPNETCORE_URLS`, the process exits with `2`.
- With no `Operator__Url`, the host starts, what it wrote says that it serves no operator route, and `POST /operator/channels/feeds` at the contract's address answers `404` with no body.
- With an operator listener and no operator credential, the host starts, what it wrote says so at level `Warning`, and the request answers `401`.
- `bank-worker`, started with `Operator__Url`, answers `404` with no body to `POST /operator/channels/feeds` at its own address, and nothing listens at the address of `Operator__Url`.

### R5, R16, R26, R51, R52, R64

No automated test of their own. R5 and R16 are for review, beside the architecture test. R26 is kept by each adapter's tests, in CH9 and MG1. R51 builds nothing. R52 and R64 are shown by hand, once, on a developer's machine:

1. `dotnet run --project src/AppHost` starts the bank. The log of `bank-worker` says that it has no backend and runs no intake.
2. `GET http://localhost:14411/health` answers `200`, with `channels:feeds` `healthy`.
3. `aspire secret get` gives the secret of the operator credential `local`.
4. The `curl` request of `docs/operator-routes.md`, sent to `http://127.0.0.1:14412` with that secret, starts a feed for `99-0001-0000045-000` in `NZD`. Sent again, it is answered `alreadyStarted`.
5. The same request sent to `http://localhost:14410` answers `404` with no body.
6. `channels.Feed` holds one row, with `StartedBy` `local`, no position and a serving limit of 0.
7. `git status` shows no new file, and no file of the repository holds the secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one.

1. **Wiring: the projects.** `Platform`, and the test projects `Primitives.Tests`, `Platform.Tests` and `Backends.Port.Tests`, with no test. The packages, and the solution.
2. **`Currency` and `Money`** (R1 to R3). Red, then green.
3. **`BusinessDate`** (R4). Red, then green.
4. **The port's types** (R16 to R25). Red, then green. The two interfaces come with them, and the canned backend in `Channels.Tests`.
5. **Text columns in a script** (R12). Red, then green.
6. **The tables and their rights** (R10, R11). The red commit has the script without its three `DENY` lines, and the tests of R11, which fail because an update succeeds. The green commit adds the lines. A script may change until it reaches `master` (ADR 0002 point 15).
7. **The `DbContext` and the mapping** (R6 to R8). Red, then green.
8. **Each model against the database** (R13). Red, then green.
9. **Running a use case again** (R9). Red, then green.
10. **Who names a table, and who changes the schema** (R14, R15). Red, then green.
11. **Starting a feed** (R27, R28). Red, then green.
12. **Taking a page in** (R29 to R31, R35, R36). The run of this step asks for one page, takes it in and ends. Red, then green.
13. **An undoing, and a movement dated in the past** (R37). Red, then green.
14. **Each piece of activity once** (R38). Red, then green.
15. **An item that cannot be taken in** (R39, and the stop of R44 for it). Red, then green.
16. **The check, the serving limit and the stop** (R42 to R45). Red, then green.
17. **A run** (R33, R34, R40, R41). Red, then green.
18. **The alert** (R46). `ServiceDefaults` sends the meters of the bank. Red, then green.
19. **The health check** (R47). `degraded` in `ServiceDefaults`, and `channels:feeds` in `Channels`. Red, then green.
20. **Ticks, and the hosts** (R32, R48 to R50). `BankWorker` references and composes `Channels`, and both hosts register the `TimeProvider`. Red, then green.
21. **The operator frame answers** (R53, R57 to R60, and the type of R61). `Platform` gets the ASP.NET Core framework. The frame takes every request as having a good credential until step 22. Red, then green.
22. **The operator credential** (R56, and its check of the configuration). Red, then green.
23. **The operator listener** (R54, R55). `bank-api` listens at it, and both frames answer by the address. The tests of `Hosts.Tests` change here, with SK3 R14 and CH1 R14 and R20. Red, then green.
24. **The route that starts a feed** (R61 to R63). The table of `Channels`, the test of the tables, and `docs/operator-routes.md`. Red, then green.
25. **Wiring: the local run** (R64). The AppHost's operator listener and credential.
26. **Wiring: how to work** (R52). The root `README.md`, and the seven steps shown by hand.

Packages used: `Microsoft.EntityFrameworkCore.SqlServer` in `Platform`; `Microsoft.SqlServer.TransactSql.ScriptDom` in `Architecture.Tests`, which reads the owner of each table from the scripts as `SchemaApplicator.Tests` reads them; `Microsoft.Extensions.TimeProvider.Testing` in the test projects that control the time; and the four test packages of SK1 in each new test project. Each new one is at its latest stable release when it is first committed. `Primitives`, `Backends.Port` and `Channels` declare none.

CH2 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Activity", "Movement", "Undoing", "Intake run", "Alert" and "Correcting entry". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, rows 2 and 11 to 13: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Before this spec was accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md) | Accepted, on 2026-12-22. This spec then got R53 to R64, the column `StartedBy`, and the route as that ADR has it. |
| When this spec was accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 5: `Platform` also maps a business date and an instant, and declares EF Core. Point 44: the architecture test checks the literals; the script test of ADR 0002 point 31 checks what a `DbContext` maps. |
| When this spec was accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Points 22 and 24: how a `DbContext` is made, and the check of R15. Point 31: what the model test compares, and the check on text columns. Point 33: the two halves, as built, and that literals are read from the assembly. Point 42: three runs, and the lock time-out of 5 seconds. |
| When this spec was accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Points 6 and 14: `BusinessDate` is built, and both hosts register `TimeProvider.System` from CH2 on. |
| When this spec was accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Points 15 and 42: `Currency` and `Money` are built by CH2, with their mapping, without the reading of an amount from text. "What is left open": what the driver was seen to do. |
| When this spec was accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 9: which accounts have a feed, and that one always starts at the first activity. Points 16 and 17: the correcting entry, and the two locks. Points 18 to 21: the size of a page, nothing of a page with an item that cannot be taken in is taken in, and the longer list of such items. Points 27 to 30: the check is made in the transaction of the last page, what else stops a feed, what is kept of a stop, and the alert. "What is left open": where a feed starts, the correcting entry, how an alert is raised, each as decided here. |
| Step 5, step 8 | [sk2-schema-applicator-and-test-database.md](sk2-schema-applicator-and-test-database.md) | R37 and "What these rules do not see": text columns are checked by CH2 R12, and each model by CH2 R13. |
| Step 10 | [sk4-code-checks-of-the-architecture-test.md](sk4-code-checks-of-the-architecture-test.md) | Summary: the check it left to the first spec with a table is CH2 R14, and R15 is beside it. |
| Step 18, step 19 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R9: the meters whose name begins with `MyBank.`. R7 and "Routes and wire shapes": the status `degraded`, and `channels:feeds`. |
| Step 20 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md), [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | SK3 R10 and CH1 R13: `BankWorker` references `Channels` and composes its work. |
| Step 23 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md), [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | SK3 R14 and CH1 R14: what each address of `bank-api` answers (R55). CH1 R20: a stand-in secret that is also an operator secret is a problem (R56). |
| Step 24 | `docs/operator-routes.md` | Created, with the route that starts a feed (R63). |
| Step 25 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R19: the port `14412`. |
| Step 26 | Root `README.md` | What R52 lists. |
| When CH2 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
