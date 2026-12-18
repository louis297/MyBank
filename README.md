# MyBank

A demo core banking system, built in the open to practise three things:

1. **The core banking domain**: a deposit-side, multi-currency double-entry ledger, the GL, products, interest and end-of-day (EOD) processing.
2. **Integration**: a long-lived channel layer that serves corporate customers a statement feed and accepts payment instructions, contract-first.
3. **Data migration**: moving from a legacy core that someone else designed ([Apache Fineract](https://fineract.apache.org/)) to a new core, and cutting over while a connected consumer keeps working.

> **Status: bootstrap.** The solution skeleton is being built: the solution, its empty module projects and the architecture test exist, with no business code yet. The design is in [`docs/`](docs/README.md); after the skeleton comes the first roadmap.

## Build and test

You need the .NET SDK that [`global.json`](global.json) names (.NET 10; a later .NET 10 SDK is accepted). At the repository root:

```sh
dotnet build   # build every project; warnings are errors
dotnet test    # build, then run every test project
```

CI runs `dotnet test` on every push and pull request (`.github/workflows/ci.yml`, job `build-and-test`). Changes reach `master` only through a pull request whose `build-and-test` run has passed.

## How it fits together

```
 corporate customer (an outside system)
        │  HTTPS: pull statement feed, send payment instructions
        ▼
 ┌─ MyBank ──────────────────────────────────────────────────────┐
 │  Channel layer API  +  channel store                          │
 │  Payments module ──▶ simulated clearing                       │
 │      │                                                        │
 │  Backend port (anti-corruption layer)                         │
 │      ├──────────────────────┐                                 │
 │  Fineract adapter        New core: customers, accounts,       │
 │      │                   ledger, products, EOD                │
 └──────┼────────────────────────────────────────────────────────┘
        ▼
 Fineract (legacy core, someone else's system)
```

The migration follows the **strangler fig** pattern: build the channel layer on top of Fineract first, let a consumer connect to it, then swap the backend for the new core. The goal is that the consumer does not notice.

## Principles

- **The ledger only appends.** A posting is never updated or deleted; a correction is a new posting. Every posting balances per currency.
- **A served record never changes.** The channel layer owns its own store of statement entries, sequence numbers and idempotency records, so changing the backend changes no entry id and no cursor.
- **The outward contract comes first.** Routes and wire shapes are written and versioned in `docs/contracts/` before any handler, and the same contract tests run against every backend.
- **Business date, not system time.** Business code reads the date through a clock abstraction, so years of EOD can be fast-forwarded in tests.
- **Reconcile from independent paths.** Migration control totals come from the legacy core's own GL and reports, never from what the migration tool extracted.
- **Generic kernel, New Zealand at the edge.** Account number rules, calendar, day count and tax (RWT) are replaceable; New Zealand is implemented first.

## Scope

Deposit side only: customers and CASA accounts, the GL and posting engine, holds and account states, products, accrual and interest, EOD, internal and outward payments through simulated clearing, the corporate channel API, and migration from Fineract with cutover and coexistence.

Out of scope: foreign exchange, loans, cards, AML monitoring, open banking and a real clearing house.

## Technology

.NET with .NET Aspire for local orchestration, a schema kept as numbered SQL scripts (no EF migrations), OpenTelemetry over OTLP, and Apache Fineract run from its pinned official image as the legacy core. The remaining choices are settled in the foundation ADRs.

## Roadmaps

The work is planned as roadmaps, one open at a time, each closing with a demo:

| # | Roadmap | Closing demo |
|---|---|---|
| 1 | Legacy bank (LG) | One command rebuilds the same Fineract bank, with several days of business. |
| 2 | Channel layer (CH) | Inward, outward and returned payments through the channel layer, with Fineract behind it. |
| 3 | Core ledger (CL) | Post, reverse, back-date; the trial balance balances and the subledger agrees with the GL. |
| 4 | Products and EOD (PE) | Fast-forward a year: interest and tax match a hand calculation; EOD catches up after downtime. |
| 5 | Migration (MG) | A one-command local mock run passes every level of reconciliation and the parallel run. |
| 6 | Cutover (CO) | A consumer stays connected while the backend changes from Fineract to the new core. |
| 7 | Coexistence (CX) | Routing by account across both cores, migration in batches, a rehearsed network outage. |

See [`docs/roadmaps/README.md`](docs/roadmaps/README.md) for the full map.

## Documentation

Everything formal lives in [`docs/`](docs/README.md):

- [`docs/README.md`](docs/README.md): conventions and current work
- [`docs/overview.md`](docs/overview.md): what the system is and the directions already settled
- [`docs/glossary.md`](docs/glossary.md): the terms every other document uses
- [`docs/adr/`](docs/adr/README.md): architecture decisions
- [`docs/roadmaps/`](docs/roadmaps/README.md): the plan of work
- [`docs/consumers/`](docs/consumers/mywealth.md): what outside systems need from the bank

## Disclaimer

MyBank is a learning project. It is not a real bank, it holds no real money, and it is not meant for production use.
