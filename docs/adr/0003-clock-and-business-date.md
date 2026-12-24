---
title: Clock and business date
status: accepted
language: en
created: 2026-12-17
updated: 2026-12-24
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
---

# Clock and business date

## Context

The bank lives in two kinds of time. The system time is the instant on the server's clock. The business date is the day whose books are open. Interest, value dates and EOD count in business dates. Timestamps and time-outs count in system time.

Five things were agreed before this ADR (see [../overview.md](../overview.md), sections 4.3 and 4.4): business code never reads the system clock; the business date follows the New Zealand calendar and moves only when EOD closes a day; it is fast-forwarded in tests and local runs and follows the real calendar on the VPS; EOD catches up after an outage, one run for each missed business date, in order; and a value date on the outward contract is a bank business date with no time-zone conversion.

Seven facts shape the decision:

- **Interest is worked out day by day, and a test of it needs hundreds of days.** Nobody can wait for them. The bank's day therefore cannot be the server's day.
- **Machines stop.** A home computer and a small VPS both do. When the bank comes back, each missed day must be closed, in order, as if it had been closed on time.
- **A business date that has passed cannot be taken back.** The ledger only appends, so postings booked on a date stay booked on it. A database that has been fast-forwarded is ahead of the calendar for good. Whether a database may be fast-forwarded is therefore a fact about its data, not a setting of a program.
- **A posting must know its date in its own transaction.** If the date were read first and the posting written later, EOD could start in between, and the posting would land on a day that is already being closed. A transaction never spans two module schemas (ADR 0001 point 35), so the date a posting reads must be in the `core` module schema.
- **There are two cores.** Fineract has a business date of its own, moved by its own jobs. The channel layer and the payments module stay when the core behind them is replaced, and they may not read a core's tables (ADR 0001 point 34). So the business date cannot be one value that the whole process shares.
- **New Zealand is 12 or 13 hours ahead of UTC, and has daylight saving.** For half of every day the New Zealand date and the UTC date differ. A consumer reads a value date as a plain date.
- **The VPS is treated as production** ([../overview.md](../overview.md), section 4.7), and its database is on an instance shared with other systems (ADR 0002 point 5). A mistake with the business date there cannot be reset away, and EOD competes with the other systems' work.

This ADR settles the two kinds of time and how code reads each; the types for dates and instants, in code and in the database; the bank's time zone; whether a non-working day is a business date; which part of the system keeps the business date; how it moves, and what the bank accepts while it moves; what starts EOD on the real calendar, and when; how catch-up works; and how fast-forward is allowed, and how it is made impossible on the VPS.

It does not settle the steps of EOD or how a run is resumed (PE3), the rules for a posting's value date (CL3, CL4), any calendar of working days (PE1, CH5), how a date is written on the wire (ADR 0006), how long an idempotency record is kept (ADR 0005), the EOD start time on the VPS (CO1), or how Fineract keeps its business date (LG4, LG6).

## Decision

### Two kinds of time

1. The bank has two kinds of time, and code keeps them apart.
   - The **system time** is an instant, in UTC. It says when something happened on the machine.
   - The **business date** is a calendar date, with no time of day and no time zone. It says which day's books something belongs to.
2. Neither is worked out from the other. No booking date, value date or other business date is ever taken from the system time. The two meet in one place only: the rule that says when a business date is due (point 26).
3. A rule about the bank's business counts in business dates: interest, a term, dormancy, a statement period. A rule about the mechanics of a call counts in system time: a time-out, the delay before a retry, a timestamp. A spec that sets a period says which of the two it counts in.
4. System time never decides order. Which of two records came first is told by a number that the owning module gives them (a sequence number, for example), never by a timestamp. A server's clock can be set back.
5. "The clock" is the name for the two things through which business code reads time: `TimeProvider` for the system time (point 6), and the core that keeps it for the business date (points 16 and 20). They are not one interface, because the business date is not a reading of a clock. It is data of a core, and it is read in a transaction.

### System time

