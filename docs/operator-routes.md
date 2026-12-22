---
title: Operator routes
status: note
language: en
created: 2026-12-22
updated: 2026-12-22
related:
  - docs/adr/0007-operator-routes.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
---

# Operator routes

Every operator route that the bank serves (ADR 0007 point 48). An operator route is served by `bank-api` at its operator listener, never at the address of the outward contract, and needs an operator credential. The spec of each route is its description. A test keeps this table whole: every route of every module's table has a row, and no row is without a route.

| Method | Path | What it does | Spec |
|---|---|---|---|
| `POST` | `/operator/channels/feeds` | Starts a feed for an account, in its currency. A repeat is harmless: it answers `alreadyStarted`. | [CH2](features/ch2-the-channel-store-the-backend-port-and-intake.md) R62 |
| `POST` | `/operator/channels/corporate-customers` | Makes a corporate customer, under the id that the operator gives. A repeat is harmless: it answers `alreadyThere`. | [CH3](features/ch3-the-statement-feed.md) R12 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/accounts` | Gives an account that has a feed to a corporate customer, for good. A repeat is harmless: it answers `alreadyGiven`. | [CH3](features/ch3-the-statement-feed.md) R12 |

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

### Let a client read an account

Three requests, in this order. The first makes the corporate customer. Its id is the name of the stand-in credential that its system presents: `local` for the local run.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"corporateCustomerId": "local"}'
```

The second starts a feed for the account, as above. The third gives the account to the corporate customer. It cannot be taken back, and the account can be given to no other.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000"}'
```
