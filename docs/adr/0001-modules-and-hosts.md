---
title: Modules and hosts
status: review
language: en
created: 2026-12-16
updated: 2026-12-16
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
---

# Modules and hosts

## Context

The bank is made of parts with different lifetimes:

- The channel layer and the payments module are long-lived. They stay when the core behind them is replaced.
- The Fineract adapter and the legacy tooling are temporary. They are deleted after cutover.
- The new core is built here. Until the Migration roadmap it is not behind the channel layer at all.

Three facts shape the decision:

- **The first backend is someone else's system, reached over HTTP.** Whatever stands between the channel layer and a core cannot assume a shared process, a shared database or a shared transaction. If it is designed for Fineract first, the new core fits behind it; the other way round it would not.
- **Memory on the VPS is short.** A process costs memory; a project does not. The parts therefore run in two hosts, and their boundaries have to be kept by something other than a process boundary.
- **A boundary inside one process wears away unless something checks it.** The check has to exist before the first line of business code.

This ADR settles which projects exist and what each may reference, where the backend port lives and who uses it, how the modules share one database, how they talk to each other inside a process, and three smaller choices: the root namespace, the test framework and the language of the legacy tooling.

It does not settle the database engine, the schema applicator or how tests get a database (ADR 0002), the shape of the clock (ADR 0003), the money type (ADR 0004), or the split of data between the channel layer and the payments module (ADR 0005).

## Decision

### Platform and names

1. The system is written in C# on .NET. Every project targets the same long-term support release (.NET 10 at the time of writing), set once in a shared build file. Moving to a later release is one change for all projects.
2. The root namespace is `MyBank`. A project under `src/` lives in `src/<short name>/`, and its project file and assembly are named `MyBank.<short name>`. Documents use the short name. `Core.*` means every project whose short name starts with `Core.`.
3. The two hosts are named `bank-api` and `bank-worker`. That name is used wherever the process is named outside code: the AppHost resource, the container, the telemetry service name. Their projects are `BankApi` and `BankWorker`.

### Projects and references

4. The projects under `src/`, and what each may reference:

   | Project | Holds | May reference | Created |
   |---|---|---|---|
   | `Primitives` | The small value types and abstractions every module needs: money and currency (ADR 0004), the business date and the clock (ADR 0003). No business rules and no I/O. | Nothing | Skeleton |
   | `Platform` | Technical building blocks with no business meaning, shared by modules: database connection plumbing, the mechanics of the outbox. | `Primitives` | With its first content |
   | `Core.Domain` | The new core's domain model: customers, accounts, the ledger, products. | `Primitives` | Skeleton |
   | `Core.Application` | The new core's use cases, including EOD. The new core's public interface. The interfaces for the persistence it needs. | `Core.Domain`, `Primitives` | Skeleton |
   | `Core.Infrastructure` | The new core's persistence, over the `core` module schema. | `Core.Application`, `Core.Domain`, `Primitives`, `Platform` | Skeleton |
   | `Backends.Port` | The backend port: interfaces, and the types they carry. | `Primitives` | Skeleton |
   | `Backends.Fineract` | The Fineract adapter. | `Backends.Port`, `Primitives` | Skeleton |
   | `Backends.NewCore` | The new-core adapter: the backend port, implemented by calls to the new core. | `Backends.Port`, `Core.Application`, `Core.Domain`, `Primitives` | MG1 |
   | `Payments` | The payments module: payment instructions, idempotency records, simulated clearing, returns, and its store over the `payments` module schema. | `Backends.Port`, `Primitives`, `Platform` | Skeleton |
   | `Channels` | The channel layer: the routes of the outward contract, the channel store over the `channels` module schema, intake, the backend balance check. | `Payments`, `Backends.Port`, `Primitives`, `Platform` | Skeleton |
   | `BankApi` | The host `bank-api`. | Any project above the hosts, and `ServiceDefaults` | Skeleton |
   | `BankWorker` | The host `bank-worker`. | Any project above the hosts, and `ServiceDefaults` | Skeleton |
   | `Migration` | The migration tool. | Any project above the hosts, and `ServiceDefaults` | MG roadmap |
   | `ServiceDefaults` | The defaults every host starts with: telemetry, health checks. | Nothing | Skeleton |
   | `AppHost` | The Aspire AppHost for local runs. | `BankApi`, `BankWorker` | Skeleton |

