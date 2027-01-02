---
title: Map of roadmaps
status: note
language: en
created: 2026-12-16
updated: 2027-01-03
related:
  - docs/README.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/consumers/mywealth.md
  - docs/roadmaps/sk-solution-skeleton.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/roadmaps/mg-migration.md
  - docs/roadmaps/co-cutover.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
---

# Map of roadmaps

The level above the roadmaps: where each one starts and stops, their order, and what closes each. The roadmaps themselves are not written here. A roadmap file is written when that roadmap opens, after the one before it has closed, because its items depend on what the earlier work taught.

The structure of a roadmap file is in [../README.md](../README.md). Which roadmap is open is under "Current work" there.

## 1. How the work is divided

- One roadmap is open at a time.
- A roadmap closes with a demo. Without the demo it is not closed.
- Items have a prefix id (`LG1`, `CH1`). One item becomes one spec: `draft` → `review` → `accepted` → built test-first → landed. Only `accepted` specs are built.
- Observability, credentials and security, and deployment are not roadmaps. Each piece lands with the item that first needs it.
- Every roadmap here is built, tested and shown without any outside system running. See section 6.

## 2. Bootstrap

Done once, before the Legacy bank roadmap opened. It is finished: SK closed on 2026-12-19.

1. `docs/README.md`, the glossary, this map.
2. The six foundation ADRs in [../adr/README.md](../adr/README.md), written and changed as one set.
3. The solution skeleton: projects, AppHost, test projects, CI, and the architecture test for the module references.

Steps 1 and 2 are documents and are not a roadmap. Step 3 is code, built test-first from specs, so it is planned as a small roadmap of its own: [SK](sk-solution-skeleton.md).

## 3. The roadmaps

| Order | Roadmap | Prefix | Depends on | Closing demo | Size |
|---|---|---|---|---|---|
| 0 | Solution skeleton | SK | The foundation ADRs | A fresh clone builds and passes every test with one command, and CI agrees. One command starts the database, the schema applicator and both hosts. A forbidden reference, a read of the system clock, a changed schema script and a module login that creates a table are each refused. | Small |
| 1 | Legacy bank | LG | Bootstrap | One command rebuilds the same Fineract bank from an empty database, with corporate accounts in NZD and USD and several days of business. | Small |
| 2 | Channel layer | CH | LG | Against the bank with Fineract behind it: an inward payment, an outward payment, a returned outward payment, a return of an inward payment, the end-of-day statement of a business date, and the backend going away and coming back. | Large |
| 3 | Core ledger | CL | Bootstrap | Open accounts, post, reverse, back-date. The trial balance balances and the subledger agrees with the GL. | Large |
| 4 | Products and EOD | PE | CL | Fast-forward one year: interest and RWT match a hand calculation. Stop the worker for some days, restart, and EOD catches up. | Large |
| 5 | Migration | MG | LG, CH, PE | One command runs a full local mock run. Every level of the migration reconciliation passes and the parallel run agrees. | Large |
| 6 | Cutover | CO | MG | Locally, a consumer stays connected while the backend changes from Fineract to the new core and sees one unbroken feed. Then the real migration to the VPS, with the bank's own checks clean for several business dates. | Medium |
| 7 | Coexistence | CX | CO | A tunnel and routing by account; a second set of legacy data migrated in batches; a network outage rehearsed. | Medium |

## 4. What each roadmap probably contains

The items are decided when the roadmap is written. These lists only show where the boundaries are.

### SK: Solution skeleton

Written: [sk-solution-skeleton.md](sk-solution-skeleton.md). Closed on 2026-12-19.

- SK1 Solution, projects and the reference checks of the architecture test; CI.
- SK2 Schema applicator and the test database.
- SK3 Hosts and the local run.
- SK4 The code checks of the architecture test.

### LG: Legacy bank

Written: [lg-legacy-bank.md](lg-legacy-bank.md). Closed on 2026-12-21. The list below is from before it was written; where the two differ, the roadmap file holds.

