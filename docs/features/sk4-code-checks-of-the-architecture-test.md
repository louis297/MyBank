---
title: "SK4: The code checks of the architecture test"
status: accepted
language: en
created: 2026-12-19
updated: 2026-12-30
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/sk-solution-skeleton.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/mg4-the-extract.md
---

# SK4: The code checks of the architecture test

The fourth and last item of the [SK roadmap](../roadmaps/sk-solution-skeleton.md). It relies on [ADR 0001](../adr/0001-modules-and-hosts.md), [ADR 0003](../adr/0003-clock-and-business-date.md) and [ADR 0004](../adr/0004-money-currency-and-rounding.md). It names [ADR 0002](../adr/0002-database-and-schema-management.md) for two points only, on SQL: points 17 and 23.

## Summary

SK4 adds the part of the architecture test that reads code (ADR 0001 point 44, second part). [SK1](sk1-solution-and-reference-checks.md) built the part that reads project files.

It adds five checks to `Architecture.Tests`:

- domain code names nothing outside the base class library, `Primitives` and other domain code, and nothing that does I/O (ADR 0001 point 14);
- business code does not read the operating system's clock or use the machine's time zone (ADR 0003 point 7);
- no string in code names a function of the database server's clock (ADR 0003 point 9);
- no code outside `Primitives` converts between `decimal` and binary floating point (ADR 0004 point 39);
- no code outside `Primitives` rounds a `decimal` (ADR 0004 point 39).

The checks read the compiled assembly of each project, not its source. This is the choice that row 8 of the roadmap's section 7 left to this spec.

The lists that ADR 0003 point 7 and ADR 0004 point 39 call "kept with the test" are written out here, under the rules.

SK4 adds no project, and changes nothing under `src/`: no project there breaks a rule today, and seven of them are still empty. Each check is therefore proved against a case made to break it (SK roadmap, principle 4).

It left to the first spec that adds a table the check that a project maps and names only tables it owns (ADR 0002 point 33). That spec is [CH2](ch2-the-channel-store-the-backend-port-and-intake.md). CH2 R14 adds to `Architecture.Tests` the half that reads the literals of code, and CH2 R15 beside it: no code creates or drops a database or applies an EF migration. The half about what a `DbContext` maps is CH2 R13, in the script tests.

[CH9](ch9-the-fineract-adapter-reading.md) adds one more beside those of CH2: above the hosts, no project but `Backends.Fineract` holds Fineract's name in a literal or in the full name of a type (CH9 R6, ADR 0001 point 9). Since [MG4](mg4-the-extract.md) (R3) it looks into `Migration` too.

## Rules

Words used below.