6. Business code reads the system time only through .NET's `TimeProvider`, which is handed to it. Delays, timers and time-outs in business code go through the same `TimeProvider`. A host, or the migration tool, registers `TimeProvider.System` when it composes its modules (ADR 0001 point 24). That is the only place where business code is given the operating system's clock.
7. The architecture test checks point 6, and that the machine's time zone is not used (point 8). In every project under `src/` except the hosts, `Migration`, `ServiceDefaults`, `AppHost` and `SchemaApplicator`, it fails on a reference to a member that reads the operating system's clock or the machine's time zone: `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, `TimeProvider.System`, `TimeZoneInfo.Local`, `Stopwatch`, and the delays, timers and time-outs that take no `TimeProvider`. It also fails on a type of such a project that derives from `TimeProvider`: a `TimeProvider` reads the operating system's clock wherever a member is not overridden, and business code is handed one and makes none. The full list is kept with the test, and is written out in the SK4 spec.
8. An instant is a `DateTimeOffset` with offset zero in code. In the database it is a `datetimeoffset` column, also with offset zero. A schema script uses no date-and-time type that carries no offset (`datetime`, `datetime2`, `smalldatetime`). The machine's own time zone is never used: a host behaves the same whatever zone its machine is set to.
9. No SQL reads the database server's clock. ADR 0002 point 17 says so for schema scripts. The same holds for hand-written SQL in code (ADR 0002 point 23), and the architecture test fails on a string literal that names such a function (`GETDATE`, `SYSUTCDATETIME` and the like), in any project under `src/`. The names are the ones the script tests refuse in a schema script. A LINQ query that reads `DateTime.UtcNow` or one of its like is turned into such a function by EF Core, with no literal; the check of point 7 finds that read. Every instant in the database was passed in by code, as a value.
10. In a running host the system time is always the real time. Nothing shifts it or simulates it, in any environment. Only a test replaces `TimeProvider`, inside its own process.

### The bank's time zone

11. The bank's time zone is `Pacific/Auckland`. It is one configuration value, given to every host and command that composes the modules. It has no default: a host that is given no value, or cannot find the zone's rules on its machine, does not start.
12. The zone is used for two things only: the rule of point 26, and work that happens at a time of day (a settlement window, for example). It is never used to turn an instant into a booking date or a value date.
13. A time of day in the bank's time zone becomes an instant by the zone's rules. On the two nights a year when daylight saving changes the clocks, a time of day that occurs twice means its first occurrence, and one that does not occur means the first instant after the gap. The conversion is a small type in `Primitives`, which the host makes from the configured zone.

### The business date

14. The type is `BusinessDate`, in `Primitives`: one calendar date. It can be compared, moved by a number of days, and written as `yyyy-MM-dd`. It cannot be made from a clock. A booking date and a value date are of this type, and so is every other date in a business rule. In the database it is a `date` column.
15. **Every calendar day is a business date**, weekends and public holidays included. EOD runs once for each. Where some activity does not happen on some days (clearing may not settle on a public holiday, say), that is a matter for the activity: it takes a calendar of working days, named by its spec. The business date knows nothing of working days.
16. **A business date belongs to a core.** Each core keeps and moves its own. The bank's business date is the business date of the backend in use.
17. The channel layer and the payments module keep no business date of their own, and never work one out. When they need the current one, they ask the backend through the backend port. The dates on the activity they read through the port (booking date, value date) are the ones the backend recorded, and they are passed on unchanged.
18. The bank never moves another system's business date. Fineract's is moved by Fineract's own jobs, which the legacy tooling runs (LG4). The Fineract adapter only reports it.
19. Every date on the outward contract is a business date, as the backend recorded it, with no time-zone conversion. It is written as ADR 0006 point 53 says, and an instant as point 54 says.

### The new core's business date

