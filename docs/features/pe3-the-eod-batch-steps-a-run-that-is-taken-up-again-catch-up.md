---
title: "PE3: The EOD batch: steps, a run that is taken up again, catch-up"
status: accepted
language: en
created: 2026-12-25
updated: 2026-12-30
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/operator-routes.md
  - docs/guides/local-run.md
  - docs/guides/host-configuration.md
  - docs/guides/using-the-bank.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
---

# PE3: The EOD batch: steps, a run that is taken up again, catch-up

The second item of the [PE roadmap](../roadmaps/pe-products-and-eod.md). It relies on [ADR 0003](../adr/0003-clock-and-business-date.md) points 21 to 23, 26, 27 and 31 to 38 for the business date, its two states, the business date lock, and what EOD is on each calendar; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 16 to 26 for the core projects, their one direction, the owner of a table, and work that must not run twice at once; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 38 and 41 to 43 for tables that are written once, short transactions, the order of locks, and work in pages with a unique key; on [ADR 0007](../adr/0007-operator-routes.md) points 34 to 37 for a request that `bank-worker` carries out; on [CL1](cl1-business-date-and-clock.md) for the business date, the start and the finish of a close, close requests, and EOD as it is; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the posting engine; on [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) for the proof run; and on [CH5](ch5-simulated-clearing.md) R14 as the pattern of a lock that a tick holds.

This spec is `accepted` since 2026-12-25. It was written on the same day, when PE1 had landed.

## Summary

PE3 gives EOD a frame. After it a close of a business date is a run of named steps between its start and its finish. Each step is recorded when it began and when it ended. A run that stops anywhere goes on at the step where it stopped, and does nothing twice. One request closes many business dates in fast-forward, and after an outage on the real calendar each date that is due has a run of its own, in order. The frame has one step, which proves the books. No interest is computed: PE2 adds the first step that books.

It adds:

- the second core project of this roadmap, `Core.Eod`, at the top of the new core, with its test project, its row in the table of ADR 0001 point 5 and in the architecture test. EOD's tick and its worker move there from `Core.Ledger`;
- one schema script, the first of `Core.Eod`, with two tables that are written once: a step of a business date began, and it ended, with what it counted;
- in `Core.Ledger`: taking the closing date, which is how EOD and nobody else writes on a date that is closing; a posting for a close; a close request that names a later business date; and the three things that EOD asks of the close requests, as public operations. The ledger keeps the start and the finish of a close, and no longer has an operation that does both;
- in `Core.Eod`: a step and the step list; the run of EOD for a business date; the EOD lock, which keeps two runs from working at once; the tick, with the steps; the step that proves the books; the read of a run; and the health check `core:eod`;
- in `Core.Accounts`: the read of the proof runs, in pages, and a request id that the route of a proof run keeps for EOD;
- two operator routes under `/operator/core/`, and two that change;
- in both hosts: `Core.Eod` composed. `bank-worker` runs EOD from it. No setting is added;
- under `tests/`: the test project `Core.Eod.Tests`; and in `Testing` a business date that is moved on by a run of EOD, and the check of the runs.

When PE3 has landed, the repository has these new files and folders:

```
database/schema/
  0022_eod_steps.sql
src/Core.Eod/
tests/Core.Eod.Tests/
```

`Core.Eod` references `Core.Accounts`, `Core.Ledger`, `Primitives` and `Platform`, and uses the ASP.NET Core framework for its hosted work, its health check and its logging, as `Core.Ledger` does. It declares no package. `BankApi`, `BankWorker` and `Testing` reference `Core.Eod`. Nothing of `Primitives` changes. `Platform` gets nothing new: the lock that a session owns (CH2 R33) and how scheduled work stops with its host (CL1) are there.

It leaves these to later items:

- every step but the one that proves the books: accrual and interest payment (PE2), interest after a back-dated posting (PE6), tax (PE4, in the transaction of an interest payment), dormancy (PE5). Each item puts its step into the list, before the proof;
- a posting to an account for a close, through `Core.Accounts`, with the kinds of interest and of tax, and the form of EOD's posting references: PE2 and PE4 (PE roadmap, section 7, row 21). PE3 builds the ledger's side, and only its tests post by it;
- the tests that stop a step of `src/` at each of its pages: the item that adds the step (PE roadmap, principle 2). PE3 has them for the frame, with steps of the tests' own;
- the business date and its state on a read of the books: the first reader that cannot ask twice. The new-core adapter of [MG1](mg1-the-new-core-as-the-second-backend.md) is none (R23);
- a route that takes a close request back, or that lets a run pass over a step: not planned (R15; ADR 0007 point 37);
- the EOD start time on the VPS, and when a build that changes the step list is deployed there: CO1;
- a settlement window at a time of day: the first item that puts a backend on the real calendar behind the bank (CH5 R20).

### The choices the roadmap left

The PE roadmap left rows 12 to 17 of its section 7 to this spec, proposed row 2, and asks for a first measurement by row 31. ADR 0003 left it the steps, a run that is taken up again, the interval of the look and what a read may rely on; ADR 0001 point 26 what keeps two runs apart; and CL6 whether EOD proves the books.

| Choice | Decided | Rule |
|---|---|---|
| The project, and the direction of its references (row 2) | As the roadmap proposes: `Core.Eod`, at the top. It may reference every other core project, and nothing but the hosts references it. | R1 |
| Where the work of a step lives | In the project that owns the rule. A step is a small type of `Core.Eod` that calls a public operation of that project. No lower project knows that there are steps, so none references `Core.Eod`. | R10 |
| What a step is (row 12) | As suggested: a name, a place in a list that is code, and one operation that is given the business date. It can be run again for that date, and the books end the same. | R10, R11 |
| The record of a run (row 12) | Two tables that are written once: a step of a business date began, and it ended, with one count. The start and the finish of the run are the rows of the history that CL1 has. A failure is not a row: it is in the log. | R12 |
| What a step counts | One whole number, of the business date and not of the attempt: a step that is run again counts what the attempt before it did as well. What is counted is each step's own rule. | R10 |
| Where a run goes on (row 12) | As suggested: at the first step of the list that has not ended for the date. A step that has ended is not begun again, and one that began and did not end is run again from its start. | R13, R14 |
| A step that a later build adds (row 12) | It runs from the next business date that closes. No closed date gets it. A build that changes the list is deployed while no date is closing. A run stops when it finds that its list does not go with what began for the date. | R11 |
| How EOD books on a date that is closing (row 13) | As suggested: a second way of taking the business date, taking the closing date. It is given the date that the run is closing, and answers taken only while that date is the business date and is closing. The date that it is given is no booking date passed in: it is what the caller believes, and the ledger holds it against what is so. | R5, R6 |
| Who may take the closing date | `Core.Eod`, and the operations that a step calls for a close. Review keeps it, as it keeps ADR 0001 point 19. | R5 |
| Two runs at once (row 14) | One lock for the whole of a tick, and not for one page as suggested: the EOD lock, an application lock that a session owns, taken without waiting, as clearing has (CH5 R14). A step pages in the project that owns its rule, which knows no lock of EOD. A second `bank-worker` leaves and comes back at its next tick. | R16 |
| What keeps the books right when that lock is lost | Not the lock: the keys of what each page writes, the keys of the record, and taking the closing date, which refuses a page of a run that another has overtaken. | R5, R10, R16 |
| Proving the books as a step (row 15) | As suggested: the last step, so every business date that closes by a run has a proof run, made over the books as that date leaves them. | R19 |
| A close that finds a difference (row 15) | As suggested: the close goes on. A difference does what CL6 says: an entry of level `Error`, the counter, and `core:books` degraded. | R19 |
| Which request id EOD's proof run has | `EOD-PROOF-` and the business date. The operator route of a proof run refuses a request id that begins with `EOD-`, as an operator's posting references begin with `OP-`. | R19, R20 |
| How the proofs of a year are read | By a read of the proof runs, in pages, which CL6 left out. | R21 |
| Many business dates by one request (row 16) | As suggested: in fast-forward a close request may name a later business date, and EOD closes every date up to it, one run for each. It names a date at most 366 days after the business date, so that a year that was typed wrongly is not a request for a thousand years. On the real calendar it is answered with a no at once, as before. | R8, R17 |
| The interval of the look (row 16) | It stays `Core:Eod:Interval`, 10 seconds unless the configuration says otherwise. | R17, R28 |
| A step that fails | It is logged at level `Error`, counted, and tried again at the next tick. Nothing passes over a step: no route, no setting and no number of failures. The date stays closing, and the core takes no business. | R15 |
| What the hosts report of a run | A health check of `Core.Eod`'s own, `core:eod`, in both hosts, which reads the store: while a date is closing, at which step the run stands and since when the date has been closing. | R25 |
| What a read may rely on (row 17) | Three things, of which two are as suggested. A read as at the close of an earlier business date is not touched by a run. What one transaction of a step wrote is seen whole or not at all. The third differs: no read of the books says under which business date and state it was made. A reader asks for the business date, or for the run. | R23 |
| What `Testing` gives a test that closes a date | The business date is moved on by a run of EOD with the steps that the hosts compose, so a date that a fixture closed has everything that a date of a host has. | R29 |
| The cost of a close (row 31) | Measured when PE3 lands, for a close with no accounts and for a year of them by one request, and written into the roadmap. | R31 |

Two of these differ from what the roadmap suggests. Row 14 has a lock for the length of one step's page, named by the business date: here it is one lock for the length of a tick. And row 17 has a read as the books stand say its business date and state: here none does yet.

### What was found while this spec was written

No code was changed for this spec. The script under "Tables" was run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-25, in a database made for the trial and dropped after it, beside the history table of CL1. The rest was read in the repository.

- **The script does what it is there for.** As a member of `core_module`: a step that began was inserted for a date that had a `closing` row, and a second step for the same date. A second row for one step and date was refused with error 2627. These were refused with error 547: a step for a date that had only an `open` row; a row whose `DateState` was `open`; a step with an empty name; an end for a step id that never began; and an end with a count below zero. A second end for one step was refused with error 2627. An `UPDATE` and a `DELETE` of either table were refused with error 229.
- **A step id may have gaps.** After five refused inserts the next step got the id 6. The ids say the order in which steps began, and nothing else.
- **A session's lock and a transaction's lock do not meet.** A member of `core_module` was granted the lock `MyBank.Core.Eod`, owned by its session, without waiting. With it held, a transaction on the same session was granted the business date lock in shared mode.
- **EOD is three types of `Core.Ledger`**: the tick, the worker and the setting of the interval. The meter's name, `MyBank.Core`, is a constant of the tick, and the use case that proves the books names it from `Core.Accounts`. So the name stays with the ledger when the tick moves.
- **The tick writes the outcome of a close request through the ledger's `DbContext`.** `Core.Eod` may not read or write a table of the ledger (ADR 0001 point 20). R9 makes the three things that the tick does with close requests public operations of the ledger.
- **The posting engine takes the business date itself**, by an operation that is given no date, and refuses when the date is closing. R6 gives it a second way in.
- **Proving the books goes on while a date is closing**, and writes that date on the proof run (CL6 R10). So the step that proves the books needs no new way in. `bank-worker` does not compose that use case today: only `bank-api` does.
- **The route of a proof run takes any request id.** Nothing keeps an operator from one that EOD will use. R20 does.
- **The fixture closes a date by the ledger's close**, which has nothing between its start and its finish. From PE2 on such a date would have no accrual, and a test of interest would have to know that. R29 moves the fixture to a run of EOD.
- **A close of the ledger that does both transactions** is called by the tick and by the fixture, and by nothing else in `src/`. With R7 the ledger has the two operations, and the run of `Core.Eod` is what joins them.