- A **project** is a project under `src/`, known by its short name (ADR 0001 point 3). Its **assembly** is what the build makes of it, `MyBank.<short name>.dll`, with its symbols (`MyBank.<short name>.pdb`) beside it.
- **The projects above the hosts** are the twelve rows above `BankApi` in the table of ADR 0001 point 5, as in SK1 R7: `Primitives`, `Platform`, `Core.Ledger`, `Core.Products` (since [PE1](pe1-products.md) R1), `Core.Accounts`, `Core.Interest` (since [PE2](pe2-accrual-and-interest-payment.md) R1), `Core.Eod` (since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R1), `Backends.Port`, `Backends.Fineract`, `Backends.NewCore`, `Payments` and `Channels`.
- **The base class library** is the assemblies of the .NET shared framework `Microsoft.NETCore.App`: what every project has without declaring anything. The shared framework of ASP.NET Core is not part of it, and neither is any package.
- The **code** of a type is everything the assembly holds for it: its declaration, its members, their bodies, and the types nested in it. Code that the compiler moved into a type of its own (a lambda, an iterator, an `async` method) is code of the type the source wrote it in. A `file` type is a type the source wrote, though the compiler gives it a name of its own in the assembly; a failure names it by the name the source gave it.
- Code **names a type** when the type appears anywhere in it: as a base type or an interface, in a generic constraint or a generic argument, in an attribute, as the type of a field, a property, a parameter, a result or a local, in a cast or a `typeof`, or as the type that declares a member the code names.
- Code **names a member** when a method body refers to it: a call, a read or a write of a property or a field, the making of an object, a method turned into a delegate, a member inside an expression tree.
- A **literal** is a string that the assembly holds as a constant: one that a method body loads, the value of a `const` field, or a string argument of an attribute, of a type or a member or of the assembly or its module.
- **Domain code** is every type whose namespace has a segment named `Domain`: `MyBank.Core.Ledger.Domain`, `MyBank.Core.Ledger.Domain.Postings`, `MyBank.Channels.Intake.Domain`. The segment is compared exactly: `Domains` and `DomainEvents` are not it.
- **Binary floating point** is `double`, `float` and `Half`. An **integer type** is `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `nint`, `nuint`, `char`, `Int128`, `UInt128` or `BigInteger`.

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **How code is read.** The code checks read the assembly of a project, and never its source. So a check sees what the compiler bound: a `using static`, an alias, a global using or `var` hides nothing from it, and a name in a comment or in `nameof` is not a use. A check reads the symbols as well, when they are there, to say where a thing was found (R11). | SK roadmap, section 7 row 8; ADR 0001 point 44 | Architecture test |
| R2 | **The assemblies read.** `Architecture.Tests` builds every project before its own tests run. Its project file names the projects by a pattern, so that a new project needs no change to it. The reference takes no assembly into the test project, as the reference of `Hosts.Tests` to the hosts takes none, and the build records where each project's assembly is. The architecture test reads each assembly from the project's own build output. A project file under `src/` (SK1 R2) with no recorded assembly, or with one that is not on disk, is a failure that names the project. So a run of `Architecture.Tests` alone reads no assembly that is older than its source. When a check needs an assembly a project's code refers to (to follow a base type, or to read an attribute's argument that is an `enum`), it looks for it in the build output of every project, in the packages each project's restore records (`obj/project.assets.json`), in the base class library, and in the other shared frameworks of the same .NET release (ASP.NET Core). An assembly a check needs and cannot find is a failure that names the type whose code needs it, the assembly, and ADR 0001 point 44: a check never passes because it could not look. | ADR 0001 point 44 | Architecture test; the build |
| R3 | **What domain code may name.** In every project, domain code names only: a type of the base class library; a type of `Primitives`; domain code, of its own project or of another; and a type the compiler wrote into the project's own assembly. Every other type it names is a failure: a type of its own project that is not domain code; a type of another project that is not domain code and is not in `Primitives`, `Platform` included; a type of any other assembly, such as a package or the shared framework of ASP.NET Core. Which other projects a project can see at all is SK1 R7's. | ADR 0001 point 14 | Architecture test |
| R4 | **Domain code and I/O.** Domain code names no type of the base class library that the table "I/O" lists. Code that is not domain code is not held to R3 or R4. That domain code reads no clock is R5's, for the projects R5 covers. | ADR 0001 point 14 | Architecture test |
| R5 | **The operating system's clock.** In each of the projects above the hosts, and in `Migration.Extract` ([MG4](mg4-the-extract.md) R3), code names no member that the table "The clock" lists, and no type that it lists whole. No type of such a project derives from `TimeProvider`: a `TimeProvider` reads the operating system's clock wherever a member is not overridden, and business code is handed one and makes none. The other six projects (`BankApi`, `BankWorker`, `Migration`, `ServiceDefaults`, `AppHost`, `SchemaApplicator`) are not checked. | ADR 0003 points 6, 7 and 8 | Architecture test |
| R6 | **The database server's clock.** In every project, no literal holds one of these names as a whole word: `GETDATE`, `GETUTCDATE`, `SYSDATETIME`, `SYSUTCDATETIME`, `SYSDATETIMEOFFSET`, `CURRENT_TIMESTAMP`, `CURRENT_DATE`. Letter case does not count. A name stands as a whole word when the character before it and the character after it, if there is one, is not a letter, a digit, `_`, `@`, `#` or `$`. This is the list of SK2 R38, which keeps the same rule for schema scripts; a change to one list is a change to the other, in the same change. | ADR 0003 point 9, ADR 0002 points 17 and 23 | Architecture test |
| R7 | **`decimal` and binary floating point.** In every project except `Primitives`, code names no member that the table "Conversions" lists. | ADR 0004 points 10 and 39 | Architecture test |
| R8 | **Rounding.** In every project except `Primitives`, code names no member that the table "Rounding" lists. A conversion of a `decimal` to an integer type is in the table: it cuts the fraction, or rounds a half to even, without saying so. | ADR 0004 points 25 and 39 | Architecture test |
| R9 | **A member is matched by what it is, not by how it is written.** A table names a member by the type that declares it, its name and, where the table says so, the types it takes or gives back. A property is matched by a read of it. A type listed whole is matched wherever code names it (a field of the type and a `typeof` included), and so is any member of it. | Needed by R4, R5, R7 and R8 | Architecture test |
| R10 | **The lists are data.** The four tables below and the names of R6 are written in `Architecture.Tests` as data, and nowhere under `src/`. A change to a list is made here and in that data in the same change. When a change takes a list away from what ADR 0003 point 7 or ADR 0004 point 39 says, the ADR is changed too. | ADR 0003 point 7, ADR 0004 point 39; SK roadmap, section 5 | Review |
| R11 | **Failures, and the real repository.** A broken rule is reported as a failure in the form of SK1 R10. It names the project's file by its path from the root, what was found, and the ADR point: ADR 0001 point 14 for R3 and R4, ADR 0003 point 7 for R5, ADR 0003 point 9 for R6, ADR 0004 point 10 for R7, ADR 0004 point 25 for R8, ADR 0001 point 44 for R2. What was found names the type whose code it is, by its full name (for an attribute of the assembly or of its module, which is code of no type, it names the assembly instead), and the thing found: the type or the member, written with its declaring type (`System.DateTime.UtcNow`), or the name of R6. For code in a method body it also names the source file, by its path from the root, and the line, when the symbols give them. A check reports every failure it finds. The same thing found twice on one line of one type is one failure. The architecture test runs every check of this spec on the real repository, beside those of SK1, and expects no failure. | ADR 0001 point 44; SK1 R10 | Architecture test |