20. The new core keeps its business date in the `core` module schema, and `Core.Ledger` owns it. Which day's books are open is bookkeeping, and the ledger needs the answer in the same transaction as every posting. No project is added for it. Other core projects ask the ledger through its public interface (ADR 0001 point 20).
21. The new core has exactly one business date at a time. It is in one of two states: **open**, or **closing** from the moment EOD starts on it until EOD has finished. EOD's last step closes the date and opens the next calendar day, in one transaction. The business date moves one day at a time. It never moves back and never skips a day. Only EOD moves it, and a closed business date is never opened again.
22. The booking date of a posting is the business date. The ledger reads it itself, in the posting's own transaction, after taking the **business date lock** in shared mode. The business date lock is an application lock (`sp_getapplock`) on one fixed name, owned by the transaction, so that it is released when the transaction commits or rolls back. Postings share it and do not wait for each other. Every change of the business date's state (EOD starting on it; EOD closing it and opening the next) takes the same lock in exclusive mode, in a transaction that makes only that change: it waits for the postings in flight to end, and postings that arrive meanwhile wait for it. While a date is closing, what keeps business out is its state (point 33), not the lock, so the lock is never held for the length of EOD. It is the first lock a transaction takes (ADR 0002 point 41), and one that is not granted within its time-out gets "try again later" (ADR 0002 point 42). No caller passes a booking date in. So no posting from outside EOD lands on a date that is closing or closed. A value date is given by the caller. The rules for it are in CL3 and CL4.
23. Every use case of the new core that changes anything gets the business date from the ledger in its own transaction, in the same way, even when it posts nothing. That is where it is refused when the date is not taking business (point 33).
24. A core's first business date is set once, on an empty core, by an explicit step that names the date and the calendar mode (point 25). A schema script never sets it (ADR 0002 point 17). In tests, a fixture runs the step. CL1 says how it is run locally. On the VPS it belongs to the real migration (MG5, CO3).

### Calendar mode

25. A core's database is in one of two **calendar modes**: the real calendar, or fast-forward. The mode is chosen by the step that sets the first business date (point 24). That step gives the real calendar unless fast-forward is asked for by name. The mode is kept in the `core` module schema in a record that is written once: no code changes it, and the database refuses an update or a delete of it (ADR 0002 point 13). The same record holds the first business date. It is one row, and a key allows no second row, so neither a second mode nor a second first business date can be inserted beside it. The only way from one mode to the other is a reset (ADR 0002 point 37).
26. **On the real calendar**, a business date is **due** when the system time reaches the EOD start time on the calendar day after it, in the bank's time zone. The EOD start time is a time of day. It is a configuration value, the same in both hosts, with the default `00:00`. EOD starts only on a business date that is due: the ledger refuses to start closing one that is not, whoever asks. So the business date is never ahead of the New Zealand date. It is behind it from midnight until EOD has finished, and for as long as the bank was stopped. A first business date later than the New Zealand date is refused.
27. **In fast-forward**, the calendar plays no part. A business date closes when a test or an operator asks, and never by itself. No business date is ever due. EOD does exactly the same work as on the real calendar: the mode decides when a business date may close, and nothing else. Fast-forward does not touch the system time (point 10).
28. Where each mode is used:

    | Where | Calendar mode |
    |---|---|
    | Tests | Fast-forward, set by the fixture. A test of the rules of the real calendar (when a date is due, catch-up) uses a fresh database on the real calendar and a `TimeProvider` that it controls. |
    | The local machine | Fast-forward, unless the run is there to practise catch-up or a real consumer is connected. Changing the mode is a reset. |
    | The VPS | The real calendar, always. |

29. Fast-forward is impossible on the VPS for three reasons that do not depend on configuration. The VPS database gets its first business date on the real calendar, in a step of the cutover runbook (CO3), and the calendar mode is one of the runbook's go/no-go checks. The mode cannot change afterwards (point 25). And the database on the VPS is never reset (ADR 0002 point 37). After that, nothing a host is configured or asked to do can close a business date that is not due (point 26).
30. A database that a real consumer is connected to is on the real calendar. This is rule 6 of "Working with outside systems" in [../README.md](../README.md). On the VPS the points above keep it. On the local machine it is the duty of whoever sets up the run.

### EOD and the calendar

31. On the real calendar, `bank-worker` starts EOD by itself. At a short interval it asks the ledger whether the business date is due. If it is, it runs EOD for that date, and then asks again at once. Nothing else starts EOD: no timer set for midnight, no scheduler outside the bank, no SQL Server Agent job (ADR 0002 point 2), no route.
32. Catch-up is this same rule and has no code of its own. After an outage the business date is some days behind, so it is due. EOD runs for it. The next date is then due as well, and so on until a business date is not due. There is one run for each date, in order. No run covers two dates and no date is skipped, because closing a date always opens the next calendar day (point 21).
33. The new core takes business only on a business date that is open and, on the real calendar, not due. Otherwise it refuses every change that comes from outside EOD (a posting, a hold, a change to an account or a customer) with an answer that means "try again later". It refuses from the instant the date is due, whether or not EOD has started yet, so the cut-off does not depend on when `bank-worker` next looks. On the real calendar:

    | The request arrives | A change | A read |
    |---|---|---|
    | Before business date D is due. This includes the hours after midnight when the EOD start time is later than `00:00`. | Is booked on D. | Is answered. |
    | From the instant D is due until EOD for D has finished. This includes the whole of a catch-up, and any time for which `bank-worker` is down. | Is refused: try again later. | Is answered. |
    | After EOD for D has finished, when D+1 is not yet due. | Is booked on D+1. | Is answered. |

