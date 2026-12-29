---
title: "Consumer: MyWealth"
status: note
language: en
created: 2026-12-16
updated: 2026-12-30
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
---

# Consumer: MyWealth

What MyWealth needs from the bank as a corporate customer, and how it behaves as a client.

- **Source:** MyWealthV2 at commit `de70dfd8` (2026-12-16). MyWealthV2's own documentation is the authority. When its bank port or the related specs change, this file and the commit id are updated.
- **Standing:** an input to the Channel layer roadmap, not a design of the bank. The bank may choose its own routes and field names; MyWealth's adapter translates. The **behaviour** below must be met.
- **Boundary:** MyWealth is a separate project. Its adapter for this bank, its configuration and any change to its port are its own work, in its own repository. Nothing in this repository is built or tested against it.

This file uses MyWealth's words where it describes MyWealth. Section 9 maps them to the bank's glossary.

## 1. Who MyWealth is

- A wealth management platform with many tenants. Each tenant (a wealth management firm) has one trust account per currency, which MyWealth calls a client money account. All of its clients' cash is in it. Today the currencies are NZD and USD.
- It does three things with the bank: pulls the statement lines of a trust account; pays out of a trust account (client withdrawals, net settlement with a broker); and returns an inward payment it cannot identify to its payer.
- Once a day it compares the bank's balance with the client cash in its own books (its bank reconciliation). The result is `Agreed` or a list of differences.

To the bank a trust account is an ordinary account of a corporate customer, on its own product. The bank does not know whose money is in it.

## 2. How it talks to the bank

These are MyWealth's rules. The bank has to fit them.

1. **Pull only.** A MyWealth worker comes on a timer, every minute by default (configurable from 1 to 60 minutes). The bank pushes nothing; MyWealth has no inbound interface.
2. **The cursor is an opaque string.** The bank returns one with every page. MyWealth stores it as it is, sends it back next time, and never parses it.
3. **A line's id is unique for ever.** The bank gives every statement line an id that never repeats and never changes on that connection. MyWealth uses (connection, id) as a unique key and refuses a repeated line.
4. **A page's lines and its new cursor are stored together.** So the bank may safely send a page again. A line that has been sent must not change.
5. **Payments are idempotent.** Each payment carries an instruction id. When the outcome is unknown (time-out, lost response) MyWealth sends the same content again with the same id. The bank must give the same answer as the first time and must not pay twice. The same id with different content is an error.
6. **A payment's outcome comes from the statement.** The call's answer says only accepted or rejected. Whether the money left, MyWealth learns only from a line on the statement. It has no status query.
7. **An unreachable bank is a normal state.** Calls time out (10 seconds by default). On failure MyWealth stores nothing, leaves the cursor where it was, and comes again on the next tick. So when something is wrong the bank must return an error. **It must not return an empty page and must not advance the cursor.**
8. **One credential per connection**, issued by the bank and held in MyWealth's configuration.

## 3. What it needs on a statement line

| Field | Requirement |
|---|---|
| id | 1 to 100 characters. See section 2, rule 3. |
| value date | A date, `yyyy-MM-dd`. MyWealth reads it as a UTC date. |
| direction | Credit or debit. |
| amount | Greater than zero, at most 4 decimal places, a JSON number (not a string). |
| currency | Must equal the account's currency. |
| counterparty name and account | The payer on a credit, the payee on a debit. The account is given in full; MyWealth masks it and keeps the last four characters. A name over 140 characters is cut. |
| reference | Free text, cut at 140. A client making a deposit writes a deposit reference here, and MyWealth matches the line to a client account by it. The bank must not parse or validate it. |
| end-to-end id | On a debit, the instruction id MyWealth sent with the payment. MyWealth parses it as a GUID. At most 100 characters. |
| return of | The id of the line this line returns. At most 100 characters. |
| return reason | Text, cut at 140. |
| kind | An ordinary payment in or out, or interest the bank paid or charged on this account itself. |

