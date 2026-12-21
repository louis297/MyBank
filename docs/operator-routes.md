---
title: Operator routes
status: note
language: en
created: 2026-12-22
updated: 2026-12-22
related:
  - docs/adr/0007-operator-routes.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
---

# Operator routes

Every operator route that the bank serves (ADR 0007 point 48). An operator route is served by `bank-api` at its operator listener, never at the address of the outward contract, and needs an operator credential. The spec of each route is its description. A test keeps this table whole: every route of every module's table has a row, and no row is without a route.

| Method | Path | What it does | Spec |
|---|---|---|---|
| `POST` | `/operator/channels/feeds` | Starts a feed for an account, in its currency. A repeat is harmless: it answers `alreadyStarted`. | [CH2](features/ch2-the-channel-store-the-backend-port-and-intake.md) R62 |

## Requests

Each request below is written for the local run, whose operator listener is `http://127.0.0.1:14412`. The secret of the operator credential `local` is read from the AppHost's store of secrets. The `aspire` command writes a line or two of its own before the secret, so only its last line is taken:

```sh
OPERATOR_SECRET="$(aspire secret get Parameters:operator-credential-local --apphost src/AppHost | tail -n 1)"
```

### Start a feed

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/feeds \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000", "currency": "NZD"}'
```
