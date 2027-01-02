---
title: Using the bank
status: note
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/guides/local-run.md
  - docs/operator-routes.md
  - docs/contracts/README.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/co2-the-change-of-backend.md
---

# Using the bank

How a client reads its feed and its statements and sends payments, and how an operator lets it in and stands for the other banks. Every request is written for the [local run](local-run.md). The contract itself is in [contracts/](../contracts/README.md).

## The outward contract

`bank-api` serves the outward contract under `/v1/`; it is described in [`docs/contracts/`](../contracts/README.md). Every request there needs a credential that the bank issued: its secret goes in the header `Authorization`, as `Authorization: Bearer <secret>`. Without a good one the answer is `401` `unauthenticated`, whatever is wrong with it. Every answer under `/v1/` carries `MyBank-Contract-Version`, and every error a `traceId`, under which the dashboard shows the request's trace.

## Credentials

An operator lets a client use an account, to read its feed and to pay from it, in four steps, each a `curl` request in [`docs/operator-routes.md`](../operator-routes.md):

1. Make a corporate customer, under an id that the operator makes up, in lower case. For the local run it is `local`.
2. Start a feed for the account.
3. Give the account to the corporate customer. No other can have it at the same time.
4. Issue a credential to the corporate customer. The answer holds its `secret`, and is the only time that the bank gives it: the bank keeps a hash. The AppHost makes no credential, so the local run needs this step too, and needs it again after each `--reset`.

To replace a credential, issue a second one: a corporate customer may have two. Both are good, and are the same corporate customer, until the first is withdrawn. Nothing that the client holds changes: its cursors, and the answers to its instructions, are as good under the second. A withdrawn credential is refused from the next request on, for good. A secret that was lost cannot be read again: withdraw its credential, and issue another. The trace of a request names the corporate customer and the credential that was presented, by its id, which is no secret. The setting `Channels__StandInCredentials__<name>`, which held the secrets before the bank issued them, is gone: nothing reads it.

## Put right what was done wrongly

Each of these is a `curl` request in [`docs/operator-routes.md`](../operator-routes.md), with a reason that the bank keeps:

- **A feed that was started wrongly**, in another currency than the account's or for an account that the backend does not have, stops at its first run. Withdraw it, start a feed for the account again, and give the account again. This works for as long as the feed has never agreed with the backend. After that it is for good.
- **An account of the wrong corporate customer**, or one that is to go to another: end the use, and give the account to the other one, which reads the whole feed from its start. The first is answered `404` `unknownAccount` from its next request on. When it gets the account back, its cursors and the answers to its instructions are good as before.

## The statement feed

`GET /v1/accounts/{accountNumber}/entries` gives one page of an account's statement feed. Once `bank-worker` has taken the account's activity in, which it does once a minute:

```sh
secret='…'   # the secret from the answer that issued the credential
curl -i -H "Authorization: Bearer $secret" "http://localhost:14410/v1/accounts/99-0001-0000002-000/entries?limit=50"
```

A page holds `entries`, at most `limit` of them and never more than 100; `cursor`, to send with the next request as `?cursor=`; `hasMore`; `statementBalance`, the balance as at the cursor; and `checkedDateTime`, when the bank last compared the feed with its backend and found them equal. At the end of the feed a page is empty and has the same cursor. The feed is served from the bank's own store, so it goes on while the backend is stopped. An account that the credential may not use, or that has no feed, answers `404` `unknownAccount`, and does not say which. A stopped feed gives the entries it had, and `503` `feedStopped` at its end.

Each feed has a pace of its own, so one account for which the backend is slow holds up no other. While a feed's run of intake has not ended, every tick passes that feed over, and `bank-worker` logs one entry at level `Warning` with the account number, and since when the run goes on or waits. A feed that is passed over is late, and not stopped.

`bank-worker` logs a feed that is stopped once at level `Error`, with the account number and the reason, and at level `Warning` at each run after that. A `bank-worker` that starts knows of no stop yet, and so it logs every feed that is stopped, and a business date at which the bank is held, once more at level `Error`. After a start such an entry may be of a stop that is not new: `/operator/channels/feeds` says since when a feed is stopped.

## End-of-day statements

`GET /v1/accounts/{accountNumber}/statements/{statementDate}` gives the statement of an account for one business date, as one XML document: ISO 20022's `camt.053.001.08`.

```sh
curl -i -H "Authorization: Bearer $secret" "http://localhost:14410/v1/accounts/99-0001-0000002-000/statements/2026-12-05"
```

A statement holds the feed's entries that were booked on its date, in the feed's order and each with its `entryId`, and the balances before and after them. A date with no entry has a statement too, with two equal balances. An entry that the bank took in after a date had ended is in a later statement, with its own booking date.

A statement is there once the backend's business date is past the date, and `bank-worker` has taken in what the account did until then and found the balances equal: within two minutes in the local run. It never changes after that, and is served from the bank's own store, so it is given while the backend is stopped. The first check of a new feed makes the statements of every date since the account's first entry. For a date with no statement there are three answers:

| Answer | When |
|---|---|
| `503` `statementNotReady` | The date has not ended yet, or the bank has not checked the feed since it did. Ask again later. |
| `503` `feedStopped` | The same, and the feed is stopped. The statements that were made are still given. |
| `404` `unknownStatement` | The date is before the first statement of the feed. |

## Payment instructions

`POST /v1/accounts/{accountNumber}/payment-instructions` takes one instruction to pay out of the account. The four steps above are all it needs, and a backend. The client draws the `instructionId` itself, 1 to 35 letters, digits and hyphens, a new one for each payment. The `reference` may be left out:

```sh
instruction="$(uuidgen | tr -d -)"
curl -i -X POST "http://localhost:14410/v1/accounts/99-0001-0000002-000/payment-instructions" \
  -H "Authorization: Bearer $secret" -H "Content-Type: application/json" \
  -d '{"instructionId": "'"$instruction"'", "amount": {"amount": "600.00", "currency": "NZD"},
       "payee": {"name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001"}, "reference": "Order 88"}'
```

There are two answers, both with the status `200`:

```json
{ "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "answer": "accepted" }
{ "paymentId": "c07e5a9134bd4f6282d1e9f0a3b56c48", "answer": "rejected", "rejectionReason": "AM04" }
```

`accepted` means that the account has been debited. Within a minute the feed has the debit, with the instruction id as `endToEndId`, the payee as `counterparty` and the `reference`. A rejection says why:

| `rejectionReason` | The account that was to pay |
|---|---|
| `AM04` | does not have the money. |
| `AC04` | is closed. |
| `AC06` | is blocked. |
| `AC01` | is not in the bank's books. |
| `AM03` | is kept in another currency. |

None of them is about the payee. The bank rejects such an instruction once, and does not answer `unavailable` for it. An answer is for good, also when the block is taken off or money comes in: a new instruction needs a new `instructionId`. The same request sent again gets the same answer, with the same payment id, and debits nothing more. The same `instructionId` with other content answers `409` `instructionIdReused`.

`503` `unavailable` is no answer. The instruction may have been recorded, and may have been debited: send the same request again until it is answered. If nobody does, `bank-worker` brings the instruction to its answer itself, a minute later, once Fineract is back, or once the new core has closed its business date. A `bank-api` with no backend answers `unavailable` to every instruction, and records none.

## Return instructions

`POST /v1/accounts/{accountNumber}/return-instructions` sends an inward payment back to its payer. It names the credit entry of the inward payment, by its `entryId` in the feed, and nothing else: the bank knows who paid and how much. How an inward payment arrives is under "Simulated clearing" below.

```sh
entry=1678360789cf84139e88815b3e10fd19   # the entryId of the credit entry, from the feed
return_instruction="$(uuidgen | tr -d -)"
curl -i -X POST "http://localhost:14410/v1/accounts/99-0001-0000002-000/return-instructions" \
  -H "Authorization: Bearer $secret" -H "Content-Type: application/json" \
  -d '{"instructionId": "'"$return_instruction"'", "returnOf": "'"$entry"'"}'
```

It is answered as a payment instruction is, and is as safe to send again. `accepted` means that the account has been debited for the whole amount. Within a minute the feed has the debit, with the instruction id as `endToEndId`, the payer as `counterparty`, the credit entry in `returnOf`, and the `returnReason` `MS02`. An inward payment goes back in whole, and once. A rejection has one of the five reasons above, or one of two more: `AG09` when `returnOf` names no inward payment of this account, and `FF12` when the payment has gone back already. After one of the five the payment has not gone back, and a new return instruction may send it. The two kinds of instruction share their instruction ids: an id that was used for one kind answers `409` `instructionIdReused` for the other.