If one line lacks a field or is malformed, MyWealth refuses the **whole page** and stays at its cursor until the bank puts it right.

Each page also needs:

- **A new cursor** and **whether there is more**. A cursor is returned even when there are no new lines.
- **A balance**: the bank's balance for the account after the last line up to that cursor. Every line counts once. At most 4 decimal places. It may be negative. MyWealth never computes this figure from the lines; its reconciliation uses the figure the bank gives.

## 4. The lines it recognises

MyWealth classifies a line by its direction, its return of and its end-to-end id.

| Line | Meaning to MyWealth |
|---|---|
| Credit, no return of | An inward payment. Matched to a client account by the reference; put into suspense when nothing matches. |
| Debit, end-to-end id is an instruction id it sent | A payment it made has been paid. |
| Credit, return of points to the debit line of a payment | Its payment came back (refused by the receiving bank, for example). |
| Debit, return of points to the credit line of an inward payment, no end-to-end id | An inward payment was recalled or dishonoured by the payer's bank. |
| A line of kind interest | Interest the bank paid on the trust account itself. MyWealth does not book it; its reconciliation lists it as a known difference. |
| Any other debit | Unrecognised. Goes into suspense for a person to handle. |

## 5. Payments

A request has: the trust account's number; an instruction id (a GUID); an amount (greater than zero, at most 4 decimal places); a currency; a reference (at most 18 characters); and one of:

- a payee: full account number and name (1 to 140 characters); or
- a return of: the id of the inward payment's line to send back, **with no payee**. MyWealth does not have the payer's full account number. The bank must find the original payer itself.

The answer is one of:

- accepted, with the bank's payment id;
- rejected, with a reason. The reasons MyWealth knows: invalid account, account closed, insufficient funds, refused, and return target not found. Any other reason is treated as "refused";
- the call itself fails (section 6). MyWealth sends it again with the same instruction id.

## 6. How it reads failures

Today's adapter classifies by HTTP status. A new adapter may do it another way, but the bank must make these cases distinguishable.

| Case | MyWealth's class | Afterwards |
|---|---|---|
| Cannot connect | Unreachable | Retries on the next tick. |
| Time-out | Timed out | The same. |
| Wrong credential | Unauthorised | The same; a person must act. |
| Bank temporarily unavailable | Unavailable | The same. |
| Account not known | Unknown account | The same; a person must act. |
| Anything else, or an answer it cannot read | Bad response | The same. |

## 7. The wire shape of its simulator bank (for reference)

This is the simulated bank MyWealth connects to today. It is a smallest shape that works. The bank does not have to copy it, and does not know that simulator exists.

```
GET  /party/bank/accounts/{accountNumber}/statement-lines?after={cursor}&limit={1..100}
  header X-Api-Key
  200 { "items": [ { "id", "valueDate", "direction": "Credit"|"Debit", "amount", "currency",
                     "payerName", "payerAccount", "reference",
                     "endToEndId", "returnOf", "returnReason", "kind": "Interest" } ],
        "cursor", "hasMore", "balance" }
  400 cursor not understood   401 credential   404 unknown account   503 unavailable

POST /party/bank/accounts/{accountNumber}/payments
  { "instructionId", "amount", "currency", "reference",
    "payee": { "accountNumber", "name" } }        or "returnOf" in place of "payee"
  200 { "paymentId", "status": "Accepted" }
  200 { "paymentId", "status": "Rejected", "reason" }
  same instructionId, same content → the first answer; different content → 409
```

## 8. Known gaps

Where MyWealth's bank port assumes its simulator and differs from ISO 20022 or from what a real bank does. "Who acts" is the suggested resolution, not a decision. Only the rows marked **Bank** ask anything of this repository; the others are MyWealth's to settle and are listed so that the bank's contract does not make them harder.

