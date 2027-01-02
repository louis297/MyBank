---
title: "CH11: Work that holds up other work, and small corrections"
status: accepted
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/contracts/README.md
  - docs/guides/host-configuration.md
  - docs/guides/using-the-bank.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/co2-the-change-of-backend.md
---

# CH11: Work that holds up other work, and small corrections

The eleventh item of the [CH roadmap](../roadmaps/ch-channel-layer.md), and the one that CH does not wait for (CH roadmap, section 7, row 31). It was written down on 2026-12-23, when the first nine items had landed and the code and the documents of CH were read against each other. It builds no new part of the bank, and no table, route, field or setting. It mends two places where one piece of work keeps others waiting, and five small things in which the code does not do what a document says.

It relies on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) for intake, its ticks, its runs and its alert; on [CH4](ch4-payment-instructions.md), [CH5](ch5-simulated-clearing.md) and [CH6](ch6-return-of-an-inward-payment-and-recalls.md) for completion, clearing, the reading of an amount and the return debit; on [CH1](ch1-the-frame-of-the-outward-contract.md) and CH2 for the two frames; on [CH8](ch8-the-end-of-day-statement-as-camt-053.md) and [CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) for the business date of a tick and its jump; and on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) point 19 for what is done when the code and the description disagree.

## Summary

CH11 has three parts.

1. **A slow feed no longer holds up the others.** Until now a tick of intake ended when the last of its runs had ended, and the next began one interval after that. So one feed for which the backend answered slowly, or whose history was read from the start again, made every other feed late by as much. A tick now ends when it has asked for its runs. A feed whose run has not ended is passed over, and every other feed gets its run.
2. **A hundred that never end no longer hold up the rest.** A tick of completion took the 100 instructions, and the 100 recalls, that had waited longest, and a tick of clearing the 100 credits of the lowest windows. When 100 could never be answered, every tick took the same 100, and nothing after them was taken up. A tick still takes 100. It now goes on where the tick before it ended, and round again.
3. **Five small corrections.** An amount of more than 21 characters is refused. A path parameter is decoded once. A path with an empty segment is no route, and a method in another letter case is not the method. The write that ends a return debit names the state that it changes from. And the alert for a stopped feed is raised by a `bank-worker` that finds the feed stopped and has not told of it, as it is for a jump of the business date.

It adds:

- in `Channels`: intake that waits for no run, and the alert that a worker tells once;
- in `Payments`: the round of completion and of clearing, and the one statement that ends a return debit;
- in `Primitives`: the greatest length of the text of an amount;
- in `Channels` and `Platform`: the two frames, which take a path as the server gives it, match it whole, and compare a method exactly;
- under `tests/`: what the canned backend of CH2 needs to hold an account's activity back, and the tests of all of the above.

It adds no file but tests, no project, no package, no schema script and no setting. The outward contract does not change, and has no new version (R17).

It leaves these to later items:

- a limit on how often a client may call: when one is needed (ADR 0006 point 44);
- where TLS ends: CO1;
- a route for the status of one payment: a later candidate ([../overview.md](../overview.md), section 7);
- a tick of completion or of clearing that is long because the backend is slow: the item that first needs it (see "What these rules do not see");
- a run of intake that is cut off because it goes on too long: not built. Every request to a backend has a time limit (CH9 R9);
- whether the two frames share code: a refactoring that changes no rule (CH2, "What these rules do not see").

The roadmap names the first three under CH11 so that nobody looks for them in CH. They are no work of this item.

### The choices the roadmap left

The CH roadmap left these to this spec (item CH11, and section 7, row 31).

| Choice | Decided | Rule |
|---|---|---|
| When a tick of intake ends | When it has asked for its runs. It waits for none of them. | R1 |
| What keeps a second run from a feed | The worker asks for no run for a feed whose run it asked for and that has not ended. The lock of CH2 R33 is still what keeps two workers apart. | R2 |
| What the limit of runs is a limit of | Of the worker, across ticks, and no longer of one tick. Runs that wait get a slot in the order in which they were asked for. | R3 |
| Whether a run is cut off that goes on too long | No. A run that is cut off has read for nothing, and the same read begins again at the next tick. | R3, R5 |
| Which business date a run has that waited | That of the tick that asked for it. An older date ends fewer dates, and never a wrong one. | R4 |
| How the bank tells of a feed that is passed over | One log entry of level `Warning` at each tick that passes it over. No status changes: a feed that is behind changes none (CH2 R47). | R5 |
| How the hundred is mended | The number stays. A tick goes on after the last piece of work that the tick before it took up, and from the start again when it reaches the end. | R7 to R9 |
| Where the place of a tick is kept | In the memory of the worker. It is no record: a worker that starts begins at the oldest. | R7 |
| The other way, by when the backend last said "try again later" (CH10 R16) | Not taken. That row is written for one of the ways in which a piece of work gets no answer, and one that fails another way would stay first for ever. And CH10 R16 says that nothing decides by it. | R7 |
| Whether the hundred becomes a setting | No. | R10 |
| Where a long amount is refused | In `Primitives`, where the text of an amount is read. So both routes that read an amount refuse it: the payment route and the operator route that injects an inward payment. | R11 |
| How a path parameter comes to be decoded once | The frame takes the path as the server has decoded it, and decodes nothing itself. | R12 |
| What a path with an empty segment gets | `404`, `unknownRoute`, also for the empty segment that a `/` at the end makes. | R13 |
| What a method in another letter case gets | `405`, `unknownRoute`, with `Allow`: the path is a route's, and `get` is no method that it has. | R14 |
| Whether the operator frame is corrected too | Yes, in all three. The roadmap says of the second that both frames do so. The other two are in the operator frame as well, in part. | R12 to R14 |
| Whether the outward contract changes | No. The description has neither an empty segment nor a method in lower case, and has the 21 characters. The code comes to it, and no version is made (ADR 0006 point 19). | R17 |
| What a write does that finds a return debit no longer `asking` | It writes nothing, and the use case gives "try again later". The repeat is answered from what the store holds. | R15 |
| The instruction's own row of state | Left as it is. The key of the answer, which is written in the same transaction, already refuses a second writer (CH4 R28). | R15 |
| How the lost alert is raised | By memory of the worker, and by nothing in the store: a worker tells once of each stop that it finds and has not told of. So a worker that starts tells of every feed that is stopped. | R16 |
| Whether the counter of stops goes up for a stop that is found | No. It counts the stops that a run made. | R16 |
| Whether the alert for a jump is mended too | Yes. It is lost in the same way, and is told in the same way. | R16 |