## Simulated clearing

No other bank is behind this one, so an operator stands for them all. Money arrives when the operator injects an inward payment, and an outward payment comes back when the operator says so. Neither moves at once: both wait for a settlement window, which happens when the operator asks for one and at no other time. Nothing arrives before a window. `bank-worker` carries a window out within about ten seconds: it sends on every payment that was accepted by then, and books the credits that were waiting. Within a minute the credits are in the feed.

There are three requests, and a read. `$operator_secret` is the operator's secret, as under "Operator routes" in [local-run.md](local-run.md). Each request has a request id that the operator makes up, new for each thing that is asked for. The same request sent again gets the same answer, and does nothing twice:

```sh
# 1. Inject an inward payment.
curl -i -X POST http://127.0.0.1:14412/operator/payments/inward-payments \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "inward-1", "accountNumber": "99-0001-0000002-000",
       "amount": {"amount": "250.00", "currency": "NZD"},
       "payer": {"name": "Aroha Ngāta", "account": "12-3456-0123456-000"}, "reference": "INV 20417"}'

# 2. Say that an outward payment comes back, and why. Its paymentId is in the answer to the payment instruction.
curl -i -X POST http://127.0.0.1:14412/operator/payments/returned-outward-payments \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "return-1", "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "returnReason": "AC04"}'

# 3. Ask for a settlement window. The answer has its windowNumber.
curl -i -X POST http://127.0.0.1:14412/operator/payments/settlement-windows \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "window-1"}'

# Read the window.
curl -i http://127.0.0.1:14412/operator/payments/settlement-windows/1 -H "Authorization: Bearer $operator_secret"
```

A window is `requested`, then `settling`, and `settled` once every credit of its batch has ended, booked or refused. While Fineract is stopped, or while the new core is closing its business date, a window stays `settling`, and `bank-worker` goes on with it afterwards. A payment can come back once, and only after a window has sent it: before that the second request answers `notSent`. Its credit names the debit entry in `returnOf`, and has the `returnReason`.

## Refused credits

The backend may refuse a credit: the account is closed, blocked, unknown to it, or in another currency. Such a credit ends as refused, for good. No entry ever comes for it, the read of the window counts it in `bookingsRefused`, and `bank-worker` logs it at level `Error`. An operator reads the refused credits, with the reason of each, at `/operator/payments/refused-credits`. When one is the credit of an outward payment that came back, the bank still holds the customer's money, and the read gives the sum. The work that still waits for the backend, with what the backend last said of each booking, is at `/operator/payments/waiting-work`.

## Recalls

The payer's bank may ask for an inward payment back. The operator stands for that bank too, and recalls the payment by the `inwardPaymentId` that its injection was answered with:

```sh
curl -i -X POST http://127.0.0.1:14412/operator/payments/recalls \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "recall-1", "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a"}'
```

The bank does not ask its customer, only whether the account holds the money. `recalled` means that the account has been debited: within a minute the feed has the debit, with the credit entry in `returnOf`, the `returnReason` `FOCR`, and no `endToEndId`. `notCovered` means that the account does not hold the money, and `refused` that the backend does not make the debit for another reason, which the answer gives; in both nothing was booked. Each of the three is for good, and the same request sent again is told the same. The other answers record nothing: `notArrived` before a window has booked the payment, `alreadyReturned` when the customer has sent it back, `alreadyRecalled` when another request recalled it, and `unknownInwardPayment`. `503` `unavailable` is no outcome: send the same request again, or leave it to `bank-worker`, which brings the recall to its outcome as it does an instruction.

Neither a return instruction nor a recall waits for a settlement window: each is a debit, and is booked when it is asked for.

A `bank-worker` with no backend carries no window out: a window that is asked for stays `requested` until a `bank-worker` with a backend runs. `bank-api` takes the three requests with or without a backend. A recall needs one.

## The business date of the new core

The new core has a business date of its own. When the new core is the bank's backend, it is the date by which entries are booked and statements are made. There are five requests. `$operator_secret` is the operator's secret, as under "Operator routes" in [local-run.md](local-run.md). None has a request id: each is harmless to send again by what it asks for.

```sh
# 1. Set the first business date, once, with the calendar mode. Neither ever changes.
curl -i -X POST http://127.0.0.1:14412/operator/core/first-business-date \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"firstBusinessDate": "2026-11-01", "calendarMode": "fastForward"}'

# 2. Read the business date: its state, and whether the core takes business on it.
curl -i http://127.0.0.1:14412/operator/core/business-date -H "Authorization: Bearer $operator_secret"

# 3. Ask for the close of the business date, in fast-forward.
curl -i -X POST http://127.0.0.1:14412/operator/core/closed-business-dates \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"businessDate": "2026-11-01"}'

# 4. Read one business date, and what became of the request to close it.
curl -i http://127.0.0.1:14412/operator/core/closed-business-dates/2026-11-01 -H "Authorization: Bearer $operator_secret"

# 5. Read the run of EOD that closed it, or that is closing it, with each of its steps.
curl -i http://127.0.0.1:14412/operator/core/eod-runs/2026-11-01 -H "Authorization: Bearer $operator_secret"
```

A close is answered `recorded`, and `bank-worker` carries it out within about ten seconds. The next business date is then open. Sending the request twice closes nothing twice: the second is answered `alreadyRequested`, or `alreadyClosed` once the date has closed.

In fast-forward the request may name a later date, and then every business date up to that one is closed, in order. This closes the rest of November:

```sh
curl -i -X POST http://127.0.0.1:14412/operator/core/closed-business-dates \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"businessDate": "2026-11-30"}'
```

The latest date that a request may name is 366 days after the business date. One after that is answered `tooFarAhead`, with the business date and the latest date. A request is not taken back, and it is `done` once the date that it names has closed. While `bank-worker` works through the dates, request 2 shows the business date moving on.

On the real calendar a request names the business date itself, and any later date is answered `notTheBusinessDate`, with the business date. There a request for a date that is not due is recorded, and ends as `refused`, with the reason `notDue`.

## The books of the new core

The new core keeps its books in GL accounts, which an operator opens, each in a currency that an operator added. A new core has neither, and it takes neither before its first business date is set. The chart of the local bank is two currencies and, for each of them, six GL accounts:

| GL account number | Name | Type | Accounts stand under it |
|---|---|---|---|
| `1010-NZD`, `1010-USD` | `Settlement (NZD)`, `Settlement (USD)` | `asset` | no |
| `2010-NZD`, `2010-USD` | `Customer deposits (NZD)`, `Customer deposits (USD)` | `liability` | yes |
| `3010-NZD`, `3010-USD` | `Capital (NZD)`, `Capital (USD)` | `equity` | no |
| `5010-NZD`, `5010-USD` | `Interest expense (NZD)`, `Interest expense (USD)` | `expense` | no |
| `2020-NZD`, `2020-USD` | `Interest payable (NZD)`, `Interest payable (USD)` | `liability` | no |
| `2030-NZD`, `2030-USD` | `Withholding tax payable (NZD)`, `Withholding tax payable (USD)` | `liability` | no |

The first two, `5010` and `2030` have the numbers and the names of the legacy bank's. `3010` is what the bank's owner paid in. `2020` is the interest that the bank owes its customers and has not paid yet. The legacy bank has no GL account for that. `2030` is the tax that the bank withheld from the interest of its customers, and owes the tax office. This makes the chart:

```sh
core() { curl -sS -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" "$@"; echo; }
books=http://127.0.0.1:14412/operator/core

for currency in NZD USD; do
  core $books/ledger-currencies -d "{\"currency\": \"$currency\"}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"1010-$currency\", \"name\": \"Settlement ($currency)\", \"glAccountType\": \"asset\", \"currency\": \"$currency\", \"hasSubledger\": false}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"2010-$currency\", \"name\": \"Customer deposits ($currency)\", \"glAccountType\": \"liability\", \"currency\": \"$currency\", \"hasSubledger\": true}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"3010-$currency\", \"name\": \"Capital ($currency)\", \"glAccountType\": \"equity\", \"currency\": \"$currency\", \"hasSubledger\": false}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"5010-$currency\", \"name\": \"Interest expense ($currency)\", \"glAccountType\": \"expense\", \"currency\": \"$currency\", \"hasSubledger\": false}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"2020-$currency\", \"name\": \"Interest payable ($currency)\", \"glAccountType\": \"liability\", \"currency\": \"$currency\", \"hasSubledger\": false}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"2030-$currency\", \"name\": \"Withholding tax payable ($currency)\", \"glAccountType\": \"liability\", \"currency\": \"$currency\", \"hasSubledger\": false}"
done

core $books/gl-accounts   # read the chart
```