### I/O (R4)

| Refused to domain code | Why |
|---|---|
| Every type in the namespace `System.IO`, or in a namespace below it | Files and streams |
| Every type in `System.Net`, or below it | The network |
| Every type in `System.Data`, or below it | A database |
| `System.Console` | The console |
| `System.Diagnostics.Process` | Another process |

Domain code that names a type of a package fails R3 before this table is asked. So domain code cannot name EF Core, the SQL client or a logger: it does not log.

`System.Environment` is not in the table, though it reaches the machine: the compiler itself names it in the code it writes for every iterator. Its two members that read a clock are R5's.

### The clock (R5)

| Type | What is refused | Why |
|---|---|---|
| `System.DateTime` | `Now`, `UtcNow`, `Today` | Reads the operating system's clock |
| `System.DateTimeOffset` | `Now`, `UtcNow` | The same |
| `System.TimeProvider` | `System` | The same. Only a host or the migration tool names it (ADR 0003 point 6) |
| `System.Environment` | `TickCount`, `TickCount64` | The same |
| `System.Diagnostics.Stopwatch` | The whole type | The same. Elapsed time is `TimeProvider.GetTimestamp` and `GetElapsedTime` |
| `System.TimeZoneInfo` | `Local`; `ConvertTimeToUtc` with a `DateTime` and nothing else; `ConvertTime` with a `DateTime` and one `TimeZoneInfo` | Uses the machine's time zone |
| `System.TimeZone` | The whole type | The same |
| `System.DateTime` | `ToLocalTime`, `ToUniversalTime` | The same, for a value that does not say it is UTC |
| `System.DateTimeOffset` | `ToLocalTime`, `LocalDateTime`; the constructor that takes a `DateTime` and nothing else; the implicit conversion from `DateTime` | The same |
| `System.TimeProvider` | `GetLocalNow`, `LocalTimeZone` | The machine's time zone, when the provider is the system's |
| `System.Threading.Tasks.Task`, `Task<TResult>` | `Delay`, `Wait`, `WaitAsync`, `WaitAll` and `WaitAny`, in each overload that takes a number of milliseconds or a `TimeSpan` and no `TimeProvider` | A delay or a time-out on the operating system's clock |
| `System.Threading.Thread` | `Sleep` | The same |
| `System.Threading.CancellationTokenSource` | A constructor that takes a number of milliseconds or a `TimeSpan` and no `TimeProvider`; `CancelAfter` | The same. `CancelAfter` uses the operating system's clock unless the source was made with a `TimeProvider`, and the check cannot tell |
| `System.Threading.PeriodicTimer` | The constructor that takes no `TimeProvider` | A timer on the operating system's clock |
| `System.Threading.Timer` | The whole type | The same. A timer is `TimeProvider.CreateTimer` |
| `System.Timers.Timer` | The whole type | The same |