### What was found while this spec was written

The code of `master` was read at the commit `4bc1e14`, on 2026-12-24. No test was run, and nothing was written to a database or to Fineract. One thing was tried: a web application of four lines, on Kestrel of the .NET SDK `10.0.301`, which writes back the method and the path that it is given.

- **What the server gives the frame.** The requests were sent with `curl --path-as-is`, which sends a path as it is written. Asked with `/v1/a/%2541/x`, the application was given the path `/v1/a/%41/x`: the server decodes a path once. With `/v1/a/%41/x` it was given `/v1/a/A/x`. With `b%2Fc` and with `b%252Fc` it was given `b%2Fc` both times: the server leaves an encoded `/` as it is, and the two cannot be told apart afterwards. `//v1//accounts/x/` came as it was sent, with every `/`. `/v1/a/../b/./c` came as `/v1/b/c`, and `/v1/a/%2e%2e/b` as `/v1/b`. `/v1/a%00b` was answered `400` by the server, and the application was not asked. The methods `get` and `Post` came as they were sent.
- **Both frames decode the value of a parameter a second time.** Each calls `Uri.UnescapeDataString` on a segment of the path that the server has decoded. So `%2541` in the place of a parameter is read as `A`. An account number that is written with `%2539` for each `9` is found, and served.
- **The contract frame drops every empty segment.** It splits the path and the route at `/` and leaves out what is empty. So `//v1//accounts/…/entries/` is the feed route. Whether a path is a contract path is decided with the slashes at its start left out, so such a path reaches the frame.
- **The operator frame drops a slash at the end, and no other.** It trims the path at both ends before it splits it. An empty segment in the middle already matches no route, and `//operator/…` is no operator path at all: the frame does not answer it.
- **Both frames compare a method without regard to letter case.** `get` is answered as `GET`.
- **The reading of an amount takes any number of zeros.** `Primitives` cuts the zeros at the end before it counts decimal places, and a test of it reads `10.5` with 200 zeros as `10.50`. The description gives `amount` a `maxLength` of 21: a minus sign, 15 digits, a point and four decimal places. The longest amount that the bank itself writes has 20 characters, in KWD.
- **The read names the state, and the write does not.** The code that ends a return debit reads the row by its booking reference and the state `asking`, and then changes the row that it read. The statement that the database is sent names the booking reference alone. Two writers that both read `asking` would both write, and the second would write over the first. The instruction lock and the recall lock keep that from happening (CH4 R20; CH6 R24). Clearing writes each state by one statement that names the state it changes from, and looks at how many rows it changed.
- **The row of state of an instruction is written the same way**, and is kept by something else: the transaction that changes it also inserts the answer, and the primary key of the answer refuses a second one (CH4 R28). So this spec leaves it.
- **The alert is raised after the transaction, from what the transaction saw.** A run that stops a feed commits, and then logs and counts. A `bank-worker` that dies between the two has stopped the feed and told nobody. The next run finds the feed stopped for the same reason, and logs at level `Warning`, as CH2 R46 says of a later run. The jump of CH10 R33 is told in the same way, and can be lost in the same way.
- **A tick of intake is one parallel loop.** It ends when its last run has ended. The limit of runs at once is the limit of that loop.
- **Completion and clearing each read the first 100 of an order.** Completion orders by the time since which the state is, and then by the id. Clearing orders by the window's number and then by the booking reference. Neither remembers anything from one tick to the next.
- **An older business date is a safe one.** CH8 R12 has a tick ask for the business date before any run reads. What it needs is that the date was read before the activity was. A run that waited has a date that was read still earlier.

## Rules

The words of CH1 to CH10 hold here: the frame, the operator frame, a contract path, an operator path, a route, a problem; activity, a run, a tick, the canned backend; an instruction, an answer, a booking, completion, the canned booking backend; clearing, a window, a clearing booking, a credit; a return debit, a recall; waiting work; a jump, held. Words added or changed below.

- A **worker** is one `bank-worker` process.
- A tick of intake **asks for** a run. A run that was asked for **waits** until it has a slot, then **goes on**, and then has **ended**. Until now a tick started its runs and waited for them.
- A **slot** is one of the `Channels:Intake:MaxConcurrentRuns` runs that may go on at once in one worker.
- A feed is **passed over** by a tick that asks for no run for it (R2).
- The **order** of completion and of clearing is the order in which each reads its waiting work (R7 to R9). The **place** is the last piece of work that the worker took up. A worker has **gone round** when it has taken up every piece of work that waited.
- A worker has **told of** a stop, or of a jump, when it has logged the entry of level `Error` for it (R16).