Each is harmless to send again by what it asks for. Nothing of a GL account ever changes, and no GL account and no currency is ever removed: one that was made wrongly goes with a reset.

**The chart of a core that a bank is loaded into** is another one. It is made before the load, on a core that has nothing on it yet. It has the chart above without `3010`, since the bank that is loaded has no capital account, and two GL accounts more for each currency:

| GL account number | Name | Type | Accounts stand under it |
|---|---|---|---|
| `2040-NZD`, `2040-USD` | `Balances of closed accounts (NZD)`, `Balances of closed accounts (USD)` | `liability` | no |
| `1090-NZD`, `1090-USD` | `Migration transit (NZD)`, `Migration transit (USD)` | `asset` | no |

`2040` is what the bank still owes on accounts that it had closed. `1090` is the migration transit account: the other side of every balance that is brought. It holds zero when the whole bank is there, and anything else says that some of it is missing. With `core` and `books` as above:

```sh
for currency in NZD USD; do
  core $books/gl-accounts -d "{\"glAccountNumber\": \"2040-$currency\", \"name\": \"Balances of closed accounts ($currency)\", \"glAccountType\": \"liability\", \"currency\": \"$currency\", \"hasSubledger\": false}"
  core $books/gl-accounts -d "{\"glAccountNumber\": \"1090-$currency\", \"name\": \"Migration transit ($currency)\", \"glAccountType\": \"asset\", \"currency\": \"$currency\", \"hasSubledger\": false}"
done
```

No request loads a bank: a load is a command, `load` of the [migration tool](migration-tool.md), which also says what else a core has to hold before it. Set the first business date to the business date of the load before the chart is made. The local bank that nothing is loaded into has neither of the two.

A GL posting then moves money between two GL accounts or more. For each currency its debits add up to its credits:

```sh
# 1. The owner pays in the capital. The posting reference begins with OP-, and is new for each posting.
core $books/postings -d '{"postingReference": "OP-capital-1", "narrative": "Capital paid in", "lines": [
  {"glAccountNumber": "1010-NZD", "side": "debit", "amount": {"amount": "1000000.00", "currency": "NZD"}},
  {"glAccountNumber": "3010-NZD", "side": "credit", "amount": {"amount": "1000000.00", "currency": "NZD"}}]}'

# 2. Read it, by the postingId in the answer.
core $books/postings/1

# 3. Read the balance of a GL account, as the books stand.
core $books/gl-accounts/1010-NZD

# 4. Reverse it, by the same postingId. The reversal is a posting of its own.
core $books/reversals -d '{"postingReference": "OP-capital-1-undo", "reversesPostingId": "1", "narrative": "Paid in twice"}'

# 5. Read the balance as the books stood at the close of a business date.
core $books/gl-accounts/1010-NZD/balances/2026-11-01
```

A posting is answered `posted`, with its `postingId`, its booking date and its value date. The same request again is answered `alreadyPosted` with the same three, on any later day, and posts nothing: so a request whose answer was lost is sent again as it was. The same reference with other lines is `refused`, with the reason `referenceUsed`. A posting that breaks a rule of bookkeeping is `refused` too, and its answer says which: `tooFewLines`, `unbalanced`, `unknownGlAccount`, `wrongCurrency` or `missingAccount`. The last is what a line against `2010-NZD` gets: accounts stand under it, and a GL posting names none.

A posting is never changed. A reversal is booked on the business date, with the value date of the posting that it reverses, so the balance at the close of an earlier date stays as it was. While the business date is closing, a new posting is answered `503`, and the repeat of an earlier one is answered as before.

## The products of the new core, and their rates

An account of the new core runs under a product, which says its currency, the GL account that it stands under, and whether it pays interest, by which day count, at which rates and to which GL accounts it and the tax on it are booked. A new core has no product. The local bank has five:

| Product code | Name | GL account | Pays interest | Dormancy period |
|---|---|---|---|---|
| `SNZD` | `Savings account (NZD)` | `2010-NZD` | 3.65% a year | 365 days |
| `SUSD` | `Savings account (USD)` | `2010-USD` | 1.825% a year | 365 days |
| `CNZD` | `Corporate account (NZD)` | `2010-NZD` | 1.825% a year | none |
| `CUSD` | `Corporate account (USD)` | `2010-USD` | 0.73% a year | none |
| `TNZD` | `Tiered savings account (NZD)` | `2010-NZD` | 1.825% a year on the part up to 10,000.00, 3.65% on the part from there to 50,000.00, and 5.475% on what is above | 365 days |

The first four have the codes and the names of the legacy bank's, and the two savings products have its rates. The legacy bank's corporate products pay nothing. A product that pays interest names two GL accounts of it, `5010` and `2020` in its own currency, and one of the tax on it, `2030`. A product may set a dormancy period, as `dormancyPeriodDays`, from 1 to 9999: how many business dates an account goes unused before EOD makes it dormant ("An account that nobody uses" below). With `core` and `books` as above, and the chart made, this makes the five:

```sh
core $books/products -d '{"productCode": "SNZD", "name": "Savings account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dormancyPeriodDays": 365, "dayCount": "actual365",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "3.65"}]}'
core $books/products -d '{"productCode": "SUSD", "name": "Savings account (USD)", "currency": "USD", "glAccountNumber": "2010-USD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-USD", "interestPayableGlAccountNumber": "2020-USD", "taxPayableGlAccountNumber": "2030-USD", "dormancyPeriodDays": 365, "dayCount": "actual365",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "USD"}, "annualRate": "1.825"}]}'
core $books/products -d '{"productCode": "CNZD", "name": "Corporate account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "1.825"}]}'
core $books/products -d '{"productCode": "CUSD", "name": "Corporate account (USD)", "currency": "USD", "glAccountNumber": "2010-USD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-USD", "interestPayableGlAccountNumber": "2020-USD", "taxPayableGlAccountNumber": "2030-USD", "dayCount": "actual365",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "USD"}, "annualRate": "0.73"}]}'
core $books/products -d '{"productCode": "TNZD", "name": "Tiered savings account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dormancyPeriodDays": 365, "dayCount": "actual365",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "1.825"},
            {"fromAmount": {"amount": "10000.00", "currency": "NZD"}, "annualRate": "3.65"},
            {"fromAmount": {"amount": "50000.00", "currency": "NZD"}, "annualRate": "5.475"}]}'

core $books/products        # read every product
core $books/products/TNZD   # read one, with its rate sets
```

Each is answered `opened`, and `alreadyOpen` when it is sent again. Nothing of a product changes but its rates, and no product is ever removed: one that was opened wrongly stays, and the right one gets another code. A code that another product has is answered `openOtherwise`, with what that one was opened with. A product that cannot be is `refused`, and the answer says why: `unknownDayCount`, `unknownGlAccount`, `noSubledger` or `wrongCurrency`, or `interestGlAccount` when one of its two GL accounts of interest cannot be that, and `taxGlAccount` when its GL account of tax cannot, each with what was `found`. `otherRole` says that another product has the GL account in the other role: one that holds interest payable for one product holds withholding tax payable for none.

Rates are changed from a business date that has not come. With the business date at `2026-11-01`:

```sh
# 1. Change the rates of a product. The request id is the operator's own, new for each change.
core $books/products/SNZD/rate-sets -d '{"requestId": "rates-1", "holdsFromDate": "2026-11-03",
  "tiers": [{"fromAmount": {"amount": "0.00", "currency": "NZD"}, "annualRate": "4.38"}]}'

# 2. Read the rates on a date, also on one that has not come.
core $books/products/SNZD/rates/2026-11-02
core $books/products/SNZD/rates/2026-11-03
```

A change is answered `changed`, with the `rateSetNumber`, and `alreadyChanged` with the same number when it is sent again. It is `refused` when there is no such product (`unknownProduct`), when the product pays none (`paysNoInterest`), when its tiers are in another currency (`wrongCurrency`), and when its date is the business date or before it (`notAfterBusinessDate`). The rates of a date that has come never change. A change that was wrong is put right before its date by another from the same date, which replaces it: the read of the product then shows the wrong one with `replacedBy`. To take a change back, send one from its date with the rates from before it.

