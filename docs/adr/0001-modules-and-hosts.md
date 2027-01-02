---
title: Modules and hosts
status: accepted
language: en
created: 2026-12-16
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg8-the-parallel-run.md
  - docs/features/co2-the-change-of-backend.md
---

# Modules and hosts

## Context

The bank is made of parts with different lifetimes:

- The channel layer and the payments module are long-lived. They stay when the core behind them is replaced.
- The Fineract adapter and the legacy tooling are temporary. They are deleted after cutover.
- The new core is built here. Until the Migration roadmap it is not behind the channel layer at all.

Four facts shape the decision:

- **The first backend is someone else's system, reached over HTTP.** Whatever stands between the channel layer and a core cannot assume a shared process, a shared database or a shared transaction. If it is designed for Fineract first, the new core fits behind it; the other way round it would not.
- **Memory on the VPS is short.** A process costs memory; a project does not. The parts therefore run in two hosts, and their boundaries have to be kept by something other than a process boundary.
- **A boundary inside one process wears away unless something checks it.** The check has to exist before the first line of business code.
- **The new core grows by what the business does, not by technical layer.** Ledger, accounts, products, interest, tax, EOD: each addition is a new thing the bank does, and two large roadmaps add them. The rules that matter most (the ledger only appends, every posting balances for each currency, the subledger agrees with the GL) belong to the ledger, and are kept by a posting and its database transaction together. Projects cut by layer would put walls where nothing presses, and none around the ledger.

This ADR settles the shape of the system, which projects exist and what each may reference, how a module and the new core are divided inside, where the backend port lives and who uses it, how the modules share one database, how they talk to each other inside a process, and three smaller choices: the root namespace, the test framework and the language of the legacy tooling.

It does not settle the database engine, the schema applicator or how tests get a database (ADR 0002), the shape of the clock (ADR 0003), the money type (ADR 0004), or the split of data between the channel layer and the payments module (ADR 0005).

## Decision

### Shape

1. The system is a **modular monolith**. It is divided first into modules, by what each part of the bank does: the new core, the channel layer, the payments module, the adapters. It is not divided first into technical layers. The modules are composed into two hosts and deployed together. A module's boundary is its project references, its public interface and its module schema, and tests check all three. No module is a service: modules do not reach each other over a network.

### Platform and names

2. The system is written in C# on .NET. Every project targets the same long-term support release (.NET 10 at the time of writing), set once in a shared build file. Moving to a later release is one change for all projects.
3. The root namespace is `MyBank`. A project under `src/` lives in `src/<short name>/`, and its project file and assembly are named `MyBank.<short name>`. Documents use the short name. `Core.*` means every project whose short name starts with `Core.`.
4. The two hosts are named `bank-api` and `bank-worker`. That name is used wherever the process is named outside code: the AppHost resource, the container, the telemetry service name. Their projects are `BankApi` and `BankWorker`.

### Projects and references

5. The projects under `src/`, and what each may reference:

   | Project | Holds | May reference | Created |
   |---|---|---|---|
   | `Primitives` | The small value types and abstractions every module needs: money, currency, the unrounded amount and rounding (ADR 0004), the business date type and the bank's time zone (ADR 0003). No business rules and no I/O. | Nothing | Skeleton |
   | `Platform` | Technical building blocks with no business meaning, shared by modules: database connection plumbing, the mapping of money, currency and the unrounded amount to columns (ADR 0004 point 15), the mechanics of the outbox. | `Primitives` | With its first content |
   | `Core.Ledger` | The new core's ledger: GL accounts, postings and posting lines, balances, the trial balance; the new core's business date, its state, its history and its calendar mode (ADR 0003 point 20). Its tables in the `core` module schema. | `Primitives`, `Platform` | Skeleton |
   | `Core.Accounts` | The new core's customers and accounts: account number rules, account states, holds, account freezes. Its tables in the `core` module schema. | `Core.Ledger`, `Primitives`, `Platform` | Skeleton |
   | `Backends.Port` | The backend port: interfaces, and the types they carry. | `Primitives` | Skeleton |
   | `Backends.Fineract` | The Fineract adapter. | `Backends.Port`, `Primitives` | Skeleton |
   | `Backends.NewCore` | The new-core adapter: the backend port, implemented by calls to the new core. | `Backends.Port`, `Core.Accounts`, `Core.Ledger`, `Primitives` | MG1 |
   | `Payments` | The payments module: payment instructions, idempotency records, simulated clearing, returns, and its store over the `payments` module schema. | `Backends.Port`, `Primitives`, `Platform` | Skeleton |
   | `Channels` | The channel layer: the routes of the outward contract, the channel store over the `channels` module schema, intake, the backend balance check. | `Payments`, `Backends.Port`, `Primitives`, `Platform` | Skeleton |
   | `BankApi` | The host `bank-api`. | Any project above the hosts, `ServiceDefaults`, and `SchemaApplicator` (only for the start-up check, ADR 0002 point 21) | Skeleton |
   | `BankWorker` | The host `bank-worker`. | Any project above the hosts, `ServiceDefaults`, and `SchemaApplicator` (only for the start-up check, ADR 0002 point 21) | Skeleton |
   | `Migration` | The migration tool. | Any project above the hosts, `ServiceDefaults`, and `SchemaApplicator` (only for the start-up check, ADR 0002 point 21) | MG roadmap |
   | `SchemaApplicator` | The schema applicator, and the schema scripts it carries (ADR 0002). | Nothing | Skeleton |
   | `ServiceDefaults` | The defaults every host starts with: telemetry, health checks. | Nothing | Skeleton |
   | `AppHost` | The Aspire AppHost for local runs. It runs `BankApi`, `BankWorker` and `SchemaApplicator` (the last before the hosts, ADR 0002 point 7) by the paths of their project files, not by reference. | Nothing | Skeleton |