### Intake: a feed has a pace of its own

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **When a tick ends.** A tick of intake does four things, in this order: it reads the live feeds, asks the port for the business date, decides whether the bank takes the date as right (CH8 R12; CH10 R32), and asks for its runs (R2). Then it has ended. It waits for no run. The next tick begins one interval after that, as CH2 R32 says, and so does not wait for a run either. This changes CH2 R32. | CH2 R32; ADR 0005 point 17; CH roadmap, item CH11 | Tests |
| R2 | **A feed that is passed over.** A tick asks for one run for each live feed, a stopped feed included, but for a feed whose run this worker asked for at an earlier tick and that has not ended: such a feed is passed over. So a feed has at most one run of a worker that waits or goes on, and its next run is asked for at the first tick after the one before has ended. What a worker knows of its runs is in its memory, and is no lock: between two workers the lock of CH2 R33 decides, as before. This changes CH2 R32. | CH2 R32 and R33; ADR 0005 point 17 | Tests |
| R3 | **The slots.** At most `Channels:Intake:MaxConcurrentRuns` runs of a worker go on at once, whichever ticks asked for them. Until now that was the limit of one tick. A run that finds no slot free waits. Runs that wait get a slot in the order in which they were asked for: those of an earlier tick first, and those of one tick by the number of their feed. Nothing else orders them, and nothing takes a slot from a run that goes on: no run is cut off for its length. So a feed that is slow holds one slot, for as long as it is slow, and keeps no other feed waiting while a slot is free. The number is still a limit on what is asked of the backend at once, and not a lock. This changes CH2 R32. | CH2 R32 and R50; CH9 R9 | Tests |
| R4 | **The business date of a run** is the one that its tick was given and took as right, or none, however long the run waited and however long it goes on. A run does not ask for a date itself (CH2 R34). The date was read before the run read any activity, which is all that CH8 R12 needs of it. A run with an older date ends fewer dates, and its feed's next run ends the rest. A run that a held tick asked for has no date, also when the jump has ended by the time it goes on. This adds to CH8 R12 and to CH10 R32. | CH8 R12 and R14; CH10 R32; CH2 R34 | Tests |
| R5 | **What the bank says of a feed that is passed over.** A tick that passes a feed over logs one entry of level `Warning`: the account number, whether the run waits or goes on, and the system time at which it was asked for. No counter moves and no health check changes its status: the feed is behind, and a feed that is behind changes none (CH2 R47). `channels:feeds` still gives the oldest of the feeds' last checks that agreed, from the store (CH7 R28). The two gauges of a feed are still recorded at the end of each run (CH7 R29), so they say nothing new while a run goes on. This adds to CH2 R46. | CH2 R46 and R47; CH7 R28 and R29 | Tests |
| R6 | **A run that fails, and a host that stops.** A run that fails ends neither the worker, nor a tick, nor another run, as before: it is logged at level `Error`, and its feed gets a run at the next tick. When the host is asked to stop, no tick begins, a run that waits is not started, and a run that goes on ends at the end of its step, or its transaction is rolled back, as CH2 R32 says. Intake has stopped when every run of the worker has ended. Every wait still goes through the `TimeProvider`. This adds to CH2 R32. | CH2 R32; ADR 0001 point 26; ADR 0003 point 6 | Tests |

### Completion and clearing: a tick goes on where the last one ended

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **The round of completion.** What a tick of completion finds does not change: the instructions that are `received` and have been so for at least one interval, in their order, which is the time since which they are so and then the payment id. It still takes up at most 100 of them, one after the other (CH4 R24). Which 100 changes. The worker keeps the place: the instruction that it took up last, at this tick or at an earlier one. A tick takes up the first 100 that stand after the place in the order. When fewer than 100 stand after it, the tick goes on from the start of the order, up to the place, until it has taken up 100 or every one that it found. It takes up none twice. A worker's first tick has no place, and begins at the start of the order. So, of `N` instructions that wait, each is taken up once in every `N / 100` ticks, rounded up, whatever becomes of the others: a hundred that are never answered take one tick of each round, and no more. The place is in the worker's memory and nowhere else. It is no record, nothing but this rule reads it, and a tick whose read fails leaves it as it is. This changes CH4 R24. | CH4 R24; ADR 0005 point 48; CH roadmap, item CH11 | Tests |
| R8 | **The same for recalls.** The recalls of a tick (CH6 R27) have an order of their own, by the time since which the return debit is `asking` and then by the inward payment id, and a place of their own. R7 holds for them, word for word. A tick still takes up its instructions first, and its recalls after them. This changes CH6 R27. | CH6 R27; CH4 R24 | Tests |
| R9 | **The round of clearing.** The credits of a tick (CH5 R16) keep their order: the clearing bookings that are `settling`, by the number of their window and then by their booking reference. A tick still asks for at most 100. The worker keeps the place, and a tick takes the first 100 after it, and goes on from the start of the order, as R7 says. A tick that does not get the clearing lock asks for nothing and leaves the place as it is (CH5 R14), and so does one that a closed booking gate ends, as does such a tick of completion ([CO2](co2-the-change-of-backend.md) R17). The cut-off of a window and its settling are as they were: neither has a number to its work. This changes CH5 R16. | CH5 R14, R16 and R17; CH roadmap, item CH11 | Tests |
| R10 | **What stays.** The hundred is the size of a tick, written once in each of the two pieces of work, and is no setting. Nothing is given up: a piece of work that gets no answer is taken up again in each round, for as long as it takes (CH4 R24; CH5 R16). Nothing is asked for sooner than before: an instruction and a recall still wait one interval before completion takes them up. The read of the waiting work still gives the 100 that have waited longest (CH10 R20), and `payments:waiting` still counts what has waited longer than its limit (CH7 R30): neither reads the place. | CH4 R24; CH5 R16; CH7 R30; CH10 R20 | Tests |

