---
title: "CO2: The change of backend"
status: accepted
language: en
created: 2027-01-03
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/operator-routes.md
  - docs/roadmaps/co-cutover.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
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
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg9-transform-and-package.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/guides/build-and-test.md
---

# CO2: The change of backend

The first item of the [CO roadmap](../roadmaps/co-cutover.md). It stands on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) points 51 to 57 for what a change of backend may not change; on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) R18, R23, R25, R27, R31 to R35, R40 and R42 to R47 for the feed, intake, the backend balance check and the serving limit; on [CH8](ch8-the-end-of-day-statement-as-camt-053.md) R11 to R18 and [CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R18, R20, R27 and R31 to R34 for the statement days, the reads of an operator and the accepted business dates; on [CH4](ch4-payment-instructions.md), [CH5](ch5-simulated-clearing.md), [CH6](ch6-return-of-an-inward-payment-and-recalls.md) and [CH7](ch7-credentials-and-what-the-bank-reports.md) R30 for the payments module's records and its waiting work; on [CH9](ch9-the-fineract-adapter-reading.md) and [MG1](mg1-the-new-core-as-the-second-backend.md) R4 and R15 to R18 for the two adapters and their intake positions; and on [MG3](mg3-the-load-path-in-the-new-core.md) R16 and R28 for what a load books to an account.

This spec was written on 2027-01-03, when every item of MG had landed, was accepted on that day, after MG had closed and CO had opened, and has landed. The user decided rows 3 and 6 of section 7 of the roadmap on the same day, before it was written: ADR 0005 is amended and no new ADR is written, and the two stores reach another database as a backup of the bank's database. With the acceptance the user had one gap of the draft put right: a tick of a host between backends takes no business date (R4, R15 and R26).

## Summary

Until now a bank has one backend for as long as its database lasts. A bank that ran beside Fineract keeps a channel store and a payments module's store whose feeds were filled from Fineract, and nothing lets those feeds go on in the new core: whoever changes the backend resets the database, and with it everything that a consumer was served (MG1 R39). CO2 builds the change of backend under a bank that has served entries and taken payment instructions. After it, on one machine and by hand, a local bank that ran beside the legacy bank goes on in the new core, and what a consumer holds is still good: every entry id, every cursor, every statement balance, every payment id and every answer.

It adds:

- **the backend of a feed**: the channel store keeps, for each feed, which backend it is in. A run of intake gives a feed its backend, and intake passes over a feed that is in another backend than the host's;
- **the carry-over**: a step that an operator asks for, once for the bank, which moves every live feed from one backend to the host's, and a record of it for each feed. It is refused as a whole, and changes nothing, unless the bank and each feed are as R8 to R10 say. The intake position that a feed is given stands at the end of the account's activity in the new backend, so what a load booked is never taken in as an entry;
- a read that says, without changing anything, what stands in the way of a carry-over: the go/no-go checkpoints of CO3 call it;
- **the booking gate**: while a live feed is in another backend than the host's, the payments module asks the backend for no booking, records no instruction, and carries no settlement window out. So a host that is given another backend than the one its store is in loses nothing and books nothing in the wrong place;
- in `/health`, what a host says of a store that is in another backend, and the backend's name;
- **the store figures**: for each of the two stores, the number of rows and a digest of every table, by which a database that was backed up and restored elsewhere is shown to have arrived as it left;
- four operator routes: the carry-over, its check, and the figures of each store;
- a contract test in which the backend of the bank under test changes under the reference consumer, from the Fineract stand-in to the new core.

When CO2 has landed, the repository has one new file:

```
database/schema/
  0034_feed_backend_and_carry_overs.sql
```

CO2 adds no project and no setting. It changes nothing of the backend port, of either adapter, of the new core, of the migration tool or of `legacy/` (R1). It makes no contract change, and the contract keeps its version.

It leaves these to later items:

- the verbs that back the bank's database up and restore it, and the file that a backup travels as: CO1 (CO roadmap, section 7, row 18). CO2 decides that the two stores move by them (R24) and builds the figures that are compared afterwards;
- the freeze window, the go/no-go checkpoints as commands, the runbook and rollback: CO3. CO2 gives the reads that the checkpoints call (R13, R25);
- one command for a rehearsal, and the reference consumer with a memory that outlasts its process: CO4;
- a carry-over of some feeds and not of others, a booking gate for one account, and a feed whose account stays in Fineract: CX2 and CX4. The record of a carry-over is one for each feed so that CX can make it so (CO roadmap, section 6);
- a difference that is booked in the new core as a posting of its own, so that a feed shows it as an entry: not built (R10). If a migration ever needs one, it is a rule of the mapping, and it needs a position that stands before that posting;
- the correcting entry of ADR 0005 point 14: still not built (CH10 R30).

### The choices the roadmap left

The CO roadmap left these to this spec (section 7, rows 7 to 9, and the part of row 6 that the user's decision left).

| Choice | Decided | Rule |
|---|---|---|
| How the channel store knows which backend a feed is in | A column of the feed's row, which a run of intake writes once and only a carry-over changes. It is not worked out from the source references or from the form of an intake position. | R2, R3 |
| What a feed is that goes on in a second backend | The same feed: the same row, the same entries, the same sequence numbers. Two things of it change, its backend and its intake position, and a record says so. | R2, R6 |
| Whether a changed `Backend:Name` carries anything over | It does not. A host that finds live feeds in another backend passes them over, asks its backend for no booking, and says so in `/health`. | R4, R17, R18, R20, R22 |
| Who asks for the carry-over, and for which feeds | An operator, through a route of `bank-api` on the new backend, once for the bank: every live feed that is in the backend that the request names. | R7, R11 |
| What the step refuses | Everything, when one condition fails. It names every condition that fails, for the bank and for each feed. | R8 to R12 |
| What has to be true of a feed in the backend that it leaves | It is not stopped, and its latest backend balance check agreed, at its last sequence number, with the latest accepted business date. | R9 |
| What has to be true of a feed in the backend that it goes on in | The backend has the account, in the feed's currency, with a balance that is the feed's last statement balance. | R10 |
| **A feed whose balance in the new backend differs** | It is not carried over, and so no feed is: the step is refused, with both balances, and nothing has changed. A feed that was carried over with a difference could never agree again, because whatever is booked in the new backend to put it right becomes an entry too. Step 6 of the closing demo says that such a feed is carried over and stays stopped while the others are served. With this spec the run of its own of that step ends at the refusal, and a feed that differs at its first check in the new backend is shown by a test (R31). The roadmap was changed when this spec was accepted. | R10, R12, R14 |
| What is done about an account whose balance a cleansing rule changes (`CR7`), and about a feed whose account is not taken on | The legacy bank is put right before the freeze, by a booking that the feed shows as an entry while it is still in Fineract, or the cutover waits. Nothing is booked in the new core for it, and no feed stays behind. CO2 builds nothing for either: the step refuses (R10), and CO3 finds both before the freeze, by the package. | R10 |
| How the intake position in the new backend is set | By reading the account's activity in the new backend through the port, from its start to its last page, and taking the position after that page, which comes with the balance of the same picture. The channel layer still makes no position and reads none. | R10 |
| Whether the first backend balance check is the step's | No. The step writes no check. Intake makes the first check in the new backend at its next run, by the rule that lets any entry out. | R14 |
| Which waiting work may cross | Work that has asked no backend: an accepted payment that no window has taken, a clearing booking that waits for a window, a sent payment, and an inward payment that was booked. Waiting work may not: it may have asked the old backend for a booking. | R16 |
| How the bank knows that no booking is without an outcome | The carry-over asks the payments module how much waiting work there is, and is refused while there is any. The booking gate keeps any from arising between the stop of the old hosts and the carry-over. | R8, R17 |
| The business date across the change | The new backend's business date has to be the latest accepted business date, and every feed's last check has to have been made with it. That is the check that both cores have the same business date, and CH8's condition on a feed's next statement date. | R8, R9, R15 |
| How the two stores reach another database | As a backup of the whole of `MyBank`, restored whole (the user, 2027-01-03). Nothing converts them or loads them. | R24 |
| The check that they arrived as they left | The store figures, read by an operator route of each module on both sides. | R25, R26 |
| Whether a carry-over can be undone, or made a second time | Neither. A feed is carried into a backend once and out of a backend once. The way back is a restore. | R6 |

### What was found while this spec was written

The code was read on 2027-01-03, at the commit that wrote the CO roadmap.

- **The channel store does not know which backend a feed is in.** The feed's row has no such column. An intake position is text that only its adapter reads (CH2 R18). The entries name a backend, and a feed with no entry names none.
- **A changed `Backend:Name` is quieter for the feeds than it is for the payments.** Intake hands the new adapter a position of the old one. Each adapter throws for a position that it cannot read (CH9 R20; MG1 R15), which is a fault of CH2 R40: the run changes nothing, the feed is not stopped, and one entry of level `Error` is logged for each feed at each tick. The payments module, though, asks whatever backend the host has. A new core that does not hold the account refuses with `unknownAccount`, and that is a rejection for good, with `AC01` (CH10 R10): of an instruction that waited, and of one that a consumer sends. A credit of clearing ends `refused` (CH10 R13). So the roadmap's sentence that a wrong setting loses nothing is true of intake and not of the bank, and R17 and R18 make it true of the bank.
- **The planned order of a cutover passes through that state.** After the stores have arrived in another database, `bank-api` runs on the new core before the load, because the first business date and the reference data are made by operator routes (MG7 R11 and R12), and the carry-over is asked of it. A core with no business date answers every booking "try again later" (MG1 R25), which is harmless. From the first business date until the carry-over it would answer by what it holds.
- **The port gives what a carry-over needs, as it is.** A read of an account's activity from its start to its last page gives the position after that page and the backend's balance, as one picture (CH2 R18 and R23). So the step needs no new operation of the port, and the channel layer never makes a position. MG1 R15 and MG3 R28 say that a position can be made for a line without a read of the core: that is true and is not used.
- **An account that was taken on has one line or none.** Its opening posting is its first line, and an account that brought a balance of zero has no line (MG3 R16). So the position that a feed is given after a load is `1:1`, or none.
- **Waiting work is exactly the work that may have asked a backend.** An instruction that is `received`, a recall whose return debit is `asking`, and a clearing booking that is `settling` (CH7 R30). Everything else that is open in the payments module has asked no backend, or has its outcome. The read of CH10 R20 counts the three kinds already.
- **The store finds a booking that two backends made.** Intake finds the payment behind a movement, and the entry that a movement returns, by the booking reference within the feed, whatever backend the entry came from (CH4 R45; CH5 R29). A movement whose booking reference an entry of the feed already carries stops the feed, `itemBookingTwice`. So a return, after the change, of an entry from before it needs nothing new, and a booking that was made in both backends cannot pass unseen.
- **A statement and a cursor ask no backend.** Both are answered from the `channels` module schema alone (ADR 0005 point 11; CH8 R9).
- **`from=reference-data` of the mock run resets nothing** (MG7 R4 and R7). So a hand can load the core of a database that holds two stores with the script as it is, and CO2 changes nothing of it (R33).
- **`Contract.Tests` can take an account on.** It references `Testing`, whose fixtures take a customer and an account on through the core's public interface (MG3). No operator route does.

## Rules

The words of CH2 hold here: a feed, a live feed, activity, an item, a page, the last page, a run, a tick, the serving limit, a stopped feed. The words of CH7 R30 hold for waiting work, and those of CH10 R31 for an accepted business date and for a bank that is held. Words added below.

- **The host's backend** is the backend that `Backend:Name` names for a host (CH9 R1), and **the adapter's name** is the name that its adapter gives in every source reference (CH2 R19). They are the same text.
- **The backend of a feed** is the backend that the feed's row names, or none (R2). A feed **is in** that backend.
- A feed is **in another backend** when it is live, has a backend, and that backend is not the host's.
- A host is **between backends** while its store holds a feed in another backend.
- A **carry-over** moves feeds from one backend, **the backend that they leave**, to another, **the backend that they go on in**.
- `A` is the latest accepted business date of the channel store.

### The port, the contract and the core

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **What does not change.** CO2 changes no interface, no type and no duty of the backend port. It changes nothing in `Backends.Fineract`, `Backends.NewCore`, `Core.*`, `Migration`, `Migration.Extract` and `legacy/`, and nothing of `mock-run.sh` and `parallel-run.sh`. It changes no route and no wire shape of the outward contract, and nothing under `docs/contracts/`: every answer that a client gets under these rules is one that the contract already describes. | CO roadmap, principle 1; ADR 0005 point 51; ADR 0001 point 12 | Review; contract tests; architecture test |

### A feed and its backend

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **A feed is in one backend.** The feed's row names a backend, in the form of CH2 R19, or none. It names the backend in whose activity the feed's intake position is a place, and from which the feed's next entry comes. A feed has no backend until a run has written to its row (R3): such a feed has no entry and no position. From then on the row always names one, and only a carry-over changes it (R11). Every entry that is appended names the feed's backend in its source reference, and the entries before a carry-over keep theirs. This adds to CH2 R27. | ADR 0005 points 9, 18 and 52; CO roadmap, section 7, row 7 | The database; tests |
| R3 | **A run gives a feed its backend.** A run reads the feed's backend with its intake position (CH2 R34, step 2). When the feed is in another backend, the run ends at once: it asks the port for nothing and writes nothing. Each transaction of a run that writes to the feed's row, which is that of a page (CH2 R35), that of the check (CH2 R42) and that of a stop with no page (CH2 R40), reads the backend again under the lock of CH2 R31. With none, it writes the adapter's name. With the adapter's name, it goes on. With another, it writes nothing and the run ends, as for a feed that was withdrawn under a run (CH10 R27). This adds to CH2 R34, R35, R40 and R42. | ADR 0005 points 18 and 52 | Tests |
| R4 | **Intake passes over a feed in another backend.** A tick asks for no run for such a feed (CH2 R32). A feed with no backend gets its run, and so does one in the host's backend. **A tick that finds a feed in another backend takes no business date**: it asks the port for none, decides nothing about one (CH10 R32), and gives the runs that it asks for none, so they end no date (CH8 R12). The date of a backend that the feeds have not gone on in is not the bank's to take as right: a first business date that was set wrongly in the new core would otherwise be an accepted business date for good, or a jump, and no feed could ever be checked with the latest one (R9). The two gauges of CH7 R29 have no value for a feed that is passed over, from the next tick on. A fault of CH2 R40 for an item whose source reference names another backend than the adapter's stands as it is: an adapter gives only its own name. This adds to CH2 R32, CH7 R29, CH8 R12 and CH10 R32. | CO roadmap, section 7, row 7; CH10 R27, as the pattern; ADR 0005 point 51 | Tests |
| R5 | **What a client sees of a feed in another backend.** Nothing new. The feed is answered from the store, up to its serving limit, as a feed whose intake is behind (ADR 0005 point 35): a request at the limit gets an empty page, and no error. A cursor is good. The end-of-day statement of a date that has ended is served. A payment instruction and a return instruction are answered `503`, `unavailable`, by R17. | ADR 0005 points 11, 35 and 38; CH3; CH8 | Contract tests |

### Carrying feeds over

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **The record of a carry-over** is one row of the channel store for one feed: the feed; the backend that it left and the backend that it goes on in; the feed's last sequence number when it was carried over; its last statement balance then, which was the balance that the new backend gave; the intake position that it had, or none; the intake position that it was given, or none; the business date `A`; the system time; and the operator's name. It is written once, and is never changed or removed: the module login may not update or delete it. A feed has at most one record that names a backend as the one it goes on in, and at most one that names a backend as the one it left, and keys keep both. A feed is also never carried back into a backend that it left, so a carry-over is not undone by a second one: no key can hold that, and the use case refuses it (`leftBefore`, R9). | ADR 0005 points 13 and 52; ADR 0002 point 13; ADR 0007 point 38; CO roadmap, section 6 and section 7, row 7 | The database; tests |
| R7 | **A carry-over is for the bank.** A request names two backends, each in the form of CH2 R19, and they are not the same. The feeds of the carry-over are every live feed that is in the backend that the request says they leave. A withdrawn feed is not carried over, and neither is a feed with no backend: the first run of such a feed gives it the host's backend, and it starts at the account's first activity there (R3; MG3 R28). A feed that is in the backend that the request says they go on in is left as it is. | CO roadmap, section 7, row 7, and principle 14 | Tests |
| R8 | **What has to be true of the bank.** The table "The reasons of the bank" under "Routes and wire shapes" gives each reason by its word. Two belong to the side that is left: the bank is not held at a jump of the business date (`held`), and the payments module has no waiting work (`waitingWork`, R16). Two belong to the side that the feeds go on in, and are looked for only by a host whose backend it is: the port gives the backend's business date (`backendUnreachable`), and that date is `A` (`businessDateDiffers`). A backend that gives an earlier date, a later one, or none, is not the backend of this bank on this day. | ADR 0005 point 55; ADR 0003 point 29 and the amendment of 2026-12-30; ADR 0010 point 14; CO roadmap, section 7, rows 8 and 9 | Tests |
| R9 | **What has to be true of a feed in the backend that it leaves.** The first of these that holds is the feed's reason, and a feed with none is ready to leave. `leftBefore`: a record of R6 names the backend that the feed is to go on in as the one that it left. `stopped`: the feed is stopped. `notChecked`: the feed has no backend balance check, or its latest check did not agree, or is not at the feed's last sequence number, which is so when a run ended before its check. `checkedOnAnotherDate`: the business date of its latest check is not `A`, or the check has none. So a feed that is ready has agreed with the backend that it leaves, at its last entry, after that backend gave the date `A`. Its serving limit is then its last sequence number, and every date before `A` has ended for it (CH2 R43; CH8 R14). All of this is read from the store. That the backend booked nothing after that check is not the bank's to know (CO3). | ADR 0005 points 27 to 30 and 53; CO roadmap, principle 2 and section 7, row 7 | Tests |
| R10 | **What has to be true of a feed in the backend that it goes on in, and the position.** A host whose backend it is asks the port for the account's activity from its start, with no position, and then after the position of each page, until a page is the last (CH2 R18). It keeps nothing of the items. From the last page it takes the position after it, which is none when the account has no activity, and the balance (CH2 R23). The feed's reason is the first of these that holds. `unknownAccount`: the backend does not have the account. `backendUnreachable`: the port answered unreachable for one of the pages. `currencyDiffers`: the balance is in another currency than the feed's. `balanceDiffers`: the balance is not the feed's last statement balance, as money, with no tolerance. An exception from the port is a fault, and ends the request. A feed with no reason **can go on** at that position: everything that the backend holds for the account is before it, and adds up to what the feed says. So what a load booked is never taken in (MG3 R28), and neither is anything else that stood in the account before. No feed is carried over with a difference, and CO2 builds nothing that books one away. | ADR 0005 points 18, 28 and 53; MG1 R15 to R17; MG3 R16 and R28; CO roadmap, principle 3 and section 7, row 7 | Tests |
| R11 | **Carrying over.** `Channels` has a use case that is given the two backends and the operator's name, and reads the system time from the `TimeProvider`. (1) When the backend that the feeds go on in is not the host's, it answers **not this backend**. (2) It reads the live feeds, with no lock. When one is in a backend that is neither of the two, it answers **third backend**. When none is in the backend that they leave, it answers **already carried over** if a live feed has a record of R6 with these two backends, and otherwise **nothing to carry over**. (3) It gathers the reasons of R8, R9 and R10, with no transaction open: it asks the payments module for the number of waiting work of each kind (CH10 R20), asks the port for the business date, and reads each feed's account as R10 says, in the order of the feeds' numbers. (4) With any reason it answers **refused**, with every reason, and has written nothing. (5) Otherwise, in one transaction of the `channels` module schema, run by CH2 R9, it takes the lock of CH2 R31 on the row of each feed, in the order of their numbers, and holds each row to what step 2 and step 3 read: the feed is live and in the backend that it leaves, it is not stopped, and its last sequence number, its intake position and its latest check are the same. It also holds that no other live feed is in that backend, that the bank is not held, and that `A` is still the latest accepted business date. With any difference it writes nothing and answers **refused**, with `movedMeanwhile`. Otherwise it writes, for each feed, the record of R6, and to the feed's row the new backend and the new position, and answers **carried over**. All of it commits together or none of it does. The use case appends no entry, writes no backend balance check, moves no serving limit and ends no date. | ADR 0005 points 52 and 53; ADR 0002 points 38 and 39; ADR 0007 points 3 and 33; CO roadmap, section 7, row 7 | Tests |
| R12 | **A repeat is harmless by what it asks for.** The request names a state: no live feed is in the first backend, and those that were are in the second. When that is so, the answer is **already carried over**, and nothing is written. A request that was refused wrote nothing, and is asked again when what stood in its way is gone. Of two requests at once, the locks of R11 let one go first, and the other finds the rows changed and is answered refused, and then already carried over. A run of intake by a host of the backend that is left, which read a page before the carry-over committed, finds another position under its lock and writes nothing (CH2 R35). | ADR 0007 points 29 and 31 | Tests |
| R13 | **The check.** `Channels` has a use case that is given the two backends and changes nothing. It gathers what steps 2 to 4 of R11 gather and answers **ready**, **not ready** with every reason, **already carried over**, **nothing to carry over** or **third backend**. In a host whose backend is not the one that the feeds go on in, it looks at the side that is left alone, which needs no backend, and says that it did: so the bank beside the legacy bank is asked before it is stopped, and the bank on the new core is asked before the carry-over. It is a read like those of CH10 R17, but that it may ask the port. | CO roadmap, principle 4 and section 7, rows 7 to 9 and 13 | Tests |
| R14 | **The first backend balance check in the new backend** is intake's, at the feed's next run, by CH2 R34 and R42 as they are. The run reads after the position that the feed was given, takes in what has been booked since, and compares. Until that check agrees, nothing from the new backend is served: every entry from it is above the serving limit (CH2 R43). When it does not agree the feed is stopped, and starts again only when a check agrees (CH2 R44 and R45). The entries from before the carry-over are served throughout, and the time of the feed's last check that agreed stays the one from the backend that it left until a check in the new one agrees (CH3 R26). This is the rule of ADR 0005 point 29, and no new one. | ADR 0005 points 29, 31 and 53; CO roadmap, principle 3 | Tests; contract tests |
| R15 | **The business date and the statement days.** A carry-over writes no statement day and changes none. The feed's next statement date stays, and is `A` (R9). The accepted business dates stay, and the dates that the new backend gives are judged against them as before (CH10 R31): `A` is accepted, so the first tick after the carry-over takes the new backend's date as right and is not held. Before the carry-over no tick takes it (R4). The first check in the new backend that agrees ends no date, because the date is `A`. The close of `A` in the new backend is then the first date that ends for the feed there: its statement has the closing balance of the statement before as its opening balance, whichever backend the entries of either came from. The end-of-day statement of a date before the carry-over is written from the statement day and the entries that the store keeps, and asks no backend (CH8 R9). This is what CH8 left to CO2. | ADR 0005 point 51; ADR 0003 point 17; CH8 R11, R14 and R16, and "What these rules do not see"; CO roadmap, section 7, row 9 | Tests; contract tests |

### Bookings

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **What crosses, and what does not.** The table "The payments module's records across a change of backend" below says it for each record. In short: waiting work does not cross, because its booking may have been asked of the backend that is left, and the new backend does not know the booking reference. Everything else that is open crosses as a record: its next booking is asked of the new backend under a booking reference that no backend has seen. A carry-over is refused while there is waiting work (R8). Waiting work ends by itself while the hosts run on the backend that is left: completion and clearing ask again until the backend has answered (CH4 R24; CH5 R16). | ADR 0005 points 47, 54 and 55; CH7 R30; CO roadmap, principle 2 and section 7, row 8 | Tests |
| R17 | **The booking gate.** The public interface of `Payments` has an interface with one question: whether the bank may ask its backend for a booking now. The answer is open or closed. `Payments` asks it in four places. **Taking a payment instruction or a return instruction**, when the channel layer hands it one after the checks of its route that need no backend (CH4 R12), and before `Payments` reads or records anything: with a closed gate the answer is "try again later", which the route gives as `503`, `unavailable`, and no instruction is recorded, also when the instruction id has an answer already. **A recall**, in the same way: the operator route answers `503`, `unavailable`, and no recall is recorded. **A tick of completion** and **a tick of clearing**, each at its start: with a closed gate the tick ends and has changed nothing, so no window is cut off, no booking is asked for and no window is settled. What asks no backend is not held by the gate: an inward payment is injected, a payment is said to come back, and a window is asked for, each as a record, as before. With no other implementation composed, the gate is open. This adds to CH4 R12 and R24, CH5 R14 and CH6. | ADR 0005 points 48 and 55; ADR 0001 points 5 and 28; CO roadmap, principle 2 | Tests |
| R18 | **When the gate is closed.** `Channels` gives the implementation, and a host that has a backend composes it: the gate is closed while the host is between backends, which is one read of the channel store, with no lock, made at each question. It is open for a store with no feed, and for feeds that have no backend. So from the moment a host starts on another backend than the one its store is in, until the carry-over commits, the payments module records no instruction and asks for no booking, and the number of waiting work cannot grow. The gate is for the bank as a whole, as a carry-over is: CX2 makes it one of an account. `Payments` still knows nothing of feeds (CH10 R27). | CO roadmap, section 7, rows 7 and 8; ADR 0001 point 28 | Tests; hosts tests |
| R19 | **Business in flight, after the change,** needs no code of CO2, and a test shows each case (R31). An instruction that is sent again finds its idempotency record and gets its first answer, and nothing is booked (ADR 0005 point 46). An accepted payment is sent by the next settlement window, which books nothing for it (CH5 R15). A payment that was sent before comes back: its credit is booked in the new backend, and the entry made from it names, as its return of, the entry of the debit, which came from the backend that was left (CH5 R29). An inward payment that was injected before and not booked is booked in the new backend. An inward payment that was booked before is returned by a return instruction, or recalled: the debit is booked in the new backend, and its entry names the entry of the credit (CH6). | ADR 0005 point 54; CO roadmap, closing demo, step 8 | Tests; contract tests |

**The payments module's records across a change of backend**

| Record, and its state when the hosts of the old backend stop | Crosses | After the carry-over |
|---|---|---|
| An instruction, of either kind, that is `received` | No: waiting work | Nothing: the carry-over is refused while it is so. |
| A recall whose return debit is `asking` | No: waiting work | Nothing: the carry-over is refused while it is so. |
| A clearing booking that is `settling` | No: waiting work | Nothing: the carry-over is refused while it is so. |
| An instruction that is `accepted` and that no window has taken | Yes | The next window sends it, and books nothing. |
| An instruction that is `sent` | Yes | It may come back: the credit of its return is a clearing booking, booked in the new backend. |
| A clearing booking that is `waiting`, of an inward payment or of a return | Yes | The next window takes it, and asks the new backend for the credit under its booking reference, which no backend has seen. |
| A settlement window that is `requested` | Yes | The first tick of clearing with an open gate cuts it off. |
| A settlement window that is `settling`, with no clearing booking of its batch `settling` | Yes | The first tick of clearing with an open gate settles it. |
| An inward payment whose credit is `booked` | Yes | It may be returned or recalled: the debit is booked in the new backend under a new booking reference. |
| An instruction that is `rejected` or `returned`; a clearing booking that is `booked` or `refused`; a return debit that is `booked` or `refused`; a window that is `settled` | It has ended | It is a record, and nothing asks a backend for it again. |

### What the hosts report

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **`channels:feeds` and `channels:backend`.** In a host that has a backend, `channels:feeds` has one field more, `inAnotherBackend`: the number of live feeds in another backend than the host's. The check is `degraded` while it is above zero, whatever else it finds. In a host with no backend the field is left out. `channels:backend` has one field more, `backend`: the name of the host's backend. Both read what they read today and ask no backend. This adds to CH2 R47, CH7 R28 and CH9 R28. | CO roadmap, item CO2: "What `channels:feeds` and `channels:backend` say in each case" | Tests; hosts tests |
| R21 | **Reading the feeds.** The read of CH10 R18 gives two things more for each feed: its backend, or nothing; and its carry-overs, the first first, each with the two backends, the sequence number, the business date, the system time and the operator's name. This adds to CH10 R18. | ADR 0007 points 26 and 30; CO roadmap, section 9 | Tests |
| R22 | **A changed `Backend:Name`.** The table "A host and its store" below gives what a host does for each case. A setting alone carries nothing over, stops no feed, rejects no instruction and books nothing. A host still starts: the store is read when a tick or a request needs it, and not before the host listens. | ADR 0001 point 28; CH9 R1 and R4; MG1 R4 and R39 | Hosts tests |
| R23 | **What is logged.** The use case of R11 logs one entry of level `Information` when it has carried feeds over: the two backends, the number of feeds, the business date and the operator's name. A refusal is logged at level `Warning`, with the words of its reasons and no account number. A worker that finds feeds in another backend at a tick of intake logs one entry of level `Warning`, with their number and both names, when it first finds them and when their number changes, and one of level `Information` when it finds none again. A worker that finds the gate closed at a tick of completion or of clearing logs one entry of level `Warning` when it first does, and one of level `Information` when it finds it open again: one for the worker, whichever of the two found it. What a worker has told of is in its memory alone (CH11 R16). CO2 adds no metric. | CH2 R46; CH11 R16; ADR 0007 point 39 | Tests |

**A host and its store**

| The live feeds of the store | Intake | The booking gate | `channels:feeds` | A client |
|---|---|---|---|---|
| All in the host's backend, or with none | Runs each, as CH2 R32 says | Open | As CH2 R47 says, with `inAnotherBackend` at `0` | As before. |
| Some or all in another backend: the setting was changed and nothing was carried over, or a store that was carried over is given its old backend | Passes those over. Runs the others, with no business date. | Closed | `degraded`, with their number | Reads every feed up to its serving limit. Gets `503`, `unavailable`, for an instruction. |
| The same, in a host with no backend | No tick (CH2 R49) | Not composed | As CH2 R47 says, without the field | As before CO2, for a host with no backend. |

### The two stores in another database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **How the two stores are moved.** The channel store and the payments module's store reach another database in one way: as a backup of the whole of `MyBank`, taken by the owner login after both hosts have stopped, and restored whole (ADR 0002 point 35). Nothing reads a record of either store and writes it again, so every id, sequence number, statement balance, answer and hash of a credential arrives as it left, and the rights that keep the append-only tables come with the schema. No public interface of `Channels` or of `Payments` takes on a record that the module did not make, and the migration tool loads neither store: ADR 0001 point 36 speaks of what the migration tool loads, which is the core. The package of MG9 does not change and does not hold the backup: a package is the same, byte for byte, for the same input (MG9 R4), and a backup is not. The backup travels beside it. Four things have to be true, and each is a checkpoint of CO3: both hosts of the source have stopped; the core of the source has no business date, so that the load finds a core that it can give its first (ADR 0010 point 14); the target's build carries the schema scripts of the source, which the start-up check of each host holds (ADR 0002 point 21); and the figures of R25 are the same on both sides. The verbs that take a backup and restore it, the form of the file, and the logins of the target are CO1's. On one machine nothing is moved: the core of the database that holds the two stores is loaded, as R33 has it. | ADR 0005 point 51; ADR 0001 point 36; ADR 0002 points 35 and 36; ADR 0010 point 5; CO roadmap, section 7, row 6 (the user, 2027-01-03) | Review; CO1 and CO3 |
| R25 | **The store figures.** `Platform` has the making of the figures of a module schema from the model of its `DbContext`: for each table, in the order of their names, the table's name, the number of its rows, and a digest. The digest is the SHA-256, as 64 hexadecimal digits in lower case, of the table's rows in the order of its primary key, each row as the values of its columns in the order of the columns' names, written by the table "How a value is written" under "Domain types". The rows are read as a stream, and no table is held in memory. `Channels` and `Payments` each have a use case that gives the figures of its own module schema, connected as its own module login, with no lock. The figures hold no content of a row: no account number, no name and no secret. They describe one moment only while nothing writes to the store. | CO roadmap, section 7, rows 6 and 13; ADR 0001 point 36; ADR 0002 point 10 | Tests |
| R26 | **When the figures are equal.** A database that is a restore of a backup of another gives the same figures as that one gave when the backup was taken, under the same build. A row that was changed, added, removed or exchanged for another changes the digest of its table. A carry-over changes the figures of `Feed` and of `FeedCarryOver` in the `channels` module schema and no other, and nothing else changes while the host is between backends and no operator asks for anything: a tick takes no business date then (R4), and with a closed gate no instruction is recorded and no work is done (R17). One thing would: a live feed with no backend gets its first run, which writes its entries and its check (R3). So the comparison is made after the restore and before the carry-over for every table, and after it for every table but those two. | CO roadmap, section 7, row 13 | Tests |

### Operator routes and the database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **Four routes.** In the table of `Channels` (CH2 R61): `POST /operator/channels/carry-overs` calls the use case of R11, and is harmless to repeat by what it asks for (R12); `GET /operator/channels/carry-overs/{fromBackend}/{toBackend}` calls that of R13; `GET /operator/channels/store-figures` gives the figures of the channel store. In the table of `Payments`: `GET /operator/payments/store-figures` gives those of the payments module's store. The `POST` is given the operator's name by the frame. Each route does nothing but call its use case and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a refusal. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the route (CH2 R63). | ADR 0007 points 7, 9, 22 to 26, 28 to 33, 38, 41, 43, 46 and 48; CH2 R61 to R63 | Tests |
| R28 | **The script.** `database/schema/0034_feed_backend_and_carry_overs.sql`, owned by `Channels`, adds the column of R2 to `channels.Feed` and the table `channels.FeedCarryOver`, as "Tables" has them. It gives each feed that has an entry the backend that its first entry names, and leaves a feed with no entry without one: at the time of this script every entry of a feed names one backend (MG1 R39). It denies the module login an update and a delete of the new table. | ADR 0002 points 13, 17 and 21; R2 and R6 | The database; tests of the schema applicator |

### Tests and tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **Two canned backends.** The tests of `Channels` make a store with feeds that were filled from one canned backend, and carry them over to a second, which has another name. They need no host, no Fineract and no new core. The tests of `Payments` give the payments module a gate that a test opens and closes. | CH2, the canned backend; ADR 0005 point 58 | Tests |
| R30 | **A bank under test that changes its backend.** The bank under test (CH3 R29) gets one ability: to go on with a second test backend on the same database. It stops both hosts, makes the second test backend, and starts both hosts with that one's settings. For that the test backend of the new core is made in a second way: with the business date that it is given as its first, in fast-forward, with its chart and its products, and with no date closed and no account of its own. It takes on each account that the test names, under the account number and with the balance that the first test backend gives, by the fixtures of `Testing` that take a customer and an account on (MG3), connected as the core's module login. That is one more place where `Contract.Tests` reaches the database, beside the two hooks of MG1 R31, since no route takes an account on. The test backend of Fineract changes in one thing: its accounts have numbers that the account number rule of the new core takes, as those of the legacy bank do. This adds to CH3 R29 to R31 and MG1 R28, R29 and R31. | ADR 0006 point 67; CH3 R29 to R31; MG1 R28 to R31; CO roadmap, principle 11 | Contract tests |
| R31 | **The contract test of a change of backend** has a bank under test of its own, and runs once: from `fineract` to `newcore`. The reference consumer holds what it pulled before the change and goes on with it afterwards. "Test list" gives what the test does and holds, in the order of steps 1 to 9 of the closing demo, as far as they are this item's. No other contract test changes: each still runs once for each backend (CH3 R36). | CO roadmap, item CO2 and closing demo, steps 4 and 6 to 9; ADR 0005 point 58 | Contract tests |
| R32 | **The hosts and the references.** `Hosts.Tests` shows the rows of the table "A host and its store" for each host, with a store that a test fills. The architecture test needs no new row: `Channels` references `Payments` already (ADR 0001 point 5), and implements an interface of it. | R20, R22; SK1 R7 | Hosts tests; architecture test |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **By hand, on the local machine.** A local bank that ran beside the legacy bank with `--fineract` goes on in the new core, in the same database, by the steps of the table "The change of backend by hand" below. No step resets the bank's database, and none writes to the legacy bank but the advance that closes its last date. The AppHost gets no new argument: started with `--newcore` and without `--reset` on a database whose feeds are in `fineract`, it starts a bank that is between backends, and that is what step 5 needs. `mock-run.sh` is used from its part `reference-data` on, as it is. The way back is the one of [../guides/local-run.md](../guides/local-run.md): the legacy bank is restored and the bank's database is reset. A way back that keeps what a consumer holds needs a backup of the bank's database, which CO1 builds. **Done on 2027-01-03** with the migration bank and three of its accounts: each step showed what the table asks for. | CO roadmap, item CO2: "After this item the backend of a local bank that has served entries can be changed by hand, on one machine"; MG7 R4; MG1 R37 | By hand |
| R34 | **Documents.** [../guides/local-run.md](../guides/local-run.md) gets the steps of R33, and "One legacy bank, one database" says that a change of backend is a carry-over or a reset. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests of a carry-over and of its check. [../guides/build-and-test.md](../guides/build-and-test.md) says that one contract test changes the backend of its bank. [../operator-routes.md](../operator-routes.md) gets the four routes. The documents in the table at the end of this spec are changed when it says. | CO roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

**The change of backend by hand**

| Step | What is done | What it has to show |
|---|---|---|
| 1 | The local bank runs beside the legacy bank, and has served entries and taken instructions (the guides). The reference consumer, or `curl`, has pulled each feed, and the last cursor of each is kept. | The start. |
| 2 | Nothing more is sent to the bank. The legacy bank closes its date, by the advance of the legacy tooling. | The backend watch reports the next date, which is `A`. |
| 3 | `GET /operator/channels/carry-overs/fineract/newcore`, at the bank that still runs on `fineract`. | `ready`, with `arrivingSideChecked` as `false`: every feed agreed with the date `A`, and there is no waiting work. |
| 4 | The four commands of the legacy side of a mock run, into a new folder (MG7 R9): `report`, `extract`, `profile` and `package`. | A package as at the day before `A`. |
| 5 | The AppHost is stopped, and started again with `--newcore`, without `--reset`. | `channels:feeds` is `degraded`, with every feed in `inAnotherBackend`. A pull with a kept cursor gets an empty page. A payment instruction gets `503`. |
| 6 | `./mock-run.sh <folder> from=reference-data`. | The migration reconciliation passes. |
| 7 | `GET /operator/channels/carry-overs/fineract/newcore`, and then `POST /operator/channels/carry-overs`. | `ready`, with `arrivingSideChecked` as `true`; then `carriedOver`. |
| 8 | The kept cursors are pulled again. An operator credits an account of the new core, and the feed is pulled once more. A business date is closed. | `channels:feeds` is `healthy`. The next page goes on from the cursor, with the next sequence number and a statement balance that adds up. The statement of a date before the change is the document that it was. |

What these rules do not see:

- **A booking in the backend that is left, after a feed's last check.** The bank knows that a feed agreed with the date `A`. It does not know that nothing was booked afterwards. The freeze window and the control report of CO3 hold that, and a second look at the legacy bank is outside what a host on the new core can do.
- **Hosts of the old backend that still run on the same database.** Their gate is open until the carry-over commits, and an instruction that they take at that moment is booked in the backend that was left. A run of intake of theirs writes nothing afterwards (R12). The runbook stops them first.
- **Activity in the new backend before the carry-over that adds up to nothing.** The step holds the balance, and does not look at the items before the position. A credit and a debit of the same amount that an operator booked to the account in between are passed over with the opening posting.
- **Whether the account of the new backend is the account of the feed.** The step holds the account number, the currency and the balance. Two accounts whose numbers were exchanged and whose balances are equal would pass. The migration reconciliation holds each account of the package against the core (MG5).
- **Holds, account freezes and accrued interest.** A hold is not activity and is in no balance that the port gives (CH2 R23). What a load brought of them is the reconciliation's to prove.
- **A change of backend on the real calendar that takes longer than its day.** When the new core's date is due before the carry-over, its date is still `A` until EOD closes it, and `bank-worker` is what closes it. Who keeps a close back is CO3's (CO roadmap, section 7, row 12).
- **A bank with very many feeds.** The step reads each account of the new backend in one request, and carries all over in one transaction. At this bank's size that is a handful. CX4 carries a batch over, and says how many at once.
- **Figures that are read while a host writes.** They are of no one moment, and differ from the next read. Nothing refuses the read.
- **A build that writes a value otherwise.** Two builds that write a value in two ways give two digests for the same rows. The comparison is between two sides of one build, which the start-up check holds as far as the schema scripts go.
- **A feed with no backend that is passed over at a cutover.** Such a feed has taken nothing in, and starts in the new core with the opening posting as its first entry, as MG1 R11 has it for a feed that is started after a load.
- **Why the gate is closed.** A client is told "try again later", and nothing else. An operator reads `/health` and the feeds.
- **A statement day that a later backend would have cut otherwise.** A day ends at a place in the feed (CH8 R15). The dates that ended before the carry-over stay as they ended.

## Domain types

In `Channels`, in the namespace `Domain`. They are given values and give values back, and reach no database, no port and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A feed that leaves | Whether it left the backend that it is to go on in before; whether the feed is stopped; its last sequence number; its latest check, or none, with its sequence number, its two balances and its business date; the date `A`, or none | The reason of R9, or none. |
| A feed that goes on | The feed's currency and last statement balance; the answer of the port for each page of the account | The reason of R10, or the position after the last page. It reads no item and no position. |
| The bank's reasons | Whether the bank is held; the numbers of waiting work; the answer of the port for the business date, or that it was not asked; the date `A`, or none | The reasons of R8, in the order of the table. |
| A carry-over | The two backends; the feeds with what the two calculations above gave; the bank's reasons | Carried over, with a record for each feed, only when no reason is left; otherwise every reason. |

In `Payments`: the booking gate, an interface with one operation, which answers open or closed (R17).

In `Platform`: the figures of a module schema (R25), and how a value is written.

**How a value is written**

Each value is written as one byte that says whether it is there, `0` for null and `1` otherwise, then its text in UTF-8 when it is there, then the byte `0x1F`. Each row ends with the byte `0x1E`. Every text is made with the invariant culture.

| Column | Text |
|---|---|
| A whole number, of any size | Its decimal digits, with `-` before a negative one. |
| `decimal(19,4)` | With exactly four decimal places: `390609.2500`. |
| `nvarchar`, `char` | The text as it is stored. |
| `date` | `yyyy-MM-dd`. |
| `datetimeoffset` | The instant in UTC, with seven decimal places of a second: `2026-12-23T01:02:03.0000000Z`. |
| `binary` | Its bytes as hexadecimal digits in lower case. |

A column of another type is a fault: the spec that adds such a column gives its row in this table.

## Tables

The script is `0034_feed_backend_and_carry_overs.sql` (R28). Names are matched exactly, with the collation that the store's other text columns have (ADR 0002 point 8).

### `channels.Feed`

One column more.

| Column | Type | Holds |
|---|---|---|
| `Backend` | `nvarchar(20)`, may be null | The backend that the feed is in (R2). A check keeps it from being empty. |

### `channels.FeedCarryOver`

| Column | Type | Holds |
|---|---|---|
| `FeedId` | `int` | The feed. A foreign key to `channels.Feed`. |
| `FromBackend` | `nvarchar(20)` | The backend that the feed left. |
| `ToBackend` | `nvarchar(20)` | The backend that it goes on in. |
| `AtSequenceNumber` | `bigint` | The feed's last sequence number when it was carried over. Zero for a feed with no entry. |
| `StatementBalance` | `decimal(19,4)` | The feed's last statement balance then, which the new backend's balance was equal to. |
| `Currency` | `char(3)` | The feed's currency. |
| `PositionLeft` | `nvarchar(200)`, may be null | The intake position that the feed had. |
| `PositionGiven` | `nvarchar(200)`, may be null | The intake position that it was given. |
| `BusinessDate` | `date` | The date `A`. |
| `CarriedOverAt` | `datetimeoffset` | The system time. |
| `CarriedOverBy` | `nvarchar(35)` | The operator's name. |

The primary key is `(FeedId, ToBackend)`, and `(FeedId, FromBackend)` is unique. Checks keep the two backends apart, each of them and the operator's name from being empty, and the sequence number at or above zero. The module login is denied `UPDATE` and `DELETE`.

## Routes and wire shapes

Not part of the outward contract. This section is the description of the four routes (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" from the store (CH2 R9), each answers `503`, `unavailable`. An instant is written as ADR 0006 point 54 writes one, an amount as point 55 writes money, and a field that has no value is left out.

### Carrying over

```
POST /operator/channels/carry-overs
  Authorization: Bearer <the secret of an operator credential>

{ "from": "fineract", "to": "newcore" }
```

Both fields are strings that must be there, each in the form of a backend's name (CH2 R19). A body with another field, a value outside the form, or the same name twice, is `400`, `invalidRequest`, and nothing is read.

```json
{
  "result": "refused",
  "from": "fineract",
  "to": "newcore",
  "arrivingSideChecked": true,
  "acceptedBusinessDate": "2026-12-06",
  "backendBusinessDate": "2026-12-06",
  "waitingWork": { "instructions": 0, "recalls": 0, "clearingBookings": 1 },
  "reasons": [ "waitingWork" ],
  "feeds": [
    {
      "feedId": 1,
      "accountNumber": "99-0001-0000002-000",
      "currency": "NZD",
      "lastSequenceNumber": 67,
      "lastStatementBalance": { "amount": "390609.25", "currency": "NZD" },
      "backendBalance": { "amount": "390609.25", "currency": "NZD" },
      "positionGiven": "1:1",
      "reasons": []
    },
    {
      "feedId": 7,
      "accountNumber": "99-0001-0000002-001",
      "currency": "USD",
      "lastSequenceNumber": 58,
      "lastStatementBalance": { "amount": "81250.00", "currency": "USD" },
      "backendBalance": { "amount": "81240.00", "currency": "USD" },
      "reasons": [ "balanceDiffers" ]
    }
  ]
}
```

| Field | Holds |
|---|---|
| `result` | `carriedOver`, `alreadyCarriedOver`, `nothingToCarryOver`, `refused`, `notThisBackend` or `thirdBackend`. With the last two, and with `nothingToCarryOver`, only `from` and `to` come with it. |
| `arrivingSideChecked` | Whether the side that the feeds go on in was looked at. Always `true` in an answer of this route that has the field, which is so with `carriedOver` and `refused`. |
| `acceptedBusinessDate` | The date `A`. Left out when there is none. |
| `backendBusinessDate` | The business date that the port gave. Left out when it gave none. |
| `waitingWork` | The numbers of waiting work, by kind. |
| `reasons` | The reasons of the bank. Empty when there is none. |
| `feeds` | The feeds of the carry-over, by `feedId`. With `alreadyCarriedOver`, the live feeds that have a record with these two backends, each with what the record holds: that answer is given before any reason is looked for (R11, step 2), and has `result`, `from`, `to` and `feeds` alone. |
| `lastSequenceNumber`, `lastStatementBalance` | As the feed's row has them, or with `alreadyCarriedOver` as the record has them. |
| `backendBalance` | The balance that the new backend gave. Left out when it gave none. |
| `positionGiven` | The position that the feed is given, or was given. Left out when it is none, and for a feed that cannot go on. |
| `reasons`, of a feed | The feed's reason of R9, and its reason of R10, each when it has one. Empty for a feed that is ready to leave and can go on. |

**The reasons of the bank**

| Word | Means | Side |
|---|---|---|
| `held` | The bank is held at a jump of the business date. | Left |
| `waitingWork` | There is waiting work. | Left |
| `backendUnreachable` | The port gave no business date. | Goes on in |
| `businessDateDiffers` | The business date that the port gave is not `A`, or there is no `A`. | Goes on in |
| `movedMeanwhile` | A feed, or the bank, was not at the write what it was when it was read. Nothing was written, and the request is asked again. | Both |

**The reasons of a feed**: `leftBefore`, `stopped`, `notChecked` and `checkedOnAnotherDate` (R9); `unknownAccount`, `backendUnreachable`, `currencyDiffers` and `balanceDiffers` (R10).

### The check

```
GET /operator/channels/carry-overs/{fromBackend}/{toBackend}
  Authorization: Bearer <the secret of an operator credential>
```

A path value that is no backend's name, or the same name twice, is `400`, `invalidRequest`. The body is that of the `POST`, with two differences. `result` is `ready`, `notReady`, `alreadyCarriedOver`, `nothingToCarryOver` or `thirdBackend`. And `arrivingSideChecked` is `false` in a host whose backend is not `{toBackend}`: the answer then has no `backendBusinessDate`, no `backendBalance` and no `positionGiven`, and `ready` says that the feeds are ready to leave and nothing more.

### The store figures

```
GET /operator/channels/store-figures
GET /operator/payments/store-figures
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "schema": "channels",
  "tables": [
    { "name": "AcceptedBusinessDate", "rows": 36, "digest": "5d41…(64 hexadecimal digits)" },
    { "name": "Feed", "rows": 6, "digest": "…" }
  ]
}
```

`tables` has every table of the module schema, by name.

### The health checks

`channels:feeds` in a host that is between backends, and `channels:backend` of the same host:

```json
{ "name": "channels:feeds", "status": "degraded", "feeds": "6", "stopped": "0", "unchecked": "0", "oldestCheckedDateTime": "2026-12-23T01:02:03Z", "inAnotherBackend": "6" }
{ "name": "channels:backend", "status": "healthy", "backend": "newcore", "businessDate": "2026-12-06", "answeredDateTime": "2026-12-23T03:00:00Z" }
```

`inAnotherBackend` counts live feeds, and is left out in a host with no backend. `backend` is always there.

### Reading the feeds

Each feed of `GET /operator/channels/feeds` has two fields more.

| Field | Holds |
|---|---|
| `backend` | The backend that the feed is in. Left out until it has one. |
| `carryOvers` | The feed's carry-overs, the first first, each with `from`, `to`, `atSequenceNumber`, `businessDate`, `dateTime` and `by`. Left out when it has none. |

### Configuration

None. CO2 reads no new setting.

## Test list

Tests are named for what they show. Unless it says otherwise, a test of `Channels` runs on a test database with canned backends (R29), and a test of `Payments` with the canned booking backend.

### R2 to R5 A feed and its backend

- A feed that was just started has no backend. After a run that takes a page in, it has the adapter's name, and so after a run whose last page is empty and whose check agrees, and after a run that stops it with `unknownAccount`.
- A run for a feed in another backend asks the port for nothing, and writes nothing: no entry, no check, no stop, and the same position.
- A feed whose backend becomes another while a run holds a page: the transaction of the page writes nothing, and the run ends.
- A tick asks for a run for a feed with no backend and for one in the host's backend, and for none for a feed in another. The two gauges have no value for that one.
- A tick that finds a feed in another backend asks the port for no business date: no accepted business date and no jump is written, whatever date the backend would give, and the run of a feed with no backend ends no date. The first tick that finds none takes the date as before.
- A feed in another backend answers a request at its serving limit with an empty page, and a request with an earlier cursor with its entries.
- The database refuses an empty backend.

### R28 The script

- After the script, a feed with entries has the backend of its first entry, and a feed with none has no backend.
- A module login is refused an update and a delete of `channels.FeedCarryOver`.
- The database refuses a second record of one feed with the same backend to go on in, and a second with the same backend left; a record whose two backends are the same; and a negative sequence number.
- The model of `Channels` agrees with the database (CH2 R13).

### R8 to R10 The reasons

- Domain tests of a feed that leaves: each reason of R9, in its order, and a feed with none. A check that agreed at an earlier sequence number is `notChecked`. A check with no business date is `checkedOnAnotherDate`.
- Domain tests of a feed that goes on: each reason of R10; an account with no activity gives no position and is held to a balance of zero; an account whose activity has three pages gives the position after the third; a balance that differs by the smallest unit of the currency is `balanceDiffers`.
- Domain tests of the bank's reasons: each of R8, alone and together.

### R11, R12 Carrying over

- Feeds in two currencies, with entries, checks that agreed and statement days, are carried over: each has a record with what R6 lists; each row has the new backend and the position that the second backend gave; no entry, check, statement day, serving limit or next statement date has changed.
- The first run in the second backend takes in what was booked there after the position, under the next sequence numbers, with source references that name the second backend, and its check agrees. The opening movement of the account is not an entry.
- Each reason refuses the whole: with two feeds of which one has a reason, neither is carried over, and the answer names the reason and the feed.
- With several reasons at once, the answer has every one.
- **Not this backend**, **third backend**, **nothing to carry over** and **already carried over**, each with nothing written.
- A repeat after a carry-over is answered already carried over. Two requests at once write each record once.
- A feed that gets an entry between the read and the write: refused with `movedMeanwhile`, and nothing is written. So for a feed that is stopped in between, for a jump that opens in between, and for a business date that is accepted in between.
- A withdrawn feed and a feed with no backend are not carried over, and do not stand in the way.
- A feed that was carried over is refused a carry-over back, with `leftBefore`, also when nothing was booked since.
- A page that a run of the first backend read before the carry-over is not taken in after it.
- The port throws: the request is a fault, and nothing is written.

### R13 The check

- It answers what the carry-over would, for each case above, and writes nothing: the figures of the store are the same before and after.
- In a host whose backend is the one that is left, it looks at that side alone: it asks the port for nothing, and says so.

### R14, R15 After the carry-over

- A check in the second backend that differs stops the feed; the entries from the first backend are served; a request at the serving limit gets the error of a stopped feed. A check that agrees starts it again.
- Nothing from the second backend is served before a check there agrees: with a run that ends before its check, the new entries are in the store and above the serving limit.
- The first check in the second backend, with the date `A`, ends no date. After the second backend gives the next date, the check ends `A`: the statement day opens with the closing balance of the day before and holds the entries of both backends that lie after the last cut.
- A statement of a date before the carry-over is the same document before and after it.
- The first tick in the second backend takes its date as right, and is not held.

### R16 to R18 The booking gate

- With a closed gate: a payment instruction and a return instruction are answered "try again later", and no row is written, for a new instruction id and for one that has an answer; a recall is answered "try again later", and no row is written; a tick of completion leaves an instruction `received`; a tick of clearing cuts no window off, asks for no booking and settles no window. The booking backend was asked for nothing.
- With a closed gate an inward payment is injected, a payment is said to come back, and a window is asked for.
- When the gate opens, the next ticks do what waited, and the instruction that was refused is taken when it is sent again.
- With no implementation composed, the gate is open.
- The gate of `Channels`: open for an empty store, for feeds with no backend and for feeds in the host's backend; closed with one live feed in another; open again after the carry-over, and with a withdrawn feed in another.
- A carry-over is refused while an instruction is `received`, while a return debit of a recall is `asking`, and while a clearing booking is `settling`; and is not refused for an accepted instruction, a sent one, a clearing booking that is `waiting`, and a window that is `requested`.

### R20 to R23 What the hosts report

- `channels:feeds` has `inAnotherBackend`, and is `degraded` while it is above zero, in both hosts; a host with no backend leaves the field out. `channels:backend` names the host's backend.
- The read of the feeds gives the backend of each feed, and the carry-overs of a feed that has one.
- `Hosts.Tests`: each host starts on `newcore` over a store whose feeds are in `fineract`, listens, reports as the table says, and `bank-api` answers an instruction `503`; after the carry-over both report `healthy`.
- The log entries of R23, each once.

### R25, R26 The store figures

- Each row of the table "How a value is written", and null beside an empty text.
- Two test databases with the same rows give the same figures. A changed amount, a changed instant, a row more, a row less, and two rows whose values were exchanged each change the digest of their table and of no other.
- The figures have every table of the module schema, by name, and those of `channels` have none of `payments`.
- A database that is a restore of a backup of another gives the same figures, on the test server.
- A carry-over changes the figures of `Feed` and `FeedCarryOver` alone.

### R27 The operator routes

- For each route: the result of each answer of its use case, in the wire shape above; a request with a field that the route does not know, a value outside its form, and the same backend twice are `invalidRequest`.
- A repeat of the `POST` (ADR 0007 point 51).
- The note has the four routes (CH2 R63).

### R30, R31 The contract test

One test class, with a bank under test of its own. It is shown in parts, each of which holds what it says.

1. **Before.** On `fineract`: a corporate customer with an account in NZD and one in USD. The reference consumer pulls both, pays out of one, has a payment sent by a window and another come back, gets an inward payment, and reads the end-of-day statements of the dates that ended. Left open: an accepted payment that no window has taken; a payment that was sent; an inward payment that was booked; and an instruction whose answer the consumer dropped.
2. **Not ready.** While the backend takes no booking, an instruction stays `received`: the check says `notReady`, with `waitingWork`. The backend takes bookings again, the instruction is completed, the business date moves on, and the check says `ready`.
3. **Between.** The bank goes on with the new core (R30). The consumer's next pull of each feed gets an empty page with the cursor that it held. `channels:feeds` is `degraded`. An instruction gets `503`, and the bank has recorded none.
4. **Refused.** In a bank of its own in which one account was taken on with another balance: the carry-over is refused with `balanceDiffers` for that feed, and no feed has changed.
5. **Carried over.** The carry-over answers `carriedOver`, and a repeat `alreadyCarriedOver`.
6. **One unbroken feed.** After a credit in the new core, the consumer's next page goes on from its cursor: the reference consumer refuses a repeated entry id and a balance that does not add up (CH3 R34). A second reference consumer pulls each feed from the start: what it is given up to the carry-over is what the first holds, entry for entry. The statement of a date before the change is the document that the first read, byte for byte.
7. **In flight.** The instruction whose answer was dropped is sent again: the answer is the first, and the new core holds no movement that the bank asked for. A window sends the accepted payment. The payment that was sent comes back: the consumer gets a credit whose `returnOf` names an entry from before the change. The consumer returns the inward payment: it gets a debit whose `returnOf` names the entry of the credit.
8. **The new core goes on.** The business date is closed: the statement of that date opens with the closing balance of the last statement before the change.
9. **A feed that differs at its first check.** In a bank of its own: `bank-worker` is stopped before the carry-over, one account of the new core is made to differ by the hook of MG1 R31 after it, and `bank-worker` is started. The consumer of that feed gets its old entries and then the error of a stopped feed, and no empty page. The other feed is served. When the account is put right, the feed starts again.

### R1, R32 to R34

- The contract keeps its version, and the check for breaking changes finds nothing (CH10 R36).
- The architecture test passes with no new row.
- By hand: the eight steps of R33, on the migration bank.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds after every commit, and the tests of the table in `CLAUDE.md` pass after every commit but a red one.

1. **The script, the model and the rights** (R2, R6, R28). The red commit has the script without its `DENY` line and without the unique key over the backend that a feed left, the model, and the tests of the database, which fail because a second record of one feed that leaves the same backend is taken and a delete succeeds. The green commit adds them.
2. **A run gives a feed its backend, and intake passes over a feed in another** (R3 to R5). CH2 R27, R32, R34, R35, R40 and R42, CH7 R29, CH8 R12 and CH10 R32 change here. Red, then green.
3. **The booking gate** (R17). CH4 R12 and R24, CH5 R14 and CH6 change here. Red, then green.
4. **When the gate is closed, and what the hosts report** (R18, R20, R22, R23, R32). CH2 R47, CH7 R28 and CH9 R28 change here. Red, then green.
5. **The reasons, and the check with its route** (R8 to R10, R13, and R27 for its route). Red, then green.
6. **Carrying over, with its route** (R11, R12, R14 to R16, and R27 for its route). MG1 R15, R18 and R39, CH9 R41 and MG3 R28 change here. Red, then green.
7. **The read of the feeds** (R21). CH10 R18 changes here. Red, then green.
8. **The store figures, with their routes** (R25 to R27). Red, then green.
9. **A bank under test that changes its backend** (R30). The red commit has the ability with a body that throws, and a test that a bank goes on with the new core and answers `/health`. Green.
10. **The contract test** (R19, R31). No red: every rule that it holds was built in steps 1 to 9, and no production code changes. Each part is shown to assert, by one expected value changed and not committed. If a part fails for a reason in production code, that is a bug: it is fixed test-first at the lowest layer that shows it, in a cycle of its own, and the user is told.
11. **Wiring: the documents, and by hand** (R33, R34). The guides, and the eight steps shown on the migration bank.

Packages used: none that the projects do not have.

CO2 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/co-cutover.md](../roadmaps/co-cutover.md) | Section 7, rows 3 and 6: as the user decided. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Carry-over", "Backend of a feed", "Booking gate" and "Store figures". |
| When this spec is accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments, and [../adr/README.md](../adr/README.md) | Points 9, 18 and 52: a feed is in one backend, which the store keeps, and a carry-over is a record. Point 53: how the position is set, and that no feed is carried over with a difference. Point 55: waiting work does not cross, and the booking gate. Point 59: what CO2 builds. Context: the two stores are moved as a backup. |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | ADR 0001 point 28: a backend that is changed over a kept store, and the booking gate as an interface of `Payments` that `Channels` implements. Point 36: the two stores are not loaded. ADR 0010 point 5, as decided. ADR 0007 points 3 and 28: a route that sets an intake position, by a use case and a record, and a read that asks the port. |
| When this spec is accepted | [../roadmaps/co-cutover.md](../roadmaps/co-cutover.md), [../README.md](../README.md) | Section 7, rows 7 to 9, as decided. Section 3, step 6, and the sentence after step 15: the run of its own ends at the refusal, and a feed that differs at its first check is shown by the test. Section 2: the glossary has the terms. The tracking table. "Current work". |
| When this spec is accepted | [../overview.md](../overview.md) | Sections 4.5 and 4.7: how a feed goes on in a second backend, and that the two stores travel as a backup beside the package. |
| Step 1 to step 7 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch7-credentials-and-what-the-bank-reports.md](ch7-credentials-and-what-the-bank-reports.md), [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md), [ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md), [ch8-the-end-of-day-statement-as-camt-053.md](ch8-the-end-of-day-statement-as-camt-053.md) | CH2 R27, R32, R34, R35, R40, R42 and R47, the table `channels.Feed` and the health check's wire shape. CH7 R28 and R29. CH9 R28 and R41. CH10 R18 and its wire shape, and R32: a tick that takes no business date. CH8 R12, for the same, and "What these rules do not see": the business date of the new backend, as R15 has it. |
| Step 3 | [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md), [ch11-work-that-holds-up-other-work-and-small-corrections.md](ch11-work-that-holds-up-other-work-and-small-corrections.md) | CH4 R12 and R24, CH5 R14, and the recall of CH6: the gate. CH11: a tick that a closed gate ends. |
| Step 6 | [mg1-the-new-core-as-the-second-backend.md](mg1-the-new-core-as-the-second-backend.md), [mg3-the-load-path-in-the-new-core.md](mg3-the-load-path-in-the-new-core.md) | MG1 R15, R18 and R39, and "It leaves these to later items": one database and two backends, one after the other. MG3 R28: the position after an opening posting, as used. |
| Step 5 to step 8 | [../operator-routes.md](../operator-routes.md) | The four routes, each with its `curl` request, in the commit that adds it. |
| Step 2 to step 8 | [../glossary.md](../glossary.md) | Changed rows, each in the commit that makes it true: "Backend", "Statement feed", "Source reference", "Intake position", "Channel store", "Waiting work" and "Cutover". |
| Step 9, step 10 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md), [mg1-the-new-core-as-the-second-backend.md](mg1-the-new-core-as-the-second-backend.md), [../glossary.md](../glossary.md) | CH3 R29 to R31 and MG1 R28, R29 and R31: a bank under test that changes its backend. "Test backend" and "Reference consumer". |
| Step 11 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md), [../guides/build-and-test.md](../guides/build-and-test.md) | What R34 lists. |
| When CO2 lands | [../README.md](../README.md), [../roadmaps/co-cutover.md](../roadmaps/co-cutover.md) | "Current work", and the tracking table. |