5. The table is an allow-list. A reference that is not in it is forbidden. A new project, or a new allowed reference, is added by an amendment to this ADR in the same change as the architecture test (point 33).
6. `Core.*` references none of `Channels`, `Payments`, `Backends.Port`, `Backends.Fineract`, `Backends.NewCore`, `Migration`. The new core does not know that a channel layer, a payments module or a backend port exists.
7. `Channels` and `Payments` reference no `Core.*` project and no adapter. They see a core only as the backend port.
8. Only `Backends.Fineract`, the extract part of `Migration`, and `legacy/` know anything about Fineract: its names, its ids, its wire shapes, its tables. No project references `Backends.Fineract` except the hosts, which only compose it, and `Migration`, for its extract part.
9. Nothing references a host or `Migration`. They are the places where modules are composed, and nothing else.
10. `Primitives` and `Core.Domain` use no package at run time, only the base class library.
11. The test of these boundaries: after cutover, deleting `Backends.Fineract` and `legacy/` needs no change in `Core.*`, `Channels` or `Payments`. What changes is host composition and configuration.

### Hosts

12. There are two hosts. Both compose the same modules; they differ in what they run.
    - `bank-api` serves HTTP: the routes of the outward contract, and any internal operator route a spec adds. An operator route is not part of the outward contract. `bank-api` starts no scheduled or background work.
    - `bank-worker` runs all scheduled and background work: EOD, intake, the sending of payments, simulated clearing, delivery from the outbox. It serves no route except its health checks.
13. A host holds no business logic. It reads configuration, composes the modules, chooses the backend behind the backend port, and starts what the modules provide. The routes of the outward contract are implemented in `Channels`, not in `BankApi`.
14. The hosts do not call each other. They share the database. Work passes from one to the other as rows: a module writes them in `bank-api` and the same module picks them up in `bank-worker`.
15. Each host runs as one instance. Work that must not run twice at once (EOD for a business date, intake for an account) is made safe in the database by its own spec. It does not rely on there being one instance.
16. The migration tool is a command that runs and exits. It is not a host.
17. Which backend is behind the backend port is configuration, read when a host composes its modules. A backend is switched as a whole: the channel layer and the payments module never use different backends for the same account.

### The backend port

18. The backend port lives in its own project, `Backends.Port`. It does not live in `Channels`, in `Payments` or in `Core.*`.
19. The payments module reaches a core through the same backend port as the channel layer. The port is a small set of interfaces grouped by need: reading activity and balances, for intake and the backend balance check; booking, for the payments module. Every backend implements all of them. The interfaces themselves are fixed by the specs that first need them.
20. The backend port carries the bank's own types, named with the glossary's terms. No Fineract name, id format or wire shape appears on it. It is the anti-corruption layer.
21. Nothing spans the backend port: no database transaction, no shared table, no object with behaviour. Code written against the port must be correct when the backend is another system that can be slow or unreachable, because the first backend is one. The new-core adapter runs in the same process, and its callers get no shortcut for that.

### The database

22. The bank has one database. Each module that keeps data has its own module schema in it: `core`, `channels`, `payments`. The engine, the database name and the schema scripts are ADR 0002's.
23. A module reads and writes only its own module schema. No query, join, view or foreign key crosses from one module schema to another. One module refers to another's record by an id, held as a plain value.
24. A database transaction belongs to one module. It never spans two module schemas.
25. What a module needs from another it asks for in code, through a public interface or the backend port, never from the other's tables. In particular, intake and the backend balance check reach the new core through the backend port and do not read the `core` module schema; and the migration tool loads data through each module's public interface.

### How modules talk inside a process

26. A module's public interface is its public types. Everything else in the module is internal. The new core's public interface is in `Core.Application`.
27. A module that needs an answer now makes a direct call, in process, through a public interface or the backend port. Calls follow the references of point 4: `Channels` calls `Payments`; `Channels` and `Payments` call the backend port; an adapter calls its core. There is no HTTP and no messaging between modules.
28. Against the direction of the references a module does not call; it publishes an internal event. The event types are part of the publisher's public interface. The publisher does not know who listens. A listener is always a module that may reference the publisher.
29. Internal events go through an outbox. The event is written to the publisher's own module schema in the same transaction as the change it reports, and is delivered afterwards, in `bank-worker`, to handlers in the process. Delivery is at least once, so a handler is idempotent. There is no message broker.
30. The outbox is built by the first item that needs an internal event, not by the skeleton. Internal events never leave the system and are not part of the outward contract.

### Aspire

31. The AppHost is for local runs only. It starts the two hosts and the bank's database. It is not deployed: on the VPS the hosts run as containers. A host therefore starts from plain configuration, with no AppHost present.
32. Only `AppHost`, `ServiceDefaults` and the two host projects reference Aspire packages. Modules do not. No consumer is ever placed in the AppHost. The Fineract adapter reaches Fineract through a configured base URL and credential, like any connection to a system the bank does not own; what starts the Fineract container locally is decided in LG1.

### Tests