**A change that was taken back stays in the way.** The one that took it back holds from its date like any other. Say that a change to 4.38 from 2026-12-01 was taken back by one to 3.65 from the same date. A change to 4.00 from 2026-11-20 that is decided afterwards then holds up to 2026-11-30 only: on 2026-12-01 the rate is 3.65 again, and nothing says so. Send the new rates from 2026-12-01 too, before that date has come. The read of the product shows every change that is still to come, so look at it after each change.

Each day earns by the rates that hold on it. What an account earns, and when it is paid, is under "The interest of the new core's accounts" below.

## The customers and accounts of the new core

The new core has customers and accounts of its own, which an operator opens. It issues the customer number and the account number itself. An account belongs to one customer and runs under one product for good, in the currency of the product and under its GL account. With `core` and `books` as above, and the products made:

```sh
# 1. Open a customer. The request id is the operator's own, new for each. The kind is person or organisation.
core $books/customers -d '{"requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata"}'

# 2. Open an account for it under a product, by the customerNumber in the answer.
core $books/accounts -d '{"requestId": "account-1", "customerNumber": "C100001", "productCode": "SNZD"}'

# 3. Read the customer, with its accounts.
core $books/customers/C100001

# 4. Read the account, by the accountNumber in the answer.
core $books/accounts/99-0001-0500007-000
```

Each opening is answered `opened`, with the number. The same request again is answered `alreadyOpened` with the same number, on any later day, and opens nothing: so a request whose answer was lost is sent again as it was. The same request id with anything else in the request is answered `409`, `requestIdReused`. An account that cannot be opened is `refused`, and the answer says why: `unknownCustomer` or `unknownProduct`. A core that has issued every number that it has answers `noCustomerNumberLeft` or `noAccountNumberLeft`. A refusal uses up neither the request id nor a number.

Nothing of a customer changes, and of an account only what an operator restrains it by, below. Neither is ever removed: a customer that was opened wrongly goes with a reset, and an account can be closed. The numbers of two accounts that were opened one after the other may leave a gap, since not every serial gives an account number. While the business date is closing, a new opening is answered `503`, and the repeat of an earlier one is answered as before.

**A customer or an account that came with a load** was kept elsewhere before, and has the number that it had there. The read of such a customer has `takenOnBatchNumber`, the number of the batch that brought it. The read of such an account has `takenOn`: the `batchNumber`; `asAtDate`, the day at whose close it was as it was brought; `firstOpenedDate`, the day on which it was first opened; and `unusedSinceDate`, the day since which nobody had used it there. None of the four ever changes. Its `openedDate` is the business date of the load. Its first line is a credit of the whole balance that it brought, of the posting kind `opening`. A `requestId` that begins with `TKO-` belongs to a load, and an operator who sends one is answered `400`.

## Money on the accounts of the new core

A new account holds nothing. Money comes to it by a credit from a GL account, which in the local bank is the settlement account of its currency, and leaves it by a debit against the same. A transfer moves money from one account to another in the same currency. With `core` and `books` as above, and a second account in NZD that was opened like the first:

```sh
# 1. Credit an account from the settlement account. The posting reference begins with OP-, and is new for each posting.
core $books/credits -d '{"postingReference": "OP-credit-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "500.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "narrative": "Paid in at the counter"}'

# 2. Debit it, against the settlement account.
core $books/debits -d '{"postingReference": "OP-debit-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "20.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "narrative": "Paid out at the counter"}'

# 3. Move money to another account.
core $books/transfers -d '{"postingReference": "OP-transfer-1", "fromAccountNumber": "99-0001-0500007-000", "toAccountNumber": "99-0001-0500015-000", "amount": {"amount": "200.00", "currency": "NZD"}, "narrative": "Rent"}'

# 4. Reverse the transfer, by the postingId in its answer.
core $books/reversals -d '{"postingReference": "OP-transfer-1-undo", "reversesPostingId": "3", "narrative": "Sent to the wrong account"}'

# 5. Read the account, with its balance.
core $books/accounts/99-0001-0500007-000

# 6. Read its lines after a line number: 0 reads from the first. The balance is that of the same moment.
core $books/accounts/99-0001-0500007-000/lines/0
```

A credit, a debit and a transfer are answered as a GL posting is: `posted`, then `alreadyPosted` for the same request again, and `referenceUsed` for the same reference with other content. One that cannot be is `refused`, and moves nothing. Its `reasonKind` says who refuses. `business` is the bank: `unknownAccount`, `sameAccount`, `wrongCurrency`, `insufficientFunds` with the `availableBalance`, or one of the three that say what an operator restrained the account by, below. `bookkeeping` is the ledger, as with a GL posting.

Each posting that names an account gives it one line, with the next line number. A line never changes. The read gives 100 lines at most: when the last of them is below `lastLineNumber`, ask again after that line number.

A reversal corrects the books, so it is not checked against the balance, and may leave an account below zero. Such an account takes credits, and no debit until its balance is above zero again.

## A posting that counts from an earlier day

A posting is booked on the business date, always. It may count from an earlier day, its value date, which a credit, a debit, a transfer and a GL posting take in the field `valueDate`. The local bank has earlier days once some business dates are closed ([local-run.md](local-run.md)). With the business date at `2026-11-04`:

```sh
# 1. Credit an account with a value date in the past.
core $books/credits -d '{"postingReference": "OP-credit-2", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "50.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "valueDate": "2026-11-02", "narrative": "Paid in on the second, booked late"}'

# 2. Read what the account held on a day, as the books stand now.
core $books/accounts/99-0001-0500007-000/balances/2026-11-02

# 3. Read the same as the books stood at the close of a business date.
core $books/accounts/99-0001-0500007-000/balances/2026-11-02/closed-business-dates/2026-11-03
```

The second request has the credit in it, and the third has not: it was booked after that close. The answer to the third never changes, and the difference between the two is what was back-dated since.

The balance of the account moves at once. A back-dated debit is checked against what is available now, and not against what the account held on that day, so a balance on a past day may be below zero. The value date is not after the business date (`valueDateAfterBusinessDate`), and not before the day on which the account was opened (`valueDateBeforeOpening`). A GL posting goes back to the first business date (`valueDateBeforeFirstBusinessDate`). The same reference with another value date, or with none, is `referenceUsed`. A reversal takes no value date: it counts from the day of the posting that it reverses.

The balance of a GL account is by booking date alone, so a back-dated posting changes none at an earlier close. What such a posting does to the interest of an account is under "The interest of the new core's accounts" below.

## Holds, account freezes and the state of an account

An operator restrains an account of the new core in three ways, and none of them moves money. Each says why, in a `reason` that is kept and that nothing decides by. With `core` and `books` as above, and money on the account:

```sh
# 1. Place a hold: it sets an amount aside, which no debit takes until the hold is released.
core $books/holds -d '{"requestId": "hold-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "120.00", "currency": "NZD"}, "reason": "Cheque 000117 under inquiry"}'

# 2. Read the holds of the account that are in place.
core $books/accounts/99-0001-0500007-000/holds

# 3. Release the hold, by the holdId in the answer of the first request.
core $books/released-holds -d '{"holdId": "1", "reason": "Inquiry closed, cheque paid"}'

# 4. Freeze the account: blocks is debits or allActivity.
core $books/account-freezes -d '{"requestId": "freeze-1", "accountNumber": "99-0001-0500007-000", "blocks": "debits", "reason": "Order of the District Court"}'

# 5. Lift the account freeze, by the accountFreezeId in the answer of the fourth request.
core $books/lifted-account-freezes -d '{"accountFreezeId": "1", "reason": "Order discharged"}'

# 6. Make the account dormant, and then open again.
core $books/account-state-changes -d '{"requestId": "state-1", "accountNumber": "99-0001-0500007-000", "accountState": "dormant", "reason": "No activity for two years"}'
core $books/account-state-changes -d '{"requestId": "state-2", "accountNumber": "99-0001-0500007-000", "accountState": "open", "reason": "The customer came back"}'

# 7. Close the account, once it is empty. This is for good.
core $books/account-state-changes -d '{"requestId": "state-3", "accountNumber": "99-0001-0500007-000", "accountState": "closed", "reason": "Closed at the request of the customer"}'
```

The read of an account shows what it is: its `accountState`, its `balance`, its `amountOnHold`, its `availableBalance`, which is the balance less the amount on hold, and an `accountFreeze` while one is in place.

