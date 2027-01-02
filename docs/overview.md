---
title: Overview
status: note
language: en
created: 2026-12-16
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/co2-the-change-of-backend.md
---

# Overview

What MyBank is, what it covers, and the directions that were settled before the first roadmap. This is background: it is not a build contract. Each direction becomes binding only through the ADR or spec named beside it.

## 1. Purpose

MyBank is a demo core banking system, built to practise three things:

1. **The core banking domain**: a deposit-side ledger, the GL, products, interest, EOD.
2. **Integration, for the long term**: the interfaces between the bank and outside systems. Once the channel layer exists, new connections are added to it.
3. **Data migration**: moving from a legacy core that someone else designed to the new core, and cutting over while a consumer stays connected. In production a migration happens once; here it is rehearsed many times.

The work is large. It is done one roadmap at a time, and each roadmap ends in something that can be shown ([roadmaps/README.md](roadmaps/README.md)).

## 2. Context

```
 corporate customer (an outside system)
        │  HTTPS: pull statement feed, send payment instructions
        ▼
 ┌─ MyBank ──────────────────────────────────────────────────────┐
 │  Channel layer API                                            │
 │      │                                                        │
 │  Channel store: statement entries, sequence numbers,          │
 │                 statement balances, credentials               │
 │  Payments module: payment instructions, idempotency records,  │
 │                   payment ids ──▶ simulated clearing          │
 │      │                                                        │
 │  Backend port (anti-corruption layer)                         │
 │      ├──────────────────────┐                                 │
 │  Fineract adapter        New core: customers, accounts,       │
 │      │                   ledger, products, EOD                │
 └──────┼────────────────────────────────────────────────────────┘
        ▼
 Fineract (legacy core, someone else's system, local only)
```

- The outside systems are corporate customers of the bank. The first one expected is MyWealth, a wealth management platform that holds its client money in accounts at the bank. It is a separate project: nothing here is built or tested against it. What it needs is recorded in [consumers/mywealth.md](consumers/mywealth.md).
- Fineract plays the legacy core. It runs only on the local machine, never on the VPS.
- The new core is written here. Until the migration it is not behind the channel layer.

## 3. Scope

Deposit side only.

| In scope | Notes |
|---|---|
| Customers and CASA accounts | Account number rules can be replaced; New Zealand first. |
| Double-entry GL and the posting engine | Multi-currency from the first day: each currency balances alone. |
| Holds, account freezes, account states | Dormant, closed. |
| Products, accrual, interest payment, EOD | Business date apart from system time. |
| Payments | Internal transfers; outward payments through simulated clearing with settlement windows; returns. |
| The corporate channel API | Statement feed, payment instructions, return of an inward payment. |
| Migration from Fineract, cutover, coexistence | |

| Out of scope | Notes |
|---|---|
| Foreign exchange | A USD account is a foreign-currency account. Nothing converts. |
| Loans | Last, or never. |
| Cards, AML monitoring, open banking, a real clearing house | Candidates for later roadmaps. |
| Changes to any consumer | A consumer adapts to the bank in its own repository. |
| A front end for customers (internet or mobile banking) | The bank's customers are corporate systems, and they reach it through the outward contract. |

## 4. Settled directions

Each row was decided in discussion before the repository started. "Fixed by" names the document that makes it binding. The six foundation ADRs are `accepted`, so their rows bind now. A row that names a roadmap or an item not yet written is a direction and not yet a contract.

### 4.1 Technology

