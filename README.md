# MyBank

A demo core banking system, built in the open to practise three things:

1. **The core banking domain**: a deposit-side, multi-currency double-entry ledger, the GL, products, interest and end-of-day (EOD) processing.
2. **Integration**: a long-lived channel layer that serves corporate customers a statement feed and accepts payment instructions, contract-first.
3. **Data migration**: moving from a legacy core that someone else designed ([Apache Fineract](https://fineract.apache.org/)) to a new core, and cutting over while a connected consumer keeps working.

> **Status:** the legacy bank (LG), the channel layer (CH) on top of it, the new core, with its books (CL) and its products and end-of-day work (PE), and the migration from the legacy bank to the new core (MG) are done. The cutover is being built (CO): changing the backend under a bank that has customers, and moving it to another machine. The open work is under "Current work" in [`docs/README.md`](docs/README.md).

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

- **The ledger only appends.** A correction is a new posting, and every posting balances per currency.
- **A served record never changes.** The channel layer owns what it has sent, so changing the backend changes no entry id and no cursor.
- **The outward contract comes first.** It is written and versioned before any handler, and the same contract tests run against every backend.
- **Business date, not system time.** Years of end-of-day processing can be fast-forwarded in tests.
- **Reconcile from independent paths.** Migration control totals come from the legacy core's own reports, never from the migration tool.
- **Generic kernel, New Zealand at the edge.** Account number rules, calendar, day count and tax are replaceable.

The bank is deposit side only: no loans, cards, foreign exchange or real clearing house. The full scope is in [`docs/overview.md`](docs/overview.md).

## Quick start

You need the .NET 10 SDK and Docker.

```sh
dotnet test                         # build, then run every test
dotnet run --project src/AppHost    # start the bank; the dashboard is at http://localhost:14400
```

It is built with .NET and Aspire, SQL Server, and OpenTelemetry. Apache Fineract runs from its pinned official image, started by the tooling under [`legacy/`](legacy/README.md).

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

## Documentation

Everything formal lives in [`docs/`](docs/README.md):

| To | Read |
|---|---|
| Learn what the system is | [Overview](docs/overview.md), [glossary](docs/glossary.md) |
| Build it and run its tests | [Build and test](docs/guides/build-and-test.md) |
| Run it, alone or beside Fineract | [Run the bank locally](docs/guides/local-run.md), [configuration of a host](docs/guides/host-configuration.md) |
| Read a feed, send payments, operate it | [Using the bank](docs/guides/using-the-bank.md), [operator routes](docs/operator-routes.md) |
| Connect a client | [The outward contract](docs/contracts/README.md) |
| See why it is built this way, and what comes next | [Architecture decisions](docs/adr/README.md), [map of roadmaps](docs/roadmaps/README.md) |

## Disclaimer

MyBank is a learning project. It is not a real bank, it holds no real money, and it is not meant for production use.