### The five small corrections

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **An amount has at most 21 characters.** The reading of an amount from text (CH4 R8) reads none from a text of more than 21 characters, whatever the characters are. A text of 21 characters or fewer is read as before, with zeros at its end that say nothing: `10.5000` of NZD is still `10.50`. The 21 is the `maxLength` that the contract description gives `amount`: a minus sign, 15 digits, a point and four decimal places. So the payment route refuses such an amount with `400`, `invalidRequest`, and a `detail` that names `amount.amount`, before anything is read from the database (CH4 R11), and the operator route that injects an inward payment refuses it in the same way (CH5 R9). Nothing that the bank writes is that long. The Fineract adapter reads a backend's number by another way, which this rule does not change (CH9 R10). This changes CH4 R8, and adds to CH4 R11 and to CH5 R9. | ADR 0004 points 11 and 36; ADR 0006 points 19 and 24; CH4 R8 | Tests; contract tests |
| R12 | **A path parameter is decoded once.** The value of a path parameter is the segment of the path as the server gives it to the frame. The server has decoded the path once, and the frame decodes nothing. So `%41` in the place of a parameter is read as `A`, and `%2541` as the three characters `%41`. An encoded `/`, which the server leaves as `%2F`, is read as those three characters. No parameter of a route has a form that holds a `%`, so every such value is refused by its route as a value outside its form, or names nothing. This holds for the frame and for the operator frame. This adds to CH3 R13 and to CH2 R61. | ADR 0006 points 19, 24 and 30; ADR 0007 point 25; CH3 R13; CH roadmap, item CH11 | Tests; contract tests |
| R13 | **A path is matched whole.** A path is a route's when it has as many segments as the route, an empty segment counted as one, and each matches: a literal segment without regard to letter case, as before (CH1, "What these rules do not see"), and a parameter by a segment that is not empty. So a path with an empty segment is no route, whether the empty segment is at its start, in its middle, or made by a `/` at its end. With a good credential it is answered `404`, `unknownRoute`, by the frame for a contract path and by the operator frame for an operator path. What is a contract path does not change: a path that begins with more than one `/` is one by its first segment that is not empty, so the frame answers it, and looks at the credential first, as ever (CH1 R19). What is an operator path does not change either. This changes CH1 R21 and CH2 R57. | ADR 0006 points 19 and 30; ADR 0007 point 25; CH1 R21; CH2 R57 | Tests; contract tests |
| R14 | **A method is compared exactly.** `GET` and `POST` are the methods of a route, in those letters. A request whose path is a route's and whose method is `get`, `Post` or any other text gets what CH1 R21 and CH2 R57 say of a method that no route of the path has: `405`, `unknownRoute`, with an `Allow` header that lists the methods of the path, in upper case. The body of such a request is not read. This holds for both frames. This changes CH1 R21 and CH2 R57. | ADR 0006 points 19 and 33; ADR 0007 point 25; CH1 R21; CH2 R57 | Tests; contract tests |
| R15 | **The write that ends a return debit names the state that it changes from.** The transaction that moves a return debit to `booked` or to `refused` (CH6 R16 and R24; CH10 R11) does so by one statement that names the booking reference and the state `asking`, and writes the new state, the system time and the reason. When the statement changes one row, the transaction goes on as before. When it changes none, the return debit has ended by another hand: the transaction writes nothing, so for a return instruction no answer and no state of the instruction either; one entry of level `Error` is logged, with the booking reference, since the locks above should have kept it from happening; and the use case gives "try again later". The repeat, and completion at its next tick, are answered from what the store then holds (CH4 R21; CH6 R24). So every write of a state that the payments module makes after a backend has answered names the state that it changes from, or is kept by a key in its own transaction: the first is so for a clearing booking, a window and a return debit, and the second for an instruction's answer (CH4 R28; CH5 R13). This adds to CH6 R14, R16 and R24. | CH5 R13; CH6 R14, R16 and R24; ADR 0002 point 38; CH roadmap, item CH11 | Tests |
| R16 | **An alert is told once by each worker that finds it.** A worker remembers, for each feed, the reason of the stop that it has told of. A run that leaves a feed stopped, for a reason that this worker has not told of for this feed, logs the entry of level `Error` of CH2 R46, whether the run stopped the feed itself or found it stopped. The entry has the account number, the reason, and the item's source reference when the feed's row holds one; it has the adapter's text and the two balances when the run itself met them. A run that leaves a feed stopped for a reason that the worker has told of logs one entry of level `Warning`, as before. A run that starts a feed again logs one of level `Information`, and the worker forgets the reason. The counter `mybank.channels.feed.stops` is as it was: it goes up when a run stops a feed that was not stopped, and not for a stop that a run finds. The same holds for a jump: a tick that finds the bank held at a jump that this worker has not told of logs the entry of level `Error` of CH10 R33, with both dates and the limit, and a tick that finds a jump that the worker has told of logs the `Warning`. The counter `mybank.channels.business_date.jumps` goes up only at the tick that writes the jump. So a `bank-worker` that died after the transaction that stopped a feed, and before its alert, is made up for by the next run of any worker, and a worker that starts tells once of every feed that is stopped and of the jump that is open. Nothing of this is in the store. This changes CH2 R46 and CH10 R33. | CH2 R44 and R46; CH10 R33; CH roadmap, section 7, row 13, and item CH11 | Tests |

### The contract, the hosts, the tests' own tools and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **No contract change.** The contract description, its examples, its changelog and the table of versions stay as they are, at `0.8.0`, and so does the landed description. R11 to R14 change what four cases get, each of which the description never had: an amount of more than 21 characters, a parameter that is encoded twice, a path with an empty segment, and a method in another letter case. Where the code and a described version disagree, the description is right and the code is changed (ADR 0006 point 19). Below `1.0.0` that needs nothing more. From `1.0.0` on each of the four would move a case from a result to an error, which is one more reason to land them before that version is declared. The contract tests of R11 to R14 are held by the check of every response (CH1 R27), like any other. | ADR 0006 points 14, 15, 17 and 19; CH1 R27 and R28; CH10 R35 to R37 | Contract tests |
| R18 | **The hosts.** Neither host composes anything new, and neither reads a new setting. `bank-worker` runs intake, completion and clearing as before, each with what this spec changes. `bank-api` has the two frames. No schema script is added, and no model changes. A host with no backend runs no tick, as before (CH2 R49; CH4 R48; CH5 R34). | ADR 0001 points 23 to 26; SK3 R13 | Tests |
| R19 | **The tests' own tools.** The canned backend of CH2 can be told to hold back its answer for the activity of one account until the test lets it go, and says how often it was asked for each account. The canned booking backend can already be told what to answer for a booking reference (CH10 R46), and can be given a step of the test's own to run when it is asked. The stand-in's library can be told to give no response to the requests that name one account, where until now it gave none to any (CH9 R33). The tests of the frames give each frame a route with a parameter, which gives back the value that it was given, as their own route tables allow (CH1 R25; CH2 R61). A test of R12 to R14 sends its request over a connection of its own, byte for byte: an HTTP client may write a path and a method anew before it sends them, and such a test would then prove nothing. | CH2, the words of its rules; CH9 R33; CH10 R46; CH1 R25 | Tests |
| R20 | **Documents.** [../guides/host-configuration.md](../guides/host-configuration.md) says of `Channels__Intake__MaxConcurrentRuns` that it is the limit of one `bank-worker`, across ticks. [../guides/using-the-bank.md](../guides/using-the-bank.md) says what the log of `bank-worker` holds for a feed that is passed over, and that a worker that starts tells of every stopped feed. The documents in the table at the end of this spec are changed when it says. The root `README.md` does not change. | CH roadmap, section 9; [../README.md](../README.md), "Guide" | Review |

