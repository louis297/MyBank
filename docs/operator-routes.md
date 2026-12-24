---
title: Operator routes
status: note
language: en
created: 2026-12-22
updated: 2026-12-24
related:
  - docs/adr/0007-operator-routes.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl1-business-date-and-clock.md
---

# Operator routes

Every operator route that the bank serves (ADR 0007 point 48). An operator route is served by `bank-api` at its operator listener, never at the address of the outward contract, and needs an operator credential. The spec of each route is its description. A test keeps this table whole: every route of every module's table has a row, and no row is without a route.

| Method | Path | What it does | Spec |
|---|---|---|---|
| `POST` | `/operator/channels/feeds` | Starts a feed for an account, in its currency. A repeat is harmless: it answers `alreadyStarted`. | [CH2](features/ch2-the-channel-store-the-backend-port-and-intake.md) R62 |
| `POST` | `/operator/channels/corporate-customers` | Makes a corporate customer, under the id that the operator gives. A repeat is harmless: it answers `alreadyThere`. | [CH3](features/ch3-the-statement-feed.md) R12 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/accounts` | Gives an account that has a feed to a corporate customer, until an operator ends that. A repeat is harmless: it answers `alreadyGiven`. | [CH3](features/ch3-the-statement-feed.md) R12 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/withdrawn-accounts` | Ends a corporate customer's use of an account, from its next request on. The account may then be given again, to the same one or to another. A repeat with the same request id is harmless: it answers `withdrawn`. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R28 |
| `POST` | `/operator/channels/corporate-customers/{corporateCustomerId}/credentials` | Issues a credential to a corporate customer, and gives its secret, once. A corporate customer has two live credentials at most. A repeat with the same request id is harmless: it answers `alreadyIssued`, with the credential id and no secret. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) R15 |
| `GET` | `/operator/channels/corporate-customers/{corporateCustomerId}/credentials` | Reads the credentials of a corporate customer: who issued and withdrew each, and when. It gives no secret. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) R19 |
| `POST` | `/operator/channels/withdrawn-credentials` | Withdraws a credential, for good. The next request that presents it is refused. A repeat is harmless: it answers `alreadyWithdrawn`. | [CH7](features/ch7-credentials-and-what-the-bank-reports.md) R17 |
| `POST` | `/operator/channels/withdrawn-feeds` | Withdraws the feed of an account, when it was started wrongly: only one that has never agreed with the backend. The account may then get a new feed, in any currency. A repeat with the same request id is harmless: it answers `withdrawn`. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R25 |
| `POST` | `/operator/channels/confirmed-business-dates` | Confirms the business date at which the bank is held, because the backend's date jumped. From the next tick on, dates end by it, for good. A repeat is harmless: it answers `alreadyAccepted`. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R34 |
| `GET` | `/operator/channels/feeds` | Reads every feed, live and withdrawn: how far it is, whether it is stopped and why, and to whom its account is given. With them comes the latest business date that the bank took as right, and the one at which it is held. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R18 |
| `GET` | `/operator/channels/corporate-customers` | Reads every corporate customer, with the accounts that it may use. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R19 |
| `POST` | `/operator/payments/inward-payments` | Injects an inward payment: money that another bank sends to an account here. It is booked at the next settlement window. A repeat with the same request id is harmless: it answers the same `inwardPaymentId`. | [CH5](features/ch5-simulated-clearing.md) R10 |
| `POST` | `/operator/payments/returned-outward-payments` | Says that an outward payment comes back, with a return reason. Its credit is booked at the next settlement window. Only a payment that a window has sent can come back, once. A repeat with the same request id is harmless. | [CH5](features/ch5-simulated-clearing.md) R12 |
| `POST` | `/operator/payments/recalls` | Recalls an inward payment: its payer's bank asks for the money back. The bank answers at once, by whether the account holds the money, and no window is needed. Once for each inward payment. A repeat with the same request id is harmless: it answers the same outcome. | [CH6](features/ch6-return-of-an-inward-payment-and-recalls.md) R30 |
| `POST` | `/operator/payments/settlement-windows` | Asks for a settlement window, which `bank-worker` carries out. A repeat with the same request id is harmless: it answers the same `windowNumber`. | [CH5](features/ch5-simulated-clearing.md) R11 |
| `GET` | `/operator/payments/settlement-windows/{windowNumber}` | Reads a settlement window: its state, and what is in its batch. | [CH5](features/ch5-simulated-clearing.md) R21 |
| `GET` | `/operator/payments/waiting-work` | Reads what waits for the backend: the instructions, the recalls and the clearing bookings, the longest first, with what the backend last said of each. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R20 |
| `GET` | `/operator/payments/refused-credits` | Reads the credits of simulated clearing that the backend refused, the last first, and how much money the bank holds for its customers because of them. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R21 |
| `GET` | `/operator/payments/inward-payments/{inwardPaymentId}` | Reads one inward payment: what became of its credit, and each debit that would send it back. | [CH10](features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R22 |
| `POST` | `/operator/core/first-business-date` | Sets the first business date of the new core, once, with its calendar mode, which never changes. With no mode named it is the real calendar. A repeat is harmless: it answers `alreadySet`. | [CL1](features/cl1-business-date-and-clock.md) R10 |
| `GET` | `/operator/core/business-date` | Reads the new core's business date: its state, its calendar mode, whether the core is taking business, and on the real calendar when the date is due and how far it is behind. | [CL1](features/cl1-business-date-and-clock.md) R14 |
| `POST` | `/operator/core/closed-business-dates` | Asks for the close of the new core's business date, which `bank-worker` carries out in fast-forward. On the real calendar a date closes when it is due, and a request for one that is not due is refused. A repeat is harmless: it answers `alreadyRequested`, and `alreadyClosed` once the date has closed. | [CL1](features/cl1-business-date-and-clock.md) R19 |
| `GET` | `/operator/core/closed-business-dates/{businessDate}` | Reads one business date of the new core, and what became of the request to close it. | [CL1](features/cl1-business-date-and-clock.md) R22 |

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

### See the feeds, and who may use which account

`/health` says how many feeds are stopped. This says which, since when and why, and it gives every other feed too:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/feeds \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

A feed with no `checkedDateTime` has never agreed with the backend, and can be withdrawn. This reads the corporate customers, each with the accounts that it may use now:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/corporate-customers \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### Withdraw a feed that was started wrongly

A feed that was started in another currency than the account's, or for an account that the backend does not have, is stopped at its first run and stays so. As long as it has never agreed with the backend, it can be withdrawn. The request id is made up by the operator, as below under "Simulated clearing", and the reason is one line of 1 to 140 characters.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/withdrawn-feeds \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-feed-1", "accountNumber": "99-0001-0000045-000", "reason": "Started in NZD, the account is in USD"}'
```

It is answered `withdrawn`, or `hasAgreed` when the feed is for good. Then start a feed for the account again, as above. A corporate customer that the withdrawn feed was given to is not given the new one: give it the account again, as below.

### Let a client read an account

Four requests, in this order. The first makes the corporate customer, under an id that the operator makes up: `local` for the local run.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"corporateCustomerId": "local"}'
```

The second starts a feed for the account, as above. The third gives the account to the corporate customer. As long as it has the account, no other can be given it.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000"}'
```

The fourth issues a credential, whose secret the client presents with each request, as `Authorization: Bearer <the secret>`. The request id is made up by the operator, as below under "Simulated clearing".

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/credentials \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-credential-1"}'
```

The answer holds the `credentialId`, which is no secret, and the `secret`. The bank keeps only a hash of it and never gives it again: hand it to the people who run the client's system, and keep no copy. When the answer was lost, the same request answers `alreadyIssued` with the `credentialId`. Withdraw that credential, and issue another under a new request id.

### End a corporate customer's use of an account

When an account was given to the wrong corporate customer, or is to go to another. The request id and the reason are as for a feed that is withdrawn:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/corporate-customers/local/withdrawn-accounts \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-account-1", "accountNumber": "99-0001-0000045-000", "reason": "Given to the wrong corporate customer"}'
```

From its next request on the corporate customer is answered `unknownAccount` for the account. What it has pulled, it has. The account can then be given again, as above. The next corporate customer reads the whole feed, from its start, with what the one before it did. When the same one gets the account back, its cursors and the answers to its instructions are good as before.

### Replace or withdraw a credential

To replace a credential, issue a second one, as above, and give its secret to the client's people. Both are good until the first is withdrawn. A corporate customer that has two live credentials is answered `twoLive`: withdraw one first. This reads which there are:

```sh
curl -sS http://127.0.0.1:14412/operator/channels/corporate-customers/local/credentials \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And this withdraws one, for good, also when it is the last:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/withdrawn-credentials \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"credentialId": "8a1d5c0e7b2f4936a4e1c7d9b6f02e58"}'
```

### Confirm a business date that jumped

The backend's business date moves on by a day at a time. When it moves on by more days than `Channels:Intake:BusinessDateJumpLimit` allows, `/health` shows `channels:feeds` as `degraded`, with the date in `heldBusinessDate`. Entries are still served, and no statement is made. When the date is wrong, put it right in the backend: the bank goes on by itself. When it is right, confirm it:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/channels/confirmed-business-dates \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"businessDate": "2027-01-01"}'
```

It is answered `confirmed`. Every date before it then ends for each feed, and none can be taken back. Another date than the one at which the bank is held is answered `notHeld`.

### Simulated clearing

The operator stands for the other banks, and says when a settlement window happens. Nothing arrives and nothing comes back before a window. A recall is the exception: it is answered at once. Each `POST` below has a request id, which the operator makes up: 1 to 35 letters, digits and hyphens, new for each thing that is asked for. The date, what is asked for and a number make a good one, such as `2026-12-23-inward-1`. A request whose answer was lost is sent again as it was, with the same request id, and does nothing twice. The same request id with other content is answered `409`, `requestIdReused`.

#### Inject an inward payment

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/inward-payments \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{
    "requestId": "2026-12-23-inward-1",
    "accountNumber": "99-0001-0000045-000",
    "amount": { "amount": "250.00", "currency": "NZD" },
    "payer": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
    "reference": "INV 20417"
  }'
```

#### Say that an outward payment comes back

The payment id is the one that the bank gave in its answer to the payment instruction. The return reason is one of `AC01`, `AC04`, `AC06`, `AG01`, `MD07` and `MS03`.

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/returned-outward-payments \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-return-1", "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "returnReason": "AC04"}'
```

The payment id of a return instruction is answered `notAnOutwardPayment`: what a client sent back does not come back.

#### Recall an inward payment

The inward payment id is the one that the bank gave when the payment was injected. The money must have arrived, by a window that is settled:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/recalls \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-recall-1", "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a"}'
```

The answer is `recalled`, or `notCovered` when the account does not hold the money, or `refused` when the backend will not debit the account for the `reason` that is given, and each is for good. `503`, `unavailable`, is no outcome yet: the same request, sent again, tells it once there is one.

#### Ask for a settlement window, and read it

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/payments/settlement-windows \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"requestId": "2026-12-23-window-1"}'
```

The answer has the number of the window. It is `settled` when every credit of its batch is booked, or has ended because the backend refused it. `bookingsRefused` says how many did:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/settlement-windows/1 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### See what waits, and what was refused

`/health` says how much work waits too long for the backend, and since when. This says which it is, and what the backend last said of each booking:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/waiting-work \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

A credit that the backend refused has ended, and is not in that list. This reads those: `reason` says why, and `heldForCustomers` is the money of outward payments that came back and could not be put on the account that they came out of:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/refused-credits \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

And this reads one inward payment, by the id that the bank gave when the payment was injected:

```sh
curl -sS http://127.0.0.1:14412/operator/payments/inward-payments/7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

### The new core's business date

The new core stands beside the backend, and nothing of the bank uses it yet. It has a business date of its own, which an operator sets once. The calendar mode is chosen with it: `fastForward` for a local run, in which a date closes when an operator asks, or `realCalendar`, in which a date closes when it is due. Neither the date nor the mode can be changed afterwards.

#### Set the first business date

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/first-business-date \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"firstBusinessDate": "2026-11-01", "calendarMode": "fastForward"}'
```

It is answered `set`. A core that has another first business date, or the other mode, answers `setOtherwise`, with what it has. The real calendar takes no date that New Zealand has not reached: that is answered `laterThanCalendar`.

#### Read the business date

```sh
curl -sS http://127.0.0.1:14412/operator/core/business-date \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

#### Close the business date, and read what became of it

In fast-forward. The request names the business date, so a repeat closes nothing twice:

```sh
curl -sS -X POST http://127.0.0.1:14412/operator/core/closed-business-dates \
  -H "Authorization: Bearer $OPERATOR_SECRET" \
  -H "Content-Type: application/json" \
  -d '{"businessDate": "2026-11-01"}'
```

It is answered `recorded`, and `bank-worker` closes the date at its next tick. This says whether it has:

```sh
curl -sS http://127.0.0.1:14412/operator/core/closed-business-dates/2026-11-01 \
  -H "Authorization: Bearer $OPERATOR_SECRET"
```

`state` is `closed` when the date has closed, and the `closeRequest` is `done`. On the real calendar a request for a date that is not due becomes `refused`, with the reason `notDue`.