| Direction | Fixed by |
|---|---|
| .NET. The project practises the domain and the method, not a language. The legacy core is Java, which keeps "two systems share no code" honest. | ADR 0001 |
| Aspire inside the system only: the bank has its own AppHost for local runs. Aspire is a development tool and a telemetry viewer, not a runtime dependency. Outside systems connect by explicit configuration, never through a shared AppHost or service discovery. | ADR 0001 |
| Two hosts. `bank-api` runs the core, the channel layer and the payments module as modules of one process. `bank-worker` runs EOD, payment sending, simulated clearing batches and intake. The migration tool is a command that runs and exits. | ADR 0001 |
| A modular monolith. The system is divided by what each part of the bank does, not by technical layer, and is deployed together. The new core is one module made of core projects, with the ledger at the bottom. | ADR 0001 |
| Module boundaries are kept in code by project references and checked by an architecture test from the first day. After cutover, deleting the Fineract adapter and `legacy/` must need no change in `Core.*`. | ADR 0001 |
| SQL Server. One database, `MyBank`, with a module schema for each module that keeps data. On the VPS it is on the instance that already runs there for other systems, with logins of the bank's own. | ADR 0001, ADR 0002 |
| The schema is a set of numbered SQL scripts applied by a schema applicator. No EF migrations. | ADR 0002 |
| Telemetry goes out over OTLP to a configured endpoint. When a consumer sends its telemetry to the same viewer, one payment can be followed from the consumer's call to the bank's posting. | SK3; the viewer on the VPS in CO1 |

### 4.2 Region: generic kernel, New Zealand at the edge

About four fifths of the kernel does not depend on a country: ledger, GL, product parameters, accrual, EOD, holds, migration. The differences are all at the edge.

| | The usual "generic" (in practice, European) | New Zealand |
|---|---|---|
| Account number | IBAN and BIC, mod-97 check | `BB-bbbb-AAAAAAA-SSS`, with a check algorithm that depends on the bank number |
| Domestic payments | SEPA, ISO 20022 end to end, instant payments | Batch clearing with a few settlement windows a day; bulk corporate payments mostly in each bank's own file format |
| Tax on interest | Usually not withheld | RWT, withheld at the customer's rate and reported to Inland Revenue |
| Deposit protection | Varies | DCS: NZD 100,000 per depositor per institution. The new core has a protection rule for it, and gives a single customer view of each customer, with accrued interest |
| Currency | Many | Mostly NZD, plus foreign-currency accounts |

- The kernel is generic: calendar, day count, tax, deposit protection and account number rules can each be replaced.
- Only New Zealand is implemented at the edge, to begin with.
- A second market (Australia's NPP, or SEPA) may be added later to test whether the kernel really is generic.

### 4.3 Outward contract

| Direction | Fixed by |
|---|---|
| The statement feed and payment instructions are a JSON API whose field names and meanings come from ISO 20022 (camt, pain): entry, value date, end-to-end id, return reason code. They are not XML messages. A consumer that pulls every minute needs "the entries after a cursor" and "the balance as at that cursor"; an end-of-day camt.053 cannot give either. | ADR 0006 |
| The end-of-day statement is also offered as a real camt.053 XML document: one for each account and each business date that has ended, written from the channel store alone. It holds entries of the feed between two of its statement balances, and it never changes. | [CH8](features/ch8-the-end-of-day-statement-as-camt-053.md) |
| Returning an inward payment has no ISO message between customer and bank (pacs.004 is interbank). It is the bank's own operation. | CH roadmap |
| New Zealand file formats are edge adapters. | Later |
| The contract is written first and versioned, and the same contract tests run against every backend. | ADR 0006 |
| One credential per corporate customer: a secret that its system presents with each request, in the header `Authorization` with the scheme `Bearer`. An operator issues it, and a second one while the first is being replaced. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) |
| A statement entry's value date is a bank business date (New Zealand), with no time-zone conversion. | ADR 0003, ADR 0006 |

### 4.4 Ledger and time

| Direction | Fixed by |
|---|---|
| The ledger only appends. A correction is a reversal, a new posting. A posting may have a value date in the past. | ADR 0008, [CL3](features/cl3-the-gl-and-the-posting-engine.md), and [CL4](features/cl4-back-dated-postings-and-the-balance-on-any-date.md) for the value date in the past. |
| Every posting balances for each currency. | ADR 0004, ADR 0008, [CL3](features/cl3-the-gl-and-the-posting-engine.md) |
| The payments module is outside the core. The core keeps accounts and records postings; instructions, idempotency, clearing and returns belong to the payments module. When the core is replaced, the payments module and the channel layer stay. | ADR 0001 |
| The business date is separate from system time and is read through the clock, from the first day. | ADR 0003 |
| Two ways to run: fast-forward in tests and local runs (interest needs hundreds of EODs in a row); the real calendar on the VPS. | ADR 0003 |
| EOD can catch up. After three days down, three EODs run in order, one per business date, each with the interest of its own day. They are never merged and never skipped. | ADR 0003, [PE3](features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), and [PE2](features/pe2-accrual-and-interest-payment.md) for the interest of a day. |