34. While a business date is closing or due, these go on as usual: every read of the new core; the statement feed and anything else served from the channel store; intake; and what the channel layer and the payments module do in their own module schemas. EOD's own changes are booked on the date it is closing.
35. The backend port lets a caller tell "try again later" from a rejection for a business reason. To the channel layer and the payments module, a core that is closing its day is a backend that cannot take a change for a while, which they must handle in any case (ADR 0001 point 32). The specs that build the port fix the shape (CH2, CH4).
36. If EOD stops partway, the business date stays closing. The next run goes on with the same date, and the new core takes no business until it has finished. EOD for one core never runs twice at once (ADR 0001 point 26).
37. The new core keeps the history of its business dates: for each one, the system times at which it opened, EOD started on it, and it closed. Each change of state is a new row. No row of this history is changed or deleted (ADR 0002 point 13), and the current state is the latest row.
38. EOD's steps are for PE3. CL1 builds the business date, its two states, the calendar modes, and a close with no steps between its start and its finish. The real calendar is not used before the check of point 31 exists in `bank-worker`: without it, a database on the real calendar would stop taking business at its first midnight.

### Tests

39. Domain code is given dates and instants as values, or a clock that the caller hands to it (ADR 0001 point 14). A test of a use case sets up both kinds of time: a `TimeProvider` that it controls, and a database whose first business date its fixture has set. No test waits for real time to pass.
40. A shared test database (ADR 0002 point 28) is in fast-forward with a fixed first business date, and the tests that share it never close a date. A test that closes a business date asks for a fresh database.

### Reporting

41. Each host reports, in its health check and its telemetry, the business date of the backend in use and its state. For the new core it also reports the calendar mode and, on the real calendar, how many days the business date is behind the New Zealand date.

## Consequences

What this gives:

- A test runs hundreds of EODs without touching the system time, through the same EOD code that runs on the VPS.
- Catch-up cannot drift from the normal run, because it is the normal run.
- On the real calendar the cut-off is exact. Nothing that arrives after a business date is due is booked on it, however late EOD starts. If `bank-worker` is down for three days, three days of business are not booked on one date.
- A posting cannot land on a closed day. The check is made in the posting's own transaction, in the one project that writes postings.
- Fast-forward on the VPS is stopped by data and by rights, not by a setting that could be wrong.
- The channel layer and the payments module carry no date of their own. A change of backend brings its business date with it, and nothing in those modules has to be moved or converted.
- One business date is one calendar day. A day of interest is a day of the calendar, and no rule is needed for a Friday that stands for three days.
- No test depends on the real time, so a test gives the same result at any hour, in any time zone.

What it costs:

- The new core refuses changes for part of every night: from the instant the business date is due until EOD has finished. That is the length of EOD plus, at most, the interval of point 31. It refuses for the whole of a catch-up. If EOD fails, or `bank-worker` is down, it refuses until someone puts that right. This is deliberate: a bank that answers "try again later" does less harm than one that books on the wrong day, and a consumer treats an unavailable bank as normal.
- Every change to the new core takes a lock on the business date and, on the real calendar, reads the system time. Postings share the lock and do not wait for each other. Only the start of EOD waits, for the postings in flight.
- The ledger's public interface grows: it now also answers for the business date, its state and its calendar mode.
- There are two kinds of local database, and the way from one to the other is a reset.
- Fast-forward does not exercise anything that counts in system time or happens at a time of day. A settlement window, in particular, has to be something that can also be run on request (CH5).
- A test of a use case has two things to set up, and a reader has two things to keep in mind.
- EOD's postings for business date D are recorded, in system time, on the calendar day after D. With an EOD start time later than `00:00`, so is the business of the first hours of the day. Someone reading the tables has to know that a booking date and the date part of a timestamp are different things.
- A `datetimeoffset` column takes 10 bytes where a `datetime2` takes 8.

What is left open or is weaker than it looks:

- The real calendar is only as right as the server's clock. A clock set days ahead closes business dates that cannot be opened again, and the only way back is a backup. A clock set back only delays EOD.
- The architecture test finds references to named members. It cannot find a clock read through a library, and it cannot check that a host uses `TimeProvider.System` only to register it.
- How the Fineract adapter learns Fineract's business date is for CH2. What follows was seen on Fineract 1.16.1, through its API, in an informal check; LG4 and LG6 repeat it on the legacy bank's own data. Fineract keeps a business date of its own only when that is switched on. Otherwise it uses the calendar date in the time zone it is configured with. The business date can be read through the API. It is moved by a call to the API, or by a job that adds one day, and neither happens unless it is set up. Fineract accepts a move back, and a move of many days. The value date of a savings transaction is given by the caller and may not be later than the business date. The date on which the transaction was recorded is set by Fineract, to the business date. Fineract has nothing like closing for savings accounts: its end-of-day work is a set of separate jobs, and it takes changes while they run. So points 16 to 18 hold, and the Fineract adapter can report the business date. It is the legacy tooling that makes Fineract's business date move one day at a time and never back (LG4).
- The first business date of the new core in a migration, and the check that both cores have the same business date at cutover, are for MG5 and CO3.
- In coexistence two backends are in use at once, each with its own business date, and for part of each night they differ. "The backend in use" (point 16) is then decided for each account. That is for the CX roadmap.
- A read during EOD may see some of EOD's postings and not yet others. PE3 says what a read may rely on while a date is closing.
- How a close is asked for in a local run in fast-forward (an operator route, a command) is for the spec that builds it. Whatever asks, the ledger's rule decides.
- The EOD start time on the VPS is chosen in CO1, away from the busy times of the other systems on the shared instance (ADR 0002, Consequences). Nothing in the design depends on its value. The interval of point 31 is for PE3.
- Which days are working days, for the activities that need to know, is for PE1 and CH5. New Zealand has regional public holidays as well as national ones.

## Alternatives considered

- **One clock interface that gives both the system time and the business date.** This is what "read both through the clock" first suggests. The business date would then look like a reading that is always safe to take. It is not: it is data that EOD changes, and a date read outside the posting's transaction can be a closed one by the time the posting is written. Rejected in favour of two things with one name (point 5).
- **A lock on a row of the business date instead of an application lock.** Under `READ_COMMITTED_SNAPSHOT` a plain read takes no lock, so a lock would need a table hint. An update lock would make every posting wait for the one before it. A shared lock held by hints would work, but such hints are easy to leave out and depend on the row and its index, and with the history of point 37 no single row's change is the change of state. Rejected in favour of the business date lock (point 22).
- **An interface of the bank's own for the system time.** `TimeProvider` is in the base class library, also covers timers and delays, and has a ready-made stand-in for tests. An interface of our own would be one more type to pass around, for nothing. Rejected.
- **A library of date and time types (NodaTime).** Its types are better than the base class library's: an instant, a local date and a zone cannot be mixed up. But `Primitives` uses no package (ADR 0001 point 11), and each type would need a mapping to the database. The few types needed here are small. Rejected.
- **A build-time analyser of banned members in place of the architecture test's check.** It would report sooner, in the editor. It needs a package and a list in every project, and the architecture test already reads the assemblies. It can be added later without changing the rule. Not pursued for now.
- **`datetime2` columns holding UTC.** Two bytes smaller. Nothing in the column says it is UTC, and a value read back does not say so either. Rejected.
- **No stored business date: the New Zealand date of the system time.** The simplest. There could be no fast-forward and no catch-up, and the date would change under an EOD that is still running. Ruled out before this ADR.
- **The business date in UTC.** The bank's day would end at noon or one in the afternoon in New Zealand. Ruled out before this ADR.
- **One business date for the whole bank, kept outside the core.** Every module could read it. A posting could not read it in its own transaction (ADR 0001 point 35). With Fineract as the backend it would be a second date beside Fineract's own, and the two would have to be kept equal by something. In a parallel run, two cores move forward at different moments. Rejected.
- **A core project of its own for the business date, under `Core.Ledger`.** The ledger would know only postings. The project would hold one small record and a handful of operations, and the ledger would call it in every posting. Rejected for now. If the Products and EOD roadmap gives the calendar more to do, it can be split off by amendment.
- **The next business date opens when EOD starts, not when it finishes.** The bank would stay open through EOD, and through a failed EOD. Two dates would be open at once, one for EOD's own postings and one for everything else, and every step of EOD would have to be right while new business arrives on the next day. A bank that must take business all night needs this. Here EOD takes seconds, and a consumer treats an unavailable bank as normal. Rejected for now.
- **A business date that is due keeps taking business until EOD starts.** No change would be refused before EOD begins. With `bank-worker` down and `bank-api` up, days of business would be booked on one date, and the interest on them would be wrong for good. The cut-off would also depend on when the worker happens to look. Rejected.
- **Only working days are business dates.** The traditional arrangement: Friday's EOD accrues three days. It needs a calendar of holidays inside the business date, a rule for a value date that falls on a weekend, and a catch-up that counts working days. A clearing system that settles every day of the year has no use for it, and New Zealand's has done so since 2023 (from memory; CH5 checks it). Rejected.
- **Fast-forward by moving a simulated system time**, with the due rule always in force. There would be one rule and no modes: to fast-forward a year would be to catch up a year. But the two hosts would have to share the simulated time, every timestamp and time-out in a local run would be false, and the VPS would still need something to stop it. Rejected: in a running host the system time is always real (point 10).
- **Fast-forward as a configuration switch of the hosts, or as code left out of a release build.** One wrong setting on the VPS would be enough, and the harm could not be undone. A build switch would mean that tests run a different build from the one that is deployed. Rejected in favour of a mode that belongs to the database (point 25).
- **EOD started from outside the bank**: by cron, by a SQL Server Agent job, or by an operator's call. Something outside the bank would have to know how many dates were missed and in what order to close them. ADR 0002 point 2 already rules out Agent jobs. Rejected.