- **A hold** is not of more than the available balance (`insufficientFunds`). It has no end date, and is released in whole.
- **An account freeze** for `debits` stops what takes money from the account, and one for `allActivity` stops credits too: `accountFrozen`. An account has one at most (`alreadyFrozen`).
- **A dormant account** takes credits, and no debit and no hold (`accountDormant`). EOD makes an account dormant too, when nobody has used it for the dormancy period of its product ("An account that nobody uses" below). Only an operator makes it open again: no credit does.
- **A closed account** takes nothing more (`accountClosed`), and is still read, with its lines. An account is closed when its balance is zero (`balanceNotZero`), nothing is on hold (`holdsInPlace`), it is not frozen (`accountFrozen`), its accrued interest rounds to zero (`accruedInterest`), and no posting with an earlier value date was booked to it on the business date (`backDatedToday`). How to close one that has earned interest is below.

A posting that is refused for one of these can be sent again under the same reference once the account is free, and is then posted. A reversal goes through on an account that is frozen, dormant or has money on hold, and may take its balance below what is on hold. It does not on a closed account.

A hold, an account freeze and a change of state are harmless to repeat by the `requestId`, as an opening is: `alreadyPlaced` or `alreadyChanged`. A release and a lifting are harmless by what they ask for: `alreadyReleased` and `alreadyLifted`. While the business date is closing, a new request is answered `503`.

## An account that nobody uses

An account whose product sets a dormancy period becomes dormant by itself, when no customer uses it for so many business dates. A use is a credit, a debit or a transfer, on the business date on which it is booked, whatever its value date. Interest, tax, a reversal, a hold and an account freeze are none. The read of an account shows `unusedSinceDate`, the business date of the last use, or of its opening, or of the day on which an operator made it open again, when that is later. While the account is open and its product sets a period, it also shows `dormancyDate`: the business date in whose close it becomes dormant if nothing happens before. With `core` and `books` as above:

```sh
# 1. Read the account: its unusedSinceDate and its dormancyDate.
core $books/accounts/99-0001-0500007-000

# 2. Close every business date up to its dormancy date, and read what the run of that date counted.
core $books/closed-business-dates -d '{"businessDate": "2027-11-01"}'
core $books/eod-runs/2027-11-01

# 3. Read the changes of its state, 100 at a time, from the first: who made each, when and why.
core $books/accounts/99-0001-0500007-000/state-changes/0

# 4. Credit it. The credit is a use, and leaves the account dormant.
core $books/credits -d '{"postingReference": "OP-credit-20", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "50.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD"}'

# 5. Make it open again, once the customer was heard from.
core $books/account-state-changes -d '{"requestId": "state-20", "accountNumber": "99-0001-0500007-000", "accountState": "open", "reason": "The customer came in"}'
```

The run has a step `makeDormant`, whose `counted` is how many accounts became dormant in the close of that date. The change of state is by `eod`, and its `reason` says by which date and which period: `Unused since 2026-11-01, for 365 business dates.` A dormant account goes on earning interest and is taxed as before, and its money stays in it for as long as nobody claims it. From the day on which it is made open again, a whole period starts anew. EOD makes its changes under request ids that begin with `EOD-`, so an operator's `requestId` that does is answered `400`.

### Three accounts, by hand

A customer has three accounts under `SNZD`, each opened on 2026-11-01. The first is credited 1,000.00 on that date and left alone. The second is credited 1,000.00 on that date and debited 100.00 on 2026-11-20. The third is never used.

| The account | Unused since | Its dormancy date | What EOD does |
|---|---|---|---|
| The first | 2026-11-01, by the credit | 2027-11-01 | It pays twelve times interest, and none of the twelve is a use. The close of 2027-11-01 makes the account dormant. |
| The second | 2026-11-20, by the debit | 2027-11-20 | The account is still open after the close of 2027-11-01. The close of 2027-11-20 makes it dormant. |
| The third | 2026-11-01, by its opening | 2027-11-01 | The close of 2027-11-01 makes it dormant with the first, so `makeDormant` counts 2 for that date. |

On 2027-11-02 a debit of the first is refused, `accountDormant`. A credit of 50.00 is posted, and the account then reads `unusedSinceDate` `2027-11-02` and is still dormant. An operator makes it open on the same date. Its dormancy date is then 2028-11-01, since 2028 has a 29 February, and the debit is posted when it is sent again.

## The interest of the new core's accounts

An account under a product that pays interest earns it by the day, and no request starts it. When a business date closes, EOD works out the interest of that day from the balance that the account has then, and writes it down as an accrual, with eight decimal places. The accruals since the last interest payment, with the interest adjustments below, add up to the accrued interest of the account. The close of the first day of a month first pays each account what it had accrued, rounded once to the cent, and the balance goes up by it. The tax on it is then taken off, as a debit of its own ("The tax on interest" below). With `core` and `books` as above, and some business dates closed:

```sh
# 1. Read what an account has accrued and was not paid yet.
core $books/accounts/99-0001-0500007-000/interest

# 2. Read its accruals from a business date on, 100 at most.
core $books/accounts/99-0001-0500007-000/accruals/2026-11-01

# 3. Read its interest payments, 100 at a time, from the first.
core $books/accounts/99-0001-0500007-000/interest-payments/0

# 4. Compare the interest that the bank owes by its GL with what the accounts have accrued.
core $books/interest-comparison
```

The first gives `accruedInterest`, with its eight decimal places, and `roundedAccruedInterest`, which is what a payment would pay now. An accrual has the `balance` that it was worked out from and the `rateSetNumber` of the rates that held. An interest payment has the `accruedInterest` that it paid, the `amount`, the `tax` that was withheld from it, and the `netAmount` that the customer kept. An accrual and an interest payment never change.

For an account that came with a load, the first also gives `openingAccruedInterest`, what the account had earned and had not been paid when it came, and `openingAsAtDate`, the day up to which that is. It is in `accruedInterest` from the start, and the first interest payment pays it with the accruals.

At each close the bank also books what it owes: a debit of `5010` and a credit of `2020`, for all accounts together. An interest payment is a debit of `2020` and a credit of the account. So `2020` always holds what the accounts have accrued, each rounded by itself, and the fourth request reads `agree`. It reads `differ` when something else posted to `2020`, for example a GL posting of an operator. A difference stops nothing.

Interest is worked out before tax: `accruedInterest`, `5010` and `2020` know nothing of it. An account of a product that pays no interest has no accrual, and neither has a closed one. An account that is dormant, is frozen or has money on hold earns and is paid like any other.

### The interest of one account, by hand

The customer Aroha Ngata has given the bank the IRD number 49091850 and chosen the tax rate 17.5%, from 2026-11-01 ("The tax on interest" below). An account is opened for Aroha Ngata under `SNZD` on that day. It is credited 1,940.71 on the same day, debited 808.55 on the 10th, credited 1,504.60 on the 22nd, and debited 305.84 on the 25th. A year has 365 days by the day count of the product, so a day earns the balance times 3.65, divided by 36,500:

| Business dates | Balance | A day's interest | Days | Accrued interest after the last of them |
|---|---|---|---|---|
| 2026-11-01 to 2026-11-09 | 1,940.71 | 0.19407100 | 9 | 1.74663900 |
| 2026-11-10 to 2026-11-21 | 1,132.16 | 0.11321600 | 12 | 3.10523100 |
| 2026-11-22 to 2026-11-24 | 2,636.76 | 0.26367600 | 3 | 3.89625900 |
| 2026-11-25 to 2026-11-30 | 2,330.92 | 0.23309200 | 6 | 5.29481100 |

The close of 2026-12-01 pays 5.29. The 0.00481100 that rounding leaves is dropped, and the account starts again from zero. The tax is 17.5% of 5.29, which is 0.92575 and rounds to 0.93, so the customer keeps 4.36. The balance is then 2,335.28, so the same close accrues 0.23352800 for 2026-12-01: interest earns interest, and tax that was withheld earns none. To see it, move the date on to each of the days with a request to close the day before it, and make the movement.

An account that has accrued less than half a cent is paid nothing on the first of a month, and keeps what it has accrued until it comes to half a cent.

### What a posting that counts from an earlier day does to interest

A posting with an earlier value date, and a reversal of an old one, change what an account held on days whose interest was worked out, and perhaps paid. No accrual and no interest payment changes. When the business date on which the posting was booked closes, EOD works out for each of those days what its interest is by the balance as it is now, less what it was by the balance as it was. The sum is one interest adjustment. It moves the accrued interest, up or down, and the next interest payment pays or takes it.

The account of the table above holds 2,335.28 after its payment of 5.29 and the tax of 0.93. The dates to 2026-12-04 are closed, and on 2026-12-05 it is credited 1,000.00 that count from 2026-11-10:

```sh
# 1. Credit the account, with the earlier value date. Its accrued interest reads what it read, 0.93411200.
core $books/credits -d '{"postingReference": "OP-late-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "1000.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "valueDate": "2026-11-10", "narrative": "Paid in on the tenth, booked late"}'

# 2. Close the business date, and wait until the next one is open.
core $books/closed-business-dates -d '{"businessDate": "2026-12-05"}'

# 3. Read the interest adjustments of the account from a business date on, 100 at most: one, of 2.50000000.
core $books/accounts/99-0001-0500007-000/interest-adjustments/2026-11-01

# 4. Read the days of that one, from a date on, 100 at most: 25, each of 0.10000000.
core $books/accounts/99-0001-0500007-000/interest-adjustments/2026-12-05/days/2026-11-10

# 5. Read the accrued interest: 3.76764000.
core $books/accounts/99-0001-0500007-000/interest
```

By hand, with a day's interest as before:

| Days | Number | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---|---|---|---|---|---|
| 2026-11-10 to 2026-11-21 | 12 | 1,132.16 | 2,132.16 | 0.11321600 | 0.21321600 | 0.10000000 |
| 2026-11-22 to 2026-11-24 | 3 | 2,636.76 | 3,636.76 | 0.26367600 | 0.36367600 | 0.10000000 |
| 2026-11-25 to 2026-11-30 | 6 | 2,330.92 | 3,330.92 | 0.23309200 | 0.33309200 | 0.10000000 |
| 2026-12-01 to 2026-12-04 | 4 | 2,335.28 | 3,335.28 | 0.23352800 | 0.33352800 | 0.10000000 |

The four accruals to 2026-12-04 are 0.93411200, that of 2026-12-05 is by the balance with the credit in it, 0.33352800, and the interest adjustment is 2.50000000: together 3.76764000. The 5.29 of 2026-12-01 stays as it is, and so does its tax. The close of 2027-01-01 pays 12.44, for 12.43936800, and withholds 2.18 from it. The account was then paid 17.73 in all, and the customer kept 14.62. If the credit had been booked on its value date the account would have been paid 7.39 and then 10.34, the same in all, with taxes of 1.29 and 1.81: the customer would have kept 14.63. In another month the interest too may differ by a cent, because a larger first payment earns interest itself. Nothing books such a difference.

A posting that is booked on the first of a month and takes from a past day, such as a debit with an earlier value date or the reversal of an old credit, holds up the interest payment of that close: the account is not paid interest that the books already say it did not earn. What is left after the close is paid a month later, or off the cycle from the next business date on. A credit that comes late holds up nothing.

An account that the posting names and that earns no interest has no interest adjustment. The day of the posting itself needs none: its accrual is made at the close, by the balance with the posting in it.

### Accrued interest below zero

A back-dated debit, or a reversal of an old credit, can take away more than the account has accrued since it was last paid. The accrued interest is then below zero: the account was paid more than it earned. Nothing is debited from it. The accruals of the days that follow raise the figure again, no interest payment is made until it is above zero, and a request for one is answered `nothingToPay`. An account that will not earn it back, or that is to be closed, is written off: the bank gives up what it paid too much.

A second account of Aroha Ngata's under `SNZD` was credited 1,000.00 on 2026-11-01. On 2026-12-01 it was paid 3.00 of interest, and 0.53 of tax was withheld. On 2026-12-03 the credit is reversed, and the date is closed:

```sh
# 1. Read the accrued interest. It is -2.99925900, and rounds to -3.00.
core $books/accounts/99-0001-0500015-000/interest

# 2. Write it off, with a reason, and with the amount that was just read, without its sign. The request has no date.
core $books/interest-write-offs -d '{"accountNumber": "99-0001-0500015-000", "expectedAmount": {"amount": "3.00", "currency": "NZD"}, "reason": "The credit of 2026-11-01 was booked in error"}'

# 3. Read the write-offs of the account, 100 at a time, from the first.
core $books/accounts/99-0001-0500015-000/interest-write-offs/0
```

The second is answered `writtenOff`, with the write-off: 3.00, for −2.99925900. It is a debit of `5010` and a credit of `2020`, and the balance of the account does not move: it keeps the 2.47 that was left of the 3.00, and the tax stays withheld. The accrued interest starts again from zero. Sent again on the same business date the request is answered `alreadyWrittenOff`. It is answered `nothingToWriteOff` when the accrued interest does not round to an amount below zero, and `refused` when there is no such account (`unknownAccount`) or it is closed (`accountClosed`). The bank writes off the whole of what is below zero, and the `expectedAmount` is only compared with it: when they differ the request is `refused`, with `notTheExpectedAmount` and what the figures are now. So a request that is sent again days later does not write off something new. It is `refused` too, with `backDatedToday` and the `businessDate`, when a posting with an earlier value date was booked to the account on that business date: the close may give back a part of the amount, so read it again after the close. While the business date is closing it is answered `503`, but a request that is sent again is still answered `alreadyWrittenOff`.

### Close an account that has earned interest

An account is not closed while it has accrued interest that would be paid. It is paid off the cycle first, then emptied, and then closed, all on one business date, since each close of a date accrues another day. With the first account of Aroha Ngata's on 2026-12-02, which holds 2,335.28 and has accrued 0.23352800:

```sh
# 1. Ask for the close of the account. It is refused, with accruedInterest: 0.23352800, which rounds to 0.23.
core $books/account-state-changes -d '{"requestId": "close-1", "accountNumber": "99-0001-0500007-000", "accountState": "closed", "reason": "Closed at the request of the customer"}'

# 2. Pay what it has accrued. The request has no amount and no date. It is paid 0.23, and 0.04 of tax is withheld.
core $books/interest-payments -d '{"accountNumber": "99-0001-0500007-000"}'

# 3. Pay out all that it holds, with what is left of the interest in it.
core $books/debits -d '{"postingReference": "OP-close-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "2335.47", "currency": "NZD"}, "glAccountNumber": "1010-NZD", "narrative": "Paid out at the close"}'

# 4. Close it, by the first request again: a refusal uses up no request id.
core $books/account-state-changes -d '{"requestId": "close-1", "accountNumber": "99-0001-0500007-000", "accountState": "closed", "reason": "Closed at the request of the customer"}'
```

The second is answered `paid`, with the interest payment and its tax. Sent again on the same business date it is answered `alreadyPaid`, and pays nothing more. It is answered `nothingToPay` when the accrued interest rounds to zero, and `refused` when there is no such account (`unknownAccount`), when it is closed (`accountClosed`), or when a posting with an earlier value date was booked to it on that business date (`backDatedToday`, with the `businessDate`). While the business date is closing it is answered `503`, but a request that is sent again is still answered `alreadyPaid`.

An account is not closed on a business date on which a posting with an earlier value date was booked to it, a reversal of an old one among them. The request is `refused`, with `backDatedToday` and the `businessDate`: what the posting changes of the interest is known only after the close. Close the date, pay or write off what the account has accrued then, and close the account on the next one.

An interest payment is not reversed, and neither is its tax: a reversal of the posting of either is `refused`, with `notAMovement`. What was paid wrongly because a posting was wrong is put right by the reversal of that posting, as above. Anything else is put right by a debit of the account.

## The tax on interest

The bank withholds tax from each interest payment, by the rules of New Zealand's resident withholding tax, and takes it off the account as a debit of its own: the account gets the interest in full, and right after it a line of the kind `tax`. How much depends on the customer, and on what the customer gave the bank for the tax office, its **tax data**:

| The customer | Taxed at | `treatment` |
|---|---|---|
| Has given no IRD number | 45% | `noTaxNumber` |
| Has given an IRD number and chosen a rate | That rate. A person chooses 10.5, 17.5, 30, 33 or 39, and an organisation 28, 33 or 39 | `chosenRate` |
| Has given an IRD number and chosen none | 33%, or 28% for an organisation | `defaultRate` |
| Has given an IRD number and is exempt | Nothing | `exempt` |

A new customer has given nothing, and is taxed at 45% until an operator sets its tax data. With `core` and `books` as above, and the business date at `2026-11-01`:

```sh
# 1. Set the tax data of a customer, from a business date on. The request id is the operator's own, new for each.
core $books/customers/C100001/tax-data -d '{"requestId": "tax-1", "holdsFromDate": "2026-11-01", "taxNumber": "49091850", "chosenRate": "17.5", "exempt": false}'

# 2. Read it: every record of it, which one holds now, and how an interest payment of today would be taxed.
core $books/customers/C100001/tax-data
```