| What the port needs | The gap | Who acts |
|---|---|---|
| Every page carries the balance as at its cursor. | camt.053 is an end-of-day statement with a balance per day; camt.054 has no balance. | **Bank.** The channel store keeps a statement balance for each sequence number, and every page has `statementBalance`, the balance as at the page's new `cursor`, an empty page included (CH3 R20 and R21). |
| Incremental pull, every minute by default. | An end-of-day statement is not enough. | **Bank.** The statement feed: `GET /v1/accounts/{accountNumber}/entries`, with `cursor` and `limit` (at most 100), in version `0.2.0` of the outward contract. camt.053 is offered separately, for each account and each business date that has ended: `GET /v1/accounts/{accountNumber}/statements/{statementDate}`, from version `0.7.0` (CH8 R2). |
| Returning an inward payment gives only the line's id and no payee. MyWealth keeps only a masked payer account. | A pain.001 cannot be built from that; pacs.004 is an interbank message. | **Bank.** The call is `POST /v1/accounts/{accountNumber}/return-instructions`, in version `0.5.0` of the outward contract. It takes `instructionId` and `returnOf`, the `entryId` of the credit line, and nothing else: no payee, no amount, no currency and no reference, because the bank knows what came and from whom. Its answer is that of a payment instruction, `paymentId` and `answer` (CH6 R2 to R4). An inward payment goes back in whole and once. It ends in a debit line with a `returnOf`, the instruction id as `endToEndId`, and the `returnReason` `MS02` (CH6 R5 and R6). |
| One send call with an immediate answer of accepted or rejected. Later outcomes come only from statement lines. No status query. | pain.002 has no consumer. A payment accepted, then refused in a settlement window without ever being debited, would stay "accepted" in MyWealth for ever. | **Bank.** The call is `POST /v1/accounts/{accountNumber}/payment-instructions`, in version `0.3.0` of the outward contract. Its answer has `paymentId` and `answer`, which is `accepted` or `rejected` (CH4 R2 to R4). An accepted instruction is debited at once, and every accepted instruction ends in a line (ADR 0005 point 48). A clearing failure is a payment that came back after it was debited and sent: a credit line with a `returnOf`, the `endToEndId` of the payment, and a `returnReason`, which is a code of ISO 20022's return reasons (CH5 R4 and R5). |
| The end-to-end id echoes the instruction id, and MyWealth parses it as a GUID. | The pain `EndToEndId` is at most 35 characters; a GUID with hyphens is 36. | MyWealth's adapter sends the 32-character form without hyphens. **Bank:** echo it unchanged. The debit line carries the instruction id as `endToEndId`, as it came (CH4 R44). An instruction id of 36 characters is refused, with `invalidRequest`. |
| Only two kinds of line: ordinary and interest. | Once the bank withholds RWT, interest on a trust account brings a tax debit line MyWealth does not know. | Decided for the bank on 2026-12-26: this product pays interest, in two lines, a credit of the kind `interest` and a debit of the kind `tax` (PE4 R18). The contract's `kind` is an open enumeration with `ordinary`, `interest` and `tax`, and says what a client does with a kind it does not know (CH3 R5). **MyWealth** has to know the kind `tax` before it is connected to a bank whose backend is the new core: until it does, the tax is an unrecognised debit, and goes into suspense (section 4). Since [MG1](../features/mg1-the-new-core-as-the-second-backend.md) such lines are served: a bank whose backend is the new core gives them at the close of the first day of each month, for every account under a product that pays interest, which the corporate products of the local bank do. A bank whose backend is the legacy bank has none, since its corporate products pay no interest. |
| A rejected payment has one of five fixed reasons. | A bank uses ISO reason codes, of which there are many more. The bank writes `rejectionReason` as a code of ISO 20022's status reasons. A payment gets `AM04`, the account does not hold the money (CH4 R5), or, from version `0.8.0`, one of four more: `AC04`, the account is closed; `AC06`, the account is blocked; `AC01`, the bank's books have no such account; and `AM03`, the bank's books keep it in another currency (CH10 R3). A return of an inward payment gets one of these five, or `AG09`, no inward payment of the account is named, or `FF12`, the inward payment has gone back already (CH6 R4). Each of the four is about the account that pays, which is MyWealth's own trust account, and never about a payee. The bank does not check a payee: one that cannot be paid shows later as a credit line with a return of. | MyWealth's adapter maps them to the five, `AG09` to "return target not found", `AM04` to "insufficient funds", `AC04` to "account closed" and `AC01` to "invalid account"; unknown ones become "refused". In its simulator the last two are about the payee, and here they are not. |
| Its configuration accepts only the simulator adapter, and a credential is a single API key. | The bank issues a credential to the corporate customer, and gives its secret once. The secret is presented with each request in the header `Authorization`, with the scheme `Bearer`, and is an opaque string of at most 200 characters, from version `0.6.0` of the outward contract (CH7 R2 and R3). It does not expire. To replace it, the bank issues a second, and both are good until the first is withdrawn (CH7 R18). | MyWealth: a new adapter name and credential shape. |
| An amount and its currency are two fields side by side, and the balance on a page is a bare amount. | The bank writes money as one object with two members, the amount as a string and the currency's code, wherever money appears, a page's balance included (ADR 0006 point 55). | MyWealth's adapter reads and writes the object. |
| It classifies failures by HTTP status alone (section 6). | The bank answers an error with a status and a problem details body that carries an error kind (ADR 0006 points 39 to 43). Its statuses keep section 6's cases apart: `401` for a credential, `404` with `unknownAccount` for an account, `503` for unavailable, which for a feed that the bank will not serve past a place is `feedStopped`. A cursor the bank cannot use is `400` with `unknownCursor`. | MyWealth's adapter may go on by status, or read the kind. |
| Amounts are JSON numbers with at most four decimal places. | The bank writes an amount as a string with exactly its currency's decimal places (two for NZD and USD), and refuses a payment instruction with a fraction of a minor unit (ADR 0004 points 16 and 34). | MyWealth's adapter translates between the string and a number, and sends whole cents. |
| The value date is read as a UTC date. | The bank's business date follows New Zealand time. Around the New Zealand day boundary the two differ by a day. | **Bank:** the contract states it: `valueDate` is a date of the bank's books, with no time zone, and nothing converts it. Whether MyWealth changes is its decision. |