## Rules

The words of CL1, CL3 and CL6 hold here: the business date, the history, taking the business date, taking business, due, a module transaction, a picture, a use case, a tick, "try again later", a close request, who asks, a posting reference, a request id, a proof run. Words added below.

- **The start** and **the finish** of a close are the ledger's two operations (CL1 R15, R16).
- **A step** is a named piece of the work of one close (R10). **The step list** is the steps in their order (R11).
- **A run of EOD** for a business date `D`, or **the run of `D`**, is the start of the close of `D`, each step of the list for `D`, and the finish (R13). **EOD** is the scheduled work of `bank-worker` that makes the runs (R17).
- **The record** is the two tables of R12: a step of a business date **began**, and it **ended**, with its **count**.
- **Taking the closing date** is the operation of R5. **A posting for a close** is R6's.
- **The EOD lock** is the lock of R16.
- **The proof step** is the step of R19.

### The project

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **`Core.Eod`.** A new project, `src/Core.Eod/MyBank.Core.Eod.csproj`, in the solution, with the test project `tests/Core.Eod.Tests`. It holds the new core's EOD: the steps, their order, the record of a run, and what runs EOD in `bank-worker`. Its tables are in the `core` module schema. It may reference `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives` and `Platform`, and no other project; in PE3 it references the four that it uses, and not `Core.Products`. Since [PE2](pe2-accrual-and-interest-payment.md) (R1) it may reference `Core.Interest` too, and does, and `Core.Interest` stands between `Core.Accounts` and `Core.Eod`. No core project references it. So the core projects are, from the bottom: `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Eod`. "Any project above the hosts" means eleven rows, with `Core.Eod` among them, so both hosts and `Migration` may reference it. The row of `Backends.NewCore` does not change. `Core.*` now has four projects, and ADR 0001 point 7 holds for each. The table of ADR 0001 point 5 gets the row by an amendment, in the same change as the table that the architecture test holds. Every check of the architecture test that reads the projects above the hosts reads `Core.Eod` too (SK4 R3 to R8; CH2 R14 and R15), and the model check of the script tests reads its `DbContext` (CH2 R13). | PE roadmap, section 7, row 2; ADR 0001 points 5, 6, 17, 22 and 44 to 46; SK1 R1, R2 and R7 | Architecture test |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **The script.** `database/schema/0022_eod_steps.sql`, owned by `Core.Eod`, creates two tables in the module schema `core`: `core.EodStepBegun` and `core.EodStepEnded`. It inserts no row. If another script has taken the number on `master` first, this one takes the next free number. The script tests learn the new project. `Core.Eod` is an owner that a script may name, and a script of it names objects in `core` only and grants and denies only to `core_module`. Inside `core` a foreign key may point from a table of `Core.Eod` to a table of `Core.Eod`, of `Core.Accounts`, of `Core.Products` or of `Core.Ledger`, and from no table of another project to a table of `Core.Eod`. This changes SK2 R32, R35 and R36. | ADR 0002 points 14 to 17; ADR 0001 point 17; SK2 R32, R35 and R36; PE1 R2 | Script tests (SK2 R31 to R39; CH2 R12) |
| R3 | **Written once, and what the database keeps.** The script denies `UPDATE` and `DELETE` on both tables to `core_module`. A key lets a step begin once for a business date, and end once. A foreign key lets a step begin only for a business date whose history has a `closing` row: the row of a step carries the word `closing` in a column of its own, which a check keeps, and that column with the date points to the row of the history. A foreign key lets a step end only when it began. A check keeps a count at zero or above, and a step name from being empty. | ADR 0002 points 13 and 17; ADR 0003 point 37 | The database; tests |
| R4 | **The model.** The `DbContext` of `Core.Eod` is `EodDbContext`. It maps the two tables of R2 and no other. It is made through `Platform` from `ConnectionStrings:Core`: alone, for a read that needs no transaction, or in a module transaction (CL1 R3). A business date and an instant are mapped as CH2 R7 says. A step name is written as it is, matched exactly. | ADR 0002 points 22 and 24; ADR 0001 point 20; CH2 R6, R7 and R13 | Script tests (CH2 R13); tests |

### The ledger, for EOD

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **Taking the closing date.** The ledger's public interface has a second operation beside taking the business date (CL1 R13), for EOD alone. It is given the module transaction of its caller and a business date `D`: the date that the caller's run is closing. It takes the business date lock in shared mode, as the first lock of the transaction, and reads the first business date record and the rows of the business date in that transaction. It reads no system time: whether `D` was due was decided when its close started. It answers **taken**, with `D` and the first business date, when `D` is the business date and is closing. Otherwise it answers **not closing**, with one of four reasons: `noBusinessDate`; `open`, when `D` is the business date and is open; `closed`, when `D` is before the business date; and `notReached`, when `D` is after it. A caller that is told not closing writes nothing. The date that is given with taken is the only date that the caller books on or writes under. `D` is no booking date that a caller passes in (ADR 0003 point 22): it is what the caller believes that it is closing, and the ledger holds it against the business date. Without it a page of a run that another run had overtaken would book the work of `D` on the day after. Because the lock is taken in shared mode, the finish of a close waits for every transaction of a step that is in flight. Two kinds of code may call the operation: `Core.Eod`, for its own writes (R12), and an operation of a core project that a step calls for the close of `D` (R10). No operator route and no use case of a request calls it. The architecture test cannot see that, so review keeps it. Taking the business date (CL1 R13) answers "not taking business" while a date is closing, as before, for every caller. This adds to CL1 R9 and R13. | PE roadmap, section 7, row 13, and principle 1; ADR 0003 points 22, 23 and 34; ADR 0001 points 18 to 21 | Tests; review, for who calls it |
| R6 | **A posting for a close.** The posting engine records a posting **for the close of `D`**: its operation that posts (CL3 R13) is given, beside what a caller gives of a posting (CL3 R11), the business date `D` that the caller's run is closing, or none. With none it does what CL3 R13 says. With `D` it takes the closing date (R5) in place of the business date, and everything else is as CL3 R13 and CL4 R2 say: the booking date is `D`, a value date is never after `D`, and the posting is recorded whole or not at all. A posting that is asked for again under its reference, with the same content, is answered from the posting that exists, whatever the state of the business date (CL3 R15), so a page that is run again finds its posting made. When `D` is not closing, the engine answers **not closing**, with the reason of R5, and writes nothing: this is a new answer of the engine, beside "not taking business". The name of who asks is `eod` for every posting that a step of `src/` makes. The engine's reversal is not given a date: nothing of EOD reverses a posting. In PE3 no step of `src/` posts, and only the tests post for a close. A posting to an account for a close goes through `Core.Accounts`, by a way in that PE2 builds. This adds to CL3 R13. | PE roadmap, section 7, rows 13 and 21, and principle 1; ADR 0003 point 34; ADR 0008 points 11 and 16; CL3 R13 and R15 | Tests |
| R7 | **The ledger keeps the start and the finish.** The start of a close (CL1 R15) and its finish (CL1 R16) stay public operations of the ledger, unchanged. The ledger has no operation that does both: a close of a business date is a run of EOD (R13), which is `Core.Eod`'s. The finish does not know whether the steps have ended, and cannot: the ledger references nothing above it. Only the run asks for a start or a finish in `src/`, and it asks for the finish only when every step of the list has ended for the date. Review keeps that, and the tests of R13. This changes CL1 R17. | PE roadmap, "What CL taught", row 1; ADR 0001 points 17 and 18; CL1 R15 to R17 | Tests; review |
| R8 | **A close request for many business dates.** The use case that asks for a close (CL1 R19) is given a business date `D` and the operator's name, as before, and answers the first of these that holds. **No business date.** **Already closed**: `D` is before the business date. **Not the business date**, with the business date: `D` is after the business date, and the core is on the real calendar. **Too far ahead**, with the latest date that a request may name: the core is in fast-forward, and `D` is more than 366 days after the business date. **Already requested**: there is a close request for `D`, in any state. Otherwise it writes the request, as `requested`: **recorded**. So in fast-forward a request may name the business date or a later one, and it asks for the close of every business date up to `D`, `D` included. A year is one request. A close request is still one row for the date that it names, there is one for a date at most, and nothing of the table changes. A request is `done` once the date that it names has closed (CL1 R21). The read of a business date (CL1 R22) gives the request that names that date, and none for a date that closed on the way to a later one. On the real calendar nothing changes: a request for a later date writes nothing, and one for the business date is refused with `notDue` unless the date is due. This changes CL1 R18, R19 and R21. | PE roadmap, section 7, row 16; ADR 0003 points 27 and 29; ADR 0007 points 34 to 37; CL1 R18 to R21 | The database; tests |
| R9 | **What the ledger gives EOD of the close requests.** The close requests are the ledger's table, and EOD asks through three public operations of the ledger, which do what the tick of CL1 R20 did itself. **The close that is asked for**: a read, in one statement and with no lock, which is given a business date and gives the latest date that a request in the state `requested` names, among the requests that name that date or a later one, or none. **Ending the requests of closed dates**: it moves every request that is `requested` and names a date before the business date that it is given to `done`. **Refusing a request**: it moves the request that is `requested` and names the business date that it is given to `refused`, with the reason `notDue`. Each of the two writes is one statement that names the state `requested` which it changes from, with the system time, and takes no lock, as CL1 R9 says of them. Nothing but EOD calls the three. This changes CL1 R9 and R20. | ADR 0001 point 20; ADR 0007 points 35 and 37; CL1 R9, R18, R20 and R21 | Tests |

