---
title: "CL1: Business date and clock"
status: accepted
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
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
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# CL1: Business date and clock

The first item of the [CL roadmap](../roadmaps/cl-core-ledger.md). It relies on [ADR 0003](../adr/0003-clock-and-business-date.md) for the new core's business date, its two states, the business date lock, the calendar modes and what the new core accepts while its date moves; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 16 to 21 for the new core and for a transaction that spans core projects; on [ADR 0002](../adr/0002-database-and-schema-management.md) for schema scripts, append-only tables, locks and how tests get a database; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written and how work reaches `bank-worker`; on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) for `Platform` and the operator frame; and on [CH5](ch5-simulated-clearing.md) as the pattern of a request that an operator records and `bank-worker` takes up.

The user accepted this spec on 2026-12-24, when CH had closed and CL had opened (CL roadmap, section 7, row 1).

## Summary

CL1 gives the new core a day. After it the new core has a business date that only its own close moves, in both calendar modes, and every later item has one question to ask before it changes anything: which business date is this, and is the core taking business on it. Nothing is booked yet.

It adds:

- in `Primitives`: `BankTimeZone`, the bank's time zone as a type;
- in `Platform`: an application lock that a transaction owns, in shared mode as well as exclusive; the module transaction, one connection and one transaction that the `DbContext`s of several projects of one module join; and how scheduled work waits for its host to start and ends when the host is asked to stop, moved there unchanged from `Payments` and `Channels`, since `Core.Ledger` may reference neither;
- the first schema script of the new core, with three tables of `Core.Ledger`: the first business date with the calendar mode, the history of the business date, and the requests to close a business date;
- the first code of `Core.Ledger`: its `DbContext`; the step that sets the first business date; the business date lock; taking the business date, which is what every later use case of the new core calls first; the rule for when a business date is due; a close with no steps between its start and its finish; the request to close a business date; EOD in `bank-worker`, which closes a business date that is due, or that an operator asked to close in fast-forward; and the health check `core:business-date`;
- the first four operator routes under `/operator/core/`;
- in both hosts: the new core composed, and the settings `Bank:TimeZone`, `Core:Eod:StartTime` and, in `bank-worker`, `Core:Eod:Interval`;
- under `tests/`: the test project `Core.Ledger.Tests`, and in `Testing` the fixture that gives a test database its first business date and the check that the history of the business date is whole.

When CL1 has landed, the repository has these new files and folders:

```
database/schema/
  0013_business_date.sql
src/Core.Ledger/            its first code
tests/Core.Ledger.Tests/
```

It adds no project under `src/` and no package. `Core.Ledger` references `Primitives` and `Platform`, as ADR 0001 point 5 allows, and uses the ASP.NET Core framework for its hosted work, its health check and its logging, as `Payments` does. `BankApi` and `BankWorker` reference `Core.Ledger`. `Testing` references `Core.Ledger`. `Core.Accounts` stays an empty project.

It leaves these to later items:

- a posting, a GL account and anything else that is booked on a business date: CL3. CL1 has no table that holds money;
- the first use of the module transaction by a second core project: CL2, whose first change takes the business date from the ledger (ADR 0001 point 21);
- the rules of a value date: ADR 0008, built by CL3 and CL4;
- the steps of EOD, a run that is taken up again partway, what keeps two runs of EOD from working at once, and what a read may rely on while a date is closing: PE3 (ADR 0003 points 36 and 38). The close of CL1 has no step, so it needs none of them (R17);
- closing many business dates by one request: the item that first needs hundreds of dates in a local run, which is PE3 at the earliest. In CL1 one request closes one date, and a test closes dates through the ledger (R19, R30);
- the new core's business date on the backend port: [MG1](mg1-the-new-core-as-the-second-backend.md) R20. Until then the channel layer and the payments module know nothing of this date. A settlement window at a time of day: CO1 (CH5 R20; [MG1](mg1-the-new-core-as-the-second-backend.md) R27);
- the first business date on the VPS, and the EOD start time there: CO3 and CO1, by the rule that ADR 0010 point 13 and [MG5](mg5-load-and-the-migration-reconciliation.md) R14 give for the core of a load (ADR 0003 points 24 and 29);
- a template database for the tests: decided by measurement when CL1 has landed (CL roadmap, section 7, row 26).

### The choices the roadmap left

The CL roadmap left these to this spec (item CL1, and section 7, rows 6 to 10).

| Choice | Decided | Rule |
|---|---|---|
| How the first business date is set locally (row 6) | By an operator route, as suggested. It is harmless by what it asks for: the same date and the same calendar mode again change nothing, and another date or the other mode is answered with a no. | R10, R26 |
| Which calendar mode the route gives | The real calendar, unless the request names fast-forward (ADR 0003 point 25). | R10 |
| What a core without a business date answers (row 6) | Both hosts start. The health check reports the state `none`, and is `healthy`: a bank with Fineract behind it is not at fault for a core that was never started, and a bank on the new core has `channels:backend`, which is `degraded` until the core has a date ([MG1](mg1-the-new-core-as-the-second-backend.md) R21). Every change to the new core gets "try again later". | R12, R13, R24 |
| How a close is asked for in fast-forward (row 7) | As suggested. An operator route records a request to close the business date that it names. `bank-worker` takes it up, and the ledger decides. A second route reads what became of it. | R19 to R22, R26 |
| What makes a repeat of that request harmless | What it asks for: the request names a business date, and there is one request for a business date at most. It has no request id. | R19 |
| A request for a date that is not the business date | Answered at once with a no, and nothing is recorded: a date that has closed, and a date that the core has not reached. So no mistyped date stays in the store as a request that will one day be carried out. | R19 |
| A request on the real calendar | Recorded, taken up and refused with the reason `notDue`, as ADR 0007 point 35 says, unless the date is due, in which case EOD is closing it anyway. No request closes a date on the real calendar. | R20, R21 |
| Who may close in fast-forward | Whoever calls the ledger's start and finish: a test does so directly, and in a host only EOD does, for a request. The ledger's rule decides, not the caller. | R15, R17, R20 |
| The real calendar in CL1 (row 8) | Built whole, as suggested: the rule for when a business date is due, for both modes, in the ledger; the EOD start time and the bank's time zone as configuration and as a type; and the look in `bank-worker`. Catch-up is that look and has no code of its own. | R1, R11, R20, R28 |
| The interval of the look | `Core:Eod:Interval`, 10 seconds unless the configuration says otherwise. PE3 may change it. | R20, R28 |
| Two closes at once | No lock of their own. The start and the finish each name the date and the state that they change from, under the business date lock in exclusive mode, so a second one finds the work done. [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) adds what the steps need: the EOD lock. | R17 |
| What reports the new core's business date (row 9) | A health check of the new core's own, `core:business-date`, in both hosts, beside `channels:backend`. With Fineract behind the bank a host reports two business dates, each under its own name. The gauges are recorded by `bank-worker` alone: both hosts would report the same rows of one database. | R23, R24 |
| When the health check is `degraded` | When the new core has a business date and is not taking business on it: the date is closing, or it is due. That is so for a moment every night on the real calendar, for the whole of a catch-up, and for as long as `bank-worker` is down. | R24 |
| Tests of the business date lock (row 10) | A test holds a module transaction open by a signal of its own, and learns that another transaction waits from `sys.dm_tran_locks`. Nothing waits for an amount of time but SQL Server's own lock time-out, which the test sets to 200 milliseconds. | R32 |
| The plumbing of one transaction across core projects | A module transaction in `Platform`: the running of a use case opens one connection and one transaction, and each project makes its `DbContext` in it. | R3 |
| What every later use case calls | One operation of the ledger, given the use case's module transaction: taking the business date. It takes the lock in shared mode, reads the date and its state in that transaction, and answers with the date or with "not taking business". | R13 |
| The fixed first business date of a shared test database | `2030-01-01`, in fast-forward. It is after the system time of any run for years, which shows that fast-forward compares no date with a clock. | R30 |

### What was found while this spec was written

No code was changed for this spec. Four things were tried on the test server, SQL Server 2022, on 2026-12-24, in a database made for the trial and dropped after it, and the rest was read in the repository.

- **Two transactions hold the lock in shared mode at once.** `sp_getapplock` with the owner `Transaction` and the mode `Shared` answered `0` for a second transaction while a first held the same lock in the same mode. A member of `core_module` with no other right may call it.
- **An exclusive request waits for the shared holders, and later shared requests wait behind it.** A request in the mode `Exclusive` waited until the transaction that held the lock in shared mode had committed, and was then granted, with the answer `1`. A shared request that arrived while the exclusive one was waiting was not granted before it: with a time-out of 500 milliseconds it answered `-1`, and with a long one it was granted only after the exclusive holder had committed. `sys.dm_tran_locks` showed the three as `S GRANT`, `X WAIT` and `S WAIT`, on the resource type `APPLICATION`. So a change of the business date's state is not starved by a stream of changes, and ADR 0003 point 22 holds as it is written: "postings that arrive meanwhile wait for it".
- **What the waiting transaction then reads is the new state.** The shared request that had waited behind the exclusive one read the row that the exclusive holder had inserted, in its next statement, under `READ_COMMITTED_SNAPSHOT`. So a change that waited for a close to start is refused, and does not book on the date that is closing.
- **A lock that is not granted is an answer, not an error.** `sp_getapplock` answers `-1` when its time-out passes, and raises no error 1222. Given no time-out of its own, it used the session's `LOCK_TIMEOUT`. By its documentation, which was not tried, it answers `-3` to the victim of a deadlock. So the running again of a use case (CH2 R9), which reads SQL Server's error numbers, would never see this lock time out: R4 makes `Platform` say so.
- **A check constraint lets "unknown" through.** A first text of the constraint on a close request, `State = N'refused' AND RefusalReason = N'notDue'`, took a row that was `refused` with no reason: a comparison with `NULL` is unknown, and a check refuses only what is false. The script under "Tables" says `RefusalReason IS NOT NULL` first. With that, the script was run whole: each table took what it should, and refused what it is there to refuse. As a member of `core_module`, an `UPDATE` and a `DELETE` of `core.FirstBusinessDate` and of `core.BusinessDateChange` were refused with error 229, and so was a `DELETE` of `core.BusinessDateCloseRequest`; a second row of `core.FirstBusinessDate` was refused with error 2627, and with error 547 when it was given another number than 1.
- **`Platform` carries a connection, not a transaction.** `ModuleContexts<TContext>` runs a use case with one context, which begins the transaction itself, and can make its contexts on a connection that the caller holds (`On`). Nothing hands a transaction that one context began to a context of another type. That is what ADR 0001 point 21 leaves to CL1, and R3 builds it beside what is there.
- **`Platform`'s lock that a transaction owns is exclusive only**, and asks with a wait that its caller gives. Intake uses it for the decision about a jump of the business date (CH10 R32). R2 adds the shared mode and leaves that caller as it is.
- **The base class library is enough for the time zone.** The architecture test allows a `TimeZoneInfo` that is found by its id, and the conversion of a `DateTimeOffset` with it (SK4, "What stays allowed"). So `BankTimeZone` needs no package, as ADR 0001 point 11 asks of `Primitives`.
- **New Zealand's clocks change at 02:00 and at 03:00, never at midnight.** With the EOD start time `00:00` no business date becomes due at a time that occurs twice or not at all. An EOD start time from `02:00` to `02:59` meets both nights. In 2027 they are 4 April, when the hour from 02:00 occurs twice, and 26 September, when it does not occur. The instants in the test list of R1 were worked out from the time zone database on 2026-12-24.
- **Both hosts already hold the connection string of the new core.** `ConnectionStrings:Core` has served the start-up check and the health check `database:core` since SK3. CL1 is its first use for anything else, and neither the AppHost nor a deployment needs a new connection string.
- **ADR 0003 leaves the look to PE3 and gives the real calendar to CL1.** Its point 38 says that CL1 builds the calendar modes, and that the real calendar is not used before `bank-worker` looks for a date that is due; "What is left open" gives the interval of the look to PE3. A real calendar that cannot be used could not be shown, so CL1 builds the look, and the ADR is amended (the table at the end).
- **ADR 0003 point 41 speaks of "the backend in use".** Before MG1 that is never the new core, so by its words no host would report the new core's business date at all. R24 gives the new core a check of its own.
- **A core with no business date has never been changed.** Every change takes the business date first (R13), and with none it is refused. So "on an empty core" (ADR 0003 point 24) needs no check of its own: a core whose first business date is not set is empty.

