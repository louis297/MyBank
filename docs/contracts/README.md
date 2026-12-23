---
title: The outward contract
status: note
language: en
created: 2026-12-21
updated: 2026-12-23
related:
  - docs/README.md
  - docs/glossary.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
---

# The outward contract

What a corporate customer's system sees of the bank: the routes of the channel layer and the shapes that travel on them. This folder is the source of truth for both. A change to a route or to a wire shape starts here, with its version, before any handler changes.

The rules for the form of the contract are in [ADR 0006](../adr/0006-form-of-the-outward-contract.md). How this folder is laid out and checked is in the [CH1 spec](../features/ch1-the-frame-of-the-outward-contract.md).

## Versions

| Major version | Folder | Described | Landed |
|---|---|---|---|
| 1 | [v1/](v1/) | `0.8.0` | `0.7.1` |

- **Described** is the version that the contract description has. It moves when a spec makes a contract change, and may be ahead of the code while that spec's item is being built.
- **Landed** is the version that the bank serves, and that every response carries in the header `MyBank-Contract-Version`. It moves in the last commit of the item that built it. "none" means that the bank does not serve this major version yet.

Below `1.0.0` any version may break a client. No consumer is connected. From `1.0.0` on, the contract tests fail when a version breaks what the landed one of the same major version promised; below it they write out what they find.

## What is in a version's folder

| File | Holds |
|---|---|
| `openapi.yaml` | The contract description: one OpenAPI 3.1 document, written by hand. It refers to no other file, so it can be taken whole. |
| `openapi.landed.yaml` | The contract description of the version under "Landed": a copy of `openapi.yaml` as it was when that version landed. The last commit of an item that moves "Landed" copies `openapi.yaml` over it. A check holds `openapi.yaml` to it, and finds what would break a client. No route serves either file. |
| `CHANGELOG.md` | One entry for each version of this major version, newest first. An earlier version is found in git, by the commit that added its entry. |
| `examples/` | The contract examples: one file for one request body or one response body. A JSON file is valid under the description. An XML file is an end-of-day statement, valid under the schema that ISO 20022 publishes for its message. |

The examples are in one folder for each route, named by the route's `operationId`, and in the folder `errors` for the error kinds:

```
examples/
├── errors/
│   ├── <kind>.json              an error of this kind, with the kind's usual status
│   └── <kind>.<status>.json     the same kind with another of its statuses
└── <operationId>/
    ├── <case>.request.json      a request body
    ├── <case>.response.json     the body of a result
    └── <case>.response.xml      the body of a result that is an XML document
```

A system that wants fixed responses for its own tests copies the examples and notes the contract version it copied them at.