### 4.5 The channel layer owns its store

Statement entry ids, cursors, payment instructions and idempotency keys belong to the channel layer and the payments module, not to a core. The channel layer is not a stateless forwarder: it has its own store, fed by the backend. Fixed by ADR 0005.

What the store holds:

- **Statement entries**: a sequence number that only grows, per account; an entry id the channel layer issues; a source reference into the backend. A cursor names a place in a feed by a sequence number and the entry id at it (ADR 0005 point 36).
- **A statement balance for each sequence number**, added up in the channel layer's own order, not taken from a backend's running balance.
- **Payment instructions**: idempotency key, payment id, state, and the booking references of the bookings each asked for. The entries a payment produced are found in the channel store by its booking references (ADR 0005 point 4).
- **Returns**: which entry returns which, by entry id.

What follows:

- Changing the backend changes no entry id and no cursor. No id mapping table is needed; only the source references change.
- Business in flight across a cutover has a home: an instruction accepted before and paid after; an instruction resent with the same instruction id after; a return, after, of an entry served before.
- **A backend may change its history; the feed may only append.** Fineract can undo a transaction and can take a transaction dated in the past. As verified on Fineract 1.16.1 (LG6 R33 to R35), an undo marks the original in place, adds no transaction and keeps its external id, and both an undo and a back-dated transaction make Fineract work out later running balances again; one that falls before an interest posting makes Fineract mark that posting reversed and post it anew, with new ids and perhaps another amount. Fineract's journal, unlike its transactions, shows an undoing as new journal entries (LG6 R34). Intake turns an undo into a new entry in the opposite direction whose return of is the original, and a back-dated transaction into a new last entry with a value date in the past. An entry already served never changes.

What it costs:

- The channel store becomes the system of record for statements, so there is one more check to keep: the backend balance check after each intake. Real banks have this layer too.
- At a real migration, the channel store and the payments module's data move with the rest: as a backup of the whole of the bank's database, which nothing converts ([CO2](features/co2-the-change-of-backend.md) R24).
- A feed is in one backend at a time, and the channel store keeps which. When the backend changes, an operator has every live feed carried over, or none: the feed goes on with the same entries, and its next entry comes from the new backend, after what the migration loaded. Nothing from there is served before its balance agrees with the feed's ([CO2](features/co2-the-change-of-backend.md) R7 to R14).

### 4.6 Migration: strangler fig

The order:

1. Build the channel layer, with Fineract as its backend.
2. A corporate customer connects to the channel layer.
3. Migrate: replace the backend with the new core.

- The channel layer is the long-lived integration layer; later connections are added there.
- The bank can have either core as its backend, by its configuration, since [MG1](features/mg1-the-new-core-as-the-second-backend.md): the same contract tests pass against both. That is a bank that starts on the new core with an empty database. Moving a bank that has customers from one to the other is what remains.
- The migration becomes "change the backend", and the goal is that a connected consumer does not notice. That is what a real bank wants from a core replacement.
- The Fineract adapter is thrown away after cutover. A strangler's adapter is temporary by design, and connecting to a system one does not control is itself the practice.

The legacy core is someone else's design on purpose: a legacy system designed by the same hand would turn out easy to migrate. Dirty data is added to it deliberately, of two kinds:

- **Differences in meaning** (more realistic, done first): made over time through Fineract's API. Product parameters changed midway, back-dated transactions, undone transactions, one person with several customer numbers, tax numbers that are missing, wrong or free text, interest rules that differ from the new core's.
- **States that should not exist**: negative balances with no overdraft, and the like. Fineract's API refuses these, so they are written into its database directly, as the last write to a bank. This is the one place where Fineract's database is written to. Fineract can be advanced afterwards, but it works an account's balance out again, and so puts the written one right without a word, when it books money on the account or works out its interest: a deposit, a withdrawal, or the advance of the first day of a month.

The kinds that were made are fifteen ([MG6](features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R30): accounts that keep an old rate of their product; accounts that nobody has used for a year or so; accounts closed with interest that was never posted, and closed accounts that still hold a balance; blocked accounts; accounts that were applied for and never opened; undone and back-dated transactions; one person with two customer numbers; tax numbers that are missing, fail their check, are spelled otherwise or are a text; and two impossible states, a balance below zero and a balance with a fraction of a cent. A closed account with a balance needed no write to the database: Fineract makes one when it is asked for the interest of an account after its closing. Interest earned and not yet posted, and holds in place, are in every legacy bank.

The method to practise:

- Mapping spec, data profiling, cleansing rules. The migration tool makes a data profile of an extract, and the mapping was written from what it found in the bank that is migrated ([MG2](features/mg2-data-profiling-and-the-mapping-spec.md)). Eleven cleansing rules say what becomes of each kind of dirty data: an account that keeps an old rate goes under a product of that rate, a balance that the transactions do not give is taken from the transactions, a closed account is left out and its money kept as a liability of the bank, and a customer without a good tax number gets no tax data. What no rule covers stops the transform. The migration tool carries the mapping and the rules out since [MG9](features/mg9-transform-and-package.md), and writes a package, with a cleansing report that names every record a rule held for.
- **How much history to migrate**: balances only, balances and recent transactions, or everything. At least: the statement entries already served (they are in the channel store), the starting point interest needs, and whatever must stay retrievable for as long as the law asks. The last may be a read-only archive outside the new core.
- **Load path**: opening postings through the posting engine against a migration transit account. Double entry is never suspended, and a zero balance on the transit account shows the migration is complete. The new core has its side of it since [MG3](features/mg3-the-load-path-in-the-new-core.md): it takes on a customer and an account with the numbers that they had, and an account with its balance, its holds, its account freeze, the interest that it had earned and the day since which nobody used it. The load that asks for it is a verb of the migration tool since [MG5](features/mg5-load-and-the-migration-reconciliation.md): it holds a package to its control file and to the core's own types, has the core take it on page by page, and is run again when it stopped. The core keeps a record of the batch, so that a batch number loads once.
- **Control totals come from another path**: from Fineract's own GL and reports, never computed by the migration tool from what it extracted. The tool is given a control report of the legacy tooling as a file, and copies its figures into the control file digit for digit. It sets none of them against the extract: that is the reconciliation's work.
- Layered migration reconciliation: counts, totals, every record, trial balance, accrued interest. It is built since [MG5](features/mg5-load-and-the-migration-reconciliation.md): each figure has the legacy bank's side, what the cleansing rules state, and the core's side, and there is no tolerance. Its report is the same for the same bank, byte for byte.
- **Parallel run**: matching balances do not prove a correct migration. Both cores run forward from the same migrated state and interest, tax and balances are compared per account. Each allowed difference is written down. It is built since [MG8](features/mg8-the-parallel-run.md): the script `parallel-run.sh` goes on from a mock run, gives both cores the same business for a month, and exits with `0` only when each difference is explained by one of eight rules. A balance has no rule: it may differ by exactly what the interest and the tax differ by.
- A mock run with one command. It is built since [MG7](features/mg7-the-mock-run-by-one-command.md): the script `mock-run.sh` makes the control report, the extract, the data profile and the package, resets the local bank, makes its reference data, loads the package and reconciles it, and exits with the status of the reconciliation. It can be run as often as wanted, and the same legacy bank gives the same files.
- A cutover runbook with freeze window, delta, go/no-go checkpoints, rollback and the point of no return.
- The extract takes a consistent snapshot, after Fineract has closed a business date and before anything is booked on the next ([MG4](features/mg4-the-extract.md)). It only reads. Fineract keeps each account's interest earned and not yet posted as at a date of the account's own, so the legacy bank works it out for every account in the advance that closes the date, and an extract is refused when one is as at another.
- The migration tool, the generator and the reports are tools that can be rerun, not one-off scripts. A migration happens once in production and dozens of times here, and the same tools serve the next one: the second set of legacy data in CX, for example.

### 4.7 Legacy is local, the target is the VPS

Fineract runs only on the local machine; its data is migrated to the new core on the VPS. This mirrors a legacy system in a machine room moving to a new core in the cloud: source and target are not on one network.

- **The local machine is the legacy machine room.** It can stay on around the clock, but its network is not always up. Fineract comes back by itself after a restart of Docker, and its database is backed up by a command of the legacy tooling (LG1 R10, R29 to R32). A schedule of backups comes with the first item that keeps data in Fineract which no rebuild can make again, which is expected in CX; until then the way back is to rebuild the baseline.
- **Rehearsal and the real migration are separate.** Every mock run is local: local Fineract to a local new core. The one command of a mock run has the addresses of the local run written in it, and takes no other ([MG7](features/mg7-the-mock-run-by-one-command.md)). The VPS is treated as production and sees only the real migration.
- **Delivery is by package, not by a remote database connection.** The database port is not opened to the internet. Each batch is extracted and transformed locally, packed with a control file, copied over SSH with resume, checked by hash on arrival, loaded by a one-off command that refuses a batch number it has seen, then reconciled against the control file. The package with its control file is built ([MG9](features/mg9-transform-and-package.md)), and so are the load and the reconciliation ([MG5](features/mg5-load-and-the-migration-reconciliation.md)), for a core on the same machine. The copy is not.
- The channel store's and the payments module's data travel too, so statement history is continuous on the VPS. They travel beside the package, as a backup of the bank's database, and not in it: a package carries the core's data alone ([CO2](features/co2-the-change-of-backend.md) R24). The backup and its restore come with CO1.
- **Rollback restores only the bank's own database**, from a backup taken before the migration.
- **The point of no return** is when a consumer has pulled entries served from the new core. The go/no-go checkpoints come before it.
- **The first real migration is a big bang**: one batch, one freeze window, all accounts. Batches are harder than they look, because the GL is one set of books: each batch needs its own migration transit accounts, transfers between migrated and unmigrated accounts need the two cores to settle with each other, and without a tunnel the two cores cannot reach each other at all.
- **Until coexistence, nothing on the VPS depends on the local machine.** A consumer meets the bank with Fineract behind it only on a local machine. On the VPS, a consumer connects after the big bang.
- **Coexistence comes later**, with a tunnel from the VPS to the local Fineract and routing by account in the channel layer: a migrated account goes to the new core, an unmigrated one through the tunnel to Fineract. It needs a second set of legacy data, for example the deposit book of another bank that was taken over.
  - The tunnel reconnects by itself and works through NAT and a changing address. Suggestion: Tailscale or WireGuard; an SSH reverse tunnel only with something that restarts it. It exposes Fineract's API and never its database, and that API has a credential of its own.
  - A batch has three things to settle: its unit (a product, a group of customers or a range of account numbers); the freeze of its accounts in Fineract once they have moved, so that the two cores do not drift apart; and the delta between extract and switch.
  - What a batch has to prove: the legacy trial balance before it equals the legacy trial balance after it plus the trial balance of what moved to the new core.
  - When the legacy backend cannot be reached, entries already taken in are still served and new ones appear later; the channel layer never skips a record and never serves an entry that could still change. A payment instruction on an unmigrated account gets an error that means "try again later", and the instruction id makes the resend safe (ADR 0005 point 48). Migrated accounts are not affected. A package transfer resumes, and no load starts before the whole package has passed its hash check.
  - Change data capture from Fineract's database is extra practice, for after batches work.

### 4.8 The VPS: memory and deployment

Estimates and suggestions from before the repository started. CO1 measures and decides.

A project costs no memory; a process does. The module projects and `ServiceDefaults` are compiled into the hosts, and the AppHost does not run on the VPS. What counts is the hosts that stay up, and the database.

| What runs | Estimated memory |
|---|---|
| `bank-api` | 150 to 250 MB |
| `bank-worker` | 150 to 250 MB |
| The migration tool, the schema applicator | None between runs. Each is a command that runs and exits. |
| The bank's database, on the instance already there | Close to none extra. The instance's memory limit may have to rise a little. |
| A clearing house as a service of its own (a later candidate) | 150 to 250 MB |
| Fineract with its own database | About 1.3 GB, as seen on 2026-12-19 on an empty Fineract 1.16.1: Fineract 1.2 GB, its PostgreSQL 0.1 GB. The containers are limited to 2 GiB and 1 GiB (LG1 R10). It never runs on the VPS. |

- **Room.** The VPS has 6 GB of memory and 2 vCPU. As at 2026-12-16 the systems already on it use about 4.2 to 4.7 GB, the SQL Server instance (2 GB) and a telemetry viewer among them. The two hosts fit, but only just. Suggestion: move the VPS to 8 GB when the bank goes live on it.
- **Ways to save memory.** A memory limit on each container; `DOTNET_GCConserveMemory`; workstation garbage collection for a small host (`DOTNET_gcServer=0`).
- **Deployment.** The bank is a compose project of its own, one system among others on the VPS. A consumer on the same VPS still reaches it by an explicit base URL and credential.
- **What the shared instance costs.** EOD competes with the other systems for the instance's memory and disk, so the EOD start time on the VPS is chosen away from their busy times (ADR 0003, "What is left open"). Backup, restore and reset touch only the bank's database (ADR 0002 points 35 to 37). A procedure that resets another system's databases is never used on the bank's.

## 5. Integration principles

- Separate repositories and separate databases. No shared libraries and no shared tables. Systems know each other only through a protocol.
- Outward interfaces are written contract-first, carry a version, and are kept by contract tests that can run against any backend.
- Every inbound instruction carries an idempotency key. Everything outbound carries a sequence or a cursor, so a consumer can pull.
- A record that has been served never changes. A correction is a new record.
- One credential per corporate customer.
- An anti-corruption layer stands between the channel layer and a core. Internal events go through an outbox.
- The two sides of a reconciliation come from two independent paths. Otherwise a thing is being compared with itself.

## 6. Questions settled during bootstrap

These were open when the repository started. Each has its answer now.

| Question | Answer | Settled in |
|---|---|---|
| Database engine | SQL Server 2022 or later. On the VPS, a database and logins of the bank's own, on the instance that already runs there for other systems. Backup, restore and reset touch only the bank's database. PostgreSQL was the alternative. | ADR 0002 points 1, 5 and 35 to 37 |
| Root namespace and database name | `MyBank` for both. | ADR 0001 point 3, ADR 0002 point 4 |
| Test framework | NUnit. | ADR 0001 point 45 |
| Language of the legacy tooling | .NET, in a solution of its own under `legacy/`. It reaches Fineract only through Fineract's API or its database. | ADR 0001 points 47 and 48 |
| Local ports | The range `14400` to `14499`, written in [guides/local-run.md](guides/local-run.md). | SK3 R19 |

## 7. Later candidates

Each could become a roadmap after the ones in the map:

- A separate clearing house service, so that an outward payment reaches "another bank".
- Confirmation of Payee.
- An open banking API.
- Push or webhooks.
- Payment status query, or pain.002.
- A second market, to test the generic kernel.
- AML transaction monitoring, cards, loans.
- An operator console: a front end for the bank's own staff, showing the business date and EOD, stopped feeds and their differences, and the trial balance, and letting them inject an inward payment. It calls only operator routes, with an operator credential, and changes no ADR. It runs where the operator listener can be reached, which is never from the internet (ADR 0007 point 13). Until then, operator routes are called with `curl`, from the requests that `docs/operator-routes.md` lists (ADR 0007 point 48), and the bank's state is read from the Aspire Dashboard and the health checks.
