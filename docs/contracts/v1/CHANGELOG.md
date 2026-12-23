---
title: "Changelog of the outward contract, major version 1"
status: note
language: en
created: 2026-12-21
updated: 2026-12-23
related:
  - docs/contracts/README.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
---

# Changelog of the outward contract, major version 1

One entry for each version, newest first. Each names the roadmap item that brought it. Below `1.0.0` any version may break a client.

## 0.8.0

Brought by [CH10](../../features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md). More reasons of a rejection, and what a client sees when the bank ends a corporate customer's use of an account. No route, no field and no error kind.

- Four more codes of `rejectionReason`, for a payment instruction and for a return instruction alike. `AC04`: the account is closed. `AC06`: the account is blocked. `AC01`: the bank's books have no account with this number. `AM03`: the bank's books keep the account in another currency than the amount's. Each is about the account in the path, never about the payee. Until this version the bank answered `unavailable` in these cases, each time the instruction was sent.
- A rejection is still the answer for good. After a return instruction was rejected with one of these codes, or with `AM04`, the inward payment has not gone back, and a later return instruction may send it back.
- Under "Credentials": the bank may end a corporate customer's use of an account. Every request of that corporate customer that names the account then gets `unknownAccount`, also one that sends an earlier instruction again. If the bank gives the account back, what the client holds is good again.
- The example `sendPaymentInstruction/rejectedAccountClosed.response.json`.
- No change to the routes and the shapes that `0.7.1` described. A new value in an open set is a compatible change.

## 0.7.1

Corrects what [CH8](../../features/ch8-the-end-of-day-statement-as-camt-053.md) described. It is a patch: the bank has done so since `0.7.0`, and no route, field or error changes.

- Under "What a statement holds", the description named one case in which an entry is not in the statement of its booking date: when that statement was made before the entry came. There is a second. An entry that stands in the feed after one with a later booking date is in no earlier statement than that one, also when neither date had ended when it came.

## 0.7.0

Brought by [CH8](../../features/ch8-the-end-of-day-statement-as-camt-053.md). The end-of-day statement: one account's statement for one business date, as a `camt.053.001.08` document of ISO 20022.

- The route `GET /v1/accounts/{accountNumber}/statements/{statementDate}`. Its result is an XML document, with the media type `application/xml`: the one result of the contract that is not JSON. Its errors are JSON, as every error is.
- The description gives no schema for the document. It names the message, in `x-iso20022-message`, and lists the elements that the bank writes, in `x-iso20022-elements`. The document is valid under the schema that ISO 20022 publishes for `camt.053.001.08`.
- The rules of a statement, in the description's introduction, under "End-of-day statements": a statement holds entries of the account's feed, those that the bank booked on its date; its opening and closing balances are statement balances of the feed, and the opening balance of one statement is the closing balance of the one before; a statement is made once its date has ended and the bank has since found the feed equal to its books; and a statement never changes.
- How an entry is written in the document: `entryId` as the account servicer reference, `kind` as a bank transaction code of the bank's own, `returnOf` as a reference of the bank's own, and a reversal indicator on an entry by which the bank took an entry of its own back. A balance has no sign in the document: a credit or debit indicator says it.
- Two error kinds. `unknownStatement`, with the status `404`: the date is before the account's first statement. `statementNotReady`, with the status `503`: the bank has not made the statement of the date yet.
- `feedStopped` is also what a request gets for a statement that the bank cannot make now, because the account's feed and its books do not agree.
- A client ignores an element of a statement that it does not know.
- The examples of `getStatement`, each an XML document, and of the two error kinds.
- No change to the routes and the shapes that `0.6.0` described.

## 0.6.0

Brought by [CH7](../../features/ch7-credentials-and-what-the-bank-reports.md). Credentials: how a client presents one, in place of the stand-in. No route and no field.

- The security scheme is `credential`, in place of `standIn`. A client still sends a secret in the header `Authorization`, with the scheme `Bearer`.
- The secret is now one that the bank issues to a corporate customer, once, outside the contract. It is a string of at most 200 characters, each a letter, a digit, or one of `-`, `.`, `_` and `~`, and a client never parses or builds one. A secret of the stand-in is no longer taken.
- The rules of a credential, in the description's introduction, under "Credentials": it does not expire, and is good until the bank withdraws it; a withdrawn credential gets `unauthenticated`, as one that was never issued does; a corporate customer may have a second credential, which replaces the first, and both are good until the first is withdrawn; and another credential of the same corporate customer changes nothing that a client holds: a cursor, an entry id, a payment id and the answer to an instruction id stay as they are.
- `unauthenticated` says that the cases look the same.
- No change to the routes and the shapes that `0.5.0` described.

## 0.5.0

Brought by [CH6](../../features/ch6-return-of-an-inward-payment-and-recalls.md). The return of an inward payment: the route by which a client sends one back, and the entries of an inward payment that went back.