## Rules

The words of CH2 and CH5 hold here: the frame, the operator frame, an operator's name, a problem, a tick, a use case, "try again later". Words added below.

- **The ledger** is the project `Core.Ledger`.
- **The first business date record** is the one row of R8 that holds the first business date and the calendar mode. **The step** is the use case of R10 that writes it.
- **The history** is the table of R8 in which each change of the business date's state is a row.
- **The business date** is the new core's, as R8 reads it from the history. Fineract's, which the backend watch reports, is "the backend's business date".
- **The calendar date** is the date in the bank's time zone at an instant. It is a `DateOnly`, and never a `BusinessDate`.
- **Taking the business date** is the operation of R13. **Taking business** is what R12 says of the core.
- **A close** of a business date is its start, the steps of EOD, and its finish (R15 to R17).
- **A close request** is the row that R19 records.
- **EOD** is the work of R20: what `bank-worker` does for the business date. In CL1 it has no steps.
- **A module transaction** is the type of R3.

### `Primitives`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **`BankTimeZone`.** A `BankTimeZone` is made from the id of a time zone, such as `Pacific/Auckland`. Text that is empty, and an id for which the machine has no rules, make none. It does two things. Given a calendar date and a time of day, it gives the instant, with offset zero, at which that time of day comes on that date in the zone: a time of day that occurs twice on that date means its first occurrence, and one that does not occur means the first instant after the gap. Given an instant, it gives the calendar date in the zone. It reads no clock and never the machine's own time zone: no member of it takes a `TimeProvider`. It gives a `DateOnly` and takes one, and no member of it gives or takes a `BusinessDate`: the zone never turns an instant into a booking date or a value date. `Primitives` still uses no package. | ADR 0003 points 8 and 11 to 13; ADR 0001 points 5 and 11; SK4 R10 | Tests; architecture test (SK1 R8, SK4) |

### `Platform`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **A lock in shared mode.** `Platform`'s application lock that a transaction owns is taken in one of two modes, shared or exclusive. Any number of transactions hold it in shared mode at once. One that asks for it in exclusive mode waits until none holds it, and one that asks while an exclusive request waits or holds is granted after that request. The lock is let go when its transaction commits or rolls back, and in no other way. It is asked for in one of two ways. With a wait that the caller gives, it answers whether it was granted, as it does today for intake (CH10 R32). With no wait of its own, it waits for as long as the lock time-out of its connection (CH2 R6), and a lock that is not granted is R4's. | ADR 0003 point 22; ADR 0002 points 23 and 39; CH2 R6 | Tests |
| R3 | **The module transaction.** `Platform` runs a use case of a module that is given to it as one function of a **module transaction**: one connection, opened from the module connection string as the module login with the lock time-out of CH2 R6, and one transaction on it. A project makes its `DbContext` **in** a module transaction, through `Platform`: such a context uses that connection and that transaction, begins no transaction and commits none, and leaves both as they are when it is disposed. Any number of contexts, of any projects of the module, are made in one module transaction, and what one of them wrote the next one reads. The transaction commits when the function has ended, and is rolled back when the function throws. Nothing of `Platform` or of a module commits or rolls back a module transaction but the run that made it. What CH2 R9 says of a use case holds for this run: the function is run again from its start, with a fresh module transaction, at most three times in all, and then the caller gets "try again later". The run of a use case with one context (CH2 R9) stays as it is. For a use case that reads the record it is about to write there is a second way to run it in a module transaction, which runs it once more when a unique key refused what it wrote ([CL3](cl3-the-gl-and-the-posting-engine.md) R1). For a read that needs one picture of the tables of more than one project there is a third, which is begun at `SNAPSHOT`, is run once and is always rolled back ([CL7](cl7-postings-to-an-account.md) R1). The new core has one runner of module transactions, over `ConnectionStrings:Core`, which `Core.Ledger` gives and every core project uses. | ADR 0001 point 21; ADR 0002 points 22, 24 and 42; CH2 R6 and R9 | Tests |
| R4 | **A lock that is not granted.** When a lock of R2 that was asked for with no wait of its own is not granted within the lock time-out, or its transaction is chosen as the victim of a deadlock while it waits, the run of the use case ends as it does for SQL Server's errors 1222 and 1205: nothing of it stays, and it is run again as CH2 R9 and R3 say. `sp_getapplock` tells both by its answer and raises no error, so `Platform` reads the answer. Any other answer below zero is a fault. This adds to CH2 R9. | ADR 0002 point 42; ADR 0003 point 22; CH2 R9 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The script.** `database/schema/0013_business_date.sql`, owned by `Core.Ledger`, creates three tables in the module schema `core`: `core.FirstBusinessDate`, `core.BusinessDateChange` and `core.BusinessDateCloseRequest`. They are the first tables of the new core. The script inserts no row: no schema script sets a business date. If another script has taken the number `0013` on `master` first, this one takes the next free number (ADR 0002 point 14). | ADR 0002 points 14 to 17; ADR 0003 points 20, 24, 25 and 37 | Script tests (SK2 R31 to R39; CH2 R12) |
| R6 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on `core.FirstBusinessDate` and on `core.BusinessDateChange` to `core_module`, and `DELETE` on `core.BusinessDateCloseRequest`. So the module login can set the first business date and can never change it, the calendar mode or a row of the history, or remove one; and it can bring a close request to its outcome and never remove one. A key lets `core.FirstBusinessDate` hold one row and no second. | ADR 0002 point 13; ADR 0003 points 25 and 37 | The database; tests |
| R7 | **The `DbContext` of `Core.Ledger`** is `LedgerDbContext`. It maps the three tables, and from [CL3](cl3-the-gl-and-the-posting-engine.md) on its four beside them (CL3 R6), and no other. It is made through `Platform` from `ConnectionStrings:Core`: alone, for a read that needs no transaction, or in a module transaction (R3). The states, the calendar mode and the reason of a refusal are written as the words under "Tables", matched exactly. | ADR 0002 points 10, 22 and 24; CH2 R6, R7 and R13 | Script tests (CH2 R13); tests |