### Steps and the run

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **A step** is a type of `Core.Eod` with a **step name** and one operation. The name is 1 to 35 letters `a` to `z` and `A` to `Z`, the first of them small, such as `proveBooks`. It never changes once a run has recorded it, and is never given to other work. The operation is given a business date `D` and the signal of a stop (R18), and does the part of the close of `D` that the step is there for. It answers **ended**, with its count; or **not ended**, because it was asked to stop or was told "try again later"; or, since 2026-12-29, **date closed**, because it found that `D` is not closing any more but closed; or it throws. The work of a step is a call of the public interface of the core project that owns the rule: `Core.Eod` holds the list and the order, and no rule of interest, tax or dormancy. That project does not know that there are steps, and references nothing of `Core.Eod`. A step keeps four things. (1) **It can be run again.** Run for `D` any number of times while `D` is closing, from its start each time, it leaves the books as one run that was not stopped leaves them. (2) **It pages.** Work over many accounts is done in pages, each in a module transaction of its own, which takes the closing date `D` first (R5), and what a page writes has a unique key that names `D`, so that a page that is run again finds its work done (ADR 0002 point 43). (3) **Each transaction leaves the books whole.** What belongs together is written in one transaction, so that the checks of the books hold between any two transactions of a step: each posting balances, and the subledger agrees with the GL. (4) **It decides by the books and by `D`.** It reads no system time to decide anything, does not know whether it is late, and works on no other business date than `D`. The **count** is a whole number, zero or above. It is of the business date and not of the attempt: a step that is run again counts what the attempt before it did too. What a step counts is its own rule, and its spec says so. A step never starts or finishes a close, and never writes the record. | PE roadmap, principles 1 to 4 and 10, and section 7, row 12; ADR 0002 points 23, 38 and 43; ADR 0003 points 32 and 34; ADR 0001 point 20 | Tests; review, for a step of a later item |
| R11 | **The step list** is code of `Core.Eod`: the steps of the new core, in the one order in which every run takes them. No setting, no table and no request changes it. In PE3 it held one step, the proof step (R19), which is the last for good: a later item puts its step before it. With [PE2](pe2-accrual-and-interest-payment.md) (R21, R24) the list was `payInterest`, `accrueInterest`, `proveBooks`, and with [PE6](pe6-interest-after-a-back-dated-posting.md) (R15) it was `payInterest`, `accrueInterest`, `adjustInterest`, `proveBooks`. With [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R11) it is `payInterest`, `accrueInterest`, `adjustInterest`, `makeDormant`, `proveBooks`. The accrual step reads what each account holds at the close of the date, so a step that books to an account is put before it. No two steps have one name. Both hosts compose the same list, and `bank-api` runs none of it: it needs the names for the read of a run (R22). A step that a later build adds runs for every business date whose run comes to its place after that build has started, so from the next business date that closes. No closed date gets it, and no route runs a step for one. A step that a later build takes out leaves its rows in the record, and is run no more. A build that changes the list is deployed while no date is closing. When it is not, because a step that fails is put right by a build while its date is closing (R15), the run holds the list against the record (R13). Since 2026-12-29 a list **goes with the record** of a business date when two things hold. (1) Every step that began for the date and has not ended is in the list. (2) The steps that began for the date and are in the list are the first ones of the list, in its order. A step that ended and is not in the list does no harm: all of its work is done. | PE roadmap, items, PE3, and section 7, rows 5 and 12 | Tests |
| R12 | **The record.** For each business date and each step, `Core.Eod` writes at most two rows, each once: that the step **began**, with the system time, and that it **ended**, with the system time and its count. A row says what is true for good: the step began when it first began, whatever stopped it afterwards, and no row says that a step failed or was taken up again. Each row is written in a module transaction of its own, which takes the closing date `D` (R5) and writes nothing else, run in the way of CL3 R1. So no row is written for a date that is not closing, and a finish waits for the write. The row that says that a step began is written before the step is run, unless there is one. The row that says that it ended is written after the step has answered ended. A step that began has a **step id**, a whole number that the database gives, and the steps of a business date are in the order of their step ids: no system time decides an order (ADR 0003 point 4). The start and the finish of a run are not in the record: they are the `closing` row and the `closed` row of the history (CL1 R8). Only `Core.Eod` reads and writes the two tables. | PE roadmap, items, PE3, and section 7, row 12; ADR 0002 point 13; ADR 0003 points 4 and 37; ADR 0001 point 20 | The database; tests |
| R13 | **A run of EOD** for a business date `D` goes through these steps, and answers at the first that gives an answer. (1) It starts the close of `D` (CL1 R15). **Started** and **already closing** go on. **No business date**, **already closed**, **not the business date**, **not due** and "try again later" are the answers of the run. (2) It reads the record of `D`, in one statement: which steps began, in the order of their step ids, and which of them have ended. When the list does not go with it (R11), the run answers **stopped**, with `recordDiffers`, and runs no step. (3) For each step of the list, in order, that has not ended for `D`: it writes that the step began, unless the record says so already (R12); it runs the step for `D` (R10); and it writes that the step ended, with the count. When the step answers not ended, or throws, the run answers **stopped**, with the step and one of the words `stopAsked`, `tryAgainLater` and `failed` (R15, R18). When a write of the record is told that `D` is not closing because it is closed, another run has finished `D`, and the run answers already closed. It does the same when the step answers date closed. (4) It reads the record once more, and stops as at step 2 when the list does not go with it: another build may have been at work meanwhile. Then it finishes the close of `D` (CL1 R16), and answers **closed**, with the new business date, or what the finish answered otherwise. The run asks for the finish only when it has seen, for every step of the list, a row that says that the step ended for `D`, read at step 2 or written by itself. So a business date that closed by a run has the work of every step of the list, once, and no step that was left halfway by another build. A run that answers `recordDiffers` names the step that is in the way: the one that began, has not ended and is not in the list, or the first of the list that the record passed over. It logs one entry of level `Error` (R24), the date stays closing, and every tick after it finds the same until a `bank-worker` runs whose list goes with the record. On the real calendar the start refuses a date that is not due, whoever asks (CL1 R15), and in fast-forward a date closes when a run is made for it: the run looks at no calendar itself. | PE roadmap, items, PE3, and section 7, row 12; ADR 0003 points 21, 26, 27, 32 and 36; CL1 R15 to R17 | Tests |
| R14 | **A run that is taken up again.** A run that stops, at any place and for any reason, leaves the business date as the table "A run that stops" says. While the date is closing the core takes no business (CL1 R12). The next run of the same date goes on at the first step of the list that has not ended. A step that has ended is not begun again. A step that began and did not end is run again from its start, and finds by its keys what the earlier attempt wrote (R10). Nothing of a run is kept in memory from one tick to the next: a run reads where it stands from the history and the record. It makes no difference whether the next run is made by the same `bank-worker`, by one that started after a crash, or by another build, as long as the list of that build goes with the record (R11). A build that does not have a step that began cannot close the date: going back to the build before is no way past a step that fails. | ADR 0003 point 36; ADR 0002 point 43; PE roadmap, principle 2 | Tests |
| R15 | **A step that fails.** When a step throws, the run logs one entry of level `Error` with the business date, the step name and the exception, adds 1 to the counter of R24, answers stopped with `failed`, and the tick ends. The entry is the alert (CH2 R46 and CL6 R13, as the pattern). The next tick takes the run up at that step, and so does every tick after it, for as long as the step fails. Nothing passes over a step: no route, no setting, and no number of failures after which EOD goes on without it. The business date stays closing, the core takes no business, and `core:business-date` and `core:eod` stay `degraded` (R25). What ends it is that the step ends: the cause is put right, by a build or in the data, and the next tick goes on. A step that answers not ended because it was told "try again later" is no failure: one entry of level `Warning`, no count, and the next tick tries again. Neither is one that answers date closed: the run lost the EOD lock with its connection (R16), and another run did the rest of the work. A date that is open, or that the core has not reached, is a fault, and a step that is run for one throws. A failure of the start, of the finish or of a write of the record is a failure of the tick, as CL1 R20 says of one. | PE roadmap, items, PE3, and section 7, rows 12 and 15; ADR 0003 points 33 and 36, and Consequences | Tests |
| R16 | **The EOD lock.** EOD for one core never runs twice at once (ADR 0003 point 36). Before a tick changes anything it takes the EOD lock: one exclusive application lock (`sp_getapplock`) with the fixed name `MyBank.Core.Eod`, owned by a session, without waiting, on a connection of its own that it opens as the module login and holds until the tick ends. When the lock is not free, the tick ends and has changed nothing. The lock is let go when the tick ends, and SQL Server lets it go when the connection ends, however that happens. So of two `bank-worker`s one works and the other leaves, and comes back at its next tick. The transactions of the tick are made on other connections, by the runner of module transactions. The EOD lock is not the business date lock, which is never held for the length of EOD (ADR 0003 point 22), and it holds up nothing but another tick of EOD. It is owned by a session and asked for without waiting, so it is in no order of locks and in no deadlock (ADR 0002 point 41). The lock keeps two runs from working through the same pages. It is not what keeps the books right: when the connection that holds it is lost in the middle of a tick, a second run may begin while the first is still at work, and then the keys of each page (R10), the keys of the record (R3) and taking the closing date (R5) see to it that nothing is written twice and nothing is booked on a date that has closed. The start and the finish were safe for two at once before (CL1 R17). | ADR 0001 point 26; ADR 0003 points 22 and 36; ADR 0002 points 23, 38 and 41; PE roadmap, section 7, row 14; CH5 R14, as the pattern | Tests |
| R17 | **EOD** runs in `bank-worker` and nowhere else, as code of `Core.Eod`. The first tick is when the host has started, and the next begins one interval after the one before it has ended. The interval is `Core:Eod:Interval`, and is 10 seconds when the configuration gives none. A tick first takes the EOD lock (R16). Under it, it goes through the steps below, and begins again at the first after each run that answered closed, until a step ends it. (1) It reads the picture of the business date (CL1 R14). With no business date the tick ends. (2) It has the ledger end the requests of closed dates (R9). (3) When the business date is closing, it makes the run of that date (R13), which goes on where the run before it stopped. (4) On the real calendar: when the business date is due, it makes the run of that date; when it is not due, it has the ledger refuse a request for it (R9), and the tick ends. (5) In fast-forward: when the ledger gives a close that is asked for, for the business date or a later one (R9), it makes the run of the business date; with none, the tick ends. A run that answers anything but closed ends the tick. So one tick in fast-forward closes every business date up to the latest that a request names, one run for each, in order; and one tick after an outage on the real calendar closes each business date that is due, one run for each, in order, until a date is not due. Catch-up is this loop and has no code of its own. Each date has its own start, its own rows of the record and its own finish, and no step is given two dates. On the real calendar EOD asks nobody, and in fast-forward it closes a date only for a request. A failure in a tick is logged at level `Error`, and ends neither EOD nor the host: the next tick goes on from what the store holds. Every wait goes through the `TimeProvider`. EOD needs no backend. This replaces CL1 R20, whose tick it is with the lock, the steps and the requests for many dates. | ADR 0003 points 26, 27, 31, 32, 36 and 38; ADR 0001 points 23, 25 and 26; ADR 0007 point 35; PE roadmap, items, PE3, section 7, row 16, and principle 3; CL1 R20 | Tests |
| R18 | **A stop of the host.** When the host is asked to stop, EOD begins no further run and no further step. A step that is under way is given the signal: it begins no further page, brings the page that it is in to its end, and answers not ended. The run then answers stopped, with `stopAsked`, writes no row that says that the step ended, and logs no failure. A page that has not ended 20 seconds after the stop was asked for is cut off, as completion's work is (CH4 R24), and its transaction is rolled back. A failure that is not the stop itself is logged at level `Error` also once the host was asked to stop, and EOD ends as a stop ends it, with no fault of its own (CL1 R20). A statement that is at work in SQL Server when its page is cut off is such a failure, as it is for completion (CH4 R24): the driver ends it with an error of its own and not with a cancellation. In a step it is a failure of the step (R15), which is logged and counted, and the run answers `failed`. The date stays closing, and the next `bank-worker` goes on (R14). | ADR 0003 point 36; CH4 R24 and CH5 R14, as the pattern; CL1 R20 | Tests |

A run that stops (R14). `D` is the business date of the run.

| The work stops | The store then holds | What the next run of `D` does |
|---|---|---|
| Before the start has committed | `D`, open | Starts the close, on the real calendar because `D` is due and in fast-forward because a request still asks for it. |
| After the start, before a step began | `D`, closing, and no row of the record | Begins the first step. |
| After a step began, before its first page has committed | The row that the step began | Runs the step from its start. |
| Between two pages of a step, or in the middle of a page | The row that the step began, and what the pages that committed wrote. The page in flight wrote nothing. | Runs the step from its start. Each page finds its work done by its keys, or does it. |
| After the last page of a step, before the row that it ended | The row that the step began, and all of its work | Runs the step from its start. It finds all of its work done, and the row is written. |
| After a step ended, before the next began | Both rows of the step | Begins the next step. |
| After the last step ended, before the finish has committed | Both rows of every step | Finishes the close. |
| At any of the places above, and the next run is made by a build whose list does not go with the record (R11) | What the row above says | Nothing. It answers stopped, with `recordDiffers`, and the date stays closing. A run by a build whose list goes with the record does what the row above says. |
| After the finish | `D`, closed, and the day after it, open | Nothing: there is no next run of `D`. |