What these rules do not see:

- **As many slow feeds as there are slots.** With the default of 4, four feeds whose runs go on for an hour keep every other feed waiting for an hour. A fifth slot is a setting away (CH2 R50). Nothing takes a slot from a run.
- **A run that never ends.** Each request to a backend has a time limit (CH9 R9), so each step of a run ends. A backend that gives a history without end, a page at a time, would keep a run going for ever, and its feed would be passed over for ever. Nothing was seen that does this. The `Warning` of R5 at every tick is what shows it.
- **A warning is not an alert.** R5 changes no status. A feed that is passed over for a day looks, in `/health`, like a feed whose backend was out of reach for a day (CH2, "What these rules do not see").
- **A tick that is long by itself.** The tick asks the port for the business date before it asks for its runs, and that request may take its whole time limit. Every feed is then late by as much. That was so before.
- **A tick of completion or of clearing that is long.** A tick still asks a backend for its 100, one after the other. When the backend answers none, each of them may take the time limit of a request, and the tick is then long: fifty minutes at 30 seconds each. The round decides which hundred a tick takes, and makes no tick shorter. CH5 says the same of a window ("What these rules do not see").
- **Two workers, two places.** Each worker goes round by itself. Two workers that take turns under the clearing lock ask for the same hundred, each at its own first tick, before either goes on. Each still reaches every credit. Completion's two workers are kept apart by the instruction lock alone, as before.
- **A worker that restarts** begins its round at the start of the order. A worker that restarts at every tick takes the same hundred each time. That is a host that does not stay up, and nothing here mends it.
- **The order of answers.** Completion never promised to answer the instructions of one account in the order in which they came, and with a round it does so even less: of two instructions that wait, the later one may be asked for first.
- **An encoded `/`.** The server gives `%2F` for `%2F` and for `%252F`. The frame cannot tell them apart, and reads both as the three characters. No route has a parameter that could hold either.
- **What the server does before the frame.** It takes `.` and `..` out of a path, also when they are encoded, and answers a path with `%00` by itself, with `400` and no body (CH1, "What these rules do not see"). So `/v1/accounts/../accounts/…` is a route's path by the time the frame sees it.
- **The letter case of a literal segment.** `/V1/Accounts/…` is still a route's path (CH1, "What these rules do not see"). R14 is about the method alone.
- **A long amount that is well formed.** `10.5` with sixteen zeros has 20 characters and is read as `10.50`. The limit is of the text, and not of the number of zeros.
- **An alert that is told more than once.** Every worker that starts tells of every stopped feed, at level `Error`, and two workers tell of one stop twice. That is the price of keeping nothing in the store: an alert that is told twice is better than one that is never told.
- **A stop that is never counted.** A worker that dies before its alert has not counted the stop, and no later run counts it (R16). The gauge `mybank.channels.feed.stopped` and `channels:feeds` say that the feed is stopped (CH7 R28 and R29).
- **Other entries that are logged after a transaction.** The entry for a refused credit (CH10 R15) and the one for a rejection that says the bank and the backend do not agree about an account (CH10 R10) can be lost in the same way. Nothing finds them again in a later tick, because nothing visits a refused credit or an answered instruction again. The reads of CH10 R20 to R22 show what they would have said.

## Domain types

### In `Primitives`

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| Reading an amount from text | The text and a `Currency` | CH4 R8, with R11: none for a text of more than 21 characters. |

### In `Payments`

In the namespace `Domain` of `Payments`. It is given values and gives values back, and reaches no database and no port (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The round | The place, or none; the pieces of work that stand after the place, in their order; those that stand at it or before it, in their order; and the most that a tick takes | R7: those after the place first, then those from the start, up to the most, and none twice. With no place, those from the start. |

The use cases that reach the database or the port are not domain code: completion, clearing, and the ending of a return debit. Each reads no more of an order than a tick can take up. Each is tested against a database, with the canned booking backend (ADR 0001 point 15).

Nothing of intake in this spec is domain code: which runs a worker has asked for, which wait and which go on is the worker's own, and is tested with the canned backend and a `TimeProvider` that the test controls. The matching of a path is code of each frame.

## Routes and wire shapes

No route is added and no shape changes, of the outward contract or of an operator route. The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), at `0.8.0`, as before (R17).

What a request gets, with a good credential. The first column is what is sent, and the path is written as it is sent.

| Request | Until now | From CH11 on | Rule |
|---|---|---|---|
| `POST …/payment-instructions` with an `amount.amount` of `10.5` and 18 zeros, 22 characters | Taken as `10.50` | `400`, `invalidRequest`, with a `detail` that names `amount.amount` | R11 |
| The same with 17 zeros, 21 characters | Taken as `10.50` | The same | R11 |
| `POST /operator/payments/inward-payments` with such an amount of 22 characters | Recorded | `400`, `invalidRequest`, with a `detail` that names the field | R11 |
| `GET /v1/accounts/%2539%2539-0001-0000002-000/entries` | The feed of `99-0001-0000002-000` | `400`, `invalidRequest`: `%39%39-0001-0000002-000` is no account number | R12 |
| `GET /v1/accounts/%39%39-0001-0000002-000/entries` | The feed of `99-0001-0000002-000` | The same: the path is encoded once, as a URL allows | R12 |
| `POST /operator/channels/corporate-customers/loca%256c/accounts` | The corporate customer `local` | `400`, `invalidRequest`: `loca%6c` is no corporate customer id | R12 |
| `GET //v1//accounts/99-0001-0000002-000/entries` | The feed | `404`, `unknownRoute` | R13 |
| `GET /v1/accounts/99-0001-0000002-000/entries/` | The feed | `404`, `unknownRoute` | R13 |
| `GET /operator/channels/feeds/` | The feeds | `404`, `unknownRoute` | R13 |
| `get /v1/accounts/99-0001-0000002-000/entries` | The feed | `405`, `unknownRoute`, with `Allow: GET` | R14 |
| `post /operator/channels/feeds` | A feed is started | `405`, `unknownRoute`, with `Allow` holding `GET` and `POST`; nothing is written | R14 |