What stays allowed, and is how business code does these things: every other member of `TimeProvider`; `Task.Delay` and `Task.WaitAsync` with a `TimeProvider`; `new CancellationTokenSource(delay, timeProvider)`; `new PeriodicTimer(period, timeProvider)`; a `TimeZoneInfo` found by its id, and a conversion of a `DateTimeOffset` with it; a `DateTimeOffset` made from a `DateTime` and an offset.

A read of `DateTime.Now`, `DateTime.UtcNow`, `DateTimeOffset.Now` or `DateTimeOffset.UtcNow` inside a LINQ query is turned by EF Core into a function of the database server's clock. It leaves no literal for R6 to find. R5 finds it, because a member inside an expression tree is named (R9).

### Conversions (R7)

| Type | What is refused |
|---|---|
| `System.Decimal` | The explicit conversions to and from `double` and `float`; `ToDouble`, `ToSingle`; the constructors that take a `double` or a `float` |
| `System.Half` | The explicit conversions to and from `decimal` |
| `System.Convert` | `ToDouble` and `ToSingle` with a `decimal`; `ToDecimal` with a `double` or a `float` |
| `System.Decimal` | `CreateChecked`, `CreateSaturating` and `CreateTruncating`, with a binary floating point type as the type argument |
| `System.Double`, `System.Single`, `System.Half` | `CreateChecked`, `CreateSaturating` and `CreateTruncating`, with `decimal` as the type argument |

A conversion between `decimal` and an integer type is not here: to `decimal` it is exact, and from `decimal` it is R8's. A conversion between `double` and `float`, or between either and an integer type, is not here either: no amount is in it.

### Rounding (R8)

| Type | What is refused |
|---|---|
| `System.Math` | `Round`, `Floor`, `Ceiling` and `Truncate`, in each overload that takes a `decimal` |
| `System.Decimal` | `Round`, `Floor`, `Ceiling`, `Truncate` |
| `System.Decimal` | The explicit conversions to an integer type; `ToByte`, `ToSByte`, `ToInt16`, `ToUInt16`, `ToInt32`, `ToUInt32`, `ToInt64`, `ToUInt64`, `ToOACurrency` |
| `System.Convert` | `ToByte`, `ToSByte`, `ToInt16`, `ToUInt16`, `ToInt32`, `ToUInt32`, `ToInt64`, `ToUInt64` and `ToChar`, with a `decimal` |
| `System.Int128`, `System.UInt128`, `System.Numerics.BigInteger` | The explicit conversion from `decimal`; the constructor of `BigInteger` that takes a `decimal` |
| An integer type | `CreateChecked`, `CreateSaturating` and `CreateTruncating`, with `decimal` as the type argument |

`Math.Abs`, `Math.Max`, `Math.Min`, `Math.Sign` and `decimal.Compare` are not here: they do not round. `Math.Round` with a `double` is not here: it takes no `decimal`.

The checks are code in `Architecture.Tests`. No project under `src/` holds them, and none gets a package or an analyser for them.

What these checks do not see:

- **Code that is not compiled.** Lines inside an `#if` that is false, and a file a project leaves out, are in no assembly.
- **A member reached through something else.** A call by reflection or through `dynamic`; a library that reads the clock or rounds for its caller; a delegate that a host handed in.
- **Generic code over numbers.** `T.CreateChecked(amount)` in a method with a type parameter, `Convert.ChangeType`, and a call through `IConvertible` name no `decimal` and no `double`.
- **A conversion of a constant.** The compiler works out `(double)1.5m` itself and leaves no call. No amount is a constant.
- **Other time-outs.** A wait on a lock, a semaphore or a handle with a time-out, and a time-out that is a setting of a library's own object (an HTTP client, a SQL command), are not in the table.
- **A date parsed from text.** A `DateTime` or a `DateTimeOffset` read from text that carries no offset takes the machine's time zone, unless the call says otherwise. The table has no parsing method.
- **The six projects R5 leaves out.** A host may name `TimeProvider.System`, and the check cannot see that it only registers it (ADR 0003, Consequences).
- **A literal the assembly does not hold as one.** A string put together at run time from pieces, a UTF-8 literal (`"…"u8`), and text in a file the assembly carries. The schema scripts are such files, and SK2 R38 checks them.
- **A literal that is not SQL.** R6 cannot tell. One of its names as a whole word in a message or in a field name is a failure all the same, and the text is changed.
- **SQL that rounds.** `ROUND`, or a cast to a smaller scale, in hand-written SQL (ADR 0004 point 25) is found by review.
- **Arithmetic on a bare `decimal`, and a format string that rounds** (`"F2"`), as ADR 0004 says.
- **Whether a business rule is in a `Domain` namespace at all.** The checks hold domain code to R3 and R4. They cannot tell that a calculation written elsewhere should have been domain code.
- **I/O through a type the table "I/O" does not list.** The table is three namespaces and two types. An XML reader given a file's path passes, and so does a read of an environment variable.
- **A project used through another.** A project can use the types of a project it does not reference, when a project it references does: `Backends.NewCore` could use `Platform` through `Core.Accounts`. SK1 R7 reads the references a project file declares and does not see this, and no check of SK4 looks for it.
- **Test projects.** Nothing under `tests/` is read. A test makes a `TimeProvider` of its own and reads any clock it likes.

## Test list

**Cases.** A case is a few source files, written in the tests as text. The test compiles them, when it runs, into assemblies in a temporary folder: each named as a project's assembly, with its symbols, against the base class library, with nullable reference types on. The source files are given paths under a root of the test's own (`src/Core.Ledger/Postings/PostingWriter.cs`), so that a failure can name a file and a line. No case is kept in the repository as a project, or as a source file that the build compiles.

Every case starts from **the clean set**: assemblies that break no rule and use what the rules allow. A case adds one thing to the clean set. Its test expects exactly the failures listed for it, and no other.

The clean set:

- `Primitives`: a small type that rounds a `decimal` with `Math.Round` and a named mode, converts a `decimal` to `double`, and finds a time zone by its id. It reads no clock.
- `Platform`: one type that is not domain code.
- `Core.Ledger`: domain code in `MyBank.Core.Ledger.Domain` and in `MyBank.Core.Ledger.Domain.Postings`, which uses collections, LINQ, a lambda, a record, `decimal` arithmetic and a type of `Primitives`. Beside it a type that is not domain code. That type names a type of the package below, a `System.IO` type and a `System.Data` type. It is handed a `TimeProvider` and uses `GetUtcNow`, `GetTimestamp`, `GetElapsedTime`, `CreateTimer`, `Task.Delay` and `Task.WaitAsync` with the provider, `new CancellationTokenSource(delay, provider)` and `new PeriodicTimer(period, provider)`. It converts an `int` to `decimal` and a `double` to `float`, calls `Math.Abs`, `Math.Max` and `Math.Sign` with a `decimal` and `Math.Round` with a `double`. It holds a SQL literal that calls `sp_getapplock`, names a column `GetDateOfBirth` and a parameter `@current_date`.
- `Core.Accounts`: domain code that names domain code of `Core.Ledger` and a type of `Primitives`, in an `async` method and in an iterator.
- `Backends.Port`: an assembly with no type, as an empty project gives.
- `BankApi`: a type that names `TimeProvider.System`, `DateTime.UtcNow` and `Stopwatch`.
- `Some.Package`: an assembly that is no project and no part of the base class library. It stands for a package.

### R1, R2 The assemblies