### The proof step

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | **The proof step** has the name `proveBooks`, and is the last of the list. For a business date `D` it calls the use case that proves the books (CL6 R10), with the request id `EOD-PROOF-` followed by `D` as `yyyy-MM-dd`, and `eod` as who asks. That use case goes on while the date is closing, and writes the business date that it took on the proof run. When it answers **recorded** or **already recorded**, the step holds the proof run to two things, that it was made on `D` and that `eod` asked for it, and throws when either is not so. Its count is the sum of the three counts of the proof run: the number of things that differ, and zero when the books agree. When the use case answers "try again later", the step answers not ended. When it answers no business date, the step throws. So every business date that closes by a run has one proof run, made while the date was closing and after every other step, over the books as that date leaves them. No business comes between it and the finish, so what it found is what the trial balance of the closed date gives (CL6 R5). A step that is run again asks under the same request id, is told already recorded, and proves nothing twice. **A difference does not stop the close.** A proof run that says that the books differ does what CL6 R13 and R14 say and no more: one entry of level `Error`, the counter, and `core:books` degraded until a later proof run agrees. The step ends, with a count above zero, and the run goes on to the finish. A difference is a defect of the core, the bank has no route that mends one, and a close that stopped on it would leave the core taking no business until someone changed rows by hand. An operator still asks for a proof run at any time (CL6 R16). This changes CL6 R10, R15 and R17. | PE roadmap, section 7, row 15, and principle 7; CL roadmap, section 7, row 25; CL6 R5, R9, R10 and R13 to R15 | Tests |
| R20 | **EOD's request ids.** A request id that begins with `EOD-` is EOD's. The operator route of a proof run (CL6 R16) refuses one with `invalidRequest`, before anything is read, as the routes that post refuse a posting reference that does not begin with `OP-` (CL3 R25). So no operator's proof run stands under the request id that a run will use. The use case itself takes any request id, as before. This changes CL6 R16. | ADR 0007 points 31 and 32; ADR 0008 point 15, as the pattern; CL6 R16 | Tests |
| R21 | **The proof runs, in pages.** The public interface of `Core.Accounts` has one more read beside the last proof run (CL6 R12). It is given a proof run id, and gives the proof runs with a higher id, in the order of their ids, 100 at most, each as CL6 R9 has it and with its request id, and whether there are more. Given zero it reads from the first. It is one statement, takes no lock, and is answered whatever the state of the business date. It is how an operator reads the proofs that EOD made of a year: four pages. This adds to CL6 R12. | PE roadmap, closing demo, step 12; ADR 0007 point 30; ADR 0001 point 20; CL7 R19, as the pattern | Tests |

### Reads

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **The read of a run.** The public interface of `Core.Eod` has a read that is given a business date and changes nothing. It is made in one picture (CL7 R1): the state of the date and the system times of its rows from the ledger's read of a business date (CL1 R22), and the rows of the record for the date. For a date that the core has or has had, it gives: the date; where its run stands, `notBegun` when the date is open, `underWay` when it is closing and `ended` when it is closed; since when the date has been closing, and when it closed; and its steps. Each step is given with its name, its state, when it began, when it ended and its count. The steps that began come first, in the order of their step ids, each `begun` or `ended`. For a date that is closing they are followed by the steps of the list that have not begun, in the order of the list, each `notBegun`. A date that is open has no steps, and a date that closed before PE3 has none either. For any other date, and in a core with no business date, it answers **unknown business date**. The read takes no lock and waits for no run. **Where a run stands**, which the health check (R25) and the entry of R24 say, is the step that began, has not ended and is not in the list of the host, when there is one, and otherwise the first step of the list that has not ended. | PE roadmap, items, PE3, and closing demo, step 3; ADR 0007 point 30; ADR 0002 point 40; CL1 R22 | Tests |
| R23 | **What a read may rely on while a date is closing.** Every read of the new core is answered while a date is closing, as before (ADR 0003 point 34). No read waits for EOD, and nothing that EOD has committed is hidden from one. Three things hold. (1) **The past is not touched.** A read as the books stood at the close of a business date before the one that is closing gives what it gave before the run began, and gives it for good: a run books on the date that it is closing and on no other (R5, R6), and such a read is by booking date (CL3 R22; CL4 R7; CL6 R5). (2) **A transaction of a step is seen whole or not at all**, by a read that is one statement or one picture. Since a step writes what belongs together in one transaction (R10), such a read never finds a posting without the balance that it moved, and later never an interest payment without its tax. The books prove at every moment of a run. (3) **A read as the books stand is of its moment.** While a date is closing it may hold the work of some pages of a step and not of others: interest that is paid to one account and not yet to the next. That is not wrong. A reader who needs to know asks for the business date (CL1 R14), whose state is then `closing`, or for the run (R22), which says at which step it stands. When the date has closed, what is read as at its close is final. No read of the books carries the business date or its state in PE3, and none changes. PE3 expected that the new-core adapter would need both on its read of the lines, made in the same picture. It does not, and none is built: intake asks for the business date before it reads, and nothing is booked on a date before one that the core has given ([MG1](mg1-the-new-core-as-the-second-backend.md) R20). | PE roadmap, section 7, row 17; ADR 0003 point 34 and "What is left open"; ADR 0002 point 40; CL7 R1 | Tests, for (1) and (2); review |

### What is logged, counted and reported

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **What is logged and counted.** By `Core.Eod`, one entry of level `Information` each: when a step is begun for a business date, which says that it is taken up again when the record had its row already; and when a step has ended, with its count. One entry of level `Error` for a step that failed (R15), one of level `Error`, with the date and the step, for a run that stopped because the list does not go with the record (R13), which says whether the step is not in the list or was passed over; one of level `Warning` for a step that was told "try again later"; and one of level `Information`, with the date and the step, for a step that found the date closed by another run. A tick that did not get the EOD lock logs one entry of level `Debug`. The entries of CL1 R23 stay: those of a date that starts closing and of one that is closed are the ledger's, and those of a tick are now `Core.Eod`'s, with the same words. The entry that `bank-worker` logs at its start says, when the business date is closing, at which step its run stands. No entry holds an amount, an account or a customer, but for the entry of a step that failed: since 2026-12-29 its exception (R15) may name an account id, also as a part of a key that was refused, since a person who has to put right what holds up the close needs to know where it is. It never names an amount, an account number, a customer or a tax number: an account id means nothing outside the core's tables. The meter `MyBank.Core` gets two counters: `mybank.core.eod.steps`, which goes up by 1 with each step that ended, and `mybank.core.eod.step_failures`, which goes up by 1 with each failure of R15 and not for a list that does not go with the record, both with the step name as the attribute `step`. The counter `mybank.core.business_dates.closed` and the three gauges of CL1 R23 are recorded by the tick as before, under the same names. What a step cost is read from the record: the two system times of its rows. This changes CL1 R23. | CL1 R23; CH2 R46 and CL6 R13, as the pattern; PE roadmap, principle 11 | Tests |
| R25 | **The health check `core:eod`.** A host that composes `Core.Eod` has one more check in `/health`, after `core:books` and before `channels:feeds`. It reads the store each time it is asked: the picture of the business date (CL1 R14) and, when the date is closing, its run (R22). It is `healthy` when the core has no business date, and when the business date is open. It is `degraded` while the business date is closing. It is `unhealthy` when the store did not answer within 5 seconds. It carries fields of its own. `run` is `none`, `notUnderWay` or `underWay`. With `underWay` it also has `businessDate`, as `yyyy-MM-dd`; `closingSinceDateTime`, the system time of the date's `closing` row; `step`, the name of the step at which the run stands (R22), which is left out when only the finish is left; and `stepBegun`, `true` or `false`, which is left out with `step`. So a run that stands at one step for hours is seen in both hosts, whether the step fails or no `bank-worker` runs. The check says nothing of a date that is due and not yet closing: `core:business-date` does (CL1 R24). A check that is `degraded` leaves `/health` at `200` (CH2 R47). This adds to SK3 R7 and to its wire shape. | PE roadmap, items, PE3; ADR 0003 point 41; CL1 R24 and CL6 R14, as the pattern; CH2 R47 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **The routes.** `Core.Eod` gives its operator routes in one public table (CH2 R61), which holds one route: `GET /operator/core/eod-runs/{businessDate}` gives the read of R22. `bank-api` hands it to the operator frame beside the tables of the other core projects. The table of `Core.Accounts` gets one route, and then holds twenty: `GET /operator/core/proof-runs/{afterProofRunId}` gives the read of R21. Two routes change. `POST /operator/core/closed-business-dates` may name a later business date in fast-forward, and has the answer `tooFarAhead` (R8). `POST /operator/core/proof-runs` refuses a request id that begins with `EOD-` (R20). A value outside its form is refused with `invalidRequest` before anything is read: in a path, a business date that is no date, and a proof run id that is not a whole number from 0 with at most 18 digits. Each route does nothing but call its project and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. No route starts a run, runs a step, passes over a step, or writes the record (PE roadmap, principle 13). `docs/operator-routes.md` gets a row and a `curl` request for each of the two new routes, and the changed text of the two others, in the commit that adds or changes the route (CH2 R63). This changes CL1 R25 and R26, and CL6 R16. | ADR 0007 points 3, 7 to 9, 28 to 31, 36, 41, 43 to 46 and 48; PE roadmap, section 7, row 6, and principle 13 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **Composing.** Both hosts compose `Core.Eod`, after `Core.Accounts` and, from PE2 on, after `Core.Interest`, whose two operations the first two steps of the list call (PE2 R34), as the third calls that of PE6 R14, and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R18) the fourth an operation of `Core.Accounts`: its store over `ConnectionStrings:Core`, the step list, the read of a run (R22) and the health check of R25. Both compose, with the ledger, taking the closing date (R5), and, with `Core.Accounts`, the read of R21. `bank-api` hands the operator frame the table of `Core.Eod`. `bank-worker` composes EOD from `Core.Eod` (R17), with the three operations of R9 and the use case that proves the books (CL6 R10), which the proof step calls: until PE3 only `bank-api` composed that use case. The ledger composes no scheduled work any more. `Core.Eod` uses the runner of module transactions that the ledger gives (CL1 R3). Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches a run. This adds to CL1 R27, and changes CL6 R17. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principle 16; CL1 R27; CL6 R17 | Architecture test (SK1 R7); tests |
| R28 | **Configuration.** No setting is added, and none changes its name, its form or its default. `Core:Eod:Interval` is read by `Core.Eod`, in `bank-worker` alone, as CL1 R28 says of it. `Bank:TimeZone` and `Core:Eod:StartTime` stay the ledger's. This changes CL1 R28 in who reads the interval. | CL1 R28; PE roadmap, section 7, row 16 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **The fixture.** `Testing` references `Core.Eod`. It moves the business date of a fresh test database on by a number of days, each by a run of EOD (R13) under the EOD lock, as the module login, with the step list that the hosts compose, and still refuses to do so on the shared test database. So a date that a fixture closed has what a date of a host has: from PE3 on a proof run, and from PE2 on its accruals and, on the first of a month, its interest payments (PE2 R36), and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R20) its dormancy step, which makes no account dormant unless the test gave its product a dormancy period. A test that needs another list gives its own steps to the run, and a test of the ledger's own start and finish still calls the two operations. `Testing` gives a test nothing else of EOD: a step that stops, fails or posts is a type of the test project that needs it. No fixture writes a row of the record past `Core.Eod`. A test that makes a run asks for a fresh test database, as every test that closes a date does (ADR 0003 point 40). This changes CL1 R30. | ADR 0003 points 39 and 40; ADR 0002 points 27 to 29; ADR 0001 point 46; PE roadmap, items, PE3; CL1 R30 | Tests |
| R30 | **The check of the runs.** `Testing` holds one more check, written once, that a test runs on a database after its own assertions, beside the checks of CL and of PE1 (CL1 R31; CL3 R28; CL7 R24; PE1 R24). It reads the tables itself, as the module login, in one `SNAPSHOT` transaction, and not through `Core.Eod`, whose code it checks. It fails, with a message that names the business date and the step, when: a business date that is closed has a step that began and did not end; the proof step of a business date began before another step of that date, by the step ids, though it is the last; the proof step ended for a business date and no proof run has the request id of R19, or that proof run was not made on that date, was not asked for by `eod`, or has three counts whose sum is not the count of the step; or a proof run whose request id begins with `EOD-` has no proof step that began for its date. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R21) it also fails when the step `makeDormant` ended for a business date with a count that is not the number of the changes of state of that date that `eod` asked for. Every test that makes a run runs it, and so does every test that moves a business date on by the fixture. With it run the check of the history, of the ledger and of the subledger, and, from PE2 on, the check of interest (PE2 R37). | PE roadmap, principles 7 and 12; ADR 0002 point 40; CL1 R31 and PE1 R24, as the pattern | Tests |
| R31 | **What a close costs.** When PE3 has landed, three things are measured once, on a developer's machine, and written into row 31 of section 7 of the PE roadmap: how long one run takes on a local bank with no account, from the system times of the history and the record; how long 366 runs by one close request take there; and how long `dotnet test` at the root takes, against what it took before PE3. One test of `Core.Eod.Tests` closes a year by one request, on a core with no account, so the frame's own cost is in every full run. | PE roadmap, section 7, row 31, and principle 11; CL roadmap, section 7, row 26 | By hand; tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R32 | **The local run.** The AppHost changes nothing. A local bank whose database was made before PE3 gets the two empty tables when the script is applied, and needs no reset. Its business dates that closed before have no steps and no proof run of EOD's, and stay so. A date that was left closing by a `bank-worker` of an earlier build is taken up by the new one, which runs the proof step and finishes it. | PE roadmap, closing demo; CL1 R34; CL6 R20 | By hand |
| R33 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how many business dates are closed by one request, how a run is read, what `core:eod` says in `/health`, and what an operator does when a step fails. [../guides/host-configuration.md](../guides/host-configuration.md) says that `Core:Eod:Interval` is the wait between two ticks of EOD, each of which may make many runs. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: a close of many dates, the run of a date, and the proof runs in pages. `docs/operator-routes.md` gets what R26 says. The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **Who takes the closing date, and who finishes.** Nothing but review finds code outside `Core.Eod` and the steps' operations that takes the closing date, or a caller of the finish that is not the run. The architecture test cannot see either.
- **A step that does not keep R10.** The frame cannot tell a step that books twice when it is run again, or one that leaves the books unbalanced between two of its transactions. The tests of the item that adds the step stop it at each of its places, and the proof step finds what they missed, one close late.
- **A build that changes the list while a date is closing**, when the list goes with the record (R11). A step that a new build puts after the last one that began is run for that date. A step that a new build takes out before it began is not run for that date. And between the last look at the record and the finish, another build that no longer has the EOD lock might begin a step that this one does not know. Whoever deploys a change of the list does so while no date is closing.
- **A step name that is reused.** A step that is given the name of one that was taken out would find that name ended for no date, and nothing else would go wrong; but the record would say one name for two kinds of work.
- **A failure that goes on.** A step that fails at every tick writes an entry of level `Error` every interval, for as long as nobody puts it right, and the core takes no business all that time. Nothing calls anyone.
- **What the exception of a failed step says.** It may name an account id and nothing else of an account (R24). The code that a step calls is written so, and a test holds one failure of the steps to it. Nothing but review holds the message of an exception that somebody adds.
- **A request for many dates that was wrong.** A close request is not taken back (ADR 0007 point 37). A request for a year closes a year, unless `bank-worker` is stopped, and then it goes on when `bank-worker` starts. The way back from dates that closed is a reset.
- **The EOD lock's connection.** A tick holds one connection idle for its whole length, which for a year of dates is minutes. When that connection is lost the tick is not told, and works on without the lock (R16).
- **A read that is not one picture.** What R23 says of a transaction that is seen whole holds for a read that is one statement or one picture. A reader that makes two requests sees two moments.
- **A proof run by an operator while a date is closing.** It is made over books that a step may be halfway through. By R10 they prove at every moment, so it should agree; when it does not, a step broke R10.
- **How long a run may take.** Nothing limits the length of a step or of a run. `core:eod` says since when a date has been closing, and a person judges whether that is long.