Each error has the body that its frame writes for the kind (CH1 R18; CH2, "Routes and wire shapes"). With no good credential each of these requests is answered `401`, as before, and learns nothing else.

## Test list

Tests are in these projects.

- `Primitives.Tests`: the reading of an amount.
- `Channels.Tests`: intake, against a test database and the canned backend of CH2, with a `TimeProvider` that the test controls; the alert; and the frame, with a route table of the test's own.
- `Payments.Tests`: the domain code, with no database; and completion, clearing, instructions and recalls, against a test database and the canned booking backend.
- `Platform.Tests`: the operator frame, with a table of the test's own.
- `Contract.Tests`: the contract tests, against the bank under test, once for each backend.
- `Hosts.Tests`: both hosts as processes, with a stand-in as Fineract.

Unless a test says otherwise, an interval is the default of its piece of work, and "the time is moved on" means by the `TimeProvider` of the test.

### R1 to R6 Intake

In `Channels.Tests`, with two feeds, `slow` and `quick`, a canned backend that holds back the activity of `slow`, and a limit of 4 runs:

- **A tick does not wait.** The first tick has ended while the run of `slow` goes on: `quick` has its entries and its check. The test waited for nothing but the tick.
- **The other feed goes on.** The time is moved on by one interval, three times. The canned backend was asked for the activity of `quick` four times, and for that of `slow` once. Each of the three ticks logged one entry of level `Warning` for `slow`, with its account number, the word for a run that goes on, and the time of the first tick.
- **The slow feed gets its next run.** The test lets the answer go. The run of `slow` ends, with its entries and its check. At the next tick the canned backend is asked for `slow` a second time, and no entry of level `Warning` is logged.
- **Every feed still has its run at each tick** when none is slow: with three feeds and three ticks, the canned backend was asked nine times, three for each. Every test of CH2's list for R32 to R34 still passes.
- **The slots are the worker's.** With a limit of 1 and both feeds: while `slow` is held back, `quick` is not asked for, at the first tick or at the two after it, and each of those two ticks logged one `Warning` for `quick`, with the word for a run that waits. When the test lets `slow` go, `quick` is asked for once, and not three times.
- **The order of the slots.** With a limit of 1 and three feeds, of which the first two are held back at the first tick: when the first is let go, the second goes on and the third waits. The next tick comes then: it asks for a run of the first alone, and passes the other two over. When the second is let go, the third goes on, and the first after it.
- **Not more than the limit.** With a limit of 2 and five feeds, all held back, over three ticks: the canned backend never had more than two requests open, and was asked once for each of two feeds.
- **The business date of a run that waited.** With a limit of 1: the first tick is given `2026-12-06`, and its run for `quick` waits behind `slow`. The second tick is given `2026-12-07`. When `quick` runs, its check keeps `2026-12-06`, and ends the dates before it and no other. The run that the next tick asks for keeps `2026-12-07`.
- **A run of a held tick.** A tick that is held at a jump asks for a run that waits. The jump is confirmed before the run goes on. The run's check has no business date, and ends no date.
- **A run that fails.** The canned backend throws for `slow`. The tick ends, `quick` has its run, the log has one entry of level `Error`, and `slow` is asked for again at the next tick.
- **A feed that is withdrawn while its run waits** is not taken in: the run writes nothing (CH10 R27), and no later tick asks for one.
- **Stopping.** With one run that goes on and one that waits, the host is asked to stop. The run that waits is never started: the canned backend was not asked for its feed. The run that goes on ends when the test lets its answer go, or its transaction is rolled back, and the host has stopped. No tick begins after the host was asked.
- **Two workers.** Two workers on one database, each ticking twenty times, with one feed that is held back for one of them: the feed has every entry once, as CH2's test of the lock says, and each worker passed the feed over only while its own run went on.

### R7 to R10 Completion and clearing

In `Payments.Tests`, for the domain code:

- With no place, 250 pieces of work and a most of 100: the first 100. With the place at the 100th: the 101st to the 200th. With the place at the 200th: the 201st to the 250th, and then the 1st to the 50th. With the place at the 250th: the 1st to the 100th.
- With 40 pieces of work and the place at the 25th: the 26th to the 40th, and then the 1st to the 25th. Each once.
- With a place that is no longer among the work, between the 10th and the 11th: the 11th onward.
- With nothing: nothing.

Against a test database, with a canned booking backend that says "try again later" for the references that the test names:

- **A hundred that never end.** With 100 instructions that never get an answer, and 20 that were recorded after them and that the backend books: at the first tick the backend is asked for the 100, and at the second for the 20, which are then `accepted`, and after them for the 1st to the 80th. At the third it is asked for the 100 again, from the 81st on.
- **The round.** With 250 instructions that never get an answer: the first tick asks for the 1st to the 100th, the second for the 101st to the 200th, the third for the 201st to the 250th and the 1st to the 50th, in that order, and the fourth for the 51st to the 150th. No tick asks for one twice.
- **Fewer than a hundred.** With 30 that never get an answer: each tick asks for the 30, once each. This is the test of CH4's list "at most 100 a tick" for a small number, and that test still passes: with 120 that the backend books, 100 calls at the first tick and 20 at the next.
- **Still one interval.** An instruction that has been `received` for less than one interval is not asked for, wherever the place is.
- **A worker that starts** begins at the oldest: a second worker's first tick, on the same store, asks for the 1st to the 100th.
- **A tick whose read fails** leaves the place: the tick after it asks for those that the failed one would have asked for.
- **Recalls.** The first three tests, with recalls whose return debit is `asking`. The place of the recalls is not that of the instructions: with 150 instructions and 150 recalls that never end, the second tick asks for the 101st to the 150th and the 1st to the 50th of each.
- **Clearing.** With 100 credits of window 1 that never get an answer, and 20 of window 2 that the backend books: the first tick asks for the 100, the second for the 20 and after them for the 1st to the 80th, and window 2 is `settled` at the second tick. Window 1 stays `settling`. With 250 credits in three windows that never get an answer: the round, as for instructions, by window and then by booking reference.
- **A tick without the lock.** While the test holds the clearing lock, a tick asks for nothing. The tick after it asks for those that it would have asked for.
- **What stays.** After the tests above: no instruction, recall or clearing booking has another state than the backend's answers give it; `GET /operator/payments/waiting-work` gives the 100 that have waited longest; and `payments:waiting` is as CH7's tests say.