6. The table is an allow-list. A reference that is not in it is forbidden. A new project, or a new allowed reference, is added by an amendment to this ADR in the same change as the architecture test (point 44).
7. `Core.*` references none of `Channels`, `Payments`, `Backends.Port`, `Backends.Fineract`, `Backends.NewCore`, `Migration`. The new core does not know that a channel layer, a payments module or a backend port exists.
8. `Channels` and `Payments` reference no `Core.*` project and no adapter. They see a core only as the backend port.
9. Only `Backends.Fineract`, the extract part of `Migration`, and `legacy/` know anything about Fineract: its names, its ids, its wire shapes, its tables. No project references `Backends.Fineract` except the hosts, which only compose it, and `Migration`, for its extract part.
10. Nothing references a host or `Migration`. They are the places where modules are composed, and nothing else.
11. `Primitives` uses no package at run time, only the base class library.
12. The test of these boundaries: after cutover, deleting `Backends.Fineract` and `legacy/` needs no change in `Core.*`, `Channels` or `Payments`. What changes is host composition and configuration.

### Inside a module

13. A module is not divided into layer projects. There is no domain project, application project or infrastructure project, for the new core or for any other module. Inside a project, code is arranged by what it does, and the code that reads and writes the database sits with the use case it serves.
14. A project that holds business rules keeps its domain code in a namespace named `Domain` (for example `MyBank.Core.Ledger.Domain`), or in a namespace below one. Domain code is the types and the calculation that need no I/O: that a posting balances, the interest for a day, the tax on an amount, the check digits of an account number. Code in a `Domain` namespace uses only the base class library, `Primitives`, and the `Domain` namespaces of its own project and of the projects its own project may reference. It reaches no database, file or network, nor the console or another process, and reads no clock but the one handed to it. The parts of the base class library that this rules out are a list kept with the architecture test (point 44).
15. A module does not put an interface in front of its own persistence only so that a test can replace it. A use case is tested against a database (ADR 0002 says how tests get one); domain code is tested without one. An interface is written where there is more than one implementation, as with the backend port.

### The new core

16. The new core is one module made of several core projects. It has one module schema, `core`. To the rest of the system it has one public interface: the public types of its core projects.
17. The core projects are divided by what the bank does, with the ledger at the bottom. References between them go one way, as the table of point 5 says: `Core.Accounts` references `Core.Ledger`, and `Core.Ledger` references no core project. No core project references one that is built on it.
18. `Core.Ledger` is the only code that writes a posting. It refers to an account by its id alone and knows nothing of customers, products, account states or holds. It refuses a posting only for a reason of bookkeeping: the posting does not balance for each currency, names a GL account that does not exist, or comes when the business date is not taking business (ADR 0003 point 33).
19. `Core.Accounts` decides whether a posting to an account is allowed: the account's state, an account freeze, the available balance. Everything outside `Core.Ledger` that posts to an account does so through `Core.Accounts`. A posting that touches only GL accounts may go to `Core.Ledger` directly. `Core.Accounts` takes an update lock on the account before it checks the available balance, and makes the check and the posting one transaction (ADR 0002 point 39), so that two debits to one account cannot both pass a check against the same balance.
20. Each table in the `core` module schema belongs to one core project. Only that project reads and writes it. Another core project asks through the owner's public interface. The owner offers reads over many accounts at once, so that a batch such as EOD does not go account by account.
21. A database transaction may span core projects. A use case in one core project calls another's public interface inside its own transaction, and the called code joins it: the check of the available balance and the posting it allows are one transaction. This is within point 35, because the module is the new core as a whole. It is carried as one connection and one transaction, which the `DbContext` of each core project joins; the plumbing is in `Platform` (ADR 0002 point 24). It is needed from the first change that `Core.Accounts` makes, because every change reads the business date from `Core.Ledger` in its own transaction (ADR 0003 point 23). CL1 builds it.
22. Products, accrual, interest payment, tax and EOD have no project yet. Their projects, and the direction of the references between them and `Core.Accounts`, are decided when the Products and EOD roadmap is written, and are added by amendment.

### Hosts

23. There are two hosts. Both compose the same modules; they differ in what they run.
    - `bank-api` serves HTTP: the routes of the outward contract, any internal operator route a spec adds, and its health checks. Neither an operator route nor a health check is part of the outward contract. `bank-api` starts no scheduled or background work.
    - `bank-worker` runs all scheduled and background work: EOD, intake, the sending of payments, simulated clearing, delivery from the outbox. It serves no route except its health checks.
24. A host holds no business logic. It reads configuration, composes the modules, chooses the backend behind the backend port, and starts what the modules provide. The routes of the outward contract are implemented in `Channels`, not in `BankApi`.
25. The hosts do not call each other. They share the database. Work passes from one to the other as rows: a module writes them in `bank-api` and the same module picks them up in `bank-worker`.
26. Each host runs as one instance. Work that must not run twice at once (EOD for a business date, intake for an account) is made safe in the database by its own spec. It does not rely on there being one instance.
27. The migration tool is a command that runs and exits. It is not a host.
28. Which backend is behind the backend port is configuration, read when a host composes its modules. A backend is switched as a whole: the channel layer and the payments module never use different backends for the same account.

### The backend port

29. The backend port lives in its own project, `Backends.Port`. It does not live in `Channels`, in `Payments` or in `Core.*`.
30. The payments module reaches a core through the same backend port as the channel layer. The port is a small set of interfaces grouped by need: reading activity and balances, for intake and the backend balance check; booking, for the payments module. Every backend implements all of them. What every backend must be able to do behind the port is in ADR 0005 points 18, 22, 28 and 47. The interfaces themselves are fixed by the specs that first need them.
31. The backend port carries the bank's own types, named with the glossary's terms. No Fineract name, id format or wire shape appears on it. It is the anti-corruption layer.
32. Nothing spans the backend port: no database transaction, no shared table, no object with behaviour. Code written against the port must be correct when the backend is another system that can be slow or unreachable, because the first backend is one. The new-core adapter runs in the same process, and its callers get no shortcut for that.

### The database

