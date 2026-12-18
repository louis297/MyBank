---
title: Architecture decision records
status: note
language: en
created: 2026-12-16
updated: 2026-12-18
related:
  - docs/README.md
  - docs/overview.md
---

# Architecture decision records

The index of ADRs, and the list of those still to be written. What an ADR is and how it is laid out is in [../README.md](../README.md).

- An ADR settles a direction or a rule. Tables, columns and routes are fixed in specs.
- Files are named `NNNN-short-title.md`. A number is given when the file is first committed and is never reused.
- An `accepted` ADR is not rewritten. Changes go under its "Amendments" heading, with a date.
- The six foundation ADRs (0001 to 0006) depend on each other, so they are written and changed as one set. While they are in `review`, a change that one of them makes to another is made in the other's text, not as an amendment. They are accepted when the set is stable: together or in batches, in any order.
- Until the SK roadmap closes, an `accepted` ADR is also changed in its own text, and no amendment is written. Amendments begin when SK closes.
- Every later ADR is written and accepted one at a time.

## Index

| No. | Title | Status | File |
|---|---|---|---|
| 0001 | Modules and hosts | `accepted` | [0001-modules-and-hosts.md](0001-modules-and-hosts.md) |
| 0002 | Database and schema management | `review` | [0002-database-and-schema-management.md](0002-database-and-schema-management.md) |
| 0003 | Clock and business date | `review` | [0003-clock-and-business-date.md](0003-clock-and-business-date.md) |
| 0004 | Money, currency and rounding | `review` | [0004-money-currency-and-rounding.md](0004-money-currency-and-rounding.md) |
| 0005 | The channel layer owns its store | `review` | [0005-the-channel-layer-owns-its-store.md](0005-the-channel-layer-owns-its-store.md) |
| 0006 | Form of the outward contract | `review` | [0006-form-of-the-outward-contract.md](0006-form-of-the-outward-contract.md) |

A row gets its file link and its status when the ADR is first committed.

## Foundation ADRs: what each must settle

These six are needed by every roadmap, so they are decided once, during bootstrap, as one set. The notes list what is already agreed (from [../overview.md](../overview.md)) and what the ADR has to answer.

### 0001 Modules and hosts

Agreed:

- The system is a modular monolith: divided by what each part of the bank does, not by technical layer, and deployed together.
- Two hosts, `bank-api` and `bank-worker`. The core, the channel layer and the payments module are modules of one process. The migration tool is a command that runs and exits.
- `Core.*` references none of `Channels`, `Payments`, `Backends.Fineract`, `Migration`. Only `Backends.Fineract`, the extract part of `Migration`, and `legacy/` know about Fineract. `legacy/` references nothing under `src/`.
- The test of the boundary: after cutover, deleting `Backends.Fineract` and `legacy/` needs no change in `Core.*`.
- An architecture test checks assembly references from the first day.
- Aspire is used inside the system only.

To answer:

- The list of projects and what each may reference; how a module, and the new core in particular, is divided inside.
- Where the backend port lives, and whether the payments module reaches a core through the same port as the channel layer.
- Whether modules share one database schema or have one each, and whether one module may read another's tables.
- How modules talk inside the process (direct calls through interfaces, an outbox for events).
- Root namespace; test framework (NUnit is suggested); language of the legacy tooling (.NET is suggested).

### 0002 Database and schema management

Agreed:

- Numbered SQL scripts in `database/schema/`, applied by a schema applicator. No EF migrations, no `EnsureCreated`, no `EnsureDeleted`.
- Backup, restore and reset touch only the bank's own database.

To answer:

- The engine: SQL Server (suggested) or PostgreSQL.
- On the VPS, whether the bank's database sits on an instance shared with other systems, with its own database and login.
- Database name; how scripts are numbered and whether a committed script may ever change.
- How tests get a database.

### 0003 Clock and business date

Agreed:

- Business code never reads the system clock. Business date and system time come through the clock.
- The business date follows the New Zealand calendar and moves only when EOD closes a day.
- Fast-forward in tests and local runs; the real calendar on the VPS.
- EOD catches up after an outage: one run per missed business date, in order.
- A value date on the outward contract is a bank business date with no time-zone conversion.

To answer:

- The shape of the clock abstraction and where the business date is stored.
- What starts EOD on the VPS and at what time; which activity is allowed while EOD runs.
- Which business date a request gets when it arrives between midnight and EOD.
- How fast-forward is switched on, and how it is made impossible on the VPS.
- Holidays and weekends: whether a non-working day is a business date.

### 0004 Money, currency and rounding

Agreed:

- The ledger is multi-currency from the first day. Every posting balances for each currency. Nothing converts between currencies.
- A first consumer sends and expects amounts with up to four decimal places, as JSON numbers.

To answer:

- The money type: decimal precision and scale in code and in the database.
- Decimal places per currency, and what happens to an amount with more.
- Rounding: the mode, and where it is applied (each accrual, each interest payment, each tax amount).
- Where a rounding difference goes.
- How amounts are written on the wire.

### 0005 The channel layer owns its store

Agreed (the full reasoning is in [../overview.md](../overview.md), section 4.5):

- Entry ids, sequence numbers, cursors, statement balances, payment ids and idempotency records live in the channel layer's store and the payments module, not in a backend.
- A record served to a client never changes. A backend's change of history becomes new entries at the end of the feed.
- The statement balance is added up in the channel layer's own order. After each intake it is compared with the backend's balance; on a difference the account's feed stops and an alert is raised.

To answer:

- The exact split of data between the channel layer and the payments module.
- What intake guarantees: order, exactly-once, what happens to a half-finished run.
- What a cursor is, and what an unknown or damaged cursor gets.
- How long idempotency records are kept.
- What "stop serving new entries" looks like to a client.

### 0006 Form of the outward contract

Agreed:

- JSON over HTTP, with field names and meanings taken from ISO 20022. Pull only.
- The contract is written first, in `docs/contracts/`, with a version, and kept by contract tests that run against every backend.
- An error is always told apart from an empty result. When the bank cannot answer, it returns an error; it never returns an empty page and never moves a cursor.

To answer:

- The description format (OpenAPI is suggested) and the file layout under `docs/contracts/`.
- Versioning: where the version appears, what counts as a breaking change, how long an old version is served.
- The error model: the shape of an error, the list of error kinds, which are safe to retry.
- Conventions for ids, dates, amounts, enumerations and unknown fields.
- How authentication appears in the contract (the mechanism itself is chosen in the CH roadmap).