### R11 An amount of more than 21 characters

In `Primitives.Tests`:

- `10.5` with 17 zeros, 21 characters, is read as `10.50` of NZD. With 18 zeros, 22 characters, none is read. `-` and 15 nines, a point and four zeros, 21 characters, is read. The same with five zeros is not.
- 22 digits, 22 zeros, and 22 characters of which one is a letter: none is read.
- The test that read `10.5` with 200 zeros now reads none. Every other test of CH4's list for R8 still passes.

In `Channels.Tests` and `Payments.Tests`: the payment route answers `400`, `invalidRequest`, with `amount.amount` in the `detail`, for the amount of 22 characters, and nothing is recorded; the operator route that injects an inward payment does the same.

In `Contract.Tests`, against the bank under test: an instruction with an amount of 22 characters is answered `400`, `invalidRequest`. The same instruction id with `10.50` is then `accepted`: the first request used up nothing.

### R12 to R14 The two frames

In `Channels.Tests`, with a route table of the test's own that has `GET /v1/things/{thing}` and `POST /v1/things`, and in `Platform.Tests`, with a table that has `GET /operator/test/things/{thing}` and `POST /operator/test/things`. Each `GET` route gives back the value that it was given. The tests send the path as it is written here.

- **Decoded once.** `%41` gives `A`. `%2541` gives `%41`. `a%2Fb` gives `a%2Fb`. `a%20b` gives `a b`. `%C4%81` gives `ā`.
- **An empty segment.** `//v1/things/a`, `/v1//things/a`, `/v1/things//a`, `/v1/things/a/` and `/v1/things/`: each `404`, `unknownRoute`, and the route was not called. The same five for the operator frame, of which `//operator/test/things/a` is no operator path and gets what the operator listener gives such a path (CH2 R55).
- **With no good credential,** `//v1/things/a` is answered `401`, as `/v1/things/a` is.
- **A method in another letter case.** `get`, `Get` and `gET` to `/v1/things/a`: each `405`, `unknownRoute`, with `Allow: GET`. `post` to `/v1/things`, with a body: `405`, with `Allow: POST`, and the body was not read. The same for the operator frame.
- **What stays.** `GET /V1/Things/a` gives `a`. `PUT` is `405`, as before. Every test of CH1's list for R21 and of CH2's list for R57 still passes.

In `Contract.Tests`, against the bank under test, with an account whose feed has entries. The requests are sent with the path as it is written:

- The feed route with each `9` of the account number written as `%2539`: `400`, `invalidRequest`. With each written as `%39`: `200`, and the same page as with the account number written plainly.
- The feed route with a `/` at its end, and with `//` after `/v1`: `404`, `unknownRoute`.
- The feed route with the method `get`: `405`, `unknownRoute`, with `Allow: GET`.
- Every response passed the check of CH1 R27.

In `Hosts.Tests`: at the operator listener, `GET /operator/channels/feeds/` and `get /operator/channels/feeds` answer `404` and `405`, and `GET /operator/channels/feeds` answers `200`.

### R15 The write that ends a return debit

In `Payments.Tests`, against a test database, with a canned booking backend that, when it is asked, first runs a step of the test's own:

- **A recall whose return debit has ended behind its back.** While the backend is asked for the debit of a recall, the test moves the return debit to `refused`, with `accountBlocked`, as another writer would. The backend then answers booked. The use case gives "try again later", and does not fail. The return debit is `refused` with `accountBlocked`, as the test wrote it, and the log has one entry of level `Error` with the booking reference. The same request again is told refused, with `accountBlocked`, and the backend is not asked.
- **A return instruction, the same.** While the backend is asked, the test moves the return debit to `booked`. The backend answers refused. The request gives "try again later". The store holds no answer for the instruction, its state is `received`, and the return debit is `booked`.
- **The way that is usual.** With no step of the test's own, every test of CH6's lists for R16 and R24, and of CH10's list "R10 to R12", still passes.
- **One statement.** With twenty writers that each end one return debit at once, ten to `booked` and ten to `refused`, each in a transaction of its own and with no lock above them: one changes the row, nineteen change none, and the row holds what the one wrote.

### R16 An alert that each worker tells once

In `Channels.Tests`, against a test database and the canned backend:

- **A stop that nobody told of.** The store holds a feed that is stopped with `balanceDiffers`, as a run leaves it, and the canned backend still gives the balance that differs. A worker starts. Its first run for the feed logs one entry of level `Error`, with the account number and the reason. The counter `mybank.channels.feed.stops` has not moved. Its second run logs one entry of level `Warning`, and none of level `Error`.
- **A stop at an item.** The same with a feed that is stopped with `itemCurrency`: the entry of the first run has the item's source reference.
- **A stop that the worker made** is told once: the run that stops the feed logs the `Error` and counts 1, and the next logs the `Warning`. This is CH2's test of R46. Until now that test gave each run a memory of its own, which is now what a new worker has. It is changed to keep one worker across its runs.
- **Another reason** is told anew: a feed that the worker has told of with `balanceDiffers`, and that a run then finds with `itemCurrency`, gets the `Error`, and the counter does not move.
- **Started again, and stopped again.** After a check that agrees, the log has the entry of level `Information`. When the feed stops once more for the first reason, the run logs the `Error`, and the counter is 2.
- **Two workers** on one store, with one stopped feed: each logs the `Error` once.
- **A jump that nobody told of.** The store holds an open jump from `2026-12-08` to `2027-01-01`, and the canned backend gives `2027-01-01`. A worker's first tick logs one entry of level `Error`, with both dates and the limit, and the counter `mybank.channels.business_date.jumps` has not moved. Its second tick logs the `Warning`. A tick that writes a jump itself logs the `Error` and counts 1, as CH10's tests say.