- LG1 Fineract running locally: compose file, pinned version, restart on boot, database backup. The image name, version and start-up settings are checked against Fineract's own documentation. As seen on Fineract 1.16.1, the tag of the official image was pushed again after its release, so the image is probably pinned by digest; and the image carries only the PostgreSQL driver, so Fineract's own database is PostgreSQL. The LG1 spec decides.
- LG2 Reference data: currencies, chart of accounts, deposit products, how a New Zealand account number is held in Fineract. Fineract sets decimal places for each deposit product, not for each currency, so every product is given the decimal places of its currency (ADR 0004 point 3). With any other setting Fineract would hand the channel layer amounts that it refuses.
- LG3 The generator: customers, accounts and daily business from a seed, including the corporate accounts (NZD and USD) a consumer will use.
- LG4 Advancing the business date: running Fineract's own end-of-day jobs, many days in a row. As seen on Fineract 1.16.1, its business date is switched off at first, it can be moved back or by many days, and Fineract's scheduler starts the jobs at midnight by the system time whatever the business date is. So the tooling probably switches the business date on, stops the scheduler, and for each day moves the date by one and runs the jobs itself. The LG4 spec decides.
- LG5 Independent control reports: counts, sums and the trial balance from Fineract's own GL and reports. These are the later source of control totals.
- LG6 Verifying Fineract's behaviour, on the legacy bank's own data. An informal check of Fineract 1.16.1, through its API, gave first answers, which ADR 0003, ADR 0004 and ADR 0005 relied on under "What is left open". [LG6](../features/lg6-verifying-fineracts-behaviour.md) writes down what Fineract does, one rule for each observation, each kept by a behaviour check, and the ADRs' amendments say what was verified:
  - Undoing a savings transaction marks the original as reversed, in place, adds no transaction, keeps its external id for good, and recomputes the later running balances. A back-dated transaction recomputes them too, and one that falls before an interest posting has that posting reversed and made anew. The journal shows an undoing as new journal entries with the sides exchanged (LG6 R26, R33 to R35).
  - `reverse` fails with the status `500` when an interest posting lies after the transaction, and otherwise adds a transaction that one list of the account shows and the other does not. The wrong balance of the informal check was not seen again. The tooling, the Fineract adapter and MG6 undo and never reverse (LG6 R39, R53, R54).
  - Interest earned and not yet posted is rounded to the product's decimal places and counts the business date; `calculateInterest` brings it up to the business date and adds no transaction (LG6 R21, R48).
  - An `Idempotency-Key` gets the first response from the cache, a refusal included, also while the first try is still running; it is kept with the kind of request, not with the account. The external id of a savings transaction is unique among all of them (LG6 R24 to R32).
  - A hold is listed among an account's transactions, and the running balance beside it, and beside every later transaction while it is in place, has the hold taken off. The account's balance has not (LG6 R40).
  - A refusal for a business reason and a broken constraint can have the same HTTP status, `403`, and are told apart by Fineract's error code. Concurrent writes to one account are refused with `409`, and a refused one booked nothing (LG6 R9, R10).
  - Interest at an exact half is not rounded up: it is rounded half to even, as the setting `rounding-mode` says (LG6 R15). Withholding tax is rounded half to even too, and a tax that rounds to zero is not booked (LG6 R16). Interest is worked out on a balance from which the tax withheld was never taken off (LG6 R18).
  - No transaction was seen to become visible out of the order of its id, which is not proof; and the order of ids is not the order of dates (LG6 R20, R52). A transfer between accounts cannot carry an external id, and is refused in the legacy bank as it stands (LG6 R45, R50).

Dirty data is not made here. It belongs to the Migration roadmap, which is when it is known which kinds are needed.

### CH: Channel layer

Written: [ch-channel-layer.md](ch-channel-layer.md). Closed on 2026-12-24. The list below is from before it was written; where the two differ, the roadmap file holds. It has three items more: CH9, the Fineract adapter's reading, cut from CH2; and CH10 and CH11, added on 2026-12-23. CH8 was not optional. CH did not wait for CH11, which landed before CH closed all the same.

