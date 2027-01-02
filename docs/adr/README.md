---
title: Architecture decision records
status: note
language: en
created: 2026-12-16
updated: 2027-01-03
related:
  - docs/README.md
  - docs/overview.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/roadmaps/mg-migration.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg8-the-parallel-run.md
  - docs/features/co2-the-change-of-backend.md
---

# Architecture decision records

The index of ADRs, and the list of those still to be written. What an ADR is and how it is laid out is in [../README.md](../README.md).

- An ADR settles a direction or a rule. Tables, columns and routes are fixed in specs.
- Files are named `NNNN-short-title.md`. A number is given when the file is first committed and is never reused.
- An `accepted` ADR is not rewritten. Changes go under its "Amendments" heading, with a date.
- The six foundation ADRs (0001 to 0006) depend on each other, so they were written and are changed as one set. All six are `accepted`. A change that one of them makes to another is made in the other, under its own "Amendments".
- Until the SK roadmap closed, on 2026-12-19, an `accepted` ADR was also changed in its own text, and no amendment was written. Amendments begin from that date.
- Every later ADR is written and accepted one at a time.

## Index

| No. | Title | Status | File |
|---|---|---|---|
| 0001 | Modules and hosts | `accepted` | [0001-modules-and-hosts.md](0001-modules-and-hosts.md) |
| 0002 | Database and schema management | `accepted` | [0002-database-and-schema-management.md](0002-database-and-schema-management.md) |
| 0003 | Clock and business date | `accepted` | [0003-clock-and-business-date.md](0003-clock-and-business-date.md) |
| 0004 | Money, currency and rounding | `accepted` | [0004-money-currency-and-rounding.md](0004-money-currency-and-rounding.md) |
| 0005 | The channel layer owns its store | `accepted` | [0005-the-channel-layer-owns-its-store.md](0005-the-channel-layer-owns-its-store.md) |
| 0006 | Form of the outward contract | `accepted` | [0006-form-of-the-outward-contract.md](0006-form-of-the-outward-contract.md) |
| 0007 | Operator routes | `accepted` | [0007-operator-routes.md](0007-operator-routes.md) |
| 0008 | Postings, value dates and balances | `accepted` | [0008-postings-value-dates-and-balances.md](0008-postings-value-dates-and-balances.md) |
| 0009 | Accrual, interest payment and withholding tax | `accepted` | [0009-accrual-interest-payment-and-withholding-tax.md](0009-accrual-interest-payment-and-withholding-tax.md) |
| 0010 | What a migration brings into the new core | `accepted` | [0010-what-a-migration-brings-into-the-new-core.md](0010-what-a-migration-brings-into-the-new-core.md) |

A row gets its file link and its status when the ADR is first committed.

## Still to be written

None. [ADR 0010](0010-what-a-migration-brings-into-the-new-core.md), on what a migration brings into the new core and by which path, was the one the MG roadmap asked for ([../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), section 7, row 3). It was accepted on 2026-12-30, before the MG2 spec was written. Before it, [ADR 0009](0009-accrual-interest-payment-and-withholding-tax.md), on accrual, interest payment and withholding tax, was the one the PE roadmap asked for ([../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), section 7, row 3). It was accepted on 2026-12-26, before the PE2 spec was. Before it, [ADR 0008](0008-postings-value-dates-and-balances.md), on postings, value dates and balances, was the one the CL roadmap asked for ([../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), section 7, row 2). It was accepted on 2026-12-24, before the CL3 spec was written. Before it, [ADR 0007](0007-operator-routes.md), on operator routes, was the one the CH roadmap asked for ([../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), section 7, row 2). It was accepted on 2026-12-22, before the first spec that adds an operator route.

An ADR is written when a roadmap meets a direction or a rule that more than one roadmap relies on.