### R17 to R20

In `Contract.Tests`, with no bank: every check of CH1 R1 to R11 and of CH10 R35 to R37 runs on the real files and finds nothing. The described and the landed version are `0.8.0`, and the two descriptions are the same, byte for byte.

In `Hosts.Tests`, with a stand-in as Fineract:

- **A slow feed, end to end.** With two feeds: the stand-in gives no response for the journal of the first account. Within a few ticks an entry that the test books on the second account is served by `bank-api`, and the log of `bank-worker` has a `Warning` that names the first account. When the stand-in answers again, an entry of the first account is served.
- **A worker that starts beside a stopped feed.** A feed is stopped. `bank-worker` is stopped and started. Its log has one entry of level `Error` that names the feed's account.

R19 and R20 have no automated test of their own. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, give it the account, and issue a credential for it.
2. With `curl --path-as-is`: the feed of the first account with a `/` at its end answers `404`, `unknownRoute`; with `-X get`, `405` with `Allow: GET`; with each `9` written as `%2539`, `400`; and written plainly, `200`.
3. A payment instruction with the amount `10.5` and 18 zeros answers `400`, `invalidRequest`. The same instruction with `10.50` answers `accepted`.
4. `stop`, by the legacy tooling. Three payment instructions are sent, and each answers `503`, `unavailable`. `GET /operator/payments/waiting-work` shows the three. `start`. Within two minutes the read shows nothing, and each of the three, sent again, answers `accepted`.
5. A feed is started for `99-0001-0000002-001` in `NZD`, which is wrong: the account is in USD. Within a minute `/health` has `channels:feeds` `degraded`. `bank-worker` is stopped and started again, from the Aspire dashboard. Its log has one entry of level `Error` that names the account, and a minute later one of level `Warning`. The feed is withdrawn, as CH10 says.
6. `git status` shows no new file, and no file of the repository holds a secret.
7. The legacy bank is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41).

A slow feed and a hundred that never end are not shown by hand: the legacy bank has six corporate accounts, and nothing by hand makes Fineract slow for one of them. The tests show both.

## Behaviour commits

The step marked "wiring" has no logic and is exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`, `database/schema/` or `docs/contracts/`.

1. **A tick of intake waits for no run** (R1 to R6, and R19 for the canned backend). The red commit has the canned backend that holds an account's activity back, and the tests of the list "R1 to R6", which fail because the first tick has not ended while a run goes on. The green commit changes the worker. CH2 R32 changes here. Red, then green.
2. **The round of completion** (R7, R8, R10). The red commit has the domain calculation with a body that throws, and the tests, of which those of the domain code fail on the exception that an assertion expects not to see, and those of completion on the hundred that is asked for again. CH4 R24 and CH6 R27 change here. Red, then green.
3. **The round of clearing** (R9). CH5 R16 changes here. Red, then green.
4. **An amount of more than 21 characters** (R11). CH4 R8 changes here. Red, then green.
5. **A path parameter is decoded once** (R12), in both frames. CH3 R13 and CH2 R61 gain a sentence here. Red, then green.
6. **A path is matched whole, and a method exactly** (R13, R14), in both frames. CH1 R21 and CH2 R57 change here. Red, then green.
7. **The write that ends a return debit** (R15). CH6 R14, R16 and R24 gain a sentence here. Red, then green.
8. **An alert that each worker tells once** (R16). CH2 R46 and CH10 R33 change here. Red, then green.
9. **What a client sees, and the hosts** (R17, R18, and the contract tests and the tests of `Hosts.Tests`). No red: every rule that these tests hold was built in steps 1 to 8, and no production code changes. Each test is shown to assert, by one expected value changed and not committed.
10. **Wiring: how to work** (R20). The two guides, and the seven steps shown by hand.

Packages used: none that the projects do not have.

CH11 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | The tracking table, and "Current work": the spec is a draft. |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 36: the text of an amount that the bank reads has at most 21 characters. |
| When this spec is accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 17: a feed has a pace of its own, and a tick waits for no run. Point 30: an alert is told by each worker that finds it. Point 48: `bank-worker` takes up waiting work in rounds, a hundred at a tick. |
| When this spec is accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | ADR 0006 points 19 and 30, as first used: four cases that the description never had are refused, with no version; a path is matched whole and its parameter is decoded once; a method is compared exactly. ADR 0007 point 25: the same for an operator route. |
| When this spec is accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | Section 7, row 31, section 9 and the tracking table. "Current work". |
| Step 1 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [../glossary.md](../glossary.md) | CH2 R32, and "What these rules do not see": a feed that is passed over. The rows "Intake run" and "Intake": a tick asks for a run, and waits for none. |
| Step 1 | [ch8-the-end-of-day-statement-as-camt-053.md](ch8-the-end-of-day-statement-as-camt-053.md), [ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) | CH8 R12 and CH10 R32: the business date of a run that waited. |
| Step 2, step 3 | [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md), [../glossary.md](../glossary.md) | CH4 R24, CH5 R16 and CH6 R27, and in each "What these rules do not see": the hundred that never ends is mended, and a long tick is not. The row "Completion". |
| Step 4 | [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md) | CH4 R8 and R11, and CH5 R9: the 21 characters. |
| Step 5, step 6 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md), [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | CH1 R21 and "What these rules do not see". CH2 R57 and R61. CH3 R13. |
| Step 7 | [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md) | CH6 R14, R16 and R24. |
| Step 8 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md), [../glossary.md](../glossary.md) | CH2 R46 and CH10 R33. The row "Alert". |
| Step 10 | [../guides/host-configuration.md](../guides/host-configuration.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R20 lists. |
| When CH11 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. If CH has closed by then, the roadmap that is open says so in its place (CH roadmap, section 7, row 31). |