The first is answered `set`, with a `taxDataNumber`, and `alreadySet` with the same number when it is sent again. Tax data holds from its date until the next holds. It is never changed: other tax data is set with a request of its own, from the business date or from a later one, and one that was typed wrongly is replaced by another from the same date. It is `refused` when there is no such customer (`unknownCustomer`), when its date is before the business date (`beforeBusinessDate`), and when the rule of the tax does not allow it (`taxDataNotAllowed`), with the word of that rule in `ruleReason`: `rateNotOffered`, `rateWithoutTaxNumber` or `exemptWithoutTaxNumber`. A number that is no IRD number, because its check digit is wrong for example, is answered `400`. The bank cannot know whether a number is the customer's.

The tax data that holds on the business date of an interest payment decides, for the whole of it. The tax is rounded once to the cent, and a tax that rounds to nothing is not taken. It is a credit of `2030` in the currency of the account. Nothing pays it over: an operator does, with a GL posting that debits `2030` and credits `1010`.

### One interest payment and four customers, by hand

Four accounts under `SNZD` are each credited 1,940.71 on 2026-11-01 and left alone. Each accrues 0.19407100 a day, and the close of 2026-12-01 pays each 5.82, for 5.82213000:

| The customer | Taxed at | Tax | Keeps | Balance then | The accrual of 2026-12-01 |
|---|---|---|---|---|---|
| A person, IRD number 49091850, chose 17.5% | 17.5% | 1.02 | 4.80 | 1,945.51 | 0.19455100 |
| A person, no tax data | 45% | 2.62 | 3.20 | 1,943.91 | 0.19439100 |
| An organisation, IRD number 35901981, exempt | Nothing | 0.00 | 5.82 | 1,946.53 | 0.19465300 |
| A person, IRD number 49098576, no rate chosen | 33% | 1.92 | 3.90 | 1,944.61 | 0.19446100 |

On 2026-12-02 the second customer gives the IRD number 136410132 and chooses 10.5%, from that date. An interest payment off the cycle pays its account 0.19, for 0.19439100, and withholds 0.02. The 2.62 of the day before stays as it is.

An organisation with the IRD number 10000009 that chose no rate has an account under `CNZD` and one under `CUSD`, each credited 10,000.00 on 2026-11-01. On 2026-12-01 the first is paid 15.00, of which 4.20 is withheld, and the second USD 6.00, of which USD 1.68 is withheld.

### The tax report

The bank tells the tax office each month what it paid and withheld. These two reads give the figures, for one month or for up to twelve in a row, in one currency:

```sh
# 1. Read the report of a month: the first month and the last are the same.
core $books/tax-reports/NZD/2026-12/2026-12

# 2. Read it by account, 100 lines at a time, from the first.
core $books/tax-reports/NZD/2026-12/2026-12/lines/0
```

When `more` is `true`, ask for the next lines with the `accountNumber` of the last one in place of `0`.

With the five customers above, the first reads an `interest` of 32.46, a `taxWithheld` of 9.76 and an `exemptInterest` of 5.82 once 2026-12-01 has closed, and `tax` reads `agree`: what the withholdings add up to is what `2030-NZD` was credited with. It reads `differ` when they are not the same, which stops nothing. `periodClosed` says whether the month is over: until then more can come. The interest payment off the cycle of the day after adds 0.19 and 0.02 to it. Tax in USD is in the report of USD, and nothing converts it. The bank sends the report nowhere.

### Tax that was wrong

No tax that was withheld is changed or taken back, whatever is learned later. An operator does one of three things:

- **The customer gave its tax data late, or changed it.** Set the new tax data, from the business date or a later one. The next interest payment is taxed by it. What was withheld before was right at the time, and the customer gets it back from the tax office.
- **The bank withheld too much by its own mistake.** Credit the account, with `2030` of its currency as the other GL account: `core $books/credits`, with `"glAccountNumber": "2030-NZD"`. A closed account takes no credit: give the tax back by a GL posting, `core $books/postings`, that debits `2030-NZD` and credits `1010-NZD`, with a narrative that says whose tax it was.
- **The bank withheld too little.** Debit the account in the same way, when the customer agrees, or leave it to the customer and the tax office.

Interest that is debited again, because it was paid wrongly, was taxed too: give the tax of it back by such a credit. Neither movement is in the tax report, whose figures are the taxes that were withheld, so the tax office is told of a correction by hand. Such a credit or debit counts as a use of the account: its `unusedSinceDate` moves to the business date of the correction, and its dormancy date with it.

## The single customer view

New Zealand's Depositor Compensation Scheme, the **DCS**, protects what a depositor has at one bank, up to NZD 100,000. Two reads show what each customer has at the bank as the scheme looks at it. With `core` and `books` as above:

```sh
# 1. Read the view of one customer.
core $books/customers/C100001/single-customer-view

# 2. Read the views of all of them, 100 at a time, from the first.
core $books/single-customer-views/C000000
```

The first is answered `found`, with the `limit` and every account of the customer that is not closed. An account in NZD is `protected`: its `principal` is its balance, its `interest` is its accrued interest rounded to the cent, before tax, and `protectedAmount` is the two together. A balance or accrued interest below zero counts as nothing, and is not set off against anything else. An account in another currency is not protected, says so with `foreignCurrency`, and adds nothing. `total` is the sum over the accounts, `cover` the part of it within the limit, and `excess` the part above. A number that no customer has is answered `unknownCustomer`.

In the second, when `more` is `true`, ask again with the `customerNumber` of the last view in place of `C000000`. The views of one answer are of one moment, and those of two answers are not: a transfer that is made in between can be counted twice, or not at all. For figures of all customers that go together, read every page while nothing is posted.

A hold, an account freeze and a dormant account change nothing in a view. It is as the books stand: the interest of the business date is in it once that date has closed, and `accruedThroughDate` says how far each account is.

### Five customers, by hand

The first business date is 2026-11-01. Each account is credited on that date and left alone, but for the last. Nine closes later, on 2026-11-10:

| The customer | The account | Balance | Accrued interest | Principal | Interest | Amount |
|---|---|---|---|---|---|---|
| `C100001`, a person | Under `SNZD` | 60,000.00 | 54.00000000 | 60,000.00 | 54.00 | 60,054.00 |
| | Under `SNZD` | 45,000.00 | 40.50000000 | 45,000.00 | 40.50 | 45,040.50 |
| `C100002`, a person | Under `SNZD` | 1,825.00 | 1.64250000 | 1,825.00 | 1.64 | 1,826.64 |
| | Under `SUSD` | USD 1,000.00 | 0.45000000 | Not protected | | |
| `C100003`, an organisation | Under `CNZD` | 250,000.00 | 112.50000000 | 250,000.00 | 112.50 | 250,112.50 |
| `C100004`, a person | Under `SNZD` | 500.00 | 0.45000000 | 500.00 | 0.45 | 500.45 |
| | Under `SNZD` | −12.00 | 0.00000000 | 0.00 | 0.00 | 0.00 |
| `C100005`, a person | None | | | | | |

The second account of `C100004` was credited 12.00 and debited 12.00 on 2026-11-01, and the credit was reversed on 2026-11-10.

| The customer | Protected deposits | Total | Cover | Excess |
|---|---|---|---|---|
| `C100001` | 2 | 105,094.50 | 100,000.00 | 5,094.50 |
| `C100002` | 1 | 1,826.64 | 1,826.64 | 0.00 |
| `C100003` | 1 | 250,112.50 | 100,000.00 | 150,112.50 |
| `C100004` | 2 | 500.45 | 500.45 | 0.00 |
| `C100005` | 0 | 0.00 | 0.00 | 0.00 |

The 12.00 that `C100004` owes is not taken off its total.

### What a view does not say

A view is no entitlement. What a depositor is paid is for the Reserve Bank to work out, as at a time that it names, from what the bank gives it and from what it learns elsewhere. The bank takes each customer as one depositor who is eligible. An operator who uses a view has to know beside it what the bank does not hold:

- **Whether the scheme leaves the customer out.** It does not protect every kind of depositor, and the bank keeps no mark for those that it leaves out.
- **Whether two customers are one person.** Each has a view with a limit of its own.
- **Whose money it is.** An account is its customer's in whole. A customer that holds the money of its clients has one view with one limit, and the bank does not know the clients.

## The bank on its new core