When ADR 0010 was accepted, ADR 0002, ADR 0003, ADR 0008 and ADR 0009 were amended, as its point 48 lists. The items of MG amend ADR 0001 for the projects that they create: `Backends.NewCore` with [MG1](../features/mg1-the-new-core-as-the-second-backend.md), on 2026-12-30, and `Migration` and `Migration.Extract`, its extract part, with [MG4](../features/mg4-the-extract.md), on the same day (MG roadmap, section 7, row 5). With the MG1 spec, ADR 0003, ADR 0005, ADR 0006 and ADR 0008 were amended too, for what the new core is as a backend. With the [MG6](../features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md) spec, ADR 0010 was amended: the user decided that the legacy bank holds tax numbers. With the [MG3](../features/mg3-the-load-path-in-the-new-core.md) spec, on 2026-12-31, ADR 0001, ADR 0002, ADR 0008, ADR 0009 and ADR 0010 were amended, for what the new core takes on and by which way in. With the [MG5](../features/mg5-load-and-the-migration-reconciliation.md) spec, on 2027-01-01, ADR 0001, ADR 0002, ADR 0003 and ADR 0010 were amended, for the record of a batch and for what the migration tool references, connects as and calls. With the [MG7](../features/mg7-the-mock-run-by-one-command.md) spec, on the same day, the same four were amended, for a script over both solutions that resets the local database, sets the first business date and keeps the order of a load and its reconciliation. With the [MG8](../features/mg8-the-parallel-run.md) spec, on the same day, ADR 0001, ADR 0004, ADR 0009 and ADR 0010 were amended, for a second script and for each difference that a parallel run allows between the two cores. On 2027-01-02, from a review of MG, ADR 0010 was amended, for what it said of a second batch. With the [CO2](../features/co2-the-change-of-backend.md) spec, on 2027-01-03, ADR 0001, ADR 0005, ADR 0007 and ADR 0010 were amended, for the change of backend under a bank that has customers, and for how the two stores reach another database. The user had decided that it gets no ADR of its own ([CO roadmap](../roadmaps/co-cutover.md), section 7, row 3). The projects that ADR 0001 left to a later amendment (point 22) are there: the [PE roadmap](../roadmaps/pe-products-and-eod.md) (section 7, row 2) drew them, and each was added by the item that creates it: `Core.Products` by [PE1](../features/pe1-products.md) and `Core.Eod` by [PE3](../features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), both on 2026-12-25, and `Core.Interest`, for accrual, interest payment and tax, by [PE2](../features/pe2-accrual-and-interest-payment.md), on 2026-12-26.

## Foundation ADRs: what each settles

These six are needed by every roadmap, so they were decided once, during bootstrap, as one set. What was agreed before them is in [../overview.md](../overview.md), section 4. Each ADR says in its own Context what it settles and what it does not. The table is a short guide to that.

| ADR | Settles | Leaves to |
|---|---|---|
| 0001 Modules and hosts | The shape of the system, a modular monolith. The projects and what each may reference. How a module and the new core are divided inside. Where the backend port lives and who uses it. How the modules share one database and how they talk inside a process. The two hosts. The root namespace, the test framework and the language of the legacy tooling. | The projects for products, interest, tax and EOD (PE roadmap). What "the extract part of `Migration`" is (MG roadmap). |
| 0002 Database and schema management | The engine and where it runs. The database's name and settings. The logins and their rights. The rules for schema scripts, and the schema applicator. How code reaches the database, and how tests get one. How the module boundaries are checked. Backup, restore and reset. Transactions and locks. | The backup schedule on the VPS and the provisioning steps there (CO1). How a load records the batches it has seen (MG roadmap). |
| 0003 Clock and business date | The two kinds of time and how code reads each. The types for dates and instants. The bank's time zone. That every calendar day is a business date. Which part of the system keeps the business date, how it moves, and what the bank accepts while it moves. What starts EOD on the real calendar, and when. Catch-up. Fast-forward, and why it is impossible on the VPS. | The steps of EOD (PE3). The rules for a posting's value date (ADR 0008; CL3, CL4). Calendars of working days (PE1, CH5). The EOD start time on the VPS (CO1). How Fineract keeps its business date (LG4, LG6). |
| 0004 Money, currency and rounding | The currencies the system can represent and their decimal places. The types for an amount, in code and in the database. What happens to an amount with too many decimal places. Unrounded amounts, the rounding mode and where rounding is done. Where a rounding difference goes. How an amount is written on the wire. | The shape of a posting, and whether a GL account holds one currency (ADR 0008; CL3). Which currencies the bank keeps accounts in (CL2, CL3). Rates, tiers, day count and the interest formula (PE1, PE2). The rules of RWT (PE4). How Fineract rounds (LG6, MG8). |
| 0005 The channel layer owns its store | Which module keeps which record. The ids the bank issues. What a feed, a sequence number and a statement balance are, and that none of them changes. What intake guarantees. The backend balance check and the serving limit. What a client sees when a feed has stopped. What a cursor is. The idempotency record and how long it is kept. What a change of backend changes. | The fields of a statement entry and the interfaces of the backend port (CH2, CH4). The size of a page and the form of a cursor (CH3). The states of a payment instruction and the rules of clearing (CH4 to CH6). Credentials (CH7). Routing by account (CX2). |
| 0006 Form of the outward contract | The format of the contract description and the layout of `docs/contracts/`. The contract version and what breaks a client. What a client must tolerate and what the bank refuses. The conventions of HTTP. Results, errors and error kinds. How fields are named and what they take from ISO 20022. How ids, cursors, dates, amounts, text and enumerations are written. How authentication appears. How the contract tests keep all of it. | Every route and list of fields (CH1, CH3, CH4, CH6). The mechanism of a credential (CH7). The end-of-day statement as camt.053 XML (CH8). The base URL and where TLS ends (CO1). |