33. The bank has one database. Each module that keeps data has its own module schema in it: `core`, `channels`, `payments`. The engine, the database name and the schema scripts are ADR 0002's.
34. A module reads and writes only its own module schema. No query, join, view or foreign key crosses from one module schema to another. One module refers to another's record by an id, held as a plain value.
35. A database transaction belongs to one module. It never spans two module schemas.
36. What a module needs from another it asks for in code, through a public interface or the backend port, never from the other's tables. In particular, intake and the backend balance check reach the new core through the backend port and do not read the `core` module schema; and the migration tool loads data through each module's public interface.

### How modules talk inside a process

37. A module's public interface is its public types. Everything else in the module is internal. The new core's public interface is that of point 16.
38. A module that needs an answer now makes a direct call, in process, through a public interface or the backend port. Calls follow the references of point 5: `Channels` calls `Payments`; `Channels` and `Payments` call the backend port; an adapter calls its core. Core projects call each other the same way, in the direction of point 17. There is no HTTP and no messaging between modules.
39. Against the direction of the references a module does not call; it publishes an internal event. The event types are part of the publisher's public interface. The publisher does not know who listens. A listener is always a module that may reference the publisher.
40. Internal events go through an outbox. The event is written to the publisher's own module schema in the same transaction as the change it reports, and is delivered afterwards, in `bank-worker`, to handlers in the process. Delivery is at least once, so a handler is idempotent. There is no message broker.
41. The outbox is built by the first item that needs an internal event, not by the skeleton. Internal events never leave the system and are not part of the outward contract.

### Aspire

42. The AppHost is for local runs only. It starts the two hosts and the bank's database. It is not deployed: on the VPS the hosts run as containers. A host therefore starts from plain configuration, with no AppHost present.
43. Only `AppHost` and `ServiceDefaults` reference Aspire packages. The hosts do not: a host starts from plain configuration (point 42). Modules do not either. No consumer is ever placed in the AppHost. The Fineract adapter reaches Fineract through a configured base URL and credential, like any connection to a system the bank does not own; what starts the Fineract container locally is decided in LG1.

### Tests

44. An architecture test exists from the solution skeleton on, in `Architecture.Tests`. It is built in three parts.
    - From SK1 it reads project files. It checks the project references declared under `src/` against the allow-list of point 5, and the package rules of points 11 and 43. It checks point 48 in both directions: nothing under `src/` or `tests/` refers to `legacy/`, and nothing under `legacy/` refers to `src/` or `tests/`. It fails on a project under `src/` that is not in the table.
    - From SK4 it reads code: the compiled assembly of each project under `src/`, which it builds first, and not the source. It checks the rule for `Domain` namespaces of point 14, that nothing reads the operating system's clock or the database server's clock (ADR 0003 points 7 and 9), and that no code outside `Primitives` converts an amount to binary floating point or rounds it (ADR 0004 point 39).
    - From the first spec that adds a table, it checks that a project maps and names only tables it owns (ADR 0002 point 33). Before that there is no table to own.
45. The test framework is NUnit, for every test project.
46. Test projects live in `tests/` and are named `<short name>.Tests`: one for each project under `src/` that has logic, created with its first test. Three belong to no single project: `Architecture.Tests`; `Hosts.Tests`, which starts each host as a process and tests what both do alike; and `Contract.Tests` for the contract tests of the outward contract. `Testing` (`MyBank.Testing`) is a library under `tests/`, not a test project: it gives test projects a database (ADR 0002 point 27). Its own tests are in `Testing.Tests`. A test project may reference anything under `src/`; nothing under `src/` references a test project or `Testing`.

### Legacy tooling

47. The legacy tooling is written in .NET. It has its own solution under `legacy/`, its own tests under `legacy/`, and the root namespace `MyBank.Legacy`.
48. There is no reference between `legacy/` and `src/` or `tests/`, in either direction. That includes `Primitives`. The legacy tooling reaches Fineract only through Fineract's API or its database, and shares no code with the Fineract adapter or the migration tool.

## Consequences

What this gives:

- Cutover is a change of composition. The channel layer and the payments module are the same code before and after, and the Fineract adapter can be deleted without touching them or the new core.
- The new core is designed for its own domain. Nothing in it is shaped by the outward contract or by Fineract.
- The ledger has a wall around it. Products, interest and tax, the parts that will change most, can reach a posting only through the public interface of `Core.Ledger`.
- A change to one thing the new core does is made in one project, not in three.
- The backend balance check compares two things that came by two paths: the statement balance from the `channels` module schema, and the backend's balance asked for through the backend port. With the new core as the backend this stays true, because the channel layer may not read the `core` module schema.
- A package for the migration, a backup and a rollback each cover a known set of module schemas.
- A module could later move to its own process or database, since nothing crosses a module schema. That is not planned.

What it costs:

- Twelve projects at the skeleton, several of them nearly empty at first.
- The new core is reached through an adapter and a mapping even though it is in the same process.
- No transaction covers two modules, or a module and a backend. Every flow that crosses one (accepting a payment instruction and booking it, for example) needs explicit states and steps that are safe to repeat. This would be needed for Fineract in any case.
- Anything that wants data from two module schemas gets it in code, not with a join. The same holds between the tables of two core projects.
- The compiler does not keep domain code free of I/O. The `Domain` namespace rule and the architecture test do.
- Use cases are tested against a database. Those tests are slower than tests against a stand-in for persistence, and they need the database of ADR 0002 from the first use case on.
- A type that one core project offers to another is public, so the new-core adapter, the hosts and the migration tool see it too. Nothing separates "public inside the new core" from "public to the system".
- The public interface of `Core.Ledger` is costly to change once other core projects are built on it. The spec that first builds it has to get it nearly right.
- Code that talks to Fineract is written more than once: in the Fineract adapter, and again in the legacy tooling. That is the price of control totals that come from an independent path.

What is left open or is weaker than it looks:

- The backend port is first shaped by Fineract alone. MG1 may have to change it when the new-core adapter arrives.
- The architecture test checks references and the `Domain` namespace rule. It cannot check point 34 (no module reads another's tables) or point 20 (no core project reads another's tables); ADR 0002 says how those are checked. It cannot check point 19 (a posting to an account goes through `Core.Accounts`), because a reference to `Core.Ledger` is allowed for postings that touch only GL accounts. It cannot check that a project "knows nothing about Fineract" beyond its references and packages.
- "The extract part of `Migration`" is not yet a thing a test can see. The MG roadmap decides whether it is a project of its own or a namespace, and adds the check.
- A reference that is declared but unused does not appear in the compiled assembly. The architecture test therefore reads the project files for references. The `Domain` namespace rule is about types, so for that it reads the assemblies. Its other checks on code read them too: an assembly holds what the compiler made of the source, however the source was written.
- `Channels` and `Payments` are one project each. If one grows parts that need a wall between them, it is split by amendment, by what the parts do and not by layer.
- The new core is two projects only until the Products and EOD roadmap (point 22). An account runs under a product and interest is worked out from accounts, so the direction between the two is not obvious; it is better drawn when that work is in view.

## Alternatives considered

- **The backend port inside `Channels`.** This is what "the interface the channel layer defines" suggests. The payments module also needs a core, so it would have to reference `Channels` for the port, which turns the direction of point 38 round, or define a second port. Rejected.
- **A second port for the payments module.** Each consumer of a core would own exactly what it needs. But there would be two anti-corruption layers to switch at cutover, and a moment at which statements come from one core and payments are booked in the other. Rejected: a backend is switched as a whole.
- **The port in the new core, or the channel layer calling the new core directly.** Fewer projects and no mapping. The new core would then be shaped by the channel layer, and the Fineract adapter would implement an interface of the new core. Rejected: it breaks point 7 and the test of point 12.
- **One `Infrastructure` project for all persistence.** One project would see every table, and nothing would stand behind point 34. Rejected in favour of persistence inside each module.
- **The new core as three layer projects: domain, application, infrastructure.** The usual clean-architecture layout, and what an earlier text of this ADR had. The new core grows by what the bank does, so every addition would touch all three projects, and the architecture test would guard a line that is seldom under pressure while nothing guarded the ledger. The ledger's rules are kept by a posting and its transaction together, which that layout puts on two sides of an interface. EOD works on all accounts at once, which fits badly behind an interface that loads one object at a time. The database engine will not be replaced, so the interface would exist for tests alone. Rejected in favour of projects by what the bank does, with domain code kept apart by namespace (points 13 to 15).
- **The new core as one project.** The simplest. Nothing would stand between product code and the posting tables. Rejected: the wall around the ledger is the one worth having from the first day.
- **Each core project a module of its own, with its own module schema and no shared transaction.** The same rules inside the new core as between modules. Paying interest would then be a change to the accrual and a posting in two transactions, with states and repeatable steps between them, inside one core. Rejected: it adds the cost of point 35 where nothing is gained, since the core projects are replaced together or not at all.
- **Projects for products, interest and EOD now.** The table would be complete. The direction of the references between accounts and products would be fixed before any of that work is understood. Rejected for now (point 22).
- **One schema for all tables, with reads across modules allowed.** A statement feed could be a query over postings. That makes the channel store a view of the core: it cannot work for Fineract, served entries would change when the core changes, and the backend balance check would compare a thing with itself. Rejected.
- **One database for each module.** The strongest boundary. It costs memory and operations on a small VPS, and a backup or a rollback of several databases has to be made consistent. A module schema gives most of the benefit. Rejected for now.
- **One process for each module.** The boundary would be kept by the network. It costs memory that the VPS does not have and adds failure modes between parts that gain nothing from it in a demo. Rejected.
- **Events in memory with no outbox, or a message broker.** In memory, an event is lost when the process stops between the change and the delivery. A broker is one more process to run. Rejected.
- **xUnit.** Either framework would do. NUnit is the one already known, so there is one thing fewer to learn.
- **Legacy tooling as scripts, or in Java.** The generator needs a seed, date arithmetic and tests of its own, which scripts handle badly. Java would match Fineract, but the tooling reaches Fineract only from outside, so it gains nothing and adds a second toolchain. Rejected.
- **Legacy tooling inside the bank's solution, sharing `Primitives`.** Convenient, but then the control totals and the migration would share code, and deleting `legacy/` would no longer be the removal of a folder. Rejected.

## Amendments