A local bank that was started with `--newcore` ([local-run.md](local-run.md)) serves the accounts of the new core. This is one way through it, from an empty database, with `core` and `books` as above and the business date at `2026-11-01`. First the chart, by the `for` loop under "The books of the new core", and the five products, by the requests under "The products of the new core, and their rates". Send no other request of the sections above that opens a customer or an account, or makes a posting: those are examples of their own, and some have the request ids, the posting references and the accounts of the requests here, with other content. Then a corporate customer of the bank with two accounts, and money on them:

```sh
core $books/customers -d '{"requestId": "customer-1", "customerKind": "organisation", "name": "Kauri Timber Limited"}'
core $books/accounts -d '{"requestId": "account-1", "customerNumber": "C100001", "productCode": "CNZD"}'
core $books/accounts -d '{"requestId": "account-2", "customerNumber": "C100001", "productCode": "CUSD"}'
core $books/credits -d '{"postingReference": "OP-credit-1", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "10000.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD"}'
core $books/credits -d '{"postingReference": "OP-credit-2", "accountNumber": "99-0001-0500015-000", "amount": {"amount": "50000.00", "currency": "USD"}, "glAccountNumber": "1010-USD"}'
```

Let a client in, by the four steps under "Credentials", for both accounts. Within a minute the feed of the first account has a credit of 10,000.00, and that of the second one of 50,000.00.

**Payments.** Every request under "Payment instructions", "Return instructions" and "Simulated clearing" works as it does with Fineract, on the account `99-0001-0500007-000`. An inward payment of 250.00, an instruction to pay 600.00, a window, the return of the 600.00 by the other bank, a second window, and a return instruction for the 250.00 give five entries in all, with the first credit:

| Entry | Amount | What it is |
|---|---|---|
| 1 | 10,000.00 credit | The credit that the operator made. |
| 2 | 600.00 debit | The payment, with its `endToEndId`. It was debited at once, so it is before the inward payment, which waited for the window. |
| 3 | 250.00 credit | The inward payment, with its payer. |
| 4 | 600.00 credit | The payment that came back: `returnOf` entry 2, `returnReason` `AC04`. |
| 5 | 250.00 debit | The inward payment that went back: `returnOf` entry 3, `returnReason` `MS02`. |

The balance is 10,000.00 again, and so is that of the settlement account `1010-NZD`: it holds what came in less what went out.

**A month end.** Close every date up to the first of December, on which interest is paid, and confirm the date at which the bank is then held, because it moved on by more than five days:

```sh
core $books/closed-business-dates -d '{"businessDate": "2026-12-01"}'

# Once the business date is 2026-12-02, and /health shows it as the heldBusinessDate of channels:feeds:
core http://127.0.0.1:14412/operator/channels/confirmed-business-dates -d '{"businessDate": "2026-12-02"}'
```

Within a minute each feed has two entries more, and the statement of `2026-12-01` of each account holds the two and nothing else:

| Account | Balance of each day | Interest, `kind` `interest` | Tax, `kind` `tax` | Closing balance |
|---|---|---|---|---|
| `99-0001-0500007-000` | 10,000.00 NZD at 1.825%, which is 0.50 a day | 15.00 for 30 days, a credit | 6.75, a debit | 10,008.25 |
| `99-0001-0500015-000` | 50,000.00 USD at 0.73%, which is 1.00 a day | 30.00 for 30 days, a credit | 13.50, a debit | 50,016.50 |

The customer has given no tax data, so 45% is withheld.

**A reversal, and a dormant account.** On `2026-12-02` an operator reverses the first credit, by the `postingId` of the first line of the account, credits 500.00, and makes the account dormant:

```sh
first="$(core $books/accounts/99-0001-0500007-000/lines/0 | jq -r '.lines[0].postingId')"
core $books/reversals -d "{\"postingReference\": \"OP-credit-1-undo\", \"reversesPostingId\": \"$first\"}"
core $books/credits -d '{"postingReference": "OP-credit-3", "accountNumber": "99-0001-0500007-000", "amount": {"amount": "500.00", "currency": "NZD"}, "glAccountNumber": "1010-NZD"}'
core $books/account-state-changes -d '{"requestId": "state-1", "accountNumber": "99-0001-0500007-000", "accountState": "dormant", "reason": "No activity for two years"}'
```

The reversal is a new entry at the end of the feed: a debit of 10,000.00 with `returnOf` entry 1, booked on `2026-12-02` with the value date `2026-11-01`. No earlier entry and no earlier statement changes, and the statement of `2026-12-02` marks it as a reversal. A payment instruction out of the dormant account is rejected with `AC06`. That answer is for good: made open again, the account is debited by a new instruction, and not by the same one.

This was gone through by hand on 2026-12-30, and again on 2027-01-02, with these figures.

## Change the backend of the bank

A bank that ran beside the legacy bank goes on in its new core, with all that its clients hold ([CO2](../features/co2-the-change-of-backend.md)). The steps, with what has to be started and stopped, are in [local-run.md](local-run.md), under "Change the backend". These are the requests, with `core` as above:

```sh
# 1. What stands in the way of a carry-over. It changes nothing, and can be asked as often as you like.
core http://127.0.0.1:14412/operator/channels/carry-overs/fineract/newcore | jq

# 2. Carry every feed over, or none. Only a bank that runs on the new core can be asked for it.
core http://127.0.0.1:14412/operator/channels/carry-overs -d '{"from": "fineract", "to": "newcore"}' | jq

# 3. The feeds afterwards, each with its backend and its carry-overs.
core http://127.0.0.1:14412/operator/channels/feeds | jq
```

The check is `ready` or `notReady`. The carry-over answers `carriedOver`, or `refused` and has written nothing. Either no names what stands in the way in `reasons`: that of the whole bank at the top, and that of one account beside it in `feeds`. The spec has every word, under "Routes and wire shapes". Two are met often:

| Reason | What to do |
|---|---|
| `waitingWork` | The bank still waits for the answer to a booking. Start it on the backend that it leaves, and let it finish. |
| `checkedOnAnotherDate` | The feed agreed last on an earlier business date than the latest. Start the bank on the backend that it leaves, and wait a minute. |

**What a client sees.** Between the start on the new core and the carry-over, a pull at the end of a feed gives an empty page with the same cursor, a statement that was made is served, and a payment instruction gets `503`, `unavailable`, and is not recorded. After it, the next pull goes on from the cursor that the client has, and the statement balance goes on from the last. An accepted payment is sent by the next settlement window. A payment that was sent before can come back, and an inward payment that came before can be returned: the new entry names the old one in `returnOf`.

This was gone through by hand on 2027-01-03, with three accounts of the migration bank. The statements from before the change were the same bytes after it.

## The proof of the new core's books

Two reads show that the books of the new core agree, and one request proves them and keeps the result. With `core` and `books` as above:

```sh
# 1. Read the trial balance, as the books stand.
core $books/trial-balance

# 2. Read it as the books stood at the close of a business date.
core $books/trial-balance/closed-business-dates/2026-11-01

# 3. Compare the balances that are kept for the accounts with the GL accounts that they stand under.
core $books/subledger-comparison

# 4. Prove the books: both of these at one moment, with what was found on record.
core $books/proof-runs -d '{"requestId": "proof-1"}'

# 5. Read the proof runs, 100 at a time, from the first.
core $books/proof-runs/0
```

The trial balance has each currency by itself, with every GL account: its debits, its credits, and its balance on the side that `balanceSide` names. A currency is `balanced` when its debits and its credits are the same, and so are the balances on the two sides. No figure adds two currencies. The trial balance of a closed business date never changes: a posting that is booked later is not in it, also when its value date is earlier. A business date that is still open is answered `notClosed`, and one that the new core never had `unknownBusinessDate`.

The comparison has one row for each GL account that accounts stand under: the sum of the kept balances of its accounts, its balance from the posting lines, and the difference. It `agrees` when every difference is zero and no account differs. `accounts` holds the accounts whose own row is not what their records say, 100 at most, and `differingAccounts` says how many there are.

A proof run is answered `recorded`, with `books`, which is `agree` or `differ`. The same request id again is answered `alreadyRecorded` with the first result, and proves nothing again, so each new proof run needs a new one. A request id that begins with `EOD-` is answered `400`: EOD proves the books under those, once at the end of each business date. The answer to books that differ is a result, and not an error. `core:books` in `/health` gives the last proof run, as [local-run.md](local-run.md) says. Request 5 gives all of them, in the order in which they were made: when `more` is `true`, ask again with the `proofRunId` of the last one in place of `0`.