## Domain types

### In `Core.Ledger`

In the namespace `MyBank.Core.Ledger.Domain`, beside what CL1 has.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| Whether a date is closing | A business date `D`, and the business date with its state, or none | R5: yes, or one of `noBusinessDate`, `open`, `closed` and `notReached`. |
| Whether a close may be asked for | A business date `D`, the business date, and the calendar mode | R8: yes, or already closed, not the business date, or too far ahead with the latest date that may be named, which is 366 days after the business date. |

The answers of taking the closing date (R5), of a posting for a close (R6) and of the three operations of R9 are public types of `Core.Ledger`.

### In `Core.Eod`

In the namespace `MyBank.Core.Eod.Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A step name | Text | R10: 1 to 35 letters `a` to `z` and `A` to `Z`, the first small. Written as it is. |
| A count | A whole number | R10: zero or above. |
| Where a run goes on | The names of the list, in order, and the names that have ended for the date | R13, R14: the first of the list that has not ended, or that only the finish is left. |
| Whether a list goes with the record | The names of the list, in order, and the steps that began for the date, in the order of their ids, each with whether it ended | R11: that it does; or the step that is in the way, and whether it is not in the list or was passed over. |
| EOD's request id of a proof run | A business date | R19: `EOD-PROOF-` and the date as `yyyy-MM-dd`. |
| The steps of a read | The steps that began, with their ids and whether each ended; the names of the list; the state of the date | R22: those that began in the order of their ids, then, for a date that is closing, those of the list that did not, as `notBegun`. |

A step, the step list, the run, the tick and the read of a run reach the database or call what does, and are not domain code: each is tested against a database (ADR 0001 point 15). The answers of a run (R13) and of the read of a run (R22) are public types of `Core.Eod`.

## Tables

All text is matched exactly, in the binary collation. No column has a default. A business date is a `date`, and a system time a `datetimeoffset`.

### `core.EodStepBegun`

One row for each step that began for a business date, written once (R3, R12).

| Column | Type | Null | Holds |
|---|---|---|---|
| `EodStepId` | `bigint`, `IDENTITY` | No | The step id. The primary key, `PK_EodStepBegun`. It may have gaps. |
| `BusinessDate` | `date` | No | The business date of the run. |
| `Step` | `nvarchar(35)` | No | The step name. With `BusinessDate` unique: `UQ_EodStepBegun_BusinessDate_Step`. |
| `DateState` | `nvarchar(7)` | No | Always `closing`, by `CK_EodStepBegun_DateState`. With `BusinessDate` it is the foreign key `FK_EodStepBegun_BusinessDateChange`, to the row of the history that says that the date began to close. |
| `BegunAt` | `datetimeoffset` | No | The system time at which the row was written. It decides no order. |

### `core.EodStepEnded`

One row for each step that ended, written once (R3, R12).

| Column | Type | Null | Holds |
|---|---|---|---|
| `EodStepId` | `bigint` | No | The step that ended. The primary key, `PK_EodStepEnded`, and the foreign key `FK_EodStepEnded_EodStepBegun`. |
| `Counted` | `bigint` | No | The count of the step. Zero or above, by `CK_EodStepEnded_Counted`. |
| `EndedAt` | `datetimeoffset` | No | The system time at which the row was written. |

### The script

`0022_eod_steps.sql`:

```sql
-- owner: Core.Eod
-- The record of the runs of EOD (PE3): that a step began for a business date, and that it ended, with what it counted.
-- Each is written once.

CREATE TABLE core.EodStepBegun
(
    EodStepId bigint IDENTITY(1,1) NOT NULL,
    BusinessDate date NOT NULL,
    Step nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    DateState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BegunAt datetimeoffset NOT NULL,
    CONSTRAINT PK_EodStepBegun PRIMARY KEY (EodStepId),
    CONSTRAINT UQ_EodStepBegun_BusinessDate_Step UNIQUE (BusinessDate, Step),
    CONSTRAINT CK_EodStepBegun_Step CHECK (DATALENGTH(Step) > 0),
    CONSTRAINT CK_EodStepBegun_DateState CHECK (DateState = N'closing'),
    CONSTRAINT FK_EodStepBegun_BusinessDateChange FOREIGN KEY (BusinessDate, DateState)
        REFERENCES core.BusinessDateChange (BusinessDate, State)
);

CREATE TABLE core.EodStepEnded
(
    EodStepId bigint NOT NULL,
    Counted bigint NOT NULL,
    EndedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_EodStepEnded PRIMARY KEY (EodStepId),
    CONSTRAINT CK_EodStepEnded_Counted CHECK (Counted >= 0),
    CONSTRAINT FK_EodStepEnded_EodStepBegun FOREIGN KEY (EodStepId) REFERENCES core.EodStepBegun (EodStepId)
);