- The clean set has no failure.
- The same source with a `using static System.DateTime;` and a bare `UtcNow` in `Core.Ledger` is a failure (R5): the check reads what the compiler bound.
- `nameof(DateTime.UtcNow)` in `Core.Ledger`, and a comment that names `DateTime.UtcNow`, are not failures.
- Given the project files of the clean set and one more, `src/Payments/MyBank.Payments.csproj`, for which no assembly is recorded, there is one failure. It names that project file and ADR 0001 point 44.
- The same when an assembly is recorded and its file is not on disk.
- A type of `Core.Ledger` that derives from a type of `Some.Package` that derives from `TimeProvider` is a failure of R5: the check finds `Some.Package` through the restore's record of packages.
- The same with no record of packages is a failure that names the type, the assembly `Some.Package` and ADR 0001 point 44.
- A type of `Channels` that derives from a type of ASP.NET Core is not a failure.

### R3 What domain code may name

Each of these, added to the clean set, is a failure that names the domain type, the type it names, and ADR 0001 point 14.

- A domain type of `Core.Ledger` with a field of a type of `Core.Ledger` that is not domain code.
- A domain type of `Core.Accounts` that calls a static method of the type of `Core.Ledger` that is not domain code.
- A domain type of `Core.Ledger` with a parameter of the type of `Platform`.
- A domain type with an attribute that is a type of `Some.Package`.
- A domain type with a field of `List<T>`, where `T` is a type of `Some.Package`.
- A domain type that names a type of `Some.Package` only inside a lambda. The failure names the domain type, not the type the compiler made for the lambda.
- A domain type whose method names a `file` type of `Core.Ledger` that is not domain code (R3).
- A type nested in a domain type, with a field of a type that is not domain code.
- A type in `MyBank.Core.Ledger.Domain.Postings`, and a type in `MyBank.Channels.Intake.Domain`, each with such a field.

These are not failures:

- A type in `MyBank.Channels.Domains`, and one in `MyBank.Channels.DomainEvents`, each with a field of a type of `Some.Package`.
- A type of `Core.Ledger` that is not domain code and names anything of the clean set.
- A domain type that switches on a string and fills an array from constants, so that it names what the compiler wrote into the assembly for that.

### R4 Domain code and I/O

- A domain type that names each of these is a failure, one case each: `System.IO.File`, `System.IO.Stream`, `System.IO.Compression.GZipStream`, `System.Net.Http.HttpClient`, `System.Net.IPAddress`, `System.Data.Common.DbConnection`, `System.Console`, `System.Diagnostics.Process`, and `System.IO.IOException` named only by a `catch` clause.
- The same nine in a type of `Core.Ledger` that is not domain code are not failures.
- A domain type that names `System.Text.StringBuilder`, `System.Threading.Tasks.Task` and `System.Diagnostics.Debug` is not a failure. Neither is a domain type with an iterator, for which the compiler names `System.Environment`.

### R5 The operating system's clock

Each of these, added to a type of `Core.Ledger` that is not domain code, is a failure that names the type, the member and ADR 0003 point 7. There is one case for each.

- `DateTime.Now`; `DateTime.UtcNow`; `DateTime.Today`; `DateTimeOffset.Now`; `DateTimeOffset.UtcNow`; `TimeProvider.System`; `Environment.TickCount`; `Environment.TickCount64`.
- `Stopwatch.StartNew()`; `Stopwatch.GetTimestamp()`; a field of the type `Stopwatch`; `typeof(Stopwatch)`.
- `TimeZoneInfo.Local`; `TimeZoneInfo.ConvertTimeToUtc(dateTime)`; `TimeZoneInfo.ConvertTime(dateTime, zone)`; `TimeZone.CurrentTimeZone`.
- `dateTime.ToLocalTime()`; `dateTime.ToUniversalTime()`; `dateTimeOffset.ToLocalTime()`; `dateTimeOffset.LocalDateTime`; `new DateTimeOffset(dateTime)`; a `DateTime` assigned to a `DateTimeOffset`.
- `provider.GetLocalNow()`; `provider.LocalTimeZone`.
- `Task.Delay(100)`; `Task.Delay(100, token)`; `Task.Delay(timeSpan)`; `Task.Delay(timeSpan, token)`; `task.WaitAsync(timeSpan)`; `task.WaitAsync(timeSpan, token)`, for a `Task` and for a `Task<int>`; `task.Wait(100)`; `task.Wait(timeSpan)`; `Task.WaitAll(tasks, 100)`; `Task.WaitAny(tasks, timeSpan)`.
- `Thread.Sleep(100)`; `Thread.Sleep(timeSpan)`.
- `new CancellationTokenSource(100)`; `new CancellationTokenSource(timeSpan)`; `source.CancelAfter(100)`; `source.CancelAfter(timeSpan)`.
- `new PeriodicTimer(timeSpan)`; `new System.Threading.Timer(callback)`; a field of the type `System.Timers.Timer`.
- A type that derives from `TimeProvider` and overrides nothing. A type that derives from it and overrides `GetUtcNow`. A `file` type that derives from it.
- `typeof(Stopwatch)` as an argument of an attribute of the assembly. The failure names the assembly in place of a type.