- The route `POST /v1/accounts/{accountNumber}/return-instructions`.
- The return instruction, `ReturnInstruction`: `instructionId`, and `returnOf`, the `entryId` of the credit entry of the inward payment. It names no payee, no amount and no reason.
- Its answer is `PaymentAnswer`, the answer to a payment instruction, whose shape does not change. A return instruction is rejected with `AG09` when `returnOf` names no inward payment of the account, with `FF12` when the inward payment has gone back already, and with `AM04` when the account does not hold the money.
- The rules of a return instruction, in the description's introduction, under "Return instructions": an inward payment goes back in whole and at most once; a return instruction and a payment instruction share their instruction ids; the content of a return instruction is the account and `returnOf`; and `accepted` means that the account has been debited.
- The rules of one more sort of entry, under "Payments in the feed". An inward payment that went back is a debit entry whose `returnOf` is the inward payment's credit entry, with the amount, the `counterparty` and the `reference` of that entry, and with a `returnReason`: `MS02` when the client sent it back, and `FOCR` when the payer's bank asked for it, which is a recall. The first has the instruction id of the return instruction as its `endToEndId`, and the second has none.
- `endToEndId`, `counterparty` and `returnReason` say what they hold on such an entry. A `returnReason` may now be on a debit entry.
- The examples of `sendReturnInstruction`, and `listEntries/inwardPaymentsSentBack.response.json`: two inward payments, one that the client sent back and one that was recalled.
- No change to the shapes that `0.4.0` described.

## 0.4.0

Brought by [CH5](../../features/ch5-simulated-clearing.md). Simulated clearing: money that arrives, and payments that come back. No route and no field.

- The rules of two sorts of entry, in the description's introduction, under "Payments in the feed". An inward payment is a credit entry with the payer as `counterparty`, with no `endToEndId` and no `returnOf`. A payment that came back is a credit entry whose `returnOf` is the payment's debit entry, with the amount, the `endToEndId`, the `counterparty` and the `reference` of that entry, and with a `returnReason`. A payment comes back in whole and at most once.
- `returnReason` is served for the first time. Its form is that of `0.2.0`. The bank gives six codes today: `AC01`, `AC04`, `AC06`, `AG01`, `MD07` and `MS03`.
- `returnReason` is always there on the entry by which a payment came back. `endToEndId` and `counterparty` say what they hold on such an entry.
- The example `listEntries/paymentAndReturn.response.json`: the entry by which the payment came back now has the `reference` of the debit entry.
- No change to the shapes that `0.3.0` described.

## 0.3.0

Brought by [CH4](../../features/ch4-payment-instructions.md). Payment instructions: the first route that takes an instruction.

- The route `POST /v1/accounts/{accountNumber}/payment-instructions`.
- The instruction, `PaymentInstruction`: `instructionId`, `amount` and `payee`, and `reference`, which may be left out. The payee, `Payee`: `name` and `account`.
- The answer, `PaymentAnswer`: `paymentId`, and `answer`, which is `accepted` or `rejected` and is closed. With `rejected`, `rejectionReason`: a code of ISO 20022's external code set for status reasons. The bank gives `AM04` today.
- The rules of an instruction, in the description's introduction: what the instruction id is unique for, what "the same content" compares, that either answer uses up the instruction id, that an accepted instruction is debited at once and shows in the feed as a debit entry with its `endToEndId`, and that an error is not an answer.
- The error kinds `instructionIdReused` and `unavailable`, and the statuses `413` and `415` of `invalidRequest`, are served for the first time. They were described from `0.1.0`.
- An entry of the feed now carries `endToEndId`, `counterparty` and `reference` when a payment instruction led to it. Their forms are those of `0.2.0`.
- No change to what `0.2.0` described.

## 0.2.0

Brought by [CH3](../../features/ch3-the-statement-feed.md). The statement feed: the first route.

- The route `GET /v1/accounts/{accountNumber}/entries`, with the query parameters `cursor` and `limit`. A page holds at most 100 entries.
- The page, `EntryPage`: `entries`, `cursor`, `hasMore`, `statementBalance`, and `checkedDateTime`, the moment at which the bank last found the feed equal to its books.
- The statement entry, `Entry`. On every entry: `entryId`, `direction`, `amount`, `bookingDate`, `valueDate` and `kind`. Where the bank knows them: `endToEndId`, `counterparty`, `reference`, `returnOf` and `returnReason`.
- `direction` holds ISO 20022's codes `CRDT` and `DBIT`, and is closed. `kind` is open: `ordinary`, `interest`, `tax`. `returnReason` holds a code of ISO 20022's external code set for return reasons.
- The form of a cursor, `Cursor`: at most 200 characters.
- The rules of the feed, in the description's introduction: what a page and an empty page mean, that the same cursor leads to the same entries, how the statement balance of one page follows from the page before, and when a request gets `unknownAccount`, `unknownCursor` or `feedStopped`.
- No change to what `0.1.0` described.

## 0.1.0

Brought by [CH1](../../features/ch1-the-frame-of-the-outward-contract.md). The frame: what every route will share. No route yet.

- The header `MyBank-Contract-Version` on every response.
- How a credential is presented: a stand-in, a secret in the header `Authorization` with the scheme `Bearer`.
- The body of an error, and the nine error kinds with their statuses.
- The forms of values: `Id`, `BusinessDate`, `Instant`, `Text`, `Money` and `AccountNumber`.
- The rules for a client.