### The business date

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **What the new core holds.** The first business date record holds the first business date, the calendar mode, the name of who set it and the system time. The history holds one row for each change of state: a business date, one of `open`, `closing` and `closed`, and the system time. **The business date** is the latest date of the history. It is **closing** when the history has a `closing` row for it, and **open** otherwise. A core with no first business date record has no business date, and its history is empty. The history is whole: its dates run from the first business date, one calendar day at a time, with no gap; every date before the business date has its three rows; the business date has its `open` row, perhaps its `closing` row, and no `closed` row. So there is one business date at a time, it never moves back, and it never skips a day. No state is kept in a row that changes, and no system time decides which row is the latest. | ADR 0003 points 4, 20, 21, 25 and 37; ADR 0002 point 13 | The database, for one row for each date and state; R15 and R16; the check of R31 |
| R9 | **The business date lock** is the lock of R2 with the name `MyBank.Core.BusinessDate`. A use case that changes anything of the new core takes it in shared mode, through R13. EOD's own writes on a date that is closing take it in shared mode too, by taking the closing date ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R5). One write takes none: the note of what became of a close request, `done` or `refused`, which the ledger makes for EOD (R20, steps 2 and 4; [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R9). It is one statement that names the state `requested` which it changes from, it changes a row whose state nothing but EOD changes, and it decides by nothing that the lock guards, so it does not wait for a close. The three writes that change the business date's state take it in exclusive mode: the step (R10), the start of a close (R15) and its finish (R16). Each of the three is one transaction that makes that change and no other. It is the first lock that a transaction takes. It is asked for with no wait of its own, so a transaction that does not get it is run again, and its caller gets "try again later" after the third run (R4). A read takes no lock. The lock is never held for longer than one transaction, so not for the length of EOD. | ADR 0003 points 22 and 23; ADR 0002 points 38, 41 and 42 | Tests |
| R10 | **Setting the first business date.** The ledger has a use case, the step, that is given a business date, a calendar mode and the name of who asks, and reads the system time from the `TimeProvider`. In one module transaction, under the business date lock in exclusive mode, it answers the first of these that holds. **Already set**: the record holds this date and this mode. **Set otherwise**, with the date and the mode that the record holds: there is a record, and it differs in either. **Later than the calendar**, with the calendar date: the mode is the real calendar, and the date is after the calendar date at the system time. Otherwise it writes the record and the first row of the history, the date as `open`, both with the same system time: **set**. In fast-forward the date is compared with no clock, and any business date is taken. A caller that names no mode gets the real calendar. No schema script, no host at its start and no setting runs the step. Neither does a load of the migration: it is refused by a core whose business date is not the day after the day as at of its package, so an operator sets the first business date of a core that is to be loaded, and does so before its reference data is made ([MG5](mg5-load-and-the-migration-reconciliation.md) R14). | ADR 0003 points 24 to 27; ADR 0007 points 3 and 31; ADR 0002 point 17 | The database; tests |
| R11 | **Due.** On the real calendar, the business date `D` is due at an instant when that instant is at or after the instant at which the EOD start time comes on the calendar date after `D`, in the bank's time zone (R1). In fast-forward no business date is ever due. The rule is domain code of the ledger: it is given the date, the EOD start time, the zone and an instant, and reads nothing. The EOD start time is a time of day to the minute, from `00:00` to `23:59`. | ADR 0003 points 2, 13, 26 and 27; ADR 0001 point 14 | Tests |
| R12 | **Taking business.** The new core takes business when it has a business date, that date is open and, on the real calendar, it is not due. Otherwise it does not, for one of three reasons: `noBusinessDate`, `closing` or `due`. A date that is closing and due is `closing`. From the instant a date is due the core takes no business, whether or not EOD has started on it. | ADR 0003 points 23 and 33 | Tests |
| R13 | **Taking the business date.** The ledger's public interface has one operation that every use case of the new core calls before it changes anything, whether it posts or not. It is given the module transaction of that use case, and no date. It takes the business date lock in shared mode; reads the first business date record and the rows of the business date in that transaction; reads the system time once from the `TimeProvider`, which only the real calendar decides by; and answers **taken**, with the business date and the first business date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3), or **not taking business**, with the reason of R12 and with the business date when the core has one. A caller that is told "not taking business" writes nothing and gives its own caller "try again later"; two callers go on, since neither is business: R19, and proving the books ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R10). Both write under the date that they are given, and book nothing. The date that is given with "taken" is the only business date the use case books on. No operation of the ledger takes a booking date from a caller. Beside this operation there is a second one, taking the closing date, for EOD alone: it answers "taken" only for the date that EOD is closing, and only while that date is closing ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R5). For every other caller a date that is closing is "not taking business", as here. In CL1 the callers are the use case of R19 and the tests; CL3 is the first that posts. | ADR 0003 points 22, 23 and 33; ADR 0001 points 18, 20 and 21; ADR 0008 point 49; CL roadmap, principles 4 and 7 | Tests; review, for a use case that forgets to call it |
| R14 | **The picture.** The ledger's public interface has a read that takes no lock and changes nothing. It gives: whether the core has a business date; the first business date, the calendar mode, who set it and when; the business date, its state, when it opened and, when it is closing, since when; whether the core is taking business, and the reason when it is not; and on the real calendar whether the business date is due, the instant at which it is or was due, and the number of days by which it is behind the calendar date. The rows of the business date are read in one statement. | ADR 0003 points 20, 34 and 41; ADR 0002 point 40 | Tests |
| R15 | **Starting a close.** The ledger has an operation that is given a business date `D`. In one module transaction, under the business date lock in exclusive mode, it answers the first of these that holds. **No business date.** **Already closed**: `D` is before the business date. **Not the business date**, with the business date: `D` is after it. **Already closing**: `D` is the business date and is closing. **Not due**: the core is on the real calendar and `D` is not due at the system time, read once. Otherwise it writes the `closing` row of `D`, with the system time: **started**. In fast-forward nothing but the date and its state is looked at: a date closes when someone asks. | ADR 0003 points 21, 22, 26 and 27; ADR 0007 point 3 | Tests |
| R16 | **Finishing a close.** The ledger has an operation that is given a business date `D`. In one module transaction, under the business date lock in exclusive mode, it answers the first of these that holds. **No business date.** **Already closed**: `D` is before the business date. **Not the business date**: `D` is after it. **Not closing**: `D` is the business date and is open. Otherwise it writes two rows with one system time: the `closed` row of `D`, and the `open` row of the calendar day after `D`. **Closed**, with the new business date. The two are never written apart, so no instant has no business date and none has two. | ADR 0003 points 21 and 22 | Tests |
| R17 | **A close** of `D` is the start of R15, the steps of EOD, and then the finish of R16. The ledger has the two operations, and no operation that does both: a close is a run of EOD, which is code of `Core.Eod` ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R7 and R13). A start that answers already closing goes on, so a close that stopped partway is ended by the next run of the same date. Two starts, or two finishes, of one date at once need no lock of their own: the second finds the work of the first done, and says so. The table "A close that stops" says what the store holds after a stop at each place. | ADR 0003 points 21, 36 and 38; ADR 0001 point 26 | Tests |

A close that stops (R17).

| The work stops | The store then holds | The new core | What ends it |
|---|---|---|---|
| Before the start has committed | `D`, open | Takes business, unless `D` is due | The next run of `D`. |
| After the start, and before the finish has committed | `D`, closing | Takes no business | The next run of `D`, which finds it closing and goes on. EOD goes on with a date that is closing before it does anything else (R20). A run that stops leaves the date so too, and goes on at the first step that has not ended: the table "A run that stops" of [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) says what the store holds at each place. |
| After the finish | `D`, closed, and the day after it, open | Takes business on the new date | Nothing is left to do. |

### Close requests, and EOD

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **A close request** is one row for a business date: who asked, when, and its state. The state is `requested`, and then `done` or `refused`, with the system time at which it ended. It never goes back, and every write that ends a request names the state `requested` that it changes from. A request that is `refused` has a reason, and the only one is `notDue`. There is one request for a business date at most, and a key keeps that. In fast-forward a request may name a later date than the business date, and it then asks for the close of every business date up to the one that it names ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8): it is still one row, for the date that it names. A request is never taken back and never removed. | ADR 0007 points 34 to 37; ADR 0002 point 13 | The database; tests |
| R19 | **Asking for a close.** The ledger has a use case that is given a business date `D` and the operator's name, and reads the system time. In one module transaction it takes the business date (R13), so it holds the lock in shared mode and the date cannot move under it, and answers the first of these that holds. **No business date.** **Already closed**: `D` is before the business date. **Not the business date**, with the business date: `D` is after it, and the core is on the real calendar. **Too far ahead**, with the latest date that a request may name: the core is in fast-forward, and `D` is more than 366 days after the business date ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8). **Already requested**: there is a close request for `D`, in any state. Otherwise it writes the request, as `requested`: **recorded**. It goes on when R13 says that the date is closing or due: a request to close is not business, and it is recorded for such a date. Of two requests at once for one date, one writes, and the other is refused by the key and answered already requested. A request that is answered with a no writes nothing. The use case closes nothing: `bank-api` never closes a business date. | ADR 0007 points 3, 23, 28, 31, 34 and 38; ADR 0003 points 23 and 31; ADR 0001 points 23 and 25 | The database; tests |
| R20 | **EOD** runs in `bank-worker` and nowhere else. Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) it is code of `Core.Eod` and not of the ledger. The first tick is when the host has started, and the next begins one interval after the one before it has ended. The interval is `Core:Eod:Interval`, and is 10 seconds when the configuration gives none. A tick first takes the EOD lock, without waiting, and ends when another has it ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R16). Under it, it goes through the steps below, and begins again at the first after each close, until a step ends it. To close a date is, since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), to make the run of the date (its R13). (1) It reads the picture (R14). With no business date the tick ends. (2) It has the ledger move every close request that is `requested` and whose date is before the business date to `done` (R18; [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R9). (3) When the business date is closing, it closes it, which goes on with the close that has begun ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R14), and begins again. (4) On the real calendar: when the business date is due, it closes it and begins again; when it is not due, it has the ledger move a close request that is `requested` for the business date to `refused`, with the reason `notDue`, and the tick ends. (5) In fast-forward: when a close request for the business date or for a later one is `requested`, it closes the business date and begins again; with none, the tick ends. So one request closes many dates, one run for each ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R17). A close that answers anything but closed ends the tick. So after an outage one tick closes each missed date, in order, each by a run of its own, until a date is not due: catch-up is this loop and has no code of its own. On the real calendar EOD asks nobody: a date closes because it is due. In fast-forward it closes a date only for a request. A failure in a tick is logged at level `Error`, and ends neither EOD nor the host: the next tick goes on from what the store holds. That goes for a step that fails once the host was asked to stop too: it is logged, and EOD ends as a stop ends it, with no fault of its own. Every wait goes through the `TimeProvider`. When the host is asked to stop, EOD begins no further step and ends the transaction that it is in, as clearing does (CH5 R14). EOD needs no backend, and runs in a `bank-worker` that has none. | ADR 0003 points 26, 27, 31, 32, 36 and 38; ADR 0001 points 23, 25 and 26; ADR 0007 point 35; ADR 0002 point 38; CH5 R14, as the pattern | Tests |
| R21 | **What becomes of a close request.** In fast-forward a request is `done` once its date has closed, and that is all it can become: it was recorded for the business date or for a later one, and only closes move that date. The dates that close on the way to the one that a request names have no request of their own ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8). On the real calendar it is `refused`, `notDue`, at the first tick that finds its date not due, and `done` when its date was due and EOD closed it. A request that is `refused` stays so when its date closes later: the request closed nothing. A request stays `requested` for as long as no `bank-worker` runs. | ADR 0007 points 35 and 37; ADR 0003 points 26 and 29 | Tests |
| R22 | **Reading a business date.** The ledger has a read that is given a business date and takes no lock. For a date that the core has or has had, it gives the date's state, `open`, `closing` or `closed`; the system times of its rows; and its close request, when there is one, with who asked, when, its state, its reason and when it ended. For any other date, and in a core with no business date, it answers **unknown business date**. This is how an operator learns what became of a request (ADR 0007 point 36). | ADR 0007 points 30 and 36; ADR 0003 point 37 | Tests |
| R23 | **What is logged and counted.** One entry of level `Information` each: when the first business date is set, with the date, the mode and who set it; when a close request is recorded, with the date and the operator's name; when a business date starts closing; when one is closed, with the date that opens; when a close request is refused, with the reason; and when `bank-worker` has started, with the business date, its state and the calendar mode, or that the new core has none; when the date is closing, the entry also says at which step its run stands ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R24). One entry of level `Warning` at the start of a tick of EOD that finds the business date more than one day behind the calendar date, with the number of days; and one when a close gives "try again later". What a tick logs and counts is `Core.Eod`'s since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) (its R24), with the same words, and the rest is the ledger's. The meter `MyBank.Core`, whose name the ledger gives, has one counter, `mybank.core.business_dates.closed`, which goes up by 1 with each close that EOD made. At the end of each tick that found a business date, EOD records three gauges: `mybank.core.business_date`, the date as a whole number `yyyyMMdd`, with the calendar mode as the attribute `calendarMode`; `mybank.core.business_date.taking_business`, 1 or 0; and, on the real calendar, `mybank.core.business_date.days_behind`. `bank-api` records none of them. `Core.Accounts` adds one counter to the same meter, `mybank.core.proof_runs`, which goes up with each proof run that is recorded, in the host that made it ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R13): `bank-api` for an operator, and `bank-worker` for EOD. [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R24 adds two for the steps of EOD. | ADR 0003 point 41; CH9 R29, as the pattern; CH2 R46 | Tests |