The forms a read can take, each a failure:

- `DateTime.UtcNow` inside a lambda; inside an `async` method; inside an iterator. Each failure names the type the source wrote, and the line.
- `x => x.At < DateTime.UtcNow` as an `Expression<Func<…>>`.
- `Task.Delay` as a method group: `Func<int, Task> wait = Task.Delay;`.

Which projects are checked:

- `DateTime.UtcNow` in a type of each of the twelve projects above the hosts, and of `Migration.Extract`, is a failure, one case each. In `Primitives` and in domain code it is a failure like anywhere else.
- `DateTime.UtcNow`, `TimeProvider.System` and `Task.Delay(100)` in each of `BankApi`, `BankWorker`, `Migration`, `ServiceDefaults`, `AppHost` and `SchemaApplicator` are not failures.

These are not failures, in `Core.Ledger`:

- `task.Wait()`, `task.Wait(token)`, `task.WaitAsync(token)`, `Task.WaitAll(tasks)`: none takes a time.
- `new CancellationTokenSource()`, and `source.Cancel()`.
- `TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland")`, `TimeZoneInfo.ConvertTime(dateTimeOffset, zone)`, `zone.GetUtcOffset(dateTimeOffset)`, `new DateTimeOffset(dateTime, offset)`, `dateTimeOffset.ToUniversalTime()`.

### R6 The database server's clock

Each of these, added to the clean set, is a failure that names the type, the name found and ADR 0003 point 9.

- A literal `SELECT GETDATE()` in a method of a type of `Channels`.
- The same for each of the other six names, one case each. `CURRENT_TIMESTAMP` and `CURRENT_DATE` stand without brackets.
- `select sysutcdatetime()`, in lower case.
- The literal as the value of a `const` field that nothing uses.
- The literal as an argument of an attribute.
- The literal as an argument of an attribute of the assembly, and of an attribute of the module. The failure names the assembly in place of a type.
- `$"SELECT Id FROM core.Person WHERE AccountId = {accountId} AND At < GETDATE()"`: the name is in the fixed text of an interpolated string.
- `"SELECT GET" + "DATE()"`: two constants that the compiler joins.
- The literal in `SchemaApplicator`, in `BankApi` and in `Primitives`: every project is checked.
- A literal with two of the names gives two failures.

These are not failures:

- `GetDateOfBirth`, `LastGetDate` and `SYSDATETIMES`: the name is part of a longer word.
- `@current_date` and `@GETDATE`: a parameter.
- A comment that names `GETDATE()`.

### R7 `decimal` and binary floating point

Each of these, in a type of `Channels`, is a failure that names the type, the member and ADR 0004 point 10. `amount` is a `decimal`, `rate` a `double` and `ratio` a `float`. There is one case for each.

- `(double)amount`; `(float)amount`; `(decimal)rate`; `(decimal)ratio`.
- `decimal.ToDouble(amount)`; `decimal.ToSingle(amount)`; `new decimal(rate)`; `new decimal(ratio)`.
- `(Half)amount`; `(decimal)half`.
- `Convert.ToDouble(amount)`; `Convert.ToSingle(amount)`; `Convert.ToDecimal(rate)`; `Convert.ToDecimal(ratio)`.
- `decimal.CreateChecked(rate)`; `decimal.CreateSaturating(ratio)`; `double.CreateTruncating(amount)`; `float.CreateChecked(amount)`.

Which projects are checked:

- `(double)amount` in `BankApi`, in `SchemaApplicator`, in `Platform` and in domain code of `Core.Ledger` is a failure, one case each.
- `(double)amount` in `Primitives` is not a failure.