- **2026-12-19, point 43** ([LG1](../features/lg1-fineract-running-locally.md) R11 and R22). The Fineract container is started locally by a command of the legacy tooling, from the compose file `legacy/compose.yaml`, and by nothing else. The AppHost never starts it.
- **2026-12-22, point 5** ([ADR 0007](0007-operator-routes.md) points 42 and 43). `Platform` also holds the operator frame: what every operator route passes through, and the type by which a module gives its operator routes. It uses the ASP.NET Core framework for that. `Platform` still references `Primitives` and nothing else.
- **2026-12-22, point 23** ([ADR 0007](0007-operator-routes.md) points 7 and 10 to 15). `bank-api` serves operator routes at an address of their own, the operator listener, and nowhere else. The path of every operator route begins with `/operator/`, and every one needs an operator credential. `bank-worker` serves none.
- **2026-12-22, point 24** ([ADR 0007](0007-operator-routes.md) points 41 to 45). An operator route is implemented in the project that owns what it acts on, beside its use case, and not in `BankApi`. A module gives its operator routes as a table in its public interface, and `bank-api` maps the tables of the modules it composes through the operator frame.
- **2026-12-22, point 5** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R5 and R7). `Platform` is created by CH2. It declares one package, `Microsoft.EntityFrameworkCore.SqlServer`. Beside the mapping of money and currency it holds the mapping of a business date to a `date` column and of an instant to a `datetimeoffset` column, and the running again of a use case of ADR 0002 point 42.
- **2026-12-22, point 44** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R13 to R15). The third part is built as two checks. What a `DbContext` maps is read by building its model, which the architecture test does not do: the script test of ADR 0002 point 31 checks that the project of a `DbContext` owns every table it maps. The architecture test checks the other half: no literal of a project's assembly names a table of another project. It also fails on a call to the members of EF Core that create or drop a database or apply an EF migration (ADR 0002 point 22).
- **2026-12-22, point 9** ([CH9](../features/ch9-the-fineract-adapter-reading.md) R6). The architecture test holds one part of this point: in each project above the hosts but `Backends.Fineract`, no literal holds `fineract`, in any letter case, and no type has it in its full name. The hosts and the AppHost are not checked: they compose and configure.
- **2026-12-22, point 28** ([CH9](../features/ch9-the-fineract-adapter-reading.md) R1 and R4). The setting is `Backend:Name`, in the configuration of both hosts. With no value a host has no backend, and still starts. With `fineract` it composes the Fineract adapter, and that value is the name the adapter gives in every source reference. Both hosts of one bank are given the same value.
- **2026-12-22, point 43** ([CH9](../features/ch9-the-fineract-adapter-reading.md) R2, R3 and R40). The base URL and the credential are four settings of both hosts: `Fineract:BaseUrl`, `Fineract:Tenant`, `Fineract:User` and `Fineract:Password`. In the local run the AppHost gives them, and the backend `fineract`, only when it is started with the argument `--fineract`. It takes the base URL and the password from two parameters, `fineract-base-url` and `fineract-password`, which a person sets and Aspire keeps outside the repository. The AppHost still starts no Fineract.
- **2026-12-22, point 46** ([CH9](../features/ch9-the-fineract-adapter-reading.md) R31 and R34). `FineractStandIn` (`MyBank.FineractStandIn`) is a second library under `tests/`, not a test project: a stand-in for Fineract's API that a test starts. It references nothing under `src/`. Its own tests are in `FineractStandIn.Tests`.
- **2026-12-23, point 46** ([CH8](../features/ch8-the-end-of-day-statement-as-camt-053.md) R30). `Testing` is more than a database for tests. It also holds the schema that ISO 20022 publishes for a message of which the bank writes a document, unchanged, as a file, and says whether a document is valid under it. Nothing under `src/` reads it.
- **2026-12-24, point 18** ([ADR 0008](0008-postings-value-dates-and-balances.md) points 13, 47 and 49). The reasons of bookkeeping for which the ledger refuses a posting are those of ADR 0008 point 47. The posting has fewer than two lines. It does not balance for each currency. A line names a GL account that does not exist, or has an amount in another currency than its GL account. A line names an account against a GL account that has none under it, or names none against a GL account that has. The value date is after the business date or before the first business date. The posting reference is that of an earlier posting with other content. And for a reversal: the posting that it names does not exist, is itself a reversal, or has been reversed. A posting that comes when the business date is not taking business gets "try again later", which ADR 0008 point 49 counts as neither a reason of bookkeeping nor a reason of the bank's business. The rest of the point stands: only `Core.Ledger` writes a posting, and it knows an account by its id alone.
- **2026-12-24, point 19** ([ADR 0008](0008-postings-value-dates-and-balances.md) points 12, 25, 36 and 37). Every posting that names an account takes the update lock on that account: a credit and a reversal too, though neither is checked against the available balance. Each takes its line numbers and moves the kept balance under that lock. `Core.Accounts` keeps, for each account, the kept balance: one figure, the account's balance as the books stand, moved in the transaction of every posting that names the account. It is what the update lock is taken on and what the available balance is worked out from, and it is not part of the ledger. A reversal with a line that names an account goes through `Core.Accounts` like every posting to an account, and is not refused for lack of money.
- **2026-12-24, point 5** ([CL1](../features/cl1-business-date-and-clock.md) R20, R24 and R27). `Core.Ledger` uses the ASP.NET Core framework, as `Payments` does, for its hosted work, its health check and its logging. It maps no route: its operator routes are a table that `bank-api` hands to the operator frame.
- **2026-12-24, point 21** ([CL1](../features/cl1-business-date-and-clock.md) R3). The plumbing is the module transaction in `Platform`. The run of a use case opens one connection and one transaction, and each core project makes its `DbContext` in it. A context commits nothing and rolls nothing back: only the run does. `Core.Ledger` gives the one runner of the new core, and every core project uses it.
- **2026-12-24, point 46** ([CL1](../features/cl1-business-date-and-clock.md) R30 and R31). `Testing` references `Core.Ledger`. It gives a test database its first business date, by the ledger's own step, and holds the check that the history of the business date is whole.
- **2026-12-24, point 18** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R13 to R15 and R18). The reasons of bookkeeping as built, in the order in which the ledger looks for them: `tooFewLines`; `unbalanced`, with the currencies that do not balance; and then for each line, in the order of the lines, `unknownGlAccount`, `wrongCurrency`, `unexpectedAccount` and `missingAccount`. `referenceUsed` is said of a posting reference that another posting holds, and `unknownPosting`, `isAReversal` and `alreadyReversed` of a reversal. CL4 adds the two about a value date. A business date that is not taking business is no reason of bookkeeping, but "try again later", and a repeat is answered before it is looked at. The id by which the ledger knows an account is the type `AccountId` of its public interface.
- **2026-12-24, point 20** ([CL2](../features/cl2-customers-and-accounts.md) R11 and R12). `Core.Accounts` asks the ledger for a GL account through its public read, and reads no table of the ledger. It holds the GL account number of the GL account that an account stands under, and no id of the ledger's.
- **2026-12-24, point 21, as first used by a second core project** ([CL2](../features/cl2-customers-and-accounts.md) R7 and R12). Opening a customer and opening an account are use cases of `Core.Accounts`. Each takes the business date from the ledger in its own module transaction, and writes its rows in the same one.
- **2026-12-24, point 19, as first used** ([CL7](../features/cl7-postings-to-an-account.md) R13 to R15). A posting to an account is a use case of `Core.Accounts`. It takes the business date, takes the lock on each account, asks whether a posting holds the reference, looks for a reason of the bank's business, and gives the engine the posting. A refusal of the ledger is given to the caller unchanged, as an answer of another type than a refusal of `Core.Accounts`.
- **2026-12-24, point 20** ([CL7](../features/cl7-postings-to-an-account.md) R7 and R19). `Core.Accounts` reads the lines of an account through a public read of the ledger, which reads in the transaction that it is given, so that the lines and the kept balance are one picture.
- **2026-12-24, point 21** ([CL7](../features/cl7-postings-to-an-account.md) R10 and R13). The first transaction in which both core projects write: the ledger writes the posting, and `Core.Accounts` moves the kept balance of each account that it names. Neither stays without the other.
- **2026-12-25, point 18** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R3). The two reasons of bookkeeping that CL4 adds are `valueDateAfterBusinessDate` and `valueDateBeforeFirstBusinessDate`. They are looked for after `unbalanced`, and before the lines are held against the chart.
- **2026-12-25, point 19** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R9). The date on which an account was opened is `Core.Accounts`' to hold a value date against: the ledger does not know it. `Core.Accounts` looks at it before it looks at the money, and at nothing else of a value date.
- **2026-12-25, point 20** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R7 and R12). The ledger has a public read of the sums of one account's lines up to a value date, in the two forms, which `Core.Accounts` asks for the balance of an account on a value date. Two reads over many accounts at once are named for PE2, which builds them: the sums of many accounts up to one value date, and the back-dated lines of a business date.
- **2026-12-25, point 19, as built** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R5 to R7). What `Core.Accounts` decides by is on the balance row that it reads under the lock on the account: the account state, the account freeze in place, and the kept balance with the amount on hold, which give the available balance. No decision adds up a history. The five use cases that post nothing, which place and release a hold, place and lift an account freeze and change the state of an account, take the same lock.
- **2026-12-25, point 18, as kept** ([CL5](../features/cl5-holds-account-freezes-and-account-states.md) R10). The ledger does not change with CL5. It learns nothing of an account state, a hold or an account freeze, and none of them is a posting.
- **2026-12-25, point 20** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R6 and R7). The ledger has its first read over every account at once: for each account id and GL account that posting lines name together, the sums of the debit and the credit lines, the number of the lines and the highest line number. The comparison of the subledger with the GL is `Core.Accounts`'. It reads the ledger's figures through the ledger's public reads, in one picture with its own tables, and its code names no table of the ledger.
- **2026-12-25, point 18, as kept** ([CL6](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R4). The trial balance is the ledger's, over its own tables alone. The ledger learns nothing of a kept balance or of a proof run.
- **2026-12-25, points 5 and 17** ([PE1](../features/pe1-products.md) R1). The table of point 5 has one more row, and the row of `Core.Accounts` one more project that it may reference. "Any project above the hosts" is ten rows with it, and the table has sixteen. The row of `Backends.NewCore` does not change: MG1 says what that project needs.

  | Project | Holds | May reference | Created |
  |---|---|---|---|
  | `Core.Products` | The new core's products: their rates, their tiers and the day count. Its tables in the `core` module schema. | `Core.Ledger`, `Primitives`, `Platform` | PE1 |
  | `Core.Accounts` | As before. | `Core.Ledger`, `Core.Products`, `Primitives`, `Platform` | Skeleton |

- **2026-12-25, point 22 and "What is left open"** (PE roadmap, section 7, row 2; [PE1](../features/pe1-products.md) R1). The direction between accounts and products is drawn, with products below: a product names the GL account that its accounts stand under, and an account names its product. So the core projects are, from the bottom, `Core.Ledger`, `Core.Products` and `Core.Accounts`. The projects for interest and for EOD, above accounts, are added by PE2 and PE3, each by an amendment of its own.
- **2026-12-25, point 20** ([PE1](../features/pe1-products.md) R17). `Core.Accounts` asks `Core.Products` for a product through its public read, and reads no table of the products. It holds the product code of the product that an account runs under. It no longer asks the ledger for a GL account when it opens an account: the product names the GL account, and was held to it when it was opened.
- **2026-12-25, point 20, the work that goes over every account** ([PE1](../features/pe1-products.md) R18). The public interface of `Core.Accounts` gives the accounts with their products, in pages by the account id: of each the account id, the account number, the product code or none, the currency and the opening date. It is the first read of `Core.Accounts` over many accounts. What a product code means, the caller asks `Core.Products`.
- **2026-12-25, points 5 and 17** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R1). The table of point 5 has one more row. "Any project above the hosts" is eleven rows with it, and the table has seventeen. No row but those of the hosts and of `Migration`, which may reference any project above the hosts, may reference `Core.Eod`.

  | Project | Holds | May reference | Created |
  |---|---|---|---|
  | `Core.Eod` | The new core's EOD: the steps, their order, the record of a run, and what runs EOD in `bank-worker`. Its tables in the `core` module schema. | `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives`, `Platform` | PE3 |