- CH1 The outward contract: API description, version, error model, contract tests.
- CH2 The channel store and the backend port; the Fineract adapter; intake; undo and back-dated transactions become appended entries; the backend balance check.
- CH3 The statement feed: pages, cursor, statement balance as at the cursor; the rules when the backend cannot be reached.
- CH4 Payment instructions (payments module): idempotency, an immediate answer of accepted or rejected, every accepted instruction ends in an entry; booking to the settlement account in the backend.
- CH5 A simple simulated clearing: settlement windows, inward payments injected by an operator, returned outward payments.
- CH6 Return of an inward payment, and recalls.
- CH7 Credentials, one per corporate customer; the backend's reachability and time of last success.
- CH8 The end-of-day statement as camt.053 XML. Optional; may come much later.
- CH10 What a backend refuses, and what an operator can see and put right.
- CH11 Work that holds up other work, and small corrections.

The behaviour a first consumer needs is in [../consumers/mywealth.md](../consumers/mywealth.md). It is the main input to CH1, CH3, CH4 and CH6.

### CL: Core ledger

Written: [cl-core-ledger.md](cl-core-ledger.md). Closed on 2026-12-25. The list below is from before it was written; where the two differ, the roadmap file holds. It has one item more: CL7, postings to an account, cut from CL3. Its order is CL1, CL3, CL2, CL7, CL4, CL5, CL6.

- CL1 Business date and clock.
- CL2 Customers and CASA accounts; replaceable account number rules, New Zealand first.
- CL3 Multi-currency double-entry GL and the posting engine; append only; reversal as a new posting.
- CL4 Back-dated postings; the balance on any date.
- CL5 Holds, account freezes, account states (dormant, closed).
- CL6 Subledger against GL; the trial balance.

### PE: Products and EOD

Written: [pe-products-and-eod.md](pe-products-and-eod.md). Closed on 2026-12-29. The list below is from before it was written; where the two differ, the roadmap file holds. It has two items more: PE6, interest after a back-dated posting, cut from PE2; and PE7, the DCS single customer view, cut from PE5 and optional. PE1 builds no calendar of working days (section 7, row 10). Its order is PE1, PE3, PE2, PE6, PE4, PE5, PE7.

- PE1 Product parameters: rates, tiers, day count, calendar.
- PE2 Accrual and interest payment.
- PE3 The EOD batch: steps, rerun, catch-up.
- PE4 RWT and the data reported to Inland Revenue.
- PE5 Dormancy and other end-of-day rules.
- PE7 The DCS single customer view (optional): for each customer, the deposits that the scheme protects, with their accrued interest, and the part of them within its limit. Its spec was accepted on 2026-12-27, and it has landed.

### MG: Migration

Written: [mg-migration.md](mg-migration.md). Open since 2026-12-29. It was written on the same day, one step before PE closed. The list below is from before it was written; where the two differ, the roadmap file holds. It has one item more: MG9, transform and package, cut from MG4. MG3 is no longer two decisions: the decisions are made by an ADR or by the user (section 7, row 3), and MG3 builds the load path in the new core, cut from MG5. MG6 makes the dirty data, and the cleansing rules are stated in MG2 and built in MG9. Its order is MG1, MG6, MG4, MG2, MG3, MG9, MG5, MG7, MG8.

- MG1 The new core as the channel layer's second backend. The CH contract tests pass against both.
- MG2 Data profiling and the mapping spec.
- MG3 Two decisions: how much history to migrate; the load path.
- MG4 Extract, transform, package; control totals taken from LG5.
- MG5 Load and the layered migration reconciliation report.
- MG6 Making dirty data, and the cleansing rules.
- MG7 The one-command mock run.
- MG8 The parallel run. The corporate products of the legacy bank pay no interest, and those of the new core do (PE roadmap, section 7, row 27): a difference to expect, which the allowed difference rule `AD3` of the [MG8 spec](../features/mg8-the-parallel-run.md) covers.