DENY UPDATE, DELETE ON core.EodStepBegun TO core_module;
DENY UPDATE, DELETE ON core.EodStepEnded TO core_module;
```

The steps of a business date are read by `UQ_EodStepBegun_BusinessDate_Step`, and their ends by the primary key. No other index is needed: a date has as many rows as the list has steps. No table of the ledger changes: a close request for a later date is a row as before (R8). No table of `Core.Accounts` changes either: the read of R21 goes by the primary key of `core.ProofRun`.

## Routes and wire shapes

PE3 adds no route to the outward contract, and changes nothing under `docs/contracts/`.

### The health check

A host that composes `Core.Eod` has the check `core:eod`, after `core:books`. While a run is under way:

```json
{ "name": "core:eod", "status": "degraded", "run": "underWay", "businessDate": "2026-11-03", "closingSinceDateTime": "2026-12-25T03:10:12Z", "step": "proveBooks", "stepBegun": "true" }
```

| The new core | The check |
|---|---|
| Has no business date | `healthy`, `"run": "none"`, and no other field |
| Its business date is open | `healthy`, `"run": "notUnderWay"`, and no other field |
| Its business date is closing, and a step has not ended | `degraded`, with `run`, `businessDate`, `closingSinceDateTime`, `step` and `stepBegun` |
| Its business date is closing, and every step has ended | `degraded`, with `run`, `businessDate` and `closingSinceDateTime` |
| The store did not answer in 5 seconds | `unhealthy`, and no field |

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date is `yyyy-MM-dd`, an instant is written as ADR 0006 point 54 writes one, a proof run id is a string of digits, and a count is a JSON number.

**The run of a business date.**

```
GET /operator/core/eod-runs/2026-11-03
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "businessDate": "2026-11-03",
  "run": "ended",
  "closingSinceDateTime": "2026-12-25T03:10:12Z",
  "closedDateTime": "2026-12-25T03:10:13Z",
  "steps": [
    {
      "step": "payInterest",
      "state": "ended",
      "begunDateTime": "2026-12-25T03:10:12Z",
      "endedDateTime": "2026-12-25T03:10:12Z",
      "counted": 0
    },
    {
      "step": "accrueInterest",
      "state": "ended",
      "begunDateTime": "2026-12-25T03:10:12Z",
      "endedDateTime": "2026-12-25T03:10:12Z",
      "counted": 2
    },
    {
      "step": "adjustInterest",
      "state": "ended",
      "begunDateTime": "2026-12-25T03:10:12Z",
      "endedDateTime": "2026-12-25T03:10:12Z",
      "counted": 0
    },
    {
      "step": "makeDormant",
      "state": "ended",
      "begunDateTime": "2026-12-25T03:10:12Z",
      "endedDateTime": "2026-12-25T03:10:12Z",
      "counted": 0
    },
    {
      "step": "proveBooks",
      "state": "ended",
      "begunDateTime": "2026-12-25T03:10:12Z",
      "endedDateTime": "2026-12-25T03:10:13Z",
      "counted": 0
    }
  ]
}
```

| Field | Holds |
|---|---|
| `businessDate`, in the path and in the result | A date. |
| `run` | `notBegun`, `underWay` or `ended` (R22). |
| `closingSinceDateTime`, `closedDateTime` | The system times of the date's `closing` row and of its `closed` row. Each is left out until the date has the row. |
| `steps` | A list, which may be empty. `state` is `notBegun`, `begun` or `ended`. `begunDateTime` is left out for `notBegun`. `endedDateTime` and `counted` are there for `ended` alone. |

| The read answers | The route answers |
|---|---|
| The run | `200`, as above |
| Unknown business date | `200`, `{ "outcome": "unknownBusinessDate" }` |
| A value in the path that is no date | `400`, `invalidRequest`, with a `detail` that names it |

**The proof runs, in pages.**

```
GET /operator/core/proof-runs/0
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "proofRuns": [
    {
      "proofRunId": "1",
      "requestId": "EOD-PROOF-2026-11-01",
      "runDate": "2026-11-01",
      "books": "agree",
      "unbalancedCurrencies": 0,
      "differingGlAccounts": 0,
      "differingAccounts": 0,
      "runBy": "eod",
      "runDateTime": "2026-12-25T03:09:58Z"
    }
  ],
  "more": false
}
```

The fields of a proof run are those of CL6, "Routes and wire shapes", and `requestId`. `more` is `true` when the core has a proof run with a higher id than the last of the page: the next request names that id. A path whose last part is not a whole number from 0, of at most 18 digits, is answered `400`, `invalidRequest`.

**Asking for a close**, changed. The request is CL1's. In fast-forward `businessDate` may be the business date or a later one, and the request then asks for the close of every business date up to it.

| The use case answers | The route answers |
|---|---|
| Recorded | `200`, `{ "outcome": "recorded" }` |
| Already requested | `200`, `{ "outcome": "alreadyRequested" }` |
| Already closed | `200`, `{ "outcome": "alreadyClosed" }` |
| Not the business date, on the real calendar | `200`, `{ "outcome": "notTheBusinessDate", "businessDate": "2026-11-02" }`, with the business date |
| Too far ahead, in fast-forward | `200`, `{ "outcome": "tooFarAhead", "businessDate": "2026-11-02", "latestBusinessDate": "2027-11-03" }`, with the business date and the latest date that a request may name |
| No business date | `200`, `{ "outcome": "noBusinessDate" }` |
| Text that is no date | `400`, `invalidRequest`, with a `detail` that names the field |

**Proving the books**, changed. The request and its answers are CL6's. A `requestId` that begins with `EOD-` is answered `400`, `invalidRequest`, with a `detail` that names the field, and nothing is read.

## Test list

Tests are in these projects.

- `Core.Eod.Tests`, new: the domain code, with no database; a run, a tick and the read of a run, each against a fresh test database, with a `TimeProvider` that the test controls; the EOD lock; the proof step; the health check; and the operator route, with the table of `Core.Eod` in the operator frame. The tests of the tick and of the worker that `Core.Ledger.Tests` has move here with the code.
- `Core.Ledger.Tests`: taking the closing date, a posting for a close, a close request for a later date, and the three operations of R9.
- `Core.Accounts.Tests`: the proof runs in pages, and the request id that the route refuses.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script and the model; the references.
- `Testing.Tests`: the fixture and the check of the runs.
- `ServiceDefaults.Tests`, `Hosts.Tests`, `Contract.Tests`: the order of the checks, what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise: "a core in fast-forward" is a fresh test database whose first business date is `2027-03-01`, with the ledger currency NZD and a chart of two GL accounts with no subledger; "a core on the real calendar" is the same, set while the test's clock stands at `2027-03-01T02:00:00Z`, with the zone `Pacific/Auckland` and the EOD start time `00:00`; and a run is made with the steps that the test names, by the code that the tick calls.

The tests have four steps of their own, types of `Core.Eod.Tests`. **The counting step** notes each time it is run, and ends with a count that the test gives. **The posting step** has three pages; page `n` makes one GL posting for the close of `D`, of NZD `n`.00, under a posting reference that names `D` and `n`, in a module transaction of its own; it ends with the count 3. It can be told to throw before a page, to wait for a signal of the test before a page, or to answer not ended after a page. **The failing step** throws until the test says otherwise. **The slow step** answers "try again later" a number of times that the test gives.

### R1 The project

- `Core.Eod` may reference `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives` and `Platform`, and since [PE2](pe2-accrual-and-interest-payment.md) (R1) `Core.Interest`, and nothing else: read from the table.
- `Core.Ledger`, `Core.Products` and `Core.Accounts` may not reference `Core.Eod`, and neither may `Channels`, `Payments`, `Backends.Port` and `Backends.Fineract`. `Core.Eod` may reference none of those four.
- The hosts may reference `Core.Eod`.
- The checks of code read `Core.Eod`: a type in `MyBank.Core.Eod.Domain` that names `EodDbContext` fails, and so does a read of `DateTime.UtcNow` anywhere in the project.

### R2 to R4 The script, the rights and the model

In `SchemaApplicator.Tests`: a script with the owner `Core.Eod` passes, and one with an owner that is not in the list fails. With PE3 `Core.Interest` was such an owner, and since [PE2](pe2-accrual-and-interest-payment.md) (R5) it is in the list. A script of `Core.Eod` that names an object in `channels` fails. A foreign key from a table of `Core.Eod` to a table of `Core.Ledger` passes, and one from a table of `Core.Accounts` to a table of `Core.Eod` fails. The carried set builds a database and changes nothing when it is applied again. The model of `EodDbContext` agrees with the database, and its project owns the two tables.

In `Core.Eod.Tests`, as `mybank_core`, on a fresh database whose history the test wrote through the ledger:

- A step that began is inserted for a date that is closing, and its end.
- A second row for the same step and date is refused with error 2627, and so is a second end.
- A step for a date that is open and never began to close is refused with error 547. So are a row whose `DateState` is `open`, a step with an empty name, an end for a step id that no step has, and an end with the count -1.
- An `UPDATE` and a `DELETE` of each table are refused with error 229.
- As `mybank_channels`: a `SELECT` from `core.EodStepBegun` is refused.

### R5 Taking the closing date

- After a start alone on a core in fast-forward: taking the closing date 2027-03-01 answers taken, with 2027-03-01 and the first business date.
- On the same core before the start it answers not closing, `open`. For 2027-03-02 it answers `notReached`. After a finish it answers `closed` for 2027-03-01, and `open` for 2027-03-02. On a database with no first business date it answers `noBusinessDate`.
- While the date is closing, taking the business date (CL1 R13) still answers not taking business, `closing`.
- **On the real calendar it reads no clock.** A date that is closing is taken with the test's clock a week on, and the operation is given no clock that it could read.
- **The finish waits for it.** A module transaction that has taken the closing date is held open by the test. A finish is begun, and `sys.dm_tran_locks` shows its request for the business date lock as waiting. The test lets the transaction end, and the finish answers closed.
- **Two at once.** Two transactions that have each taken the closing date are held open at once. Neither waited.
- A transaction of the test holds the business date lock in exclusive mode: a use case that takes the closing date, with a lock time-out of 200 milliseconds, gives "try again later" after three runs.

### R6 A posting for a close

- While 2027-03-01 is closing, a posting for the close of that date is posted, with the booking date and the value date 2027-03-01 and `eod` as who asked. The check of the ledger passes.
- The same posting with no date of a close is answered not taking business, and nothing is written.
- A posting for the close of 2027-03-01 while that date is open is answered not closing, `open`. After the finish it is answered `closed`. For 2027-03-02 while 2027-03-01 is closing it is answered `notReached`. None writes a row.
- **A repeat.** The same posting for the close, asked again while the date is closing, is answered already posted. Asked again after the date has closed, it is answered already posted too, and nothing is written.
- A posting for a close with a value date of the day before is posted, back-dated. With a value date of the day after it is refused, as CL4 R2 says.
- A posting for a close whose lines do not balance is refused with the reason that CL3 gives.

### R7 The ledger keeps the start and the finish

- The public types of `Core.Ledger` have a start and a finish of a close, and no operation that does both: read by reflection.
- The tests of CL1 R15 to R17 pass with a start and then a finish in place of a close: the stop between the two, two at once, and the wait for a change in flight.

### R8 A close request for many business dates

- **In fast-forward.** On a core at 2027-03-01, a request for 2027-03-10 answers recorded, and the row names 2027-03-10. A request for 2027-03-01 beside it answers recorded too.
- The same request again answers already requested.
- A request for 2028-03-01, which is 366 days on, answers recorded. One for 2028-03-02 answers too far ahead, with 2028-03-01, and writes nothing.
- A request for 2027-02-28 answers already closed.
- **On the real calendar.** A request for the day after the business date answers not the business date, with the business date, and writes nothing. One for the business date is recorded.
- The read of 2027-03-10 gives the request. After the ticks that close it, the request is `done`, and the read of 2027-03-05, which closed on the way, gives no request.

### R9 The close requests, for EOD

- The close that is asked for, given 2027-03-01: none on a core with no request; 2027-03-10 with requests for 2027-03-01 and 2027-03-10; and none when both are `done`.
- A request for a date before the one that is given is not counted.
- Ending the requests of closed dates, given 2027-03-05: requests for 2027-03-01 and 2027-03-04 are `done`, with the test's instant, and one for 2027-03-05 stays `requested`. A request that was `refused` stays so.
- Refusing a request, given the business date: the request for it is `refused`, `notDue`. Asked again, nothing changes, and the time of its end is as it was.
- Each of the two writes goes on while a transaction of the test holds the business date lock in exclusive mode.

### R10, R11 A step, and the list

Domain code, with no database:

- `proveBooks` and `a` are step names. The empty text, `ProveBooks`, `prove-books`, `prove books`, `step1` and a name of 36 letters are none.
- A count of -1 throws.
- Where a run goes on: with the list `one`, `two`, `three` and nothing ended, `one`; with `one` ended, `two`; with `one` and `three` ended, `two`; with all three ended, only the finish is left.

Against the list that the hosts compose:

- Its names are step names, and no two are the same.
- Its last step is `proveBooks`.

### R12 to R14 A run, and a run that is taken up again

- **A run.** On a core in fast-forward, a run of 2027-03-01 with the counting step and the posting step answers closed, with 2027-03-02. The record has four rows: each step began and ended, the counting step first by the step ids, with the counts that they gave. The three postings have the booking date 2027-03-01. The history has the four rows of a close. The checks of R30, of the history and of the ledger pass.
- A run of 2027-03-01 again answers already closed, and runs no step. A run of 2027-03-05 answers not the business date. On a database with no first business date a run answers no business date.
- **A step that has ended is not begun again.** The posting step is told to throw before its first page. The run answers stopped, with that step and `failed`. The counting step was run once and has both rows, and the posting step has the row that it began and no other. The date is closing. The posting step is let go, and a second run answers closed: the counting step was still run once, and its rows are as they were.
- **A stop at every place.** For each row of the table "A run that stops" a test stops a run of the two steps there: the posting step throws before page 1, before page 2 and before page 3; it answers not ended after page 3; and the test makes the start alone, the start and the first row of the record alone by a run that is cut off, and all but the finish. After each stop: the date is closing, taking the business date answers `closing`, and the store holds what the table says. Then a second run answers closed, and in every case the books hold three postings of the posting step, one for each page, the record holds four rows, the count of the posting step is 3, and the checks pass.
- **The count is of the date.** After a stop before page 3 and a second run, the posting step ended with the count 3, though its last attempt made one posting.
- **The finish waits for every step.** With the list of three steps of which the last is the failing step, the run answers stopped, the date is closing, and no `closed` row is written. The read of the run gives two steps `ended` and one `begun`.
- **A run that was overtaken.** The posting step waits before its page 2 for a signal of the test. A second run of the same date is made past the EOD lock: it runs the posting step whole, and finishes the date. The test gives the signal. The first run answers already closed. The books hold three postings, all booked on 2027-03-01, and none on 2027-03-02.
- **Two runs at once, with no lock.** Two runs of one date with the posting step, begun together past the EOD lock: one answers closed, and the other closed, already closed or stopped. The date closed once, the books hold three postings, and the record holds two rows.
- **On the real calendar.** A run of a date that is not due answers not due, and writes nothing. At the instant the date is due it answers closed.
- **A step that another build left halfway.** A run with the counting step and the failing step stops at the second. A run with the counting step alone answers stopped, with the failing step and `recordDiffers`: the date stays closing, no `closed` row is written, one entry of level `Error` names the date and the step, and the failure counter does not move. So does every run after it. The failing step is let go, and a run with both closes the date.
- **A step that a build puts before one that began.** After a run with the posting step and the failing step that stopped at the second, a run with the counting step before the two answers stopped, with the counting step and `recordDiffers`, and does not run it. A run with the two steps in the other order answers the same of the failing step. A run with the first list closes the date.
- **A list that goes with the record.** A step that ended and is not in the list stops nothing, and neither does a step that a build puts after the last one that began.
- **Another build at work meanwhile.** A step that is not in the list is begun while the last step of the list is at work: the run does not finish the date, and answers `recordDiffers`.
- A run writes no row of the record on a date that is open: the write that says that a step began is refused once the test has finished the date itself, and the run answers already closed.

### R15 A step that fails

- A run with the failing step logs one entry of level `Error` with the date, the step name and the exception, and the counter `mybank.core.eod.step_failures` goes up by 1, with the step name.
- Three ticks with the failing step leave the date closing, three entries of level `Error`, and one row that says that the step began. The step is let go, and the fourth tick closes the date.
- **Try again later is no failure.** With the slow step told to wait twice, two ticks each log one entry of level `Warning` and none of level `Error`, the failure counter does not move, and the third tick closes the date.
- **Date closed is no failure.** A step finds in the middle of its work that another run has closed the date: the run answers already closed, logs one entry of level `Information` that names the step and none of level `Error` or `Warning`, and the failure counter does not move. Each step of the list that works in pages answers date closed for a date that has closed, and throws for one that is open.
- No type of `Core.Eod` has an operation that ends a step which did not answer ended: the tests above are what holds it, and the table of routes has no such route (R26).

### R16 The EOD lock

- **Two ticks at once.** The posting step of the first tick waits for a signal of the test. A second tick is run: it ends at once, has changed nothing, and logs one entry of level `Debug`. The test gives the signal, and the first tick closes the date. The posting step was run once.
- A tick that ended lets the lock go: the next tick gets it.
- **A tick that died.** The test takes the lock on a connection of its own and closes that connection without letting the lock go. The next tick gets the lock.
- The lock has the name `MyBank.Core.Eod` and is owned by a session: read from `sys.dm_tran_locks` while a tick is held.
- A change of the core is not held up by it: while a tick is held between two pages, a transaction that takes the closing date is granted the business date lock at once.

### R17, R18 The tick

A tick is run by the test, against a fresh database, with the test's clock and the steps that the test names. The tests of CL1 R20 pass as they did, with the tick of `Core.Eod`: a request in fast-forward, no request, no business date, a date that is closing, the real calendar when a date is not due and when it is, a refused request that stays refused, the gauges, and a failure after the host was asked to stop.

- **Many dates by one request.** On a core at 2027-03-01 with a request for 2027-03-10, one tick with the counting step leaves the business date at 2027-03-11, open. The counting step was run ten times, once for each date, in the order of the dates. The record has ten dates with both rows. The request is `done`. The counter of closed dates went up by 10.
- Two requests, for 2027-03-03 and for 2027-03-05: one tick ends at 2027-03-06, and both are `done`.
- A tick with no request, after those, changes nothing.
- **Catch-up with steps.** On a core on the real calendar, with the clock four days and one hour after the first business date became due, one tick with the counting step and the posting step closes five dates, in order, and ends at a date that is not due. Each date has its own four rows of the record and its own three postings, booked on that date. The step ids rise with the dates. No step was given a date twice. The checks pass.
- **Catch-up that stops and goes on.** The same, with the posting step told to throw at the third date. The tick ends with two dates closed and the third closing. The clock is moved on by a day. The step is let go, and the next tick closes the third date and three more, and ends at a date that is not due. The third date has three postings.
- **Catch-up with the steps of the hosts.** On a core on the real calendar with two accounts that earn interest, the clock stands in the afternoon of the fourth date and no date has closed. A credit is told to try again later. One tick closes the three dates that are due. Each has its own accrual for each account, its own five steps and its own proof run that agrees. A credit that is asked for in each step of each date is told to try again later, and one after the tick is booked on the fourth date.
- **Catch-up over the first of a month.** On such a core, whose customer gave no tax number, the dates to 2027-03-29 are closed by one tick, and `bank-worker` is then away until 2027-04-03. The next tick closes two dates and fails in the accrual step of 2027-04-01, after its pay step has ended. The tick after it goes on there. There is one interest payment and one tax, both booked on 2027-04-01, one accrual for each of the 33 dates, of which those from 2027-04-01 on are by the balance with the interest in it, and one proof run for each date.
- **A year.** On a core in fast-forward with a first business date of 2027-03-01 and a request for 2028-02-29, one tick with the list that the hosts compose closes 366 dates. Each has a proof step that ended with the count 0 and a proof run that agrees, made on its date. The business date is 2028-03-01.
- **A stop of the host.** EOD runs in a small host of the test's, with the posting step, which waits before its page 2 for a signal. The test asks the host to stop and gives the signal. The step makes its page 2 and no page 3. The host stops, the date is closing, the record has the row that the step began and no row that it ended, and the log has no entry of level `Error`. A second host on the same database closes the date, and the books hold three postings.
- **A statement that is cut off.** The posting step waits in SQL Server, in the first statement of its page 2, for the business date lock that the test holds. The run is asked to stop and is cut off there. It answers stopped, with the posting step and `failed`, logs one entry of level `Error` with the driver's error, and the failure counter goes up by 1. The books hold the posting of page 1. The next run closes the date, and the books hold three postings.
- A tick whose start gives "try again later", because the test holds the business date lock, logs one entry of level `Warning` and changes nothing. The next tick closes the date.

### R19 to R21 The proof step, and proof runs

In `Core.Eod.Tests`:

- **Books that agree.** On a core with a customer and an account that holds money, a run with the list that the hosts compose closes the date. The core has one proof run, with the request id `EOD-PROOF-2027-03-01`, made on 2027-03-01, asked for by `eod`, which says `agree`. The proof step ended with the count 0.
- **It proves once.** The step is run for the date a second time, by a run that was stopped after the proof run was recorded and before the row that the step ended: the core still has one proof run, and the step ends with the count 0.
- **Books that differ do not stop the close.** The test changes a balance row as the owner login. The run answers closed. The proof run says `differ`, with one account that differs, and the proof step ended with the count of the things that differ. The log has the entry of level `Error` of CL6 R13, and the health check `core:books` is `degraded`. The check of the subledger fails, as the test expects.
- **A proof run that is not EOD's.** The test writes, as the module login and past the use case, a proof run with the request id of the date, made on that date and asked for by `local`. The run answers stopped, with `proveBooks` and `failed`, and the date is closing.
- **Try again later.** With the business date lock held in exclusive mode by the test for the length of the use case's three runs, the step answers not ended, and the run answers stopped with `tryAgainLater`.
- A proof run that an operator asks for while a posting step waits between two pages says `agree`.
- The request id of 2027-03-01 is `EOD-PROOF-2027-03-01`, and is a request id (CL2 R7).

In `Core.Accounts.Tests`:

- **Pages.** With 250 proof runs, the read after 0 gives the first 100 and says that there are more; after the hundredth it gives the next 100; after the two hundredth it gives 50 and says that there are no more; after the last it gives none. Each has its request id and what CL6 R9 holds.
- In a core with no proof run the read gives none, and no more.
- `POST /operator/core/proof-runs` with the request id `EOD-PROOF-2027-03-01`, and with `EOD-1`, answers `400`, `invalidRequest`, and no proof run is written. With `eod-1` and with `XEOD-1` it answers `recorded`.
- `GET /operator/core/proof-runs/0` answers the first page. `GET /operator/core/proof-runs/x`, `/-1` and a number of 19 digits answer `400`.

### R22, R23 The read of a run, and what a read may rely on

- The read of a date that is open gives `notBegun` and no step. On a database with no first business date, and for a date after the business date, it answers unknown business date.
- **Under way.** With the list of the counting step, the posting step and the failing step, after a run that stopped: `underWay`, since when the date is closing, two steps `ended` with their times and counts, and the failing step `begun`, with no end.
- With the posting step held before its first page, a step after it in the list is `notBegun`, with no time.
- **Ended.** After the date has closed: `ended`, with both times of the date and the steps in the order of their step ids.
- A date that the test closed by a start and a finish alone reads `ended`, with no steps.
- **The past is not touched.** A posting step is held between two pages while 2027-03-02 is closing. The trial balance as at the close of 2027-03-01, and the balance of a GL account as at that close, read as they read before the run began. They read the same after the date has closed.
- **A transaction is seen whole.** With the posting step held between two pages, the trial balance as the books stand is balanced, and holds the posting of the first page and not that of the second.
- The read of a run does not wait: it is answered while the test holds the business date lock in exclusive mode.

### R24, R25 What is logged, counted and reported

- A run of two steps logs, of each, one entry that it began and one that it ended, with the count. A step that is run again logs that it is taken up again.
- The counter `mybank.core.eod.steps` goes up by 1 for each step that ended, with its name. It does not go up for a step that was found ended.
- No entry of a run holds an account number or an amount: read from the log of a run with an account that holds money.
- **A failure that an account is the cause of.** An account has lost its balance row. Each step that reads the accounts fails, and its entry holds an exception that names the account id, and neither the account number nor the customer number.
- The health check on a database with no first business date: `healthy`, `run` `none`. On a core that is open: `healthy`, `notUnderWay`.
- After a start alone, with the list that the hosts compose: `degraded`, `underWay`, with the date, the time of the `closing` row, `step` `payInterest` (before PE2 it was `proveBooks`) and `stepBegun` `false`. With the step held: `stepBegun` `true`.
- With every step ended and the finish not made: `degraded`, with no `step`. With a step besides that began, has not ended and is not in the list: `step` is that step, and `stepBegun` is `true`. The entry that `bank-worker` logs at its start names it too.
- **A date that closes while a `bank-worker` starts.** The date is closing when the worker reads the business date, and a run with another list closes it before the worker reads the run. The entry of the start says the date that is open then, and the log has no entry of level `Error`.
- With a connection string to a server that does not answer: `unhealthy`.

In `Hosts.Tests`: the order of the checks of each host has `core:eod` after `core:books`, and before `channels:feeds`.

### R26 The operator routes

In `Core.Eod.Tests`, with the table of `Core.Eod` in the operator frame:

- `GET /operator/core/eod-runs/{businessDate}` answers `found`, with the fields of "Routes and wire shapes", for a date that is open, one that is closing and one that is closed; `unknownBusinessDate`; and `400` for `2027-03-1`.
- With no good credential it answers `401`.
- The test of the tables (CH2 R61) passes: the route is under `/operator/core/`, and has its row in `docs/operator-routes.md`. The table of `Core.Eod` has one route, and that of `Core.Accounts` twenty.
- No route of any table of the new core has a path that names a step: read from the tables.

In `Core.Ledger.Tests`: `POST /operator/core/closed-business-dates` answers `recorded` for a later date in fast-forward, `tooFarAhead` with both dates, and `notTheBusinessDate` on the real calendar.

### R27, R28 The hosts

In `Hosts.Tests`:

- `/health` of each host has `core:eod` after `core:books`, `healthy`, with `run` `none` on a database with no first business date.
- **End to end, in fast-forward.** With `Core__Eod__Interval` of `00:00:01`: the first business date 2027-03-01 is set, NZD is made a ledger currency, and a close of 2027-03-05 is asked for. Within a few ticks the business date reads 2027-03-06. `GET /operator/core/eod-runs/2027-03-03` gives `ended`, with the step `proveBooks`, `ended`, counted 0. `GET /operator/core/proof-runs/0` gives five proof runs, each `agree`, asked for by `eod`, one for each date. `core:books` reads `agree`.
- **A `bank-worker` that is stopped and started.** The hosts are stopped and started on the same database: the business date is as it was, and no date closed meanwhile.
- **`bank-api` runs no step.** With no `bank-worker` running, a close request stays `requested`, and `core:eod` reads `notUnderWay`.
- `bank-worker` with `Core__Eod__Interval` of `00:00:00` exits with `2`, and what it wrote names the variable. `bank-api` starts with `Core__Eod__Interval` of `soon`.
- At the contract's address each of the two new paths answers `404` with no body.

In `Contract.Tests`: every contract test passes as it did. In `Architecture.Tests`, by the tests that are there: `Core.Eod`, `BankApi`, `BankWorker` and their references keep the allow-list, and the code of `Core.Eod` keeps SK4 and CH2 R14 and R15.

### R29, R30 The fixture and the check

In `Testing.Tests`:

- Moving a fresh database on by 3 days leaves the business date three days later. Each of the three dates has a proof step that ended, and a proof run of EOD's. The checks pass. Asked of the shared database, it throws.
- The shared test database has no row of the record, and no proof run of EOD's.
- **The check finds what is wrong.** On databases whose rows the test wrote itself, as the owner login: a closed date with a step that began and did not end; a proof step with a lower step id than another step of its date; a proof step that ended with no proof run under its request id; one whose proof run was made on another date, or was asked for by `local`, or whose count is not the sum of the three; and a proof run `EOD-PROOF-2027-03-04` with no step of that date. Each fails the check, with a message that names the date and the step.

### R31 to R33

No automated test of their own but the year of R17. Shown by hand, once, on a developer's machine, with no Fineract running, when PE3 landed: the step list then held `proveBooks` alone.

1. `dotnet run --project src/AppHost -- --reset` starts the bank. `/health` of both hosts has `core:eod`, `healthy`, with `run` `none`.
2. The first business date `2026-11-01` is set in fast-forward, and the chart of CL3 R29 is made. `core:eod` reads `notUnderWay`.
3. A close of `2026-11-01` is asked for. Within twenty seconds the business date reads `2026-11-02`. The run of `2026-11-01` reads `ended`, with the step `proveBooks`, `ended`, counted 0, and its two times.
4. A close of `2026-11-30` is asked for, and answers `recorded`. Within twenty seconds the business date reads `2026-12-01`. `GET /operator/core/proof-runs/0` gives thirty proof runs, each `agree`, asked for by `eod`. `core:books` reads `agree`.
5. A close of `2028-06-01` answers `tooFarAhead`, with `2027-12-02`. A proof run with the request id `EOD-PROOF-2026-12-01` answers `400`.
6. A close of `2027-12-01` is asked for, and answers `recorded`. While `bank-worker` works, it is stopped in the dashboard. The business date reads a date between, and may read `closing`; if it does, `core:eod` of `bank-api` reads `underWay`, and a credit is answered `503`. `bank-worker` is started again. Within a minute the business date reads `2027-12-02`, and the run of the date at which it was stopped reads `ended`, with one proof run.
7. The log of `bank-worker` has no entry of level `Error`.
8. What R31 asks for is measured: the system times of one run, the time from the request of step 6 to its last close when `bank-worker` is not stopped, and a full run of the tests. The figures are written into the roadmap.
9. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. A step marked "refactor" changes no behaviour, and the tests pass before and after it. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The project `Core.Eod`, and what may reference it** (R1). The red commit has the project, with its four references, and its test project, both in the solution; the tests of `Architecture.Tests` fail because the table has no such project. The green commit adds the row and the amendment of ADR 0001.
2. **The script checks know `Core.Eod`** (R2, for SK2 R32, R35 and R36). Red, then green.
3. **The tables of the record, and their rights** (R2 to R4). The red commit has the script without its two `DENY` lines, `EodDbContext`, and the tests of the database, which fail because an update of a step succeeds. The green commit adds the two lines.
4. **Taking the closing date** (R5). Red, then green.
5. **A posting for a close** (R6). Red, then green.
6. **A close request for many business dates** (R8, and R26 for the changed route). Red, then green.
7. **Refactor: the close requests, for EOD** (R9). The three things that the tick does with close requests become public operations of the ledger, with tests of their own. Then, as a second refactor commit: EOD's tick, its worker and its setting move from `Core.Ledger` to `Core.Eod`, unchanged, with their tests, and `bank-worker` composes them from there (R27, R28). The meter's name stays the ledger's.
8. **A run of EOD, with steps** (R10 to R14, without the proof step, and R24 for what a run logs). The step list is empty in this step, and the tick makes a run in place of the ledger's close. Red, then green.
9. **A step that fails, and a stop of the host** (R15, R18, and R24 for the counters). Red, then green.
10. **The EOD lock** (R16). Red, then green.
11. **The tick: many dates, and catch-up with steps** (R17). Red, then green.
12. **The proof step** (R19, R20). The list gets its step, `bank-worker` composes the use case that proves the books, and the route refuses EOD's request ids. Red, then green.
13. **The proof runs, in pages** (R21, and R26 for its route). Red, then green.
14. **The read of a run, and its route** (R22, R23, R26). The table of `Core.Eod`, and `docs/operator-routes.md`. Red, then green.
15. **The health check `core:eod`** (R25). Red, then green.
16. **The fixture moves a date on by a run, and the check of the runs** (R29, R30). `Testing` references `Core.Eod`. Red, then green. Then, as a refactor: the ledger's operation that does both the start and the finish goes (R7), with the tests of CL1 R17 rewritten to the two operations.
17. **The hosts compose `Core.Eod`** (R27). `bank-api` composes the read of a run and the table, and both hosts the health check. The red commit has the tests of `Hosts.Tests`, which fail because no host has the check `core:eod` and `bank-api` does not serve the route.
18. **Wiring: how to work** (R31 to R33). The guides, the nine steps shown by hand, and the figures of R31.

Packages used: none that the projects do not have.

PE3 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "EOD step", "Run of EOD" and "EOD lock". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 7, rows 12 to 17 and 31: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Points 22, 23 and 34: EOD takes the closing date, which is given the date that the run is closing and is taken only while that date is closing, in shared mode, so that a finish waits for a step in flight; no other caller books on a date that is closing (R5, R6). Points 31, 36 and 38, and "What is left open": a close is a run of steps; a run that stopped goes on at the first step that has not ended; the EOD lock keeps two runs apart; the interval stays; in fast-forward one request closes many dates, one run for each (R8, R13 to R17). Point 34 and "What is left open": what a read may rely on while a date is closing (R23). Point 41: `core:eod` (R25). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Points 34 to 37, as used by a request for many dates: one row that names the last date, carried out as one run for each date, and not taken back (R8, R17). Points 31 and 32: the request ids that begin with `EOD-` are EOD's (R20). |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../README.md](../README.md) | Section 7, rows 12 to 17, as decided. The tracking table. "Current work". |
| Step 1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments; [../adr/README.md](../adr/README.md) | Points 5, 17 and 22: the row of `Core.Eod`, what it may reference, and that no core project references it. The change that `adr/README.md` expects. |
| Step 1 | [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md), [sk4-code-checks-of-the-architecture-test.md](sk4-code-checks-of-the-architecture-test.md), [../glossary.md](../glossary.md) | SK1 R7, and SK4's "The projects above the hosts": eleven rows, with `Core.Eod`. "Business code": the same. |
| Step 2 | [sk2-schema-applicator-and-test-database.md](sk2-schema-applicator-and-test-database.md); [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | SK2 R32, R35 and R36: the owner `Core.Eod`, and the directions of a foreign key inside `core` (R2). ADR 0002 points 16 and 17: the same. |
| Step 3 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: the record of a run is written once (R3). Point 17: the first foreign key from a table of `Core.Eod` to a table of `Core.Ledger`. |
| Step 4, step 5 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | CL1 R9 and R13: taking the closing date (R5). CL3 R13: a posting for a close, and the answer not closing (R6). |
| Step 6 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [../operator-routes.md](../operator-routes.md) | CL1 R18, R19, R21, R26 and "Routes and wire shapes": a close request for a later date (R8). The changed text of the route. |
| Step 7 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL1 R9, R20, R23, R27 and R28: the three operations of the ledger, and that EOD is code of `Core.Eod` (R9, R17, R24, R27, R28). |
| Step 8 to step 11 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md); [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) and [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | CL1 R17 and R20, the table "A close that stops" and "What these rules do not see": a close is a run (R13, R14, R17). ADR 0001 point 26: the EOD lock, and what keeps the books right without it (R16). ADR 0002 points 41 and 43: the steps as built, and a lock of a session that is in no order (R10, R16). |
| Step 12, step 13 | [cl6-the-subledger-against-the-gl-and-the-trial-balance.md](cl6-the-subledger-against-the-gl-and-the-trial-balance.md), [../operator-routes.md](../operator-routes.md) | CL6 R10, R12 and R15 to R17, and "Routes and wire shapes": EOD asks for a proof run, as its last step, and a difference stops no close; the request ids that are EOD's; the proof runs in pages (R19 to R21). The route of the pages, and the changed text of the route that proves the books. |
| Step 14, step 15 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | The route of R26, with its `curl` request. CL1 R25: `Core.Eod` gives a table of its own, with one route. SK3 R7, and its wire shape: the check `core:eod`, and its place in the order (R25). |
| Step 16 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL1 R17, R30 and R31: the ledger has no operation that does both; the fixture moves a date on by a run; the check of the runs stands beside that of the history (R7, R29, R30). |
| Step 17 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL1 R27: what both hosts compose of `Core.Eod` (R27). |
| Step 18 | [../guides/local-run.md](../guides/local-run.md), [../guides/host-configuration.md](../guides/host-configuration.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R33 lists. |
| When PE3 lands | [../glossary.md](../glossary.md) | The rows "EOD", "Close request", "Catch-up", "Proof run", "Closing", "Business date lock", "Fast-forward" and "Request id", as built. |
| When PE3 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. Section 7, row 31: the figures of R31. |