The four that shape the bank's design most:

- **The balance on each page is aligned with the cursor.** An end-of-day statement cannot give that; the channel layer keeps balances by its own sequence.
- **Every accepted payment ends in a line.** A clearing failure appears as a credit line with a return of and a return reason.
- **Returning an inward payment is an operation on an entry id**, not an ordinary payment.
- **Interest on a trust account and RWT**: two lines, the interest and the tax. The bank taxes the interest as that of the organisation that is its customer, and does not know whose money it is.

## 9. Vocabulary

Each side keeps its own glossary. They are not merged.

| MyWealth says | The bank says | Note |
|---|---|---|
| Client money account, trust account | An account of a corporate customer | Nothing special to the bank; only the product differs. |
| Tenant | Corporate customer | One tenant is one customer of the bank, with its own credential. |
| Bank connection | A corporate customer's credential and the accounts it may use | |
| Bank statement line | Statement entry | A record in the channel store, not a posting of the core. |
| Outside id | Entry id | Issued by the channel layer. |
| Statement balance | Statement balance | The balance as at one sequence number. |
| Outgoing payment | Payment instruction | In the payments module. |
| Instruction id | Instruction id | The idempotency key, and also the end-to-end id. |
| Deposit reference | Part of an entry's reference text | The bank does not know it exists. |
| Customer (a client of the wealth firm) | Not visible | The bank does not know whose money is in a trust account. |
| Simulator | Nothing | The bank does not know it exists. The bank's simulated clearing is something else. |