### CO: Cutover

Written: [co-cutover.md](co-cutover.md). Not open yet: it was written on 2027-01-03, when every item of MG had landed, and it opens when MG has closed and the user has read it. The list below is from before it was written; where the two differ, the roadmap file holds. It has one item more: CO7, settlement windows at a time of day, cut from CO1. CO2 is the change of backend, and holds the move of the two stores. CO4 also makes the bank that is cut over. Its order is CO2, CO1, CO7, CO3, CO4, CO5, CO6. Where each row of the table below went is in its section 7, row 2.

- CO1 The bank on the VPS: its own compose project, memory limits, backup, a rollback that restores only the bank's database. A settlement window at a time of day, and the calendar of working days that it needs (MG1 R27; MG roadmap, section 7, row 10).
- CO2 Continuity across the cutover: the channel store and the payments module's data move too; instructions in flight, idempotency records, returns of earlier entries.
- CO3 The runbook: freeze window, delta, go/no-go checkpoints, rollback, point of no return.
- CO4 The full local rehearsal: a consumer stays connected while the backend changes.
- CO5 The real migration to the VPS, as a big bang.
- CO6 Acceptance: the bank's own checks clean for several business dates.

What MG leaves to CO beside what the list names. The CO roadmap gives each row to an item or says that it is not done, and the item that is named here is only the likely one:

| Item | What | Left by |
|---|---|---|
| CO1, CO3 | A backup of the bank's database before a load, and its restore as the way back. On a local machine the way back is a reset. | MG7, Summary |
| CO2, CO3 | A booking whose outcome is unknown. The new backend does not know its booking reference, so none may be open when the backend changes. | MG1, "What these rules do not see"; ADR 0005 point 55 |
| CO2, CO4 | A parallel run under a consumer, with the two stores moved. | MG8, Summary |
| CO3 | Whether the core holds a close back while a batch is loaded in part. | MG3 and MG5, Summary; ADR 0010, "What is left open" |
| CO3 | A delta. It has no place in ADR 0010 points 12 to 16, and amends them if there is one. | ADR 0010, "What is left open" |
| CO3 | Somebody looks at each account whose balance was taken from its transactions (`CR7`) before the real migration. | MG2, "What these rules do not see" |
| CO3 | An operator lifts the account freeze of each account that was blocked for credits alone (`CR6`), or places one on debits, when the reason for the block is known. | MG2, "What these rules do not see" |
| CO3, CO5 | A parallel run on the VPS, and how long the two cores run side by side before the cutover. A run that crosses two interest payment dates needs a rule first. | MG8, Summary and R9 |
| CO3, CO5 | An extract on the VPS's side of the migration, and for how long its archive is kept there. | MG4, Summary; ADR 0010 point 4 |
| None yet | Fewer round trips to the database in the pay step, in the taking on of accounts and in the setting of tax data. CO does not wait for it, unless the bank that CO5 migrates has tens of thousands of accounts. | MG roadmap, section 7, row 31 |

### CX: Coexistence

- CX1 The tunnel, and a separate credential for Fineract's API. The tunnel reconnects by itself. Only the API port is exposed, never Fineract's database.
- CX2 The channel layer routes by account to the new core or the legacy core.
- CX3 Accounts each core holds for the other, and transfers between a migrated and an unmigrated account.
- CX4 Migration in batches: the unit of a batch, the freeze, the delta, a migration transit account per batch, and the proof by trial balance that a batch is complete.
- CX5 Rehearsing a network outage: what the statement feed, a payment instruction and a package transfer do while the legacy core cannot be reached.
- CX6 Change data capture from Fineract's database (extra practice).

What MG leaves to CX beside what the list names, in the same way:

| Item | What | Left by |
|---|---|---|
| CX4 | A migration reconciliation for a core that held business before the load: the layer `trial-balance`, and a customer whom two batches bring. | MG3 and MG5, "What these rules do not see"; ADR 0010, amendment of 2027-01-02 |
| CX4 | A package of a part of a bank, with its control totals. | MG9, Summary |
| CX4 | An extract, a mapping spec, control totals and cleansing rules for another legacy core, or for a bank that keeps more of a customer than the legacy bank does. | MG2 and MG4, Summary; MG5 and MG9, "What these rules do not see" |
| None yet | Accounts that are opened after a migration in both cores, in a parallel run. | MG8, Summary |

What coexistence has to settle is outlined in [../overview.md](../overview.md), section 4.7.

## 5. Why this order

- **Integration before the new core.** The largest unknown is whether the channel layer can meet a consumer's contract on top of a core it does not control. That is tested first. The new core is not needed behind the channel layer until the migration.
- **See the legacy core before designing the new one.** After LG and CH, the shape of Fineract's data and behaviour is known, and the mapping will be easier.
- **The cost:** the backend port is first shaped by Fineract alone. MG1 may have to change it when the second backend arrives. That is part of what a strangler migration practises.
- **What may move:** CL and PE depend only on bootstrap. They could be done before LG; it was decided not to (section 7, question 3). What may not move: LG before CH; CH and PE before MG; MG before CO; CO before CX.

## 6. Outside systems

MyWealth is expected to be the bank's first real consumer. It is a separate project with its own repository, plan and rules. Its side of the connection (a bank adapter that speaks this bank's contract, its configuration, its end-to-end runs) is planned and done there. It is not a roadmap here, no item here waits for it, and no test here needs it.

What that means for the roadmaps above:

| Roadmap | Without an outside system |
|---|---|
| CH | The demo is driven through the outward contract by the contract tests and by hand. The consumer document is an input, not a test dependency. |
| MG | Acceptance is the migration reconciliation and the parallel run. |
| CO | "A consumer stays connected" is shown with a stand-in inside this repository (see the questions below). The point of no return is defined by the first real consumer pulling from the new core, whenever that happens. |
| CX | The same stand-in. |

If MyWealth is connected, its own daily bank reconciliation is a further, independent check on a cutover. It is welcome and it is not required.

Two rehearsals are a consumer's to run, against a bank on a local machine: the bank out of reach, and the bank's database reset under a connected consumer, which then holds a cursor that names an entry the store does not have. What the bank answers in the second is ADR 0005 points 56 and 57.

## 7. Decisions and questions

| # | Topic | State |
|---|---|---|
| 1 | The connection work on MyWealth's side is not part of this repository's roadmaps. | Decided 2026-12-16. |
| 2 | **Reference consumer.** CO and CX need something that stays connected while the backend changes. Proposal: a small client in this repository's tests that follows the consumer rules (pull by cursor, keep every entry, never parse the cursor, resend an instruction with the same id) and checks the invariants a consumer relies on: no entry id repeats or changes, the cursor continues, each statement balance equals the previous one plus the entries between. | Decided 2026-12-22: built by CH3, as code of `Contract.Tests` ([CH3](../features/ch3-the-statement-feed.md) R34 and R35). CH4 adds the sending of instructions. |
| 3 | Whether CL and PE go before LG. | Decided 2026-12-18: no. LG comes first, then CH. Fineract is the channel layer's first backend as well as the source of the migration, and what is believed about it (ADR 0003, ADR 0004, ADR 0005) is checked before the channel layer is built on it. |
| 4 | Where the results of LG6 are kept. In the LG6 spec, one rule for each observation, with the check that proves it. A CH or MG spec that relies on one cites the rule and does not repeat it. | Decided 2026-12-19, in the LG roadmap: [lg-legacy-bank.md](lg-legacy-bank.md), section 7, row 2. |
| 5 | Trust-style accounts and RWT: a consumer may not understand a separate tax entry on its own account. See the consumer document, section 8. | Decided by the user on 2026-12-26: such a product pays interest, with two entries, the interest and the tax. See [pe-products-and-eod.md](pe-products-and-eod.md), section 7, row 27. |

## 8. Later candidates

Listed in [../overview.md](../overview.md), section 7.