## Amendments

- **2026-12-20, point 18** ([LG4](../features/lg4-advancing-the-business-date.md) R1, R12 and R13). Fineract's business date is moved by the legacy tooling, through Fineract's API, one day at a time and never back, as the last request of an advance. No job of Fineract moves it, and no job of Fineract runs by itself: the tooling switches every job off, and starts the one job the legacy bank uses by a request. The rest of the point stands: the bank never moves another system's business date, and the Fineract adapter only reports it.
- **2026-12-20, "What is left open"** ([LG4](../features/lg4-advancing-the-business-date.md) R1, R12 and R15, as seen on Fineract 1.16.1 through its API). Fineract keeps two dates when its business date is switched on: the business date and the close-of-business date. With none set, `GET /businessdate` answers an empty list. `POST /businessdate` with the type `BUSINESS_DATE` sets the business date to the date it names, earlier or later, and moves the close-of-business date to the day before by itself; the same date sent again changes nothing. Its scheduler starts again whenever Fineract starts, but a job that is switched off stays off, so the legacy tooling switches every job off and moves the date only through the API. A business date is closed, for the legacy bank, when an advance of it has ended: Fineract shows that as a later business date, and its close-of-business date is the latest closed one. Fineract itself has no closing and takes writes on a closed date. LG6 verifies these.
- **2026-12-20, "What is left open"** ([LG6](../features/lg6-verifying-fineracts-behaviour.md), verified on Fineract 1.16.1 on the legacy bank). What the informal check saw is verified. A transaction keeps the date it was sent with, and its `submittedOnDate` is the business date Fineract had when it was booked; a date later than the business date, or earlier than the account's activation, is refused; every date between is taken, a closed one included (LG6 R11). A customer and an account may be dated in the past, and not in the future (LG6 R12). The business date, the close-of-business date and that no job is on are held by the live checks of LG4. That `POST /businessdate` moves the date back and forward, wherever it is told, was seen by hand again (LG6 R46): no check moves the business date.
- **2026-12-22, points 6 and 14** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R4, R7 and R48). `BusinessDate` is built by CH2, with its mapping to a `date` column in `Platform`. From CH2 on, both hosts register `TimeProvider.System` when they compose `Channels`, the first module that reads the system time. The bank's time zone, as configuration and as a type, still waits for the first item that needs a time of day.
- **2026-12-22, point 41 and "What is left open"** ([CH9](../features/ch9-the-fineract-adapter-reading.md) R26 to R29). What this ADR leaves to CH2 about the Fineract adapter is CH9's. The adapter reads Fineract's business date through its API each time the port is asked, as the entry of the type `BUSINESS_DATE`, and keeps nothing between two calls. A Fineract that has no business date is answered as a backend that cannot be reached. Fineract keeps no state of a business date (LG4 R15), so with Fineract behind the port a host reports the date alone. Each host that has a backend runs the backend watch, which asks the port for the business date, every minute unless the configuration says otherwise. The health check `channels:backend` carries the last date the watch was given, and is `degraded`, never `unhealthy`, while the backend does not answer. The gauge `mybank.channels.backend.business_date` reports that date.
- **2026-12-22, point 35** ([CH4](../features/ch4-payment-instructions.md) R31 and R32). The booking side of the port has three answers: booked; refused, with a reason of the bank's business; and try again later, which covers a backend that cannot be reached, one that cannot take a change for a while, and an answer that its adapter has no rule for. A booking carries no date: the backend dates it with its own business date, as point 17 says. The reading side has had its shape since CH2 (CH2 R25).
- **2026-12-23, points 12 and 15, "What is left open" and "Alternatives considered"** ([CH5](../features/ch5-simulated-clearing.md) R11, R14 and R20). In CH a settlement window happens when an operator asks for one, through an operator route, and `bank-worker` carries it out. None is at a time of day: with Fineract behind the bank no business date follows the real calendar (LG4 R13), so a time of day says nothing of the bank's day. A window belongs to no business date, and each booking it makes has the date the backend gives it (point 17). So the bank's time zone, as configuration and as a type, is still not built, and neither is a calendar of working days. Point 12 stands for a backend whose business date follows the real calendar: the first item that puts one behind the bank adds the window at a time of day, beside the operator's request, and says how the payments module learns that the backend follows the real calendar. What "Alternatives considered" says from memory of New Zealand's clearing was checked: its participants have processed electronic payments on every day of the year since 26 May 2023, weekends and public holidays included. So that item has no calendar to bring unless it finds a reason for one.
- **2026-12-23, point 41** ([CH7](../features/ch7-credentials-and-what-the-bank-reports.md) R25 to R27). Beside the business date a host reports two system times of its backend: when the backend last answered the backend watch, and since when it has given no answer. Both are fields of the health check `channels:backend`, and two gauges and the log say the same. They are of one host since its start, are kept in memory, and decide nothing.
- **2026-12-23, point 17** ([CH8](../features/ch8-the-end-of-day-statement-as-camt-053.md) R11 to R14). The channel store records two things about the backend's business date: with each backend balance check, what the backend said its business date was before the check's run read any activity; and for each feed, which business dates had ended by then. It still keeps no current business date and works none out. Whether there is an end-of-day statement of a date is decided by those records and by nothing else: a request asks no backend for the date, and none is taken from the system time.
- **2026-12-23, point 17** ([CH10](../features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R31 to R34). The channel store records one thing more about the backend's business date: which of the dates that the backend gave the bank took as right. The first is taken, and so is one that is at most a few days after the last that was taken; the number of days is a setting. Any other is a jump: the bank is held, no date ends for any feed, and an alert is raised, until an operator confirms the date that the backend gave or the backend's date is within the limit again. It is still the backend's date. The bank works none out, and an operator can confirm no date that the backend has not given.
- **2026-12-23, point 35** ([CH10](../features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R5, R6 and R10 to R13). A rejection for a business reason says which reason, for a debit and for a credit: the account is closed, is blocked, is not known to the backend, or is kept there in another currency. For a debit alone it may also say that the account does not hold the money. Behind the port a refusal is not remembered, so the same booking asked for again may be made. It is for good above the port: the payments module records what it was told, and asks no more. A backend whose reason an adapter cannot tell is one that cannot take the change for a while.
- **2026-12-24, Context and point 22** ([ADR 0008](0008-postings-value-dates-and-balances.md) points 28 to 33 and 52). The rules for a posting's value date, which this ADR leaves to CL3 and CL4, are in ADR 0008. A posting has one value date, for all of its lines. The caller gives it, and it is the booking date when the caller gives none. It is never after the business date, never before the core's first business date, and never before the date on which an account that the posting names was opened. CL sets no other limit on how far back it may lie. CL4 builds the past: until it has landed, a value date is the business date. The rest of the point stands: the booking date is the business date, the ledger reads it itself under the business date lock, and no caller passes one in.