- **2026-12-25, point 22 and "What is left open"** (PE roadmap, section 7, row 2; [PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R1). `Core.Eod` stands at the top of the new core, and no core project references it. So the core projects are, from the bottom, `Core.Ledger`, `Core.Products`, `Core.Accounts` and `Core.Eod`. The project for interest, between accounts and EOD, is added by PE2.
- **2026-12-25, point 26** ([PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R16). EOD is made safe in the database by a lock and by keys. Before a tick of EOD changes anything it takes the EOD lock: one exclusive application lock with the fixed name `MyBank.Core.Eod`, owned by a session, asked for without waiting. So of two `bank-worker`s one works and the other leaves. The lock keeps two runs from working through the same pages. It is not what keeps the books right: when the connection that holds it is lost, the keys of each page, the keys of the record and taking the closing date see to it that nothing is written twice and nothing is booked on a date that has closed.
- **2026-12-26, points 5 and 17** ([PE2](../features/pe2-accrual-and-interest-payment.md) R1). The table of point 5 has one more row, and the row of `Core.Eod` one more project that it may reference. "Any project above the hosts" is twelve rows with it, and the table has eighteen. No other core project may reference `Core.Interest`, and neither may `Backends.NewCore`.

  | Project | Holds | May reference | Created |
  |---|---|---|---|
  | `Core.Interest` | The new core's interest: a day's interest, the accruals, the accrued interest of each account, and the interest payments. From PE4 on, tax. Its tables in the `core` module schema. | `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives`, `Platform` | PE2 |
  | `Core.Eod` | Unchanged. | `Core.Interest`, `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives`, `Platform` | PE3 |

- **2026-12-26, point 22** (PE roadmap, section 7, row 2; [PE2](../features/pe2-accrual-and-interest-payment.md) R1). The core projects are, from the bottom, `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Interest` and `Core.Eod`. With this the projects that this point left open are all there. Tax gets no project of its own: PE4 puts it into `Core.Interest`, apart by namespace.
- **2026-12-26, point 20, the work that goes over every account, with the balances** ([PE2](../features/pe2-accrual-and-interest-payment.md) R10). The accounts with their products, in pages, are given with the account state and the kept balance of each, read in one statement. The caller may give its module transaction: a page of a step of EOD reads in its own, after it has taken the closing date.
- **2026-12-26, point 19, the way in for the bank's own postings** ([PE2](../features/pe2-accrual-and-interest-payment.md) R11, [ADR 0009](0009-accrual-interest-payment-and-withholding-tax.md) point 26). `Core.Accounts` has one operation by which the bank's own postings reach accounts, for `Core.Interest` alone. It runs in the module transaction of its caller, takes up to 1,000 of them at once, and takes the lock on each account before the first is made. No hold, no account freeze, no dormant state and no lack of money refuses one; a closed account does.
- **2026-12-26, point 20, the reads of the ledger over many accounts** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R4 and R5). The ledger has two reads over many accounts for the work that a back-dated posting makes. One gives, for a business date, the accounts that its back-dated lines name, a page at a time, each with its debits and its credits of each earlier value date. The same can be asked of one account. The other gives, for up to 1,000 accounts, the sums up to a value date and those of each later value date, as the books stand. The caller of each may give its module transaction.
- **2026-12-26, point 20, the customer of an account and the customers of a list** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R5). The accounts with their products, by a page and by a list, are also given with the customer number and the customer kind of the customer of each, read in the same statement. `Core.Accounts` has one read more: for 1 to 1,000 customer numbers it gives the number, the kind and the name of each customer that there is. Both are for `Core.Interest`, which withholds tax by the customer. `Core.Accounts` learns nothing of tax by them.
- **2026-12-26, point 20, the lines of a GL account of one posting kind** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R7). The ledger has one read more: of one GL account and one posting kind, the sum of the debit lines and the sum of the credit lines, of all time or of a run of booking dates. The tax report of `Core.Interest` holds the withholdings to it. The caller may give its module transaction. The ledger keeps no figure for it.
- **2026-12-26, point 20, the last movement date of an account** ([PE5](../features/pe5-dormancy-and-other-end-of-day-rules.md) R7). The read of the lines of every account, added up, gives one thing more for each entry: the latest booking date among its lines whose posting has the kind `movement` and reverses no posting, or none. The ledger gives a date of its own lines, by a kind and by whether a posting is a reversal, and does not know what the date is for. `Core.Accounts` works out from it since when an account is unused.
- **2026-12-26, point 22** (PE roadmap, section 7, row 2; [PE5](../features/pe5-dormancy-and-other-end-of-day-rules.md) R6, R10 and R11). The rule of dormancy gets no project. It is `Core.Accounts`', which holds the account states and the date that the rule reads, and asks `Core.Products` for the dormancy period of each product. `Core.Eod` has a step that calls one operation of it.
- **2026-12-27, points 5 and 22** (PE roadmap, section 7, rows 2 and 30; [PE7](../features/pe7-the-dcs-single-customer-view.md) R2 and R6). The single customer view gets no project. `Core.Interest` holds it beside interest and tax, apart by the namespace `MyBank.Core.Interest.Protection`: the protection rule, which is an interface, with New Zealand's as the first; the view, as domain code; and its two reads. It is there because the view needs the accrued interest, which only `Core.Interest` reads. The table of point 5 does not change.
- **2026-12-27, point 20, the customers with their accounts** ([PE7](../features/pe7-the-dcs-single-customer-view.md) R1). `Core.Accounts` has one read more, in two forms: of one customer, and of the customers after a customer number, 1 to 100 of them. Of each customer it gives the number, the kind, the name, and every account with what the read of the accounts with their products gives. The caller gives its picture, so the customers and the balances are of one moment. It is for `Core.Interest`. `Core.Accounts` learns nothing of a deposit protection scheme by it.
- **2026-12-30, points 5 and 20** ([MG1](../features/mg1-the-new-core-as-the-second-backend.md) R1 and R35). `Backends.NewCore` is created with the row that the table of point 5 has for it, and needs no other project. It asks `Core.Accounts` for the reading of an account number, for the lines of an account with its balance, for an account, and for a credit or a debit, and `Core.Ledger` for the business date. The read of the lines of an account gives one thing more for each line: its place in its posting.
- **2026-12-30, point 32 and "What is left open", the backend port with a second backend** ([MG1](../features/mg1-the-new-core-as-the-second-backend.md) R2 and R19). The port did not change: no interface, no type and no duty. The new core gives each duty in the port's words. What "unreachable" means for a core in the same process is that its store failed: a call ended with an exception of the database. A core with no business date is unreachable for the business date alone.
- **2026-12-30, point 28** ([MG1](../features/mg1-the-new-core-as-the-second-backend.md) R4 and R5). A host is told which backend it has by `Backend:Name`, which has two values, `fineract` and `newcore`. A host composes one adapter or none. For the new core it is told the settlement account of each currency too.
- **2026-12-30, points 5, 9 and 10, and "What is left open"** ([MG4](../features/mg4-the-extract.md) R1 to R3; MG roadmap, section 7, row 5). `Migration` is created, and the extract part of the migration tool is a project of its own, `Migration.Extract`. The table of point 5 has one more row, and the row of `Migration` one more project that it may reference. The table has nineteen rows with it. "Any project above the hosts" stays twelve: `Migration.Extract` is not among them, so no host may reference it.

  | Project | Holds | May reference | Created |
  |---|---|---|---|
  | `Migration` | The migration tool: a command with verbs. It is no host, and it names nothing of Fineract's. | Any project above the hosts, `ServiceDefaults`, `SchemaApplicator`, and `Migration.Extract` | MG4 |
  | `Migration.Extract` | The extract part of the migration tool: everything on the legacy side of a package. From MG4 on the extract; from MG2 on the data profile; from MG9 on the transform and the writing of a package. | `Primitives` | MG4 |

  Point 9 with it: "the extract part of `Migration`" means `Migration.Extract`. It does not reference `Backends.Fineract` and shares no code with it, so nothing but the hosts references the adapter. Point 10: nothing references `Migration`, and only `Migration` references `Migration.Extract`.