These are not failures, in `Channels`:

- `(decimal)count`, where `count` is an `int`; `amount * 2`; `amount / 3m`.
- `(double)count`; `(float)rate`; `Convert.ToDouble(count)`; `Convert.ToDecimal(count)`.
- `decimal.CreateChecked(count)`.
- `(double)1.5m`: a constant.

### R8 Rounding

Each of these, in a type of `Channels`, is a failure that names the type, the member and ADR 0004 point 25. There is one case for each.

- `Math.Round(amount)`; `Math.Round(amount, 2)`; `Math.Round(amount, MidpointRounding.AwayFromZero)`; `Math.Round(amount, 2, MidpointRounding.AwayFromZero)`; `Math.Floor(amount)`; `Math.Ceiling(amount)`; `Math.Truncate(amount)`.
- `decimal.Round(amount, 2)`; `decimal.Floor(amount)`; `decimal.Ceiling(amount)`; `decimal.Truncate(amount)`.
- `(long)amount`; `(int)amount`; `(long)(amount * 100)`; `decimal.ToInt32(amount)`; `decimal.ToInt64(amount)`.
- `Convert.ToInt32(amount)`; `Convert.ToInt64(amount)`.
- `(Int128)amount`; `(BigInteger)amount`; `new BigInteger(amount)`.
- `long.CreateTruncating(amount)`; `int.CreateChecked(amount)`.

Which projects are checked:

- `Math.Round(amount, 2)` in `BankApi`, in `Platform` and in domain code of `Core.Ledger` is a failure, one case each.
- `Math.Round(amount, 2, MidpointRounding.AwayFromZero)` in `Primitives` is not a failure.

These are not failures, in `Channels`:

- `Math.Round(rate)` and `Math.Floor(rate)`, where `rate` is a `double`.
- `Math.Abs(amount)`; `Math.Max(amount, other)`; `Math.Sign(amount)`; `decimal.Compare(amount, other)`; `amount.CompareTo(other)`.
- `(decimal)units`, where `units` is a `long`.

### R9 to R11 Members, failures and the real repository

- Each test above checks the failure's parts: the project's file, the type, the thing found, the ADR point.
- A case with `DateTime.UtcNow` on line 12 of `src/Core.Ledger/Postings/PostingWriter.cs` gives a failure that names that file and line 12.
- `DateTime.UtcNow` twice on one line is one failure. On two lines it is two.
- The same case compiled with no symbols gives the failure with no file and no line, and with everything else.
- A case that breaks R5 in `Core.Ledger` and R8 in `Channels` reports both failures.
- A type of `Core.Ledger` that reads `DateTime.UtcNow` and rounds a `decimal` on the same line gives two failures.
- The real repository has no failure, and every project file under `src/` has an assembly on disk. This is the test of SK1 R10, which from SK4 on runs the code checks as well.

### R10

No automated test. A change to a list is seen in review, in this spec and in the data together.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one.

1. **Wiring: what the checks need.** In `Architecture.Tests`: the two packages; the reference to every project under `src/` and the record of where each assembly is (R2); the support that compiles a case; the clean set. No test yet.
2. **The assemblies** (R1, R2, and R11 for the real repository). The check that every project has an assembly, and the test of the real repository, which passes as soon as it reads the assemblies: no project breaks a rule. Red, then green, for the cases of R2.
3. **What domain code may name** (R3, with R9 and R11 as far as R3 needs them). Red, then green.
4. **Domain code and I/O** (R4). Red, then green.
5. **The operating system's clock** (R5, and the rest of R9 and R11). Red, then green.
6. **The database server's clock** (R6). Red, then green.
7. **`decimal` and binary floating point** (R7). Red, then green.
8. **Rounding** (R8). Red, then green.

Packages used, in `Architecture.Tests` only: `Mono.Cecil`, to read an assembly and its symbols; `Microsoft.CodeAnalysis.CSharp`, to compile the cases. Each is at its latest stable release when step 1 is committed.

When SK4 lands, the tracking table of the SK roadmap and "Current work" in [../README.md](../README.md) are updated in the same change. SK4 is the last item of SK: what remains after it is the roadmap's closing demo.