33. An architecture test exists from the solution skeleton on, in `Architecture.Tests`. It checks the project references declared under `src/` against the allow-list of point 4, the package rules of points 10 and 32, and that nothing under `src/` or `tests/` refers to `legacy/`. It fails on a project that is not in the table.
34. The test framework is NUnit, for every test project.
35. Test projects live in `tests/` and are named `<short name>.Tests`: one for each project under `src/` that has logic, created with its first test. Two belong to no single project: `Architecture.Tests`, and `Contract.Tests` for the contract tests of the outward contract. A test project may reference anything under `src/`; nothing under `src/` references a test project.

### Legacy tooling

36. The legacy tooling is written in .NET. It has its own solution under `legacy/`, its own tests under `legacy/`, and the root namespace `MyBank.Legacy`.
37. There is no reference between `legacy/` and `src/` or `tests/`, in either direction. That includes `Primitives`. The legacy tooling reaches Fineract only through Fineract's API or its database, and shares no code with the Fineract adapter or the migration tool.

## Consequences

What this gives:

- Cutover is a change of composition. The channel layer and the payments module are the same code before and after, and the Fineract adapter can be deleted without touching them or the new core.
- The new core is designed for its own domain. Nothing in it is shaped by the outward contract or by Fineract.
- The backend balance check compares two things that came by two paths: the statement balance from the `channels` module schema, and the backend's balance asked for through the backend port. With the new core as the backend this stays true, because the channel layer may not read the `core` module schema.
- A package for the migration, a backup and a rollback each cover a known set of module schemas.
- A module could later move to its own process or database, since nothing crosses a module schema. That is not planned.

What it costs:

- Twelve projects at the skeleton, several of them nearly empty at first.
- The new core is reached through an adapter and a mapping even though it is in the same process.
- No transaction covers two modules, or a module and a backend. Every flow that crosses one (accepting a payment instruction and booking it, for example) needs explicit states and steps that are safe to repeat. This would be needed for Fineract in any case.
- Anything that wants data from two module schemas gets it in code, not with a join.
- Code that talks to Fineract is written more than once: in the Fineract adapter, and again in the legacy tooling. That is the price of control totals that come from an independent path.

What is left open or is weaker than it looks:

- The backend port is first shaped by Fineract alone. MG1 may have to change it when the new-core adapter arrives.
- The architecture test checks references. It cannot check point 23 (no module reads another's tables); ADR 0002 says how that is checked. It cannot check that a project "knows nothing about Fineract" beyond its references and packages.
- "The extract part of `Migration`" is not yet a thing a test can see. The MG roadmap decides whether it is a project of its own or a namespace, and adds the check.
- A reference that is declared but unused does not appear in the compiled assembly. The architecture test therefore reads the project files, not only the assemblies.
- The schema applicator is not in the table of point 4. ADR 0002 decides whether it is a project or part of one, and adds it here by amendment.
- `Channels` and `Payments` are one project each. If one grows layers of its own, it is split by amendment.

## Alternatives considered

- **The backend port inside `Channels`.** This is what "the interface the channel layer defines" suggests. The payments module also needs a core, so it would have to reference `Channels` for the port, which turns the direction of point 27 round, or define a second port. Rejected.
- **A second port for the payments module.** Each consumer of a core would own exactly what it needs. But there would be two anti-corruption layers to switch at cutover, and a moment at which statements come from one core and payments are booked in the other. Rejected: a backend is switched as a whole.
- **The port in `Core.Application`, or the channel layer calling the new core directly.** Fewer projects and no mapping. The new core would then be shaped by the channel layer, and the Fineract adapter would implement an interface of the new core. Rejected: it breaks point 6 and the test of point 11.
- **One `Infrastructure` project for all persistence.** One project would see every table, and nothing would stand behind point 23. Rejected in favour of persistence inside each module.
- **One schema for all tables, with reads across modules allowed.** A statement feed could be a query over postings. That makes the channel store a view of the core: it cannot work for Fineract, served entries would change when the core changes, and the backend balance check would compare a thing with itself. Rejected.
- **One database for each module.** The strongest boundary. It costs memory and operations on a small VPS, and a backup or a rollback of several databases has to be made consistent. A module schema gives most of the benefit. Rejected for now.
- **One process for each module.** The boundary would be kept by the network. It costs memory that the VPS does not have and adds failure modes between parts that gain nothing from it in a demo. Rejected.
- **Events in memory with no outbox, or a message broker.** In memory, an event is lost when the process stops between the change and the delivery. A broker is one more process to run. Rejected.
- **xUnit.** Either framework would do. NUnit is the one already known, so there is one thing fewer to learn.
- **Legacy tooling as scripts, or in Java.** The generator needs a seed, date arithmetic and tests of its own, which scripts handle badly. Java would match Fineract, but the tooling reaches Fineract only from outside, so it gains nothing and adds a second toolchain. Rejected.
- **Legacy tooling inside the bank's solution, sharing `Primitives`.** Convenient, but then the control totals and the migration would share code, and deleting `legacy/` would no longer be the removal of a folder. Rejected.

## Amendments

None.