### What the hosts report

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **The health check `core:business-date`.** A host that composes `Core.Ledger` has one more check in `/health`, after the three database checks and before `core:books` ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R14), `core:eod` ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R25) and `channels:feeds`. It reads the picture (R14) each time it is asked. It is `healthy` when the core has no business date, and when it is taking business. It is `degraded` when the core has a business date and is not taking business on it: the date is closing, or due. It is `unhealthy` when the store did not answer within 5 seconds. It carries fields of its own. `state` is `none`, `open` or `closing`. `businessDate`, as `yyyy-MM-dd`, and `calendarMode`, `realCalendar` or `fastForward`, are left out when the state is `none`. On the real calendar it also has `due`, `true` or `false`, and `daysBehind`, a whole number. A check that is `degraded` leaves `/health` at `200` (CH2 R47). This adds to SK3 R7 and to its wire shape. | ADR 0003 point 41; CL roadmap, section 7, row 9; CH2 R47; CH9 R28 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **The table of `Core.Ledger`.** `Core.Ledger` gives its operator routes in one public table (CH2 R61), which holds the four routes of R26, each under `/operator/core/`, and from [CL3](cl3-the-gl-and-the-posting-engine.md) on the seven of CL3 R25 beside them, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on the two that read the trial balance (its R16): thirteen in all. `bank-api` hands it to the operator frame beside the tables of `Channels` and `Payments`, and `bank-worker` hands the frame none. `Core.Ledger` maps no route itself. `Core.Accounts` gives a table of its own under the same segment, with nineteen routes: the four of [CL2](cl2-customers-and-accounts.md) R16, the five of account postings and of reversals ([CL7](cl7-postings-to-an-account.md) R21), the two that read a balance on a value date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R14), the five of holds and account freezes ([CL5](cl5-holds-account-freezes-and-account-states.md) R22), and the three of the comparison, of a proof run (CL6 R16) and of the proof runs in pages ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R21). `Core.Products` gives one too, with the five of [PE1](pe1-products.md) R21, `Core.Interest` one with fourteen ([PE2](pe2-accrual-and-interest-payment.md) R33, [PE6](pe6-interest-after-a-back-dated-posting.md) R27, [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R25), of which one changes the state of an account, and `Core.Eod` one with a single route, which reads the run of a business date ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R26). A later core project does the same. | ADR 0007 points 7, 41 and 43 to 45; CH2 R61 | Tests |
| R26 | **The four routes.** `POST /operator/core/first-business-date` calls the step of R10, with the operator's name as who asks. `GET /operator/core/business-date` gives the picture of R14. `POST /operator/core/closed-business-dates` calls the use case of R19. `GET /operator/core/closed-business-dates/{businessDate}` calls the read of R22. Both `POST` routes are harmless to repeat by what they ask for, and neither has a request id: the first names the state "the first business date is this one, in this mode", and the second names the state "this business date is closed", also when it names a later date in fast-forward ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8). A date in a body or in a path that is not a date in the form `yyyy-MM-dd`, and a calendar mode that is neither `realCalendar` nor `fastForward`, are refused with `invalidRequest` before anything is read. Each route does nothing but call the ledger and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the routes (CH2 R63). | ADR 0007 points 3, 7 to 9, 22 to 24, 28 to 31, 36, 38, 46 and 48; ADR 0003 points 24 and 25 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **Composing.** Both hosts compose `Core.Ledger`, before `Channels`: its store over `ConnectionStrings:Core`, the runner of R3, the operations of R10 and R13 to R17, and the health check of R24. `bank-api` also composes the use case of R19 and the read of R22, and hands the operator frame the table of R25. `bank-worker` also composes EOD (R20). Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) that is code of `Core.Eod`, and the ledger composes no scheduled work: both hosts compose `Core.Eod` after `Core.Accounts`, with its store, the step list, the read of a run and the health check `core:eod`, and `bank-worker` alone the scheduled work, with the three operations of PE3 R9; `bank-api` also hands the operator frame the table of `Core.Eod` (PE3 R27). From [CL3](cl3-the-gl-and-the-posting-engine.md) on both also compose the posting engine and the reads of the chart, of postings and of balances, and `bank-api` the use cases that CL3's routes call (CL3 R26). From [CL2](cl2-customers-and-accounts.md) on both compose `Core.Accounts` after `Core.Ledger`, with its store, the account number rule and its two reads, and `bank-api` also its two use cases and its table (CL2 R17). From [CL7](cl7-postings-to-an-account.md) on both also compose the ledger's read of the lines of an account and the read of an account's lines with its balance, and `bank-api` the use cases of a credit, a debit, a transfer and a reversal, and no use case of a reversal from the ledger (CL7 R22). From [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) on both also compose the ledger's read of the sums of an account up to a value date, and the read of the balance of an account on a value date (CL4 R15). From [CL5](cl5-holds-account-freezes-and-account-states.md) on both also compose the read of the holds of an account, and `bank-api` the five use cases that place and release a hold, place and lift an account freeze, and change the state of an account (CL5 R23). From [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on both also compose the trial balance, the lines of every account added up, the comparison of the subledger with the GL, the read of the last proof run and the health check `core:books`, and `bank-api` the use case that proves the books (CL6 R17). From [PE1](pe1-products.md) on both compose `Core.Products` after `Core.Ledger` and before `Core.Accounts`, with its store, the day counts that the core knows, the reads of products and the reads of the rates on a business date, and `bank-api` also composes the use cases that open a product and change its rates, and hands the operator frame the table of `Core.Products` (PE1 R22). From [PE2](pe2-accrual-and-interest-payment.md) on both compose `Core.Interest` after `Core.Accounts` and before `Core.Eod`, with its store, the two operations that the steps of EOD call, the reads of what an account has accrued and was paid, and the comparison of interest, and `bank-api` also composes the use cases that pay interest off the cycle and change the state of an account, and hands the operator frame the table of `Core.Interest` (PE2 R34). From [PE6](pe6-interest-after-a-back-dated-posting.md) on both also compose the ledger's reads of the back-dated lines of a business date and of the sums of many accounts by value date, the read of the rates of a run of dates, the read of the accounts of a list, the operation that adjusts the interest of past days and the reads of what it wrote and of what was written off, and `bank-api` the use case that writes accrued interest off (PE6 R28). From [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) on both also compose the tax rule that the core has, which is `nzRwt`, the read of the customers of a list, the lines of a GL account of one posting kind, the reads of tax data and the tax report with its lines, and `bank-api` the use case that sets tax data (PE4 R26). From [PE5](pe5-dormancy-and-other-end-of-day-rules.md) on both also compose the read of an account with its dormancy date the read of the changes of state of an account, and the operation that the dormancy step of EOD calls (PE5 R18). From [PE7](pe7-the-dcs-single-customer-view.md) on both also compose the read of the customers with their accounts, the protection rule that the core has, which is `nzDcs`, and the reads of the single customer views (PE7 R11). Each gives the ledger the `TimeProvider` that it registered, the bank's time zone and the EOD start time. From [MG1](mg1-the-new-core-as-the-second-backend.md) on both reference the new-core adapter and compose it when their configuration names the new core as the backend, and `bank-worker` also composes the use cases of a credit, a debit and a transfer, which the adapter asks for (MG1 R6). Neither host calls the ledger's store itself. Nothing of `Channels` or of `Payments` changes: they reach the new core through the backend port alone, and no route of the outward contract names it. | ADR 0001 points 5, 7, 8, 23 and 24; ADR 0003 point 6; CL roadmap, principle 13 | Architecture test (SK1 R7); tests |
| R28 | **Configuration.** `Bank:TimeZone` is the id of the bank's time zone, in the configuration of both hosts. It has no default. A host that is given none, or an id for which its machine has no rules, has a problem that names the variable. `Core:Eod:StartTime` is the EOD start time, a time of day written `HH:mm`, from `00:00` to `23:59`, in the configuration of both hosts, and is `00:00` when the configuration gives none. `Core:Eod:Interval` is a time span written `hh:mm:ss`, from `00:00:01` to `01:00:00`, and in no other form that .NET reads, in the configuration of `bank-worker`; `bank-api` does not read it. Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) `Core.Eod` reads it (its R28), and the other two are the ledger's. A value outside its form is a problem that names the variable. With a problem a host does not start: it logs each, connects to nothing and exits with `2` (SK3 R13). Both hosts of one bank are given the same time zone and the same EOD start time. | ADR 0003 points 11 and 26; SK3 R11 and R13; CH2 R50 | Tests |
| R29 | **A new core that was never started.** A host whose core has no business date starts and does all its work for the channel layer and the payments module as before. Its check of R24 is `healthy`, with the state `none`. `bank-worker` runs its ticks of EOD, each of which ends at its first step, and says once at its start that the new core has no business date. | CL roadmap, section 7, row 6, and principle 13; ADR 0003 point 24 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **The fixture.** `Testing` gives a test database its first business date by the step of R10, through the ledger's public interface, as the module login, under the name `test-fixture`. The shared test database of a run has the first business date `2030-01-01`, in fast-forward, from the moment it is made, and no test closes a date on it or sets another. A fresh test database has no first business date unless the test asks for one, with a date and a mode. `Testing` also moves the business date of a fresh test database on by a number of days, and refuses to do so on the shared one. Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) it does that by a run of EOD for each day, under the EOD lock and with the steps that the hosts compose (its R29), so a date that the fixture closed has what one that a host closed has. A test of the ledger's own start and finish calls the two operations. The ledger currencies of a test database are CL3 R27's: the shared one has every currency, and a fresh one those that the test asks for together with a first business date. A test of the real calendar asks for a fresh database on the real calendar and controls the `TimeProvider`. The customers and the accounts that `Testing` gives a test are [CL2](cl2-customers-and-accounts.md) R18's. No fixture writes a row of the business date past the ledger. | ADR 0003 points 24, 28, 39 and 40; ADR 0002 points 27 to 29; ADR 0001 point 46 | Tests |
| R31 | **The check of the history.** `Testing` holds one check, written once, that a test runs on a database after its own assertions: the history is whole, as R8 says, the first row of the history is the first business date of the record, and the `closed` row of each date has the system time of the `open` row of the next. Every test of `Core.Ledger.Tests` that sets a first business date or closes a date runs it. The check of the runs of EOD stands beside it ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R30): a test that makes a run, or that moves a business date on by the fixture, runs that one too. With it run the check of the ledger, which reads the postings (ADR 0008 point 50; [CL3](cl3-the-gl-and-the-posting-engine.md) R28), and the check of the subledger, which reads the balance rows with the lines that name an account ([CL7](cl7-postings-to-an-account.md) R24). | CL roadmap, principle 8; ADR 0003 points 21 and 37 | Tests |
| R32 | **Tests of the lock wait for no amount of time.** A test that needs a transaction to stay open gives the run of R3 a function that waits for a signal of the test's own, and gives the signal when it has seen what it came for. It learns that another transaction waits for the business date lock from `sys.dm_tran_locks`, read as the administrator of the test server: a request for the lock's name in the test's database with the status `WAIT`. The only time that such a test lets pass is SQL Server's lock time-out, which it sets to 200 milliseconds for a test of a lock that is not granted, as the tests of CH2 R9 do. | ADR 0003 point 39; CL roadmap, section 7, row 10 | Tests |
| R33 | **The tests that start a host** give it `Bank__TimeZone`, with the value `Pacific/Auckland`: `Hosts.Tests`, and the bank under test of `Contract.Tests`. Nothing else of the contract tests changes, and the contract version is as CH left it. | CL roadmap, principle 13; CH3 R29 | Tests; contract tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R34 | **The local run.** The AppHost gives both hosts `Bank__TimeZone` with the value `Pacific/Auckland`, and gives neither an EOD start time nor an interval. It sets no first business date: after a reset the new core has none, and an operator sets it by the route of R26, in fast-forward unless the run is there to practise catch-up or a real consumer is connected (ADR 0003 points 28 and 30). The way from one calendar mode to the other is a reset. The AppHost gets no new port. | ADR 0003 points 24, 28 and 30; SK3 R17 and R19; CH2 R64 | By hand |
| R35 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how a local bank is given its first business date, how a business date is closed, what `core:business-date` says in `/health`, and that changing the calendar mode is a reset. [../guides/host-configuration.md](../guides/host-configuration.md) gets the three settings of R28. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the four requests by hand. `docs/operator-routes.md` gets what R26 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A use case that does not take the business date.** Nothing but review finds a use case of the new core that changes something without calling R13, or that takes another lock first. The architecture test cannot see either.
- **The history is whole by code.** A key keeps one row for a date and a state, and the rights keep a row from changing. That the dates run with no gap is kept by the two writes of R15 and R16, each under the lock in exclusive mode, and by the check of R31, not by a constraint.
- **A transaction that holds the lock for long.** A change of the new core that held its transaction open would hold up the start of a close, and behind it every other change, until SQL Server's lock time-out ends them. ADR 0002 point 38 keeps a transaction short, and nothing measures it.
- **The instant at which a date is due.** A use case reads the system time once, when it takes the business date. One that read it a moment before the date was due books on that date, though its transaction commits a moment after. The close waits for it, through the lock.
- **Two hosts with two EOD start times, or two time zones.** `bank-api` would refuse changes from another instant than the one at which `bank-worker` starts EOD. Nothing compares the settings of two hosts.
- **The machine's rules for the zone.** The rules of `Pacific/Auckland` come from the machine's time zone data. A machine with old data moves the clocks on another night than New Zealand does, and with the EOD start time `00:00` nobody would see it. CO1 says where the data on the VPS comes from.
- **A clock that is wrong.** On the real calendar a clock set days ahead closes business dates that cannot be opened again (ADR 0003, "What is left open").
- **Fast-forward where it must not be.** The route of R26 gives fast-forward to whoever asks for it by name, on any empty core, also on the VPS: no route exists in one environment and not in another (ADR 0007 point 4). What keeps the VPS on the real calendar is that its first business date is set in the cutover runbook, with the mode as a go/no-go check, and that the record never changes (ADR 0003 point 29). A local database in fast-forward that a real consumer is connected to is the fault of whoever set the run up (ADR 0003 point 30).
- **Many dates by hand.** Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) one request in fast-forward closes every date up to the one that it names, a year at most (its R8). Before it one request closed one date.
- **A request with no worker.** A close request stays `requested` while no `bank-worker` runs, and nothing but the read of R22 says so.
- **A read while a date closes.** Reads are answered whatever the state of the date. In CL1 a close writes nothing but its own rows, so a read sees nothing half done. What a read may rely on while the steps of a run write is [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R23.
- **The last date.** A business date is at most `9999-12-31`, and that date cannot be closed.

## Domain types

### In `Primitives`

| Type | Holds | Keeps |
|---|---|---|
| `BankTimeZone` | The rules of one time zone, found by its id | R1 |

### In `Platform`

| Type | Holds | Keeps |
|---|---|---|
| The lock that a transaction owns | A name and a mode, shared or exclusive | R2, R4 |
| The module transaction | One open connection of a module login, and one transaction on it | R3. Only the run that made it commits it or rolls it back. |

Neither is domain code.

### In `Core.Ledger`

In the namespace `MyBank.Core.Ledger.Domain`. They are given values and give values back, and reach no database and no clock but the instant that is handed to them (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The calendar mode | `RealCalendar` or `FastForward` | Written `realCalendar` and `fastForward`. |
| The state of the business date | `Open` or `Closing` | Written `open` and `closing`. A row of the history also has `closed`. |
| The EOD start time | A time of day | The form `HH:mm`, to the minute (R11). |
| Due | A business date, the EOD start time, the bank's time zone, an instant | R11: whether the date is due at the instant, and the instant at which it is due. |
| Taking business | Whether there is a business date, its state, the calendar mode, whether it is due | R12: yes, or the reason. |
| The days behind | A business date, the bank's time zone, an instant | The calendar date at the instant less the business date, in days. |
| Whether a first business date may be set | The date, the mode, the bank's time zone, an instant | R10: yes, or later than the calendar, with the calendar date. |
| What may follow a state | A row of the history and the next | R8: `closing` after `open` and `closed` after `closing`, of one date; `open` of the next calendar day after `closed`. |
| The state of a close request | `requested`, `done` or `refused`, and the reason | R18 |

The answers of the ledger's public operations are public types of `Core.Ledger`: what taking the business date gives (R13), the picture (R14), and what the step, the start, the finish, asking for a close and the read of a business date answer (R10, R15, R16, R19, R22). `Core.Accounts` and every later core project name them. The operations themselves reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

## Tables

All text is matched exactly, in the binary collation. No column has a default.

### `core.FirstBusinessDate`

One row at most, written once by the step (R10), and never changed or removed (R6).

| Column | Type | Null | Holds |
|---|---|---|---|
| `OneRow` | `tinyint` | No | Always 1. The primary key, `PK_FirstBusinessDate`: with the check it lets the table hold one row. |
| `BusinessDate` | `date` | No | The first business date. |
| `CalendarMode` | `nvarchar(12)` | No | `realCalendar` or `fastForward`. |
| `SetBy` | `nvarchar(35)` | No | The name of who ran the step: an operator's name, or the name of a fixture or of a part of the bank. |
| `SetAt` | `datetimeoffset` | No | The system time at which the row was written. |

### `core.BusinessDateChange`

The history: one row for each change of the business date's state. Written once (R6).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BusinessDate` | `date` | No | The business date whose state changed. |
| `State` | `nvarchar(7)` | No | `open`, `closing` or `closed`. With `BusinessDate` the primary key, `PK_BusinessDateChange`. |
| `ChangedAt` | `datetimeoffset` | No | The system time of the change. It decides no order (R8). |

### `core.BusinessDateCloseRequest`

One row for each business date that an operator asked to close. Its first three columns are written once. Its state changes once (R18).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BusinessDate` | `date` | No | The business date to close. The primary key, `PK_BusinessDateCloseRequest`. |
| `RequestedBy` | `nvarchar(35)` | No | The operator's name. |
| `RequestedAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `State` | `nvarchar(9)` | No | `requested`, `done` or `refused`. |
| `RefusalReason` | `nvarchar(6)` | Yes | `notDue`. There exactly when the state is `refused`. |
| `EndedAt` | `datetimeoffset` | Yes | The system time at which the request became `done` or `refused`. Null while it is `requested`. |

### The script

```sql
-- owner: Core.Ledger
-- The new core's business date: the first business date with the calendar mode, the history of the
-- business date, and the requests to close a business date (CL1).

CREATE TABLE core.FirstBusinessDate
(
    OneRow tinyint NOT NULL,
    BusinessDate date NOT NULL,
    CalendarMode nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetAt datetimeoffset NOT NULL,
    CONSTRAINT PK_FirstBusinessDate PRIMARY KEY (OneRow),
    CONSTRAINT CK_FirstBusinessDate_OneRow CHECK (OneRow = 1),
    CONSTRAINT CK_FirstBusinessDate_CalendarMode CHECK (CalendarMode IN (N'realCalendar', N'fastForward')),
    CONSTRAINT CK_FirstBusinessDate_SetBy CHECK (DATALENGTH(SetBy) > 0)
);

CREATE TABLE core.BusinessDateChange
(
    BusinessDate date NOT NULL,
    State nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ChangedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BusinessDateChange PRIMARY KEY (BusinessDate, State),
    CONSTRAINT CK_BusinessDateChange_State CHECK (State IN (N'open', N'closing', N'closed'))
);

CREATE TABLE core.BusinessDateCloseRequest
(
    BusinessDate date NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    State nvarchar(9) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RefusalReason nvarchar(6) COLLATE Latin1_General_100_BIN2 NULL,
    EndedAt datetimeoffset NULL,
    CONSTRAINT PK_BusinessDateCloseRequest PRIMARY KEY (BusinessDate),
    CONSTRAINT CK_BusinessDateCloseRequest_RequestedBy CHECK (DATALENGTH(RequestedBy) > 0),
    CONSTRAINT CK_BusinessDateCloseRequest_State CHECK (
        (State = N'requested' AND RefusalReason IS NULL AND EndedAt IS NULL)
        OR (State = N'done' AND RefusalReason IS NULL AND EndedAt IS NOT NULL)
        OR (State = N'refused' AND RefusalReason IS NOT NULL AND RefusalReason = N'notDue' AND EndedAt IS NOT NULL))
);

DENY UPDATE, DELETE ON core.FirstBusinessDate TO core_module;
DENY UPDATE, DELETE ON core.BusinessDateChange TO core_module;
DENY DELETE ON core.BusinessDateCloseRequest TO core_module;
```

The business date is read from `core.BusinessDateChange` by its primary key: the rows of the greatest `BusinessDate`. No other index is needed. No foreign key joins the three tables: the request of a date and the rows of that date are written by different use cases, and a request may be recorded before its date has a `closing` row.

## Routes and wire shapes

CL1 adds no route to the outward contract, and changes nothing under `docs/contracts/`.

### The health check

A host that composes `Core.Ledger` has the check `core:business-date`, after the three database checks. In a host with no backend, in fast-forward:

```json
{
  "status": "healthy",
  "checks": [
    { "name": "database:core", "status": "healthy" },
    { "name": "database:channels", "status": "healthy" },
    { "name": "database:payments", "status": "healthy" },
    { "name": "core:business-date", "status": "healthy", "state": "open", "businessDate": "2026-11-03", "calendarMode": "fastForward" },
    { "name": "core:books", "status": "healthy", "books": "notProved" },
    { "name": "core:eod", "status": "healthy", "run": "notUnderWay" },
    { "name": "channels:feeds", "status": "healthy", "feeds": "0", "stopped": "0", "unchecked": "0" },
    { "name": "payments:waiting", "status": "healthy", "instructions": "0", "recalls": "0", "clearingBookings": "0" }
  ]
}
```

`core:books` is the check of [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R14 and `core:eod` that of [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R25, which say what they hold.

| The new core | The check |
|---|---|
| Has no business date | `healthy`, `"state": "none"`, and no other field |
| In fast-forward, open | `healthy`, `state`, `businessDate` and `calendarMode` |
| On the real calendar, open and not due | `healthy`, with `"due": "false"` and `"daysBehind": "0"` as well. With an EOD start time after `00:00`, `daysBehind` is `1` from midnight until the date is due. |
| On the real calendar, open and due | `degraded`, with `"due": "true"` and the days behind |
| Closing, in either mode | `degraded`, `"state": "closing"` |
| The store did not answer in 5 seconds | `unhealthy`, and no field |

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" from the store (R4, CH2 R9), each of the four answers `503`, `unavailable`.

**Setting the first business date.**

```
POST /operator/core/first-business-date
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "firstBusinessDate": "2026-11-01", "calendarMode": "fastForward" }
```

| Field | Holds |
|---|---|
| `firstBusinessDate` | A string that must be there: a date, `yyyy-MM-dd`. |
| `calendarMode` | A string that may be left out: `realCalendar` or `fastForward`. Left out, it is the real calendar. |

| The step answers | The route answers |
|---|---|
| Set | `200`, `{ "outcome": "set", "firstBusinessDate": "2026-11-01", "calendarMode": "fastForward" }` |
| Already set | `200`, `{ "outcome": "alreadySet", "firstBusinessDate": "2026-11-01", "calendarMode": "fastForward" }`. A repeat gets this. |
| Set otherwise | `200`, `{ "outcome": "setOtherwise", "firstBusinessDate": "2026-11-01", "calendarMode": "fastForward" }`, with what the record holds |
| Later than the calendar | `200`, `{ "outcome": "laterThanCalendar", "calendarDate": "2026-12-24" }`, with the calendar date in the bank's time zone |
| Text that is no date, or no calendar mode | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading the business date.**

```
GET /operator/core/business-date
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "state": "open",
  "businessDate": "2026-12-24",
  "calendarMode": "realCalendar",
  "firstBusinessDate": "2026-12-21",
  "setBy": "local",
  "setDateTime": "2026-12-23T22:15:02Z",
  "openedDateTime": "2026-12-23T22:15:13Z",
  "takingBusiness": true,
  "due": false,
  "dueDateTime": "2026-12-24T11:00:00Z",
  "daysBehind": 0
}
```

| Field | Holds |
|---|---|
| `state` | `none`, `open` or `closing`. With `none`, the result has `state` and `takingBusiness` and nothing else. |
| `businessDate`, `calendarMode` | The business date, and `realCalendar` or `fastForward`. |
| `firstBusinessDate`, `setBy`, `setDateTime` | The first business date record: the date, who set it, and when, as ADR 0006 point 54 writes an instant. |
| `openedDateTime`, `closingSinceDateTime` | The system times of the business date's rows. The second is left out while the date is open. |
| `takingBusiness` | `true` or `false`. |
| `notTakingBusinessReason` | `closing` or `due`. Left out when `takingBusiness` is `true`, and when `state` is `none`, which says why. |
| `due`, `dueDateTime`, `daysBehind` | On the real calendar only: whether the business date is due, the instant at which it is or was due, and the number of days by which it is behind the calendar date. |

**Asking for a close.**

```
POST /operator/core/closed-business-dates
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "businessDate": "2026-11-01" }
```

| The use case answers | The route answers |
|---|---|
| Recorded | `200`, `{ "outcome": "recorded" }` |
| Already requested | `200`, `{ "outcome": "alreadyRequested" }`. A repeat gets this, until the date has closed. |
| Already closed | `200`, `{ "outcome": "alreadyClosed" }` |
| Not the business date, on the real calendar | `200`, `{ "outcome": "notTheBusinessDate", "businessDate": "2026-11-02" }`, with the business date |
| Too far ahead, in fast-forward ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R8) | `200`, `{ "outcome": "tooFarAhead", "businessDate": "2026-11-02", "latestBusinessDate": "2027-11-03" }`, with the business date and the latest date that a request may name |
| No business date | `200`, `{ "outcome": "noBusinessDate" }` |
| Text that is no date | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading a business date, and what became of its close request.**

```
GET /operator/core/closed-business-dates/2026-11-01
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "businessDate": "2026-11-01",
  "state": "closed",
  "openedDateTime": "2026-12-24T01:02:03Z",
  "closingSinceDateTime": "2026-12-24T01:05:10Z",
  "closedDateTime": "2026-12-24T01:05:10Z",
  "closeRequest": {
    "state": "done",
    "requestedBy": "local",
    "requestedDateTime": "2026-12-24T01:05:04Z",
    "endedDateTime": "2026-12-24T01:05:10Z"
  }
}
```

| Field | Holds |
|---|---|
| `businessDate`, in the path and in the result | A date, `yyyy-MM-dd`. |
| `state` | `open`, `closing` or `closed`. |
| `openedDateTime`, `closingSinceDateTime`, `closedDateTime` | The system times of the date's rows. Each is left out until the date has the row. |
| `closeRequest` | Left out when nobody asked. `state` is `requested`, `done` or `refused`. `reason` is there when it is `refused`, and is `notDue`. `endedDateTime` is left out while it is `requested`. |

| The read answers | The route answers |
|---|---|
| The date | `200`, as above |
| Unknown business date | `200`, `{ "outcome": "unknownBusinessDate" }` |
| A value in the path that is no date | `400`, `invalidRequest`, with a `detail` that names it |

So an operator moves a local bank on by one day in two requests: the close, and a read of the business date.

### Configuration

What CL1 adds to both hosts:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Bank:TimeZone` | `Bank__TimeZone` | The id of the bank's time zone: `Pacific/Auckland` (R28). | The host does not start. |
| `Core:Eod:StartTime` | `Core__Eod__StartTime` | The EOD start time, `HH:mm` (R11, R28). | `00:00` |

What CL1 adds to `bank-worker`:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Core:Eod:Interval` | `Core__Eod__Interval` | The wait between two ticks of EOD (R20, R28). | `00:00:10` |

## Test list

Tests are in these projects.

- `Primitives.Tests`: `BankTimeZone`, with no database.
- `Platform.Tests`: the lock in its two modes, and the module transaction, against a test database. Where one needs a table it uses `channels.Feed`, connected as `mybank_channels`, as the tests of CH2 R9 do, with two small `DbContext`s of the test's own that both map it.
- `Core.Ledger.Tests`, new: the domain code, with no database; the operations and use cases of the ledger and a tick of EOD, each against a fresh test database unless the test only reads the shared one, with a `TimeProvider` that the test controls; and the operator routes, with the table of `Core.Ledger` in the operator frame.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script and the model; the references.
- `Testing.Tests`: the fixture and the check of the history.
- `ServiceDefaults.Tests`, `Hosts.Tests`, `Contract.Tests`: the order of the checks, what the hosts compose and read, and that the contract tests pass as they did.

Unless a test says otherwise: "the zone" is `Pacific/Auckland`; the EOD start time is `00:00`; "a core in fast-forward" is a fresh test database whose first business date is `2027-03-01`; and "a core on the real calendar" is a fresh test database whose first business date is `2027-03-01`, set while the test's clock stands at `2027-03-01T02:00:00Z`, which is 15:00 on that day in the zone.

### R1 `BankTimeZone`

- `Pacific/Auckland` makes a zone. The empty text and `Pacific/Nowhere` make none.
- `00:00` on 2027-01-02 is `2027-01-01T11:00:00Z`, and `00:00` on 2027-07-02 is `2027-07-01T12:00:00Z`.
- **A time that occurs twice.** `02:30` on 2027-04-04 is `2027-04-03T13:30:00Z`, its first occurrence, and not `14:30:00Z`.
- **A time that does not occur.** `02:30` on 2027-09-26 is `2027-09-25T14:00:00Z`, the first instant after the gap, and so is `02:00`. `01:59` on that date is `2027-09-25T13:59:00Z`, and `03:00` is `2027-09-25T14:00:00Z`.
- The calendar date at `2027-01-01T10:59:59Z` is 2027-01-01, and at `2027-01-01T11:00:00Z` it is 2027-01-02.
- An instant that is given with the offset `+13:00` gives the same as the same instant with offset zero.
- No public member of `BankTimeZone` takes a `TimeProvider` or names `BusinessDate`: read by reflection.

### R2, R4 The lock

In `Platform.Tests`:

- Two transactions take one lock in shared mode, and both hold it at once.
- **Exclusive waits for shared.** A transaction of the test holds the lock in shared mode. A second asks for it in exclusive mode: `sys.dm_tran_locks` shows its request as waiting. The test commits the first, and the second is granted.
- **Shared waits behind exclusive.** With the first still holding and the second waiting, a third asks in shared mode, and is shown as waiting too. When the first has committed, the second is granted. When the second has committed, the third is granted.
- A lock that is asked for with a wait of 100 milliseconds while another holds it in exclusive mode answers "not granted", and the transaction goes on.
- **A lock that is not granted.** A transaction of the test holds the lock in exclusive mode. A use case that asks for it in shared mode with no wait of its own, on a connection with a lock time-out of 200 milliseconds, is run three times and then gives "try again later". The same, and the test lets go after the first run: the use case ends well on its second.
- A lock is let go when its transaction rolls back: the next request for it is granted at once.

### R3 The module transaction

In `Platform.Tests`, with two `DbContext` types of the test's own:

- A row that the first context wrote in a module transaction is read by the second context in it, before anything has committed, and is not read by a context outside it.
- Both contexts report one session id and one transaction id.
- When the function ends, both writes are there. When it throws after both writes, neither is, and the exception reaches the caller.
- Disposing a context in the middle of the function leaves the transaction open: a third context made after it reads what the first wrote.
- A function that lost a deadlock on its first run and succeeded on its second left its rows once, and was given a fresh module transaction for the second run.
- The connection of a module transaction has the lock time-out of CH2 R6.

### R5 to R7 The script, the rights and the model

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `LedgerDbContext` agrees with the database, and its project owns the three tables (CH2 R13).

In `Core.Ledger.Tests`, as `mybank_core`:

- A first business date record, a row of the history and a close request are inserted.
- An `UPDATE` and a `DELETE` of the record are refused with SQL Server's error 229. So are both on the row of the history. A `DELETE` of the close request is refused, and an `UPDATE` that makes it `done` succeeds.
- A second record with `OneRow` 1 is refused, and so is one with `OneRow` 2.
- A second `open` row for one date is refused. A row with the state `Open` is refused.
- A close request that is `refused` with no reason is refused, and so are one that is `done` with a reason, one that is `requested` with an `EndedAt`, and a second request for one date.
- As `mybank_channels`: a `SELECT` from `core.BusinessDateChange` is refused.

### R8, R10 The first business date

- **Set.** On a fresh database the step with 2027-03-01 and fast-forward answers set. The record holds the date, the mode, the name and the test's instant, and the history holds one row, 2027-03-01 `open`, with the same instant.
- The same again answers already set, and nothing is written. With 2027-03-02 it answers set otherwise, with 2027-03-01 and `fastForward`. With the real calendar it answers the same.
- With no mode named, the record holds `realCalendar`.
- **Later than the calendar.** With the clock at `2027-03-01T10:59:00Z`, which is 23:59 on 2027-03-01 in the zone, the real calendar takes 2027-03-01 and refuses 2027-03-02 with the calendar date 2027-03-01. A minute later it takes 2027-03-02.
- The real calendar takes 2020-01-01. Fast-forward takes 2030-01-01 with the clock at any instant.
- **Two at once.** Two steps with two dates, begun together: one answers set, the other set otherwise, and there is one record.
- A step that is rolled back after its two writes leaves neither.

### R11, R12 Due, and taking business

Domain code, with no database:

- 2027-03-01 is not due at `2027-03-01T10:59:59Z` and is due at `2027-03-01T11:00:00Z`, the midnight that ends it in the zone.
- With the EOD start time `02:30`: 2027-04-03 is due from `2027-04-03T13:30:00Z`, and 2027-09-25 is due from `2027-09-25T14:00:00Z`.
- In fast-forward 2027-03-01 is not due at `2099-01-01T00:00:00Z`.
- `24:00`, `2:30`, `02:30:00` and the empty text make no EOD start time.
- Taking business: no business date gives `noBusinessDate`; a closing date gives `closing`, also when it is due; an open date that is due gives `due`; an open date in fast-forward takes business, and so does one on the real calendar that is not due.
- The days behind: 0 on the calendar date of the business date, and 3 three days later.

### R9, R13, R14 Taking the business date, and the picture

- On a core in fast-forward, a use case that takes the business date is given 2027-03-01.
- On a fresh database with no first business date it is told not taking business, `noBusinessDate`, with no date.
- On a core on the real calendar: with the clock at `2027-03-01T10:59:59Z` it is given 2027-03-01. With the clock at `2027-03-01T11:00:00Z` it is told `due`, with 2027-03-01, though no close has started.
- **Changes share the lock.** Two use cases that have each taken the business date are held open by the test at once (R32). Neither waited.
- **A lock that is not granted.** A transaction of the test holds the business date lock in exclusive mode. A use case that takes the business date, with a lock time-out of 200 milliseconds, gives "try again later" after three runs.
- The operation has no parameter that is a date: read by reflection.
- The picture of a core in fast-forward gives 2027-03-01, open, `fastForward`, the record, taking business, and nothing of due. On a fresh database it gives no business date, and not taking business.
- The picture on the real calendar: with the clock two days and one minute after the first business date became due, it gives due, the instant at which it became due, and 3 days behind.

### R15 to R17, R32 A close, and the lock

- **In fast-forward.** A start of 2027-03-01 answers started, and its finish closed, with 2027-03-02. The history has four rows: 2027-03-01 `open`, `closing` and `closed`, and 2027-03-02 `open`, the last two with one instant. The picture gives 2027-03-02, open, taking business. The check of R31 passes.
- Ten closes one after the other end at 2027-03-11, and the check passes.
- A start and a finish of 2027-03-01 again answer already closed. Those of 2027-03-05 answer not the business date, with 2027-03-02. On a fresh database with no first business date both answer no business date. None of them writes a row.
- **A stop between the two transactions.** After a start alone: the picture gives 2027-03-01, closing, not taking business, and a use case that takes the business date is told `closing`. A second start answers already closing. A finish of 2027-03-01 then answers closed.
- A finish of an open date answers not closing, and writes nothing.
- **On the real calendar.** With the clock at `2027-03-01T10:59:59Z` a start of 2027-03-01 answers not due, and writes nothing. With the clock at `2027-03-01T11:00:00Z` it answers started, and the date is finished. A start of 2027-03-02 at that instant answers not due.
- **Two closes at once.** Two starts of one date, begun together: one answers started, the other already closing. Then two finishes: one answers closed, the other already closed. The history has one `closing` row and one `closed` row for the date, and one `open` row for the next.
- **A close waits for a change in flight.** A use case that has taken the business date is held open by the test. A start of a close is begun, and `sys.dm_tran_locks` shows its request for `MyBank.Core.BusinessDate` as waiting. The picture still says open. The test lets the use case end, and the start answers started.
- **A change that arrives meanwhile waits for the close, and is refused.** With the first use case held and the start waiting, a second use case asks for the business date, and is shown as waiting. The test lets the first end. The start answers started, and the second is told `closing`.
- **A close that cannot get the lock.** A transaction of the test holds the business date lock in shared mode. A start with a lock time-out of 200 milliseconds gives "try again later" after three runs, as a finish does, and the date is open.

### R18, R19, R21, R22 Close requests

- **Recorded.** On a core in fast-forward a request for 2027-03-01 by `local` answers recorded. The row is `requested`, with the name and the instant.
- The same again answers already requested, also under another operator's name, and the row is as it was.
- A request for 2027-02-28 answers already closed, and one for 2027-03-02 not the business date, with 2027-03-01. On a database with no first business date it answers no business date. None writes a row.
- A request is recorded after a start alone, while the date is closing, and on the real calendar while the date is due.
- **Two at once.** Two requests for one date, begun together: one answers recorded, the other already requested, and there is one row.
- The read of 2027-03-01 gives `open` and the request as `requested`. After a close it gives `closed`, with three instants, and the request still as `requested`: a tick of EOD ends it (R20). The read of 2027-03-02 then gives `open`, with no request. The read of 2027-03-09 and of 2027-02-28 answers unknown business date.

### R20, R21, R23 EOD

A tick is run by the test, against a fresh database, with the test's clock.

- **Fast-forward, with a request.** After a request for 2027-03-01, one tick leaves the business date at 2027-03-02, open, and the request `done`, with the instant at which it ended. The counter went up by 1. The tick closed one date and no more.
- A request whose date a test closed through the ledger is `done` after the next tick.
- **Fast-forward, with none.** A tick on a core with no request changes nothing, however far the clock is moved on.
- **A core with no business date.** A tick changes nothing and logs nothing above `Information`.
- **A date that is closing.** After a start alone, one tick finishes it, with no request.
- **The real calendar, not due.** A tick changes nothing. With a request for the business date, it leaves the request `refused`, `notDue`, and the date open.
- **The real calendar, due.** With the clock at the instant the date is due, one tick closes it, and no more.
- **Catch-up.** With the clock four days and one hour after the first business date became due, one tick closes five dates, in order, and ends at a date that is not due. The history has five dates with three rows and one with an `open` row, and the check of R31 passes. One entry of level `Warning` names the days behind.
- **A refused request stays refused.** A request that was refused `notDue` is still `refused` after its date was due and closed.
- **Two workers.** Two ticks at once on one database, with a request, close one date.
- A tick whose close gives "try again later", because the test holds the lock in exclusive mode with a lock time-out of 200 milliseconds, logs one entry of level `Warning` and changes nothing. The next tick closes the date.
- **A failure after the host was asked to stop.** EOD runs in a small host of the test's. On the real calendar with a date that is due, the test holds the business date lock, so that the close waits; asks the host to stop; takes from the module login the right to read the history; and lets the lock go. The host stops, the work of EOD ended with no fault, and the log has one entry of level `Error`, that of a tick that failed. No date closed.
- The three gauges hold the date as `20270302`, 1, and on the real calendar the days behind.
- No entry of the log holds a connection string.

### R24 The health check

In `Core.Ledger.Tests`, with the check made as a host makes it:

- No business date: `healthy`, with `state` `none` and no other field.
- Fast-forward, open: `healthy`, with `state`, `businessDate` and `calendarMode`, and neither `due` nor `daysBehind`.
- The real calendar: `healthy` with `due` `false` and `daysBehind` `0` before the date is due; `degraded` with `due` `true` and `daysBehind` `1` from that instant; and `daysBehind` `3` two days after it.
- After a start alone: `degraded`, with `state` `closing`.
- With a connection string to a server that does not answer: `unhealthy`.

In `ServiceDefaults.Tests`: a degraded check of a module leaves `/health` at `200`, as before.

### R25, R26 The operator routes

In `Core.Ledger.Tests`, with the table of `Core.Ledger` in the operator frame:

- `POST /operator/core/first-business-date` answers `set`, then `alreadySet`, then `setOtherwise` for another date and for the other mode, each with the date and the mode that the record holds. With no `calendarMode` on a fresh database it answers `set` with `realCalendar`. On the real calendar with the date `9999-12-31` it answers `laterThanCalendar`.
- It answers `400` for `2026-11-1`, for `2026-02-30`, for a `calendarMode` of `fast`, for a body with a field `date`, and for a body with no `firstBusinessDate`. Nothing is written.
- `GET /operator/core/business-date` gives `none` with `takingBusiness` `false` on a fresh database; the fields of "Routes and wire shapes" in fast-forward, with no `due`; and `due`, `dueDateTime` and `daysBehind` on the real calendar.
- `POST /operator/core/closed-business-dates` answers `recorded`, `alreadyRequested`, `alreadyClosed`, `notTheBusinessDate` with the business date, `tooFarAhead` with it and with the latest date that a request may name, and `noBusinessDate`.
- `GET /operator/core/closed-business-dates/{businessDate}` answers `found`, with and without `closeRequest`, and with `reason` for a refused one; `unknownBusinessDate`; and `400` for `2026-11-1`.
- Each `POST` leaves the operator's name in the row that it wrote.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`.

### R27 to R29, R33 The hosts

In `Hosts.Tests`:

- Each host with no `Bank__TimeZone`, and with `Pacific/Nowhere`, exits with `2`, and what it wrote names the variable. So does each with `Core__Eod__StartTime` of `24:00` and of `midnight`, and `bank-worker` with `Core__Eod__Interval` of `00:00:00`. `bank-api` starts with `Core__Eod__Interval` of `soon`: it does not read it.
- **A new core that was never started.** Both hosts start on a database with no first business date. `/health` of each has `core:business-date` after `database:payments`, `healthy`, with `state` `none`, and the whole answer is what it was before. `bank-worker` said once that the new core has no business date.
- **End to end, in fast-forward.** With `Core__Eod__Interval` of `00:00:01`: the first business date 2027-03-01 is set at the operator listener of `bank-api`. `/health` of both hosts gives 2027-03-01, `open`, `fastForward`. A close of 2027-03-01 is asked for. Within a few ticks the read of the business date gives 2027-03-02, and the read of 2027-03-01 gives `closed` with the request `done`.
- **The hosts stop and start.** Both hosts are stopped and started on the same database: the business date and its state are as they were, and no date closed meanwhile.
- **`bank-api` closes nothing.** With no `bank-worker` running, a close request stays `requested`.
- At the contract's address each of the four paths answers `404` with no body.

In `Contract.Tests`: every contract test passes as it did, with the bank under test given `Bank__TimeZone`.

In `Architecture.Tests`, by the tests that are there: `Core.Ledger`, `BankApi`, `BankWorker` and their references keep the allow-list (SK1 R7), and the code of `Core.Ledger` keeps SK4 and CH2 R14 and R15.

### R30, R31 The fixture and the check

In `Testing.Tests`:

- The shared test database has the first business date 2030-01-01, in fast-forward, set by `test-fixture`. Asked for twice, it is the same database with the same record.
- A fresh database has no record. Asked for with 2027-03-01 on the real calendar, it has that record.
- Moving a fresh database on by 3 days leaves the business date three days later, and the check passes. Asked of the shared database, it throws.
- **The check finds what is wrong.** On databases whose history the test wrote itself, as the owner login: a date with no `closing` row between `open` and `closed`, a gap of one day, a `closed` row on the latest date, a first row that is not the record's date, and a `closed` and a next `open` with two instants each fail the check, with a message that names the date.

### R34, R35

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running:

1. `dotnet run --project src/AppHost -- --reset` starts the bank. `/health` of both hosts has `core:business-date`, `healthy`, with the state `none`. The request of "Reading the business date" answers `none`.
2. The request of "Setting the first business date", with `2026-11-01` and `fastForward`, answers `set`. Sent again, it answers `alreadySet`. With `2026-11-02` it answers `setOtherwise`, and so it does with `realCalendar`.
3. `/health` of both hosts gives `2026-11-01`, `open`, `fastForward`.
4. The request of "Asking for a close", with `2026-11-01`, answers `recorded`. Within twenty seconds the read of the business date gives `2026-11-02`, open, and the read of `2026-11-01` gives `closed`, with a close request that is `done`.
5. The close of `2026-11-01` again answers `alreadyClosed`. A close of `2026-11-09` answers `notTheBusinessDate`, with `2026-11-02`.
6. Three more dates are closed, one request each.
7. The AppHost is stopped and started without `--reset`. The business date is `2026-11-05`, open, as it was.
8. The AppHost is started with `--reset`. The request of step 2 with the day after the New Zealand date and no `calendarMode` answers `laterThanCalendar`, and the business date still reads `none`. With the day three days before the New Zealand date it answers `set`, with `realCalendar`. Within twenty seconds the business date is the New Zealand date, `due` is `false` and `daysBehind` is `0`, and the log of `bank-worker` has one warning that names the days behind. A close of that date answers `recorded`, and within twenty seconds its read gives the request as `refused`, `notDue`.
9. The AppHost is started with `--reset` once more, and the first business date is set in fast-forward, as the local run is kept.
10. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The bank's time zone** (R1). Red, then green.
2. **A lock in shared mode, and a lock that is not granted** (R2, R4). CH2 R9 changes here. Red, then green.
3. **The module transaction** (R3). Red, then green.
4. **The tables of the business date and their rights** (R5 to R7). `Core.Ledger` gets its references and its `DbContext`, and `Core.Ledger.Tests` is created. The red commit has the script without its three `DENY` lines and without the check on the state of a close request, the model, and the tests of the database, which fail because an update of the first business date record succeeds and a request that is refused with no reason is taken. The green commit adds them.
5. **Setting the first business date** (R8, R10, and R23 for it). Red, then green.
6. **The fixture that sets it, and the check of the history** (R30, R31). `Testing` references `Core.Ledger`. Red, then green.
7. **Due, taking business, taking the business date, and the picture** (R9, R11 to R14). Red, then green.
8. **A close** (R15 to R17 and R32, and R23 for it). The fixture moves a business date on (R30). Red, then green.
9. **Close requests** (R18, R19, R22). Red, then green.
10. **EOD** (R20, R21, and R23 for it). Red, then green. Before it, as a refactor of its own: what clearing and intake use to wait for the host's start and to end their work moves to `Platform`, unchanged.
11. **The health check** (R24). Red, then green.
12. **The operator routes of `Core.Ledger`** (R25, R26). The table, and `docs/operator-routes.md`. Red, then green.
13. **The hosts compose the new core** (R27 to R29, R33). Both hosts reference `Core.Ledger`, read the three settings, and are given the time zone by `Hosts.Tests`, by the bank under test and by the AppHost (R34). SK3 R7 changes here. The red commit has the tests of `Hosts.Tests`, which fail because a host starts with no time zone and has no check `core:business-date`.
14. **Wiring: how to work** (R34, R35). The guides, and the ten steps shown by hand.

Packages used: none that the projects do not have.

CL1 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "First business date", "Taking business", "Close request" and "Module transaction". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, rows 6 to 10: what this spec proposes. Section 8, and the tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Points 11 to 13: the bank's time zone is built, as the setting `Bank:TimeZone` and the type `BankTimeZone`, which gives and takes a calendar date and never a business date (R1, R28). Point 24: locally the step is run by an operator route, and a core without a first business date starts, reports `none` and takes no business (R10, R12, R26, R29). Point 26: the setting of the EOD start time (R28). Points 31 and 38, and "What is left open": CL1 builds the look in `bank-worker`, with the setting `Core:Eod:Interval`, so the real calendar can be used from CL1 on; in fast-forward a close is asked for by an operator route, and EOD carries it out (R19, R20). Point 22: a lock that is not granted is told by the answer of `sp_getapplock`, and later changes wait behind a waiting change of state, as tried (R4). Point 41: the new core's business date is reported by a health check of its own in both hosts, whatever the backend in use, and its gauges by `bank-worker` alone (R23, R24). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 5: `Core.Ledger` uses the ASP.NET Core framework for its hosted work, its health check and its logging. Point 21: the plumbing as built, the module transaction (R3). Point 46: `Testing` gives a test database its first business date and holds the check of the history, and references `Core.Ledger` for both (R30, R31). |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: the first tables of `core` that are written once (R6). Point 24: the module transaction (R3). Point 42: an application lock that is not granted, or whose transaction lost a deadlock while it waited, runs the use case again (R4). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Points 31 and 34 to 36, as first used by the new core: a request to close is harmless by what it asks for, with the business date as its key; a request for a date that is not the business date is answered with a no and records nothing; on the real calendar it is recorded, taken up and refused (R19 to R21). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, rows 6 to 10, as decided. The tracking table. "Current work". |
| Step 2 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R9: a lock of R2 that is not granted runs the use case again (R4). |
| Step 12 | [../operator-routes.md](../operator-routes.md) | The four routes of R26, each with its `curl` request. |
| Step 13 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R7, and its wire shape: the check `core:business-date`, and its place in the order (R24). R11: the settings of R28. |
| Step 13 | [ch5-simulated-clearing.md](ch5-simulated-clearing.md) | R20: from CL1 on the bank's time zone is configuration and a type; a settlement window at a time of day still waits for a backend on the real calendar. |
| Step 13, step 14 | [../guides/host-configuration.md](../guides/host-configuration.md), [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R35 lists. The settings come with step 13, since a host no longer starts without the time zone. |
| When CL1 lands | [../glossary.md](../glossary.md) | The rows of "Time", as built: "Business date", "Clock", "Bank's time zone", "EOD", "Business date lock", "Closing", "Calendar mode", "Due", "EOD start time", "Catch-up" and "Fast-forward". |
| When CL1 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. What the full run of the tests costs, for section 7, row 26. |