- **2026-12-30, point 9, the check** ([MG4](../features/mg4-the-extract.md) R3; [CH9](../features/ch9-the-fineract-adapter-reading.md) R6). Fineract's name may stand in two projects, `Backends.Fineract` and `Migration.Extract`. The architecture test looks into every other project above the hosts, and into `Migration`. It looks into `Migration.Extract` for a read of the operating system's clock, as into the projects above the hosts, and not into `Migration`, as not into a host (SK4 R5).
- **2026-12-31, point 20, what the core took on** ([MG3](../features/mg3-the-load-path-in-the-new-core.md) R3, R19 and R24). The take-on records of a customer and of an account are tables of `Core.Accounts`, and the opening accrued interest is a table of `Core.Interest`. An account is taken on in one module transaction that both write in: `Core.Interest` has the use case, and asks `Core.Accounts` for the account, its balance row, its holds, its account freeze and its opening posting, by one operation that works in the transaction of its caller and that nothing else calls. Neither maps a table of the other.
- **2026-12-31, point 36, the public interface that a load calls** ([MG3](../features/mg3-the-load-path-in-the-new-core.md) R9, R13, R24 and R30). It is three use cases, in three core projects: taking on customers, of `Core.Accounts`; taking on accounts, of `Core.Interest`; and the opening posting of a GL account, of `Core.Ledger`. Tax data is set by the use case that an operator's request reaches (PE4 R13). No operator route reaches the three, and no host calls them.
- **2027-01-01, points 5 and 27, what `Migration` references and is** ([MG5](../features/mg5-load-and-the-migration-reconciliation.md) R1). Of the projects that the table allows it, `Migration` references `Primitives`, `Platform`, `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Interest`, `SchemaApplicator` and `Migration.Extract`. It composes the core as a host does, by the compositions of the core projects, and is still no host: it runs one verb and exits, serves nothing, and has no health check, no telemetry and no scheduled work.
- **2027-01-01, point 36, the public interface that a load and a reconciliation call** ([MG5](../features/mg5-load-and-the-migration-reconciliation.md) R10 to R12 and R22 to R26). Beside the use cases that MG3 named: beginning and ending a batch, and the read of its record, of `Core.Ledger`; the reads of the customers and of the accounts that a batch took on, of `Core.Accounts`; and the read of the opening accrued interest of many accounts, of `Core.Interest`. The rest are reads that an operator route gives too. No operator route reaches the use cases or the reads that are named here, and no host calls them.
- **2027-01-01, points 47 and 48, a script over both solutions** ([MG7](../features/mg7-the-mock-run-by-one-command.md) R1). `mock-run.sh`, at the root of the repository, runs a migration from the control report to the migration reconciliation. It calls one verb of the legacy tooling, `report`, and the verbs of the migration tool, each as a command. It is a project of neither solution, holds no code of either, and is referenced by none, so the two still share nothing: what passes from the one to the other is a file, the control report. It is the one place outside `legacy/` that calls a verb of the legacy tooling. After cutover it is deleted with `legacy/`, and nothing under `src/` changes for that.
- **2027-01-01, points 47 and 48, a second script over both solutions** ([MG8](../features/mg8-the-parallel-run.md) R1 and R13). `parallel-run.sh`, beside `mock-run.sh`, gives both cores the same business and has them compared. It calls two verbs of the legacy tooling, `plan` and `extend`, and four of the migration tool, each as a command. What passes from the one to the other is files, the text of each plan, and the migration tool reads them by a reader of its own: the two still share no code. It is deleted after cutover with `legacy/` and with `mock-run.sh`.
- **2027-01-01, points 27 and 36, what a parallel run calls of the core** ([MG8](../features/mg8-the-parallel-run.md) R16 to R21). `Migration` references no project more, and still closes no date: it asks `Core.Ledger` for a close, as the operator route does, and `bank-worker` carries it out. It books through the use cases of `Core.Accounts` and `Core.Interest` that operator routes reach, and reads through their reads.
- **2027-01-03, points 9, 47 and 48, what the two scripts know of Fineract** ([MG7](../features/mg7-the-mock-run-by-one-command.md) R9; [MG8](../features/mg8-the-parallel-run.md) R13). `mock-run.sh` and `parallel-run.sh` name the address of the local Fineract, its tenant and its user, and read the password from the store of the legacy tooling. They hand these to the verb `extract` as its settings, and look at nothing that Fineract answers. That is no exception that reaches the bank: the scripts are in no solution, nothing under `src/` or `tests/` but the tests of the scripts names them, and they are deleted after cutover with `legacy/`.
- **2027-01-03, point 28, a backend that is changed over a kept store** ([CO2](../features/co2-the-change-of-backend.md) R17, R18 and R22). A bank whose channel store has feeds in one backend may be given another by configuration. Its hosts start, and the setting alone carries nothing over: the feeds are passed over by intake, and nothing is booked, until an operator has asked for the carry-over. So the two modules still never use different backends for the same account. `Payments` learns it by an interface of its own, the booking gate, which asks whether the bank may ask its backend for a booking now. `Channels` implements it, as it may by the table of point 5, and a host that has a backend composes the two. `Payments` knows nothing of feeds.
- **2027-01-03, point 36, the two stores are not loaded** ([CO2](../features/co2-the-change-of-backend.md) R24). What the migration tool loads through public interfaces is the core. The channel store and the payments module's store reach another database as a backup of the whole, by the owner login. Neither module has a use case that takes on a record that it did not make.
