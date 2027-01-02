---
title: "CH3: The statement feed"
status: accepted
language: en
created: 2026-12-22
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/roadmaps/README.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/consumers/mywealth.md
  - docs/contracts/README.md
  - docs/operator-routes.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/co2-the-change-of-backend.md
---

# CH3: The statement feed

The fourth item of the [CH roadmap](../roadmaps/ch-channel-layer.md) in the order of building. It relies on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for what a client sees of a feed and what a cursor is, on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for how a route and its fields are written, on [CH1](ch1-the-frame-of-the-outward-contract.md) for the frame, on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) for the channel store, and on [CH9](ch9-the-fineract-adapter-reading.md) for the backend its contract tests run against.

## Summary

CH3 gives the outward contract its first route, and the bank its first result: a corporate customer's system pulls the statement feed of its accounts, page by page.

It adds:

- the contract change to version `0.2.0`: the route of the feed, the page, the statement entry and the cursor. It is written with this spec, in [../contracts/v1/](../contracts/v1/), and is accepted with it (ADR 0006 point 14);
- the corporate customer as the channel layer knows it, and the accounts it may use: two tables, and two operator routes by which an operator makes the one and gives the other;
- in the frame of CH1: a route is told whose credential a request presented, reads its query parameters, and may answer with an error;
- in `Channels`: the cursor, and the use case that reads one page from the `channels` module schema alone;
- on a feed's row, the time of its last backend balance check that agreed, which intake writes and a page gives;
- in `Contract.Tests`: the bank under test, which is both hosts and a backend; the test backend with its hooks; the reference consumer; the contract tests of what a consumer relies on, as far as the feed goes; and the check of the body of every result.

When CH3 has landed, the repository has these new files:

```
database/schema/
  0003_corporate_customers.sql
docs/contracts/v1/examples/listEntries/
  *.response.json
```

It adds no project and no package.

It leaves these to later items:

- payment instructions, and with them the end-to-end id, the counterparty and the reference on an entry: CH4. The contract of `0.2.0` has the three fields, and no entry carries one before CH4 (R4);
- inward payments and returned payments, and with them the return reason, and a return of that is not an undoing: CH5 and CH6;
- the mechanism of a credential, and issuing, replacing and withdrawing one: CH7. CH3 binds the stand-in credential of CH1 to a corporate customer (R11);
- what the bank reports for each feed in its health checks and its telemetry: CH7. It finds the time of the last check that agreed on the feed's row (R26);
- the end-of-day statement, and how a kind and an entry that takes another back are written in camt.053: CH8;
- a check that finds a breaking change: CH10 (CH roadmap, section 7, row 8);
- reading the corporate customers and their accounts through an operator route, and taking an account away from one: CH10 ([CH roadmap](../roadmaps/ch-channel-layer.md), section 5);
- a limit on how often a client may call: when one is needed (ADR 0006 point 44).

### The choices the roadmap left

The CH roadmap left these to this spec (item CH3, and section 7, rows 4, 6, 18 and 19).

| Choice | Decided | Rule |
|---|---|---|
| The route | `GET /v1/accounts/{accountNumber}/entries`, with the query parameters `cursor` and `limit`. | R2 |
| The size of a page | At most 100 entries. A client may ask for fewer with `limit`, a whole number from 1 to 100. | R2, R20 |
| The form of a cursor | A few bytes written as text in the URL-safe base 64 alphabet: the number of the form, the feed, the sequence number and the entry id. 18 characters for the start and 60 for a place after an entry, today. | R18 |
| The greatest length of a cursor | 200 characters. | R2 |
| Whether a page says when the feed last agreed with the backend | Yes: `checkedDateTime`, an instant. It is of the feed at the time of the answer, and is absent until the first check that agreed. | R3, R26 |
| Which fields of an entry are always present | Six: `entryId`, `direction`, `amount`, `bookingDate`, `valueDate` and `kind`. The other five are there only when the bank knows them. | R4 |
| The kinds of an entry | An open enumeration: `ordinary`, `interest`, `tax`. A client that does not know a kind treats the entry as a movement it cannot classify. | R5 |
| Which enumerations are open | `kind` is open. `direction` is closed. `returnReason` holds ISO's codes, and ISO's set grows. | R5 |
| What an undoing shows as its reason | Nothing: it has a return of and no return reason. A return reason says why a payment came back through clearing. | R4 |
| The corporate customer's record | A row with an id that an operator gives, in lower case. It never changes and is never removed. | R7, R9 |
| The accounts a corporate customer may use | An account that has a feed is given to one corporate customer, once, by an operator. | R8, R10 |
| How a credential is bound to a corporate customer | It is issued to one ([CH7](ch7-credentials-and-what-the-bank-reports.md) R6). Until CH7, a stand-in credential belonged to the corporate customer whose id was its name. | R11 |
| What gets `unknownAccount` | An account with no feed, a feed that is given to nobody, and a feed that is given to another. The three look the same. | R17 |
| The test hooks | A test backend, in `Contract.Tests`: what a contract test asks of a backend, in the bank's words. It can make an account's balance differ, which stops the feed, and can go out of reach and come back. For Fineract it is the Fineract stand-in. | R30 |
| The reference consumer | Built, as code of `Contract.Tests`. Every contract test that pulls a feed pulls through it. One test runs it against a bank that is already running, when three variables say so. | R34, R35 |
| What the contract tests start | Both hosts, as processes, on a test database of their own, with the test backend behind them. They set the bank up through operator routes, and see it through HTTP alone. | R29, R31 |

### What was found while this spec was written

- **The proofs of CH1's checks hold on to the text of version `0.1.0`.** Each check of CH1 R1 to R11 is proved against a copy of the real files with one thing changed (CH1 R12). The support code of those proofs adds its made-up routes by replacing the text `paths: {}` of the real description, and a few proofs replace `version: 0.1.0` and the cells of the table of versions. One test says that the real description has no operation. With the contract change of this spec in the tree, 62 tests of `Contract.Tests` fail for that reason and no other: the checks themselves, run on the real files, find nothing. ADR 0006 point 14 lets the description be ahead of the code, and CH1 R28 was written for that. The proofs were not. R37 freed them, before this spec was accepted (see "Behaviour commits").
- **The direction of an entry is one of ISO's codes.** ADR 0006 point 49: where ISO 20022 has a code set and the field means exactly what the set means, the values are ISO's codes. The credit and debit indicator is such a set, with two codes. So the wire has `CRDT` and `DBIT`, and the store keeps its own words, `credit` and `debit` (CH2). The other way was to write the bank's words on the wire and amend point 49 to mean ISO's external code sets alone. It was not taken: the ADR is not wrong, and CH8 then writes the same two codes.
- **A cursor is not text that a person can read a number from.** ADR 0005 point 10 says that a sequence number is never shown to a client as a number, and point 36 puts it in the cursor. So the cursor is bytes written in base 64, and not `7.65.<entry id>`. It is not a secret: a client that decodes one learns what it may read anyway (ADR 0005 point 39).
- **.NET reads the names of settings without regard to letter case.** `Channels:StandInCredentials:Acme` and `...:acme` are one setting. A corporate customer's id is matched exactly, as every id is (ADR 0002 point 8). So an id has no capital letter (R7), and a stand-in credential whose name had one belonged to nobody, until CH7 took the stand-in credentials away.
- **The time of the last check that agreed is kept on the feed's row.** It could be read from `channels.BackendBalanceCheck`: the newest row whose two balances are equal. For a feed that has been stopped for a week that read passes ten thousand rows that do not agree, and no index can hold "the two columns are equal". So intake writes the time to the feed's row, in the transaction that moves the serving limit, which is one more assignment in CH2 R43. CH7 reports the same time for every feed, and finds it there.
- **`bank-api` needs no backend to serve the feed**, and the feed's use case is given none (R24). The contract tests show it: with the backend out of reach, and with `bank-worker` stopped, the feed is served as before.
- **The run of the contract tests with no backend goes.** CH1 R29 runs them once against a `bank-api` with no backend, for want of one. From CH3 on they run once for each backend that exists, which is one: Fineract, as the stand-in (R36). A host with no backend is still shown by `Hosts.Tests` (CH2 R49).
- **The glossary's row "Return" said that a return carries a return reason.** An entry made from an undoing is a return by that row, and has no reason to give. The row now says "a return reason when clearing gave one".
- **The statement balance at the start of a feed is zero, and the contract does not promise it.** Every feed starts at zero (CH2 R27), and ADR 0005 point 9 still speaks of a starting balance. The description promises how the balance of one page follows from the page before, and nothing about the first. The contract tests, which know CH2 R27, hold the first page to the sum of its entries.
- **An instant on the wire has whole seconds** (ADR 0006 point 54), and the store keeps more. The page gives the time of the check cut down to the second, never rounded up: a time that has not come yet is never given (R25).
- **The names of ISO's elements were held against the schema of `camt.053.001.08`, as others copy it.** ISO's own site answers an automated request with `403`, so ISO's file itself was not read. Three copies of it, kept in three repositories, have one structure, down to every type and every limit. In them each path of the contract change exists, and none had to be corrected. A related party is a choice of a party or an agent, so the name of a counterparty is at `Debtor/Party/Name`, as the draft believed. The greatest lengths are the contract's: 35 for the two references, 140 for a name and for a remittance text, 34 for an account, 4 for a return reason's code. The credit and debit indicator has the codes `CRDT` and `DBIT` and no other. A schema has only ISO's short tags. The names in words were read from copies of the messages `camt.052`, `camt.053` and `camt.054`, version `001.08`, whose annotations give them, and which share these types: every name is as written here. Those copies are of a usage guideline that leaves some elements out, and in them the account servicer reference is named among a transaction's references, not on the entry itself. An entry has an entry reference, an account servicer reference and a reversal indicator.
- **Two ISO elements could carry the entry id**: an entry's `EntryReference` and its `AccountServicerReference`. The second is the reference by which the bank that keeps the account names the entry without doubt, which is what an entry id is, so the entry id takes it. What CH8 writes as the first is CH8's.
- **Interest and tax on a corporate customer's feed do not arise in CH.** The corporate products of the legacy bank pay no interest (LG2 R7). The kind `tax` is in the contract so that the entry has a name on the day a product pays interest with tax withheld. Whether such a product pays net in one entry was left to PE. The user decided on 2026-12-26 for two entries, the interest and the tax ([../roadmaps/README.md](../roadmaps/README.md), section 7, question 5).

## Rules

The words of CH1 and CH2 hold here: a contract path, the frame, the route table, the closed reading, a problem; a run, a tick, the canned backend, the operator frame, an operator's name. Words added below.

- The **feed route** is the route of R2.
- A **place** is a place in one feed: just after one entry, or the **start**, which is before the first. The place after an entry has that entry's sequence number, and the start has 0.
- The **caller** of a request is the corporate customer that the request's credential belongs to (R11).
- The **limit** of a request is the value of its parameter `limit`, or 100 when it has none.
- The **bank under test** is what a contract test calls (R29). The **test backend** is the backend behind it, as a contract test sees it (R30).
- The **reference consumer** is the client of R34.

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.2.0`.** The contract change of this spec is four things in `docs/contracts/`: the description at `0.2.0`, the entry `0.2.0` of the changelog, the examples in `v1/examples/listEntries/`, and `0.2.0` under "Described" in the table of versions. They are written with this spec and are a build contract when this spec is accepted. The description is the source of truth for the route and its shapes. This spec says what the description cannot: where each field comes from in the store, and how the bank answers. Where the two disagree on a shape, the description is right and this spec is corrected. | ADR 0006 points 14 and 69; CH roadmap, principle 1 | Contract tests (CH1 R1 to R11) |
| R2 | **The route** is `GET /v1/accounts/{accountNumber}/entries`, with the `operationId` `listEntries`. `accountNumber` is the account, in the one spelling of the schema `AccountNumber`. It has two query parameters, and either may be left out: `cursor`, in the form of the schema `Cursor`, which is 1 to 200 characters, each a letter, a digit or one of `-`, `.`, `_` and `~`; and `limit`, a whole number from 1 to 100, written in digits with no sign and no leading zero. `Channels` adds the route to the route table, and to nothing else (CH1 R25). | ADR 0006 points 27, 30 and 52; ADR 0005 point 37; CH roadmap, item CH3 | Contract tests |
| R3 | **A page** is the schema `EntryPage`: `entries`, `cursor`, `hasMore` and `statementBalance`, which are always there, and `checkedDateTime`, which is there once the feed has had a check that agreed. What each holds is R20, R21 and R26. | ADR 0005 points 32 and 33; ADR 0006 points 26, 48 and 54; CH roadmap, section 7, row 18 | Contract tests |
| R4 | **An entry on the wire** is the schema `Entry`. The table "The fields of an entry", under "Routes and wire shapes", says for each field where the store has it, which ISO 20022 element it takes its meaning from, and which item first fills it. Six are on every entry: `entryId`, `direction`, `amount`, `bookingDate`, `valueDate` and `kind`. CH3 writes those six, and `returnOf` on an entry made from an undoing. CH4 writes `endToEndId`, `counterparty` and `reference`, each when the entry has it ([CH4](ch4-payment-instructions.md) R46). CH5 writes `returnReason` on the entry of a payment that came back, and `returnOf` on it too ([CH5](ch5-simulated-clearing.md) R32). From CH6 on the debit entry of an inward payment that went back has both, with its payer as `counterparty`, and has `endToEndId` when a return instruction sent it ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R5). An item that adds a column writes its field, and may change the field's form by a contract change of its own while the version is below `1.0.0`. An entry made from an undoing has no `returnReason`, now and later. | ADR 0005 points 11 and 23; ADR 0006 points 46 to 48 and 60; CH roadmap, section 7, row 18; CH5 R32 | Contract tests |
| R5 | **The enumerations.** `direction` is closed, and holds ISO's two codes: `CRDT` for an entry the store has as `credit`, `DBIT` for `debit`. `kind` is open, and holds the store's three words unchanged: `ordinary`, `interest`, `tax`. The description says what a client does with a kind it does not know: it treats the entry as a movement it cannot classify, which still counts in the statement balance. `returnReason` is not an enumeration of the description: it is a code of ISO's external set of return reasons, 1 to 4 letters and digits, and the description says that the set grows. A word in the store that this rule lacks is a fault (CH1 R22): the database keeps the store's words (CH2). | ADR 0006 points 49 and 59; CH roadmap, section 7, row 19 | Tests; contract tests |
| R6 | **What the description says in prose.** The section "The statement feed" of the description's introduction holds the rules that no schema can express. Each is kept by a contract test: an entry never changes; an entry id never repeats; the same cursor leads to the same entries, and later perhaps to more; the statement balance of a page is that of the page before plus its credits and less its debits; an empty page has the cursor and the balance of the place asked; an undoing and a movement dated in the past are new last entries; a stopped feed gets `feedStopped` at its end and never an empty page; an unknown cursor gets `unknownCursor`; with an error the client holds what it held. | ADR 0006 point 4; ADR 0005 point 58 | Contract tests |

### The corporate customer

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **A corporate customer, as the channel layer knows it,** is one row: its **corporate customer id**, the operator who made it, and when. The id is 1 to 35 characters, each a small letter `a` to `z`, a digit or a hyphen. An operator gives it. It is matched exactly, it never changes, and it is never given to another: a corporate customer is never removed. It is the id that the channel layer hands to the payments module with an instruction (ADR 0005 point 3), from CH4 on. The channel layer keeps nothing else of a corporate customer: no name, no address, and no number that a core gave. | ADR 0005 points 1 to 3; CH roadmap, section 7, row 4 | The database; tests |
| R8 | **The accounts a corporate customer may use.** An account may be used by at most one corporate customer at a time, and only an account that has a feed can be given to one. The record of a giving is one row: the feed, the corporate customer, the operator who gave it, and when. It is written once. It is never changed and never removed. A giving ends by a record of its own, and another may then follow it, to the same corporate customer or to another ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R28). An account that is given may be used for everything the outward contract offers on an account: in CH3 that is its feed. | ADR 0005 point 2; ADR 0006 point 63; CH roadmap, item CH3 | The database; tests |
| R9 | **Making a corporate customer.** `Channels` has a use case that is given an id and the operator's name, and reads the system time from the `TimeProvider`. In one transaction of the `channels` module schema: when no corporate customer has the id, it writes one and answers **made**; when one has, it changes nothing and answers **already there**. A repeat is harmless. Of two requests at once for one id, one writes the row and the other is answered as a repeat. Text that is no id of R7 is refused before anything is read. | ADR 0007 points 31 and 38; ADR 0005 point 2 | Tests |
| R10 | **Giving an account.** `Channels` has a use case that is given a corporate customer id, an account number and the operator's name. In one transaction of the `channels` module schema it answers one of five, and writes only for the first. **Given**: the corporate customer is there, the account has a live feed ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R26), and the feed is given to nobody now; it writes the row of R8, which follows the last giving of the feed when there was one that has ended. **Already given**: the feed is given to this corporate customer. **Given to another**: it is given to another one. **No feed**: the account has no live feed. **Unknown corporate customer**: no corporate customer has the id. When more than one holds, the first of unknown corporate customer, no feed, given to another. Of two requests at once for one account, one writes and the other is answered already given or given to another. Text that is no id of R7 or no account number is refused before anything is read. The use case asks no backend. | ADR 0007 points 23, 31 and 38; ADR 0005 point 2 | Tests |
| R11 | **Whose credential.** A credential belongs to one corporate customer, for good. The frame reads it from the channel store and hands the route the corporate customer id of the caller ([CH7](ch7-credentials-and-what-the-bank-reports.md) R10 and R11). Every good credential has a caller. Replacing a credential changes nothing here: the corporate customer stays, and with it everything that the client holds (CH7 R18). Until CH7 this rule bound a stand-in credential to a corporate customer by its name. | ADR 0006 points 62, 63 and 66; ADR 0005 point 42; CH7 R11 | Tests |
| R12 | **Two operator routes**, in the table of `Channels` (CH2 R61): `POST /operator/channels/corporate-customers`, which calls the use case of R9, and `POST /operator/channels/corporate-customers/{corporateCustomerId}/accounts`, which calls that of R10. Each is given the operator's name by the operator frame and does nothing else. Each names a state, so a repeat is harmless by what it asks for, and neither has a request id. They answer as "Routes and wire shapes" says. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the route (CH2 R63). | ADR 0007 points 7, 23, 31, 41, 46 and 48 | Tests |

### The frame

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **What a route is given, and what it gives back.** The frame gives a route the corporate customer id of the caller (R11), the values of the path's parameters, and the query parameters as R14 has read them. The value of a path parameter is the segment of the path as the server gives it to the frame, which has decoded it once: the frame decodes nothing ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R12). A route gives back a result; or a document, which is a media type and the bytes of a whole body ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R22); or an error: one of the kinds of the contract, with the status that CH1 R9 gives the kind, and a `detail` or none. The frame writes each as CH1 R18 and R23 say. A route does not write a response itself. This changes how a route is declared in `Channels`, and changes no rule of CH1. | CH1 R15, R18 and R23; ADR 0006 points 33 and 39 | Tests |
| R14 | **Reading the query.** A route names its query parameters. Before it calls the route, the frame answers `400`, `invalidRequest`, with a `detail` that names the parameter, for a request with a query parameter that the route did not name, or with one parameter twice. A name is matched exactly, so `Cursor` is not `cursor`. A value is taken as it is after the decoding that a URL asks for. A parameter with an empty value is there, with an empty value. The body of a `GET` is not read. | ADR 0006 points 24 and 30; CH1, "It leaves these to later items" | Tests |
| R15 | **A method the route does not have.** `POST`, and every other method but `GET`, to the path of the feed route is answered `405`, `unknownRoute`, with the header `Allow: GET`. This is CH1 R21, served by a real route for the first time. | CH1 R21 | Contract tests |

### The feed

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The order.** After the frame has checked the credential and found the route (CH1 R15), the feed route does these in order and stops at the first that answers. (1) The form of the request: an account number outside its one spelling, a cursor outside the form of R2, a limit outside the form of R2. Each is `400`, `invalidRequest`, with a `detail` that names the parameter and says its form, and nothing was read from the database. (2) The account (R17). (3) The cursor (R19). (4) The page (R20 and R21), or the stopped feed (R22). | ADR 0006 points 43 and 45 | Tests |
| R17 | **`unknownAccount`.** The request is answered `404`, `unknownAccount`, when any of these holds: the account has no feed, or only withdrawn ones ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R27); the feed is given to nobody; the feed is given to another corporate customer than the caller. The three answers are the same: the same status, kind and title, and no `detail`. The cursor is not read before this: only its form was looked at (R16). | ADR 0006 points 41, 43 and 65 | Tests; contract tests |
| R18 | **A cursor** is a place written as text. The bytes are, in this order: one byte that is the number of the form, which is 1; the feed's id in the store, as four bytes, the highest first; the place's sequence number, as eight bytes, the highest first; and the characters of the entry id at that place, one byte each, or nothing for the start. The text is those bytes in the base 64 alphabet for URLs (RFC 4648, section 5), with no padding. The start of a feed is 18 characters, and a place after an entry whose id has 32 characters is 60. No cursor of this form is longer than 64. A text is read as a cursor only when it is such a text whole: its bytes have the form number 1; they are 13 bytes with the sequence number 0, or 14 to 48 bytes with a sequence number of 1 or more; each character of the entry id is one that ADR 0006 point 50 allows; and the place, written again, gives the same text. So one place has one text. A later form takes another number, and the code then reads both. Writing and reading a cursor is domain code of `Channels`. | ADR 0005 points 10, 36, 38 and 39; ADR 0006 points 18 and 52 | Tests |
| R19 | **An unknown cursor.** A cursor is unknown when: it cannot be read by R18; it names another feed than the account's; its sequence number is above the feed's serving limit; or the feed's entry at that sequence number has another entry id. The request is answered `400`, `unknownCursor`, with no `detail`. The bank does not guess: it does not start at the start, does not take the cursor for the end, and gives no page. It logs one entry of level `Warning`, with the corporate customer id, the account number and the cursor as it came. A request with no `cursor` is at the start, and a cursor for the start of the account's feed means the same. | ADR 0005 points 37 and 40; ADR 0006 point 43 | Tests; contract tests |
| R20 | **A page.** Let the place of the request be p, the feed's serving limit L, and the limit n. The page's entries are the feed's entries with a sequence number above p and not above L, in the order of their sequence numbers, the first n of them. When there is at least one: `cursor` is the place after the last of them; `statementBalance` is the statement balance the store holds for that last entry; and `hasMore` is true when that entry's sequence number is below L. No entry above L is given, counted or shown in any field. | ADR 0005 points 29 and 32; CH2 R31 and R43 | Tests; contract tests |
| R21 | **An empty page.** When p is L and the feed is not stopped, the request is answered with a result: no entries, `hasMore` false, the cursor of the place p, and the statement balance at p. That balance is the one the store holds for the entry at p, or zero in the feed's currency at the start. The cursor is the text that R18 gives for p, which is the text the request sent when it sent one. | ADR 0005 point 33; ADR 0006 point 35 | Tests; contract tests |
| R22 | **A stopped feed.** When p is L and the feed is stopped (CH2 R44), the request is answered `503`, `feedStopped`, with no `detail`: not why, and not since when. When p is below L the request is answered by R20 as if the feed were not stopped, and a page that reaches L has `hasMore` false. Nothing else of a stopped feed is seen by a client, and no other feed is touched by it. | ADR 0005 point 34; ADR 0006 points 41 and 43 | Tests; contract tests |
| R23 | **The same cursor, the same entries.** Two requests with the same cursor and the same limit get the same entries in the same order, each field the same, for as long as the feed exists. The later one may be given more, when the first page was not full and the serving limit has moved since. With a smaller limit a request gets the first of them. This needs no code of its own: an entry never changes (CH2 R11), a serving limit never moves back (CH2 R43), and R20 reads by sequence number. It has tests of its own. | ADR 0005 points 13 and 41 | Tests; contract tests |
| R24 | **Answered from the channel store alone.** The use case of the feed route reads the `channels` module schema and nothing else: no backend, no call to `Payments`, no other schema. It is given no implementation of the backend port. It makes at most three reads and no write: the feed's row with the row of R8, by the account number, in one statement; the entry at p, when p is not the start; and the entries of R20. It opens no transaction and takes no lock. The first read gives the serving limit, the stop and the time of R26 as one picture, and whatever the other reads find at or below that limit can no longer change. So `bank-api` serves the feed while the backend is out of reach and while `bank-worker` is stopped. | ADR 0005 points 11 and 35; ADR 0001 points 25 and 36; ADR 0002 points 38 and 40 | Tests; contract tests |
| R25 | **Writing a page.** An amount is written by `Primitives`, in the form of CH2 R3, with its currency's code beside it. A date is written as `yyyy-MM-dd`, as the store has it. An instant is written in UTC as `yyyy-MM-ddTHH:mm:ssZ`, with the part of a second cut off. A field that has no value is left out. The wire types are written by hand in `Channels`, and are not the store's records. | ADR 0006 points 2, 53 to 56 and 60; ADR 0004 point 34 | Tests; contract tests |
| R26 | **The time of the last check that agreed.** `channels.Feed` gets a column for it. The transaction of intake that moves a feed's serving limit (CH2 R43) writes there the system time of the check, which is the `CheckedAt` of the row it writes for the check. Nothing else writes the column. `checkedDateTime` of a page is that time, whatever the request's cursor, and is absent while the column is null. A feed that was started before the script of R27 ran has null there until its next check that agrees. This is a change to CH2 R43. | ADR 0005, "What is left open"; ADR 0006, "What is left open"; CH roadmap, section 7, row 18 | Tests; contract tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **The script.** `database/schema/0003_corporate_customers.sql`, owned by `Channels`, creates `channels.CorporateCustomer` and `channels.CorporateCustomerAccount`, and adds the column `LastAgreedCheckAt` to `channels.Feed`. The `DbContext` of `Channels` maps the two tables and the column. The script changes no row. | ADR 0002 points 14 to 17 and 22 | Script tests (SK2 R31 to R39; CH2 R12 and R13) |
| R28 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on `channels.CorporateCustomer` and on `channels.CorporateCustomerAccount` to `channels_module`. So the module login can make a corporate customer and give an account, and can never change or remove either record. A giving ends by a row of another table ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R28). | ADR 0002 point 13; ADR 0007 point 3 | The database; tests |

### The contract tests

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **The bank under test** is `bank-api` and `bank-worker`, each started as a process of its own, as `Hosts.Tests` starts a host, on one test database that no other bank under test uses, with the test backend as their backend. `bank-api` has an operator listener and one operator credential. It has the corporate customers `first` and `second`, each with a credential that was issued to it (CH7 R37), and a test that issues or withdraws a credential has a corporate customer of its own. Intake and the backend watch run every second. One bank under test serves all the contract tests of a backend that can share it: each such test uses accounts that no other test uses. A test that takes the backend out of reach, or stops a host, starts a bank under test of its own, and so does one that goes on with a second test backend on the same database ([CO2](co2-the-change-of-backend.md) R30). This is in place of the lone `bank-api` of CH1 R27, and changes nothing else of that rule. | ADR 0006 point 67; ADR 0002 point 28; CH1 R27 | Contract tests |
| R30 | **The test backend** is an interface in `Contract.Tests`: what a contract test asks of a backend, in the bank's words and in none of a backend's. The table "The test backend", below, lists it. Each backend that exists has one implementation, which also gives the settings that make the hosts use it. For Fineract the implementation holds a Fineract stand-in (CH9 R31), in the test's process, and `Contract.Tests` references `FineractStandIn`. No contract test names the stand-in, or anything of Fineract, outside that one implementation. A test backend says which states it can be put into, and a test that needs a state that not every backend has runs for the backends that have it. The second implementation is that of the new core, which is in the hosts of the bank under test themselves: it is told when `bank-api` is alive, and makes its bank through operator routes ([MG1](mg1-the-new-core-as-the-second-backend.md) R28 to R30). A bank under test can go on from the one to the other ([CO2](co2-the-change-of-backend.md) R30). | ADR 0006 points 32 and 67; CH9 R31 to R33; CH roadmap, item CH3 | Contract tests; review |
| R31 | **Set up through operator routes, seen through HTTP.** A contract test makes its corporate customers, issues their credentials, starts its feeds and gives its accounts through the operator routes, at the operator listener. It never writes to the database and never reads it. What it knows of the bank it knows from a response: of the contract, of an operator route, or of `/health`. A hook of a test backend may reach the database, where no route of the bank can bring the backend into the state: the two hooks of the new core do ([MG1](mg1-the-new-core-as-the-second-backend.md) R31), and so does its taking on of accounts for a bank that goes on with it ([CO2](co2-the-change-of-backend.md) R30). | ADR 0006 points 67 and 68; ADR 0007 point 1 | Review |
| R32 | **Waiting like a client.** A test does not know when intake has run. It pulls until what it waits for is there, at most 30 seconds, with a short pause between two pulls, and fails with what it last got. | ADR 0005 point 35 | Contract tests |
| R33 | **The body of every result is checked.** The check of CH1 R27 gets what that rule left to a later item: a response with the status `200` has a body that is valid, in the closed reading, under the schema that the description gives for the `200` of the route that was called. When the description gives a document for that `200`, the body is held to the form of one, to ISO's schema of its message and to the paths that the description lists ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R31). The check is told which operation a request was for. It is proved against results that a test builds: a page with a field the description does not have; an entry without `kind`; a kind the description does not list; an amount as a JSON number; a `null`. | ADR 0006 points 25 and 67; CH1 R27 | Contract tests |
| R34 | **The reference consumer** is a class of `Contract.Tests`. It is a client that keeps the rules for a client to the letter (ADR 0006 point 23), for one account. It holds its cursor as text and does nothing with it but send it back. One pull is one request with the cursor it holds, or none at the first. With a result it stores the page's entries and the new cursor together. With an error or a failure it stores nothing and keeps its cursor. It reads the fields it knows by their names and takes no offence at another. It refuses a page, which fails the test, when: an entry id is one it already holds, for any account of the same run; the page's statement balance is not the one before plus the page's credits less its debits, from its second page on; an amount or the balance is in another currency than the first balance it was given; or a `returnOf` names no entry that it holds for this account, or one of the same direction. It can ask again for every cursor it has held, and then holds each answer against what it stored after that cursor: the same entries, in the same order, each field the same, and perhaps more after them. Every contract test that pulls a feed pulls through it. From CH4 on it also sends instructions, and from CH5 on it knows an inward payment and a payment that came back ([CH5](ch5-simulated-clearing.md) R36). From CH6 on it sends return instructions too, and knows an inward payment that went back ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R38 and R39). From CH8 on it also asks for the end-of-day statements of its account, and holds each to the entries and the balances that it pulled ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R32). | CH roadmap, section 7, row 6; [../roadmaps/README.md](../roadmaps/README.md), section 7, question 2; ADR 0005 point 58; ADR 0006 point 23 | Contract tests |
| R35 | **The reference consumer against a bank that is already running.** One test of `Contract.Tests` runs only when three environment variables are set: `MYBANK_TEST_BANK`, the address at which a `bank-api` serves the outward contract; `MYBANK_TEST_BANK_CREDENTIAL`, the secret of a credential that an operator issued; and `MYBANK_TEST_BANK_ACCOUNTS`, account numbers with commas between them. Without the first it is skipped, and the test run says so and names the variable, and so for the others. For each account the reference consumer pulls from the start to an empty page, asks again for every cursor it held, and writes one line: the number of pages and of entries, the last statement balance and the last `checkedDateTime`. From CH8 on it also asks for the end-of-day statement of each booking date among the entries, and its line says how many statements it read and how many dates were not made ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R33). It sends nothing but `GET` requests. CI sets none of the three. It is how the closing demo, and a bank beside a legacy bank, are held to R34 by hand. | CH roadmap, section 3 and section 7, row 6; CH9 R36, as the pattern | Contract tests; by hand |
| R36 | **Backends.** The contract tests that call the bank run once for each backend that exists. With CH3 there is one, `fineract`, and since [MG1](mg1-the-new-core-as-the-second-backend.md) R28 there are two, `fineract` and `newcore`. The run against a `bank-api` with no backend goes. This is a change to CH1 R29. | ADR 0006 point 67; CH roadmap, section 8 | Contract tests |
| R37 | **The proofs of CH1's checks stand on any description.** The support code of the proofs (CH1 R12) adds its made-up routes, schemas and examples to whatever the real description holds, and a proof that changes a version reads the version it changes from the files. No proof names a version, and none expects `paths` to be empty. The test that says "the description has no operation" goes, and the route table of `Channels` is still held to the description by CH1 R28. No check changes, and no rule of CH1 but the test list. | CH1 R12 and R28; ADR 0006 point 14 | Contract tests |

The test backend (R30):

| What a test asks of it | What the bank then sees, through the port |
|---|---|
| A new account, in a currency | An account with no activity and a balance of zero, under an account number that no other test has. |
| A credit or a debit on an account, with an amount and a value date. An earlier value date needs an account that is old enough, which a test asks for as it asks for the account | One more movement at the end of the account's activity, booked on the backend's business date. The test gets a handle of it. |
| Interest and tax on an account, as one thing, without the amounts | Two more movements at the end of the activity, one of the kind `interest` and one of the kind `tax`. The test is told the two amounts. The business date may be a later one afterwards. |
| The undoing of a movement, by its handle | One more item at the end of the activity: the undoing of that movement. |
| A later business date | The backend's business date. |
| The account's balance | Nothing changes. The test is told the balance that the backend gives for the account, to hold a statement balance against. |
| **Hook:** the account's balance differs from its activity by an amount; and the same put right | The balance of the last page is off by that amount, so the backend balance check does not agree and the feed stops (CH2 R44). Put right, the next check agrees. |
| **Hook:** the backend takes no booking for a while; and takes bookings again | Every booking is answered "try again later" (CH4 R32), for every account, until it takes bookings again. |
| **Hook:** the backend goes out of reach; and comes back. Not every backend has it | Every read is unreachable (CH2 R25), for every account, until it comes back. |

For Fineract: an account is an account of the stand-in under a product of its currency; a credit is a deposit and a debit is a withdrawal; interest and tax are an interest posting and a tax of the stand-in, of amounts of its own; any account is old enough; the undoing is the stand-in's undo; the hooks of the balance and of being out of reach are those of CH9 R33, and while it is to take no booking the stand-in is out of reach. For the new core the table "The test backend of the new core" of [MG1](mg1-the-new-core-as-the-second-backend.md) says it.

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R38 | **The local run.** The AppHost gives `bank-api` the operator credential `local` (CH2 R64), and no credential of a corporate customer (CH1 R30). A person makes the corporate customer `local`, gives it accounts and issues it a credential with the `curl` requests of `docs/operator-routes.md`. | CH1 R30; CH2 R64; CH7 R41 | By hand |
| R39 | **Documents.** The root `README.md` says: the feed route, with one request by hand and what a page holds; the steps by which an operator lets a client read an account, which are a corporate customer, a feed and the account given, and since [CH7](ch7-credentials-and-what-the-bank-reports.md) a credential issued (CH7 R42); how the contract tests now start both hosts and a stand-in; and the three variables of R35. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9 | Review |

What these rules do not see:

- **An account given to the wrong corporate customer.** An operator can end that customer's use of it, by a new record and not by a change to this one ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R28). What the customer pulled before that, it has.
- **How long an answer takes.** The three cases of R17 make different reads. That a client cannot tell them apart by the time they take is not promised and not tested.
- **A database that cannot be reached.** The read fails, and the request is answered `500`, `internalError`, by CH1 R22. That status says "may succeed later", which is true. The kind `unavailable` is first served by CH4.
- **What a client does with a page.** That a consumer stores a page's entries and its cursor together, and never parses a cursor, is its own to keep. The reference consumer does, and no test can make another client do it.
- **A wrong counterparty, reference or end-to-end id.** An entry has what the payments module says of its booking (CH4 R43 to R46). A wrong one is seen by nobody but the customer ([CH4](ch4-payment-instructions.md), "What these rules do not see").
- **An entry id that is not 32 hexadecimal digits.** The cursor takes any id of ADR 0006 point 50, up to 35 characters, and the store has only ids of CH2 R30.
- **A feed with more entries than a sequence number of eight bytes holds.** It is not expected in the life of the bank.
- **The reference consumer over a long run.** In CH3 it lives for one test, or for one run of R35. What it would find over weeks, connected while a backend changes, is CO's and CX's to show.
- **Whether an ISO element is the right one** (CH1 R8). That is for review. That it exists was checked ("What was found while this spec was written").

## Domain types

In `Channels`, in the namespace `Domain`. They are given values and give values back, and reach no database (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The corporate customer id | Text | The form of R7. Text in another form makes none. |
| A place | A feed's id, a sequence number, and an entry id or none | The sequence number is 0 exactly when there is no entry id. It is not below 0. The entry id has the form of ADR 0006 point 50. |
| Writing a cursor | A place | The text of R18. |
| Reading a cursor | Text | A place, or "cannot be read" (R18). Reading what was written gives the place, and writing what was read gives the text. |
| The page | The feed's serving limit; the place, and the statement balance there; the entries the store gave after it | A page with its entries, its place after, its statement balance and whether there is more (R20 and R21). That a feed is stopped (R22) is looked at by the use case, before it reads the entries. |

The use cases that reach the database are not domain code: making a corporate customer, giving an account, and reading a page. Each is tested against a database (ADR 0001 point 15).

## Tables

`0003_corporate_customers.sql` creates two tables in `channels` and adds one column. All text is matched exactly, in the binary collation. No column has a default.

### `channels.CorporateCustomer`

One row for each corporate customer. Written once (R28).

| Column | Type | Null | Holds |
|---|---|---|---|
| `CorporateCustomerId` | `nvarchar(35)` | No | The corporate customer id (R7). The primary key, `PK_CorporateCustomer`. `CK_CorporateCustomer_CorporateCustomerId` keeps its form. |
| `MadeAt` | `datetimeoffset` | No | The system time at which the row was written. It decides nothing. |
| `MadeBy` | `nvarchar(35)` | No | The name of the operator who made it (ADR 0007 point 38). |

### `channels.CorporateCustomerAccount`

One row for each giving: a feed that is given to a corporate customer. Written once (R28). As this spec wrote it, the primary key was the feed, so a feed was given to one corporate customer at most. `0012_withdrawals_and_business_dates.sql` lets a giving end and another follow it, by two columns more and other keys ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R28 and R42).

| Column | Type | Null | Holds |
|---|---|---|---|
| `GivingId` | `int`, `IDENTITY` | No | The number of the giving. The primary key, `PK_CorporateCustomerAccount`, from CH10 on. |
| `FeedId` | `int` | No | The feed of the account. The primary key until CH10. `FK_CorporateCustomerAccount_Feed`. |
| `CorporateCustomerId` | `nvarchar(35)` | No | The corporate customer that may use the account. `FK_CorporateCustomerAccount_CorporateCustomer`. |
| `GivenAt` | `datetimeoffset` | No | The system time at which the row was written. It decides nothing. |
| `GivenBy` | `nvarchar(35)` | No | The name of the operator who gave the account (ADR 0007 point 38). |
| `Follows` | `int` | Yes | The giving of the same feed that has ended and that this one follows. Null for the first giving of a feed. From CH10 on. |

### `channels.Feed`

One column more.

| Column | Type | Null | Holds |
|---|---|---|---|
| `LastAgreedCheckAt` | `datetimeoffset` | Yes | The system time of the feed's last backend balance check that agreed (R26). Null until one has. |

### The script

```sql
-- owner: Channels
-- Corporate customers, the accounts each may use, and the time of a feed's last check that agreed (CH3).

CREATE TABLE channels.CorporateCustomer
(
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    MadeAt datetimeoffset NOT NULL,
    MadeBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_CorporateCustomer PRIMARY KEY (CorporateCustomerId),
    CONSTRAINT CK_CorporateCustomer_CorporateCustomerId CHECK (
        CorporateCustomerId <> N'' AND CorporateCustomerId NOT LIKE N'%[^a-z0-9-]%')
);

CREATE TABLE channels.CorporateCustomerAccount
(
    FeedId int NOT NULL,
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    GivenAt datetimeoffset NOT NULL,
    GivenBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_CorporateCustomerAccount PRIMARY KEY (FeedId),
    CONSTRAINT FK_CorporateCustomerAccount_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT FK_CorporateCustomerAccount_CorporateCustomer FOREIGN KEY (CorporateCustomerId)
        REFERENCES channels.CorporateCustomer (CorporateCustomerId)
);

ALTER TABLE channels.Feed ADD LastAgreedCheckAt datetimeoffset NULL;

DENY UPDATE, DELETE ON channels.CorporateCustomer TO channels_module;
DENY UPDATE, DELETE ON channels.CorporateCustomerAccount TO channels_module;
```

In the binary collation the range `a-z` of the check holds the 26 small letters and nothing else. CH3 adds no column to `channels.StatementEntry`: every field it serves is there since CH2.

## Routes and wire shapes

### The feed route

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. This section says what version `0.2.0` adds to it, and what the description leaves to this spec.

```
GET /v1/accounts/99-0001-0000002-000/entries?cursor=AQAAAAcAAAAAAAAAAA&limit=2
  Authorization: Bearer <the secret of a credential>
```

```json
{
  "entries": [
    {
      "entryId": "bb7d0cf1ee44aca0bcc0f739b77b935f",
      "direction": "CRDT",
      "amount": { "amount": "12500.00", "currency": "NZD" },
      "bookingDate": "2026-11-02",
      "valueDate": "2026-11-02",
      "kind": "ordinary"
    },
    {
      "entryId": "6c9b19cb967b563d9d96b341ad4a89a7",
      "direction": "DBIT",
      "amount": { "amount": "740.25", "currency": "NZD" },
      "bookingDate": "2026-11-03",
      "valueDate": "2026-11-03",
      "kind": "ordinary"
    }
  ],
  "cursor": "AQAAAAcAAAAAAAAAAjZjOWIxOWNiOTY3YjU2M2Q5ZDk2YjM0MWFkNGE4OWE3",
  "hasMore": true,
  "statementBalance": { "amount": "11759.75", "currency": "NZD" },
  "checkedDateTime": "2026-12-22T03:14:15Z"
}
```

The page (R3):

| Field | Always there | Holds | Comes from |
|---|---|---|---|
| `entries` | Yes | At most 100 entries, and at most the limit. May be empty. | R20 |
| `cursor` | Yes | The place after the page's last entry, or the place asked when the page is empty. | R18, R20, R21 |
| `hasMore` | Yes | Whether an entry after `cursor` could have been given. | R20 |
| `statementBalance` | Yes | The statement balance as at `cursor`, in the feed's currency. The bank's own, with its own sign. | `StatementBalance` and `Currency` of the entry at that place; zero in the feed's `Currency` at the start |
| `checkedDateTime` | Once a check has agreed | The time of the feed's last backend balance check that agreed. | `LastAgreedCheckAt` of the feed (R26) |

The fields of an entry (R4). "ISO" is the element of `camt.053.001.08` that the field takes its meaning from, below the message's `Statement/Entry`; "Details" stands for `EntryDetails/TransactionDetails`.

| Field | Always there | Comes from, in the store | ISO, or the bank's own | Filled by |
|---|---|---|---|---|
| `entryId` | Yes | `EntryId` | `AccountServicerReference` | CH3 |
| `direction` | Yes | `Direction`: `credit` as `CRDT`, `debit` as `DBIT` | `CreditDebitIndicator` | CH3 |
| `amount` | Yes | `Amount` and `Currency` | `Amount` | CH3 |
| `bookingDate` | Yes | `BookingDate` | `BookingDate/Date` | CH3 |
| `valueDate` | Yes | `ValueDate` | `ValueDate/Date` | CH3 |
| `kind` | Yes | `Kind`, unchanged | The bank's own | CH3 |
| `returnOf` | No | `ReturnOf` | The bank's own | CH3 for an undoing; CH5 and CH6 for a return |
| `endToEndId` | No | `EndToEndId` | `Details/References/EndToEndIdentification` | CH4 for a payment instruction; CH6 for a return instruction |
| `counterparty`: `name`, `account` | No | `CounterpartyName` and `CounterpartyAccount` | `Details/RelatedParties/Debtor/Party/Name` and `DebtorAccount/Identification/Other/Identification` on a credit; `Creditor` and `CreditorAccount` on a debit | CH4 for a payee; CH5 for a payer. CH6 for the payer of an inward payment that went back, on a debit |
| `reference` | No | `Reference` | `Details/RemittanceInformation/Unstructured` | CH4, CH5 and CH6 |
| `returnReason` | No | `ReturnReason` | `Details/ReturnInformation/Reason/Code` | CH5 on a credit; CH6 on a debit |

The greatest lengths that the later columns take from this contract change (CH2, "The fields of a statement entry"): an end-to-end id is an id, of 35 characters; a counterparty's name and a reference are texts of 140; a counterparty's account is a text of 34; a return reason is 4. A text of n characters is a column of `nvarchar(2n)` (ADR 0002 point 8).

`MadeFrom`, `SequenceNumber`, `StatementBalance`, the source reference and `AppendedAt` of an entry are not on the wire.

What the feed route answers:

| Request | Status | Kind | `detail` | Rule |
|---|---|---|---|---|
| With no good credential | `401` | `unauthenticated` | No | CH1 R19 |
| Another method than `GET` | `405` | `unknownRoute` | No | R15 |
| A query parameter that is not `cursor` or `limit`, or one of them twice | `400` | `invalidRequest` | Names the parameter | R14 |
| An account number, a cursor or a limit outside its form | `400` | `invalidRequest` | Names the parameter | R16 |
| An account that the caller may not use, or that has no feed | `404` | `unknownAccount` | No | R17 |
| A cursor that is unknown | `400` | `unknownCursor` | No | R19 |
| At the serving limit of a stopped feed | `503` | `feedStopped` | No | R22 |
| A fault | `500` | `internalError` | No | CH1 R22 |
| Everything else | `200` | | | R20, R21 |

Every response carries `MyBank-Contract-Version` and `Cache-Control: no-store` (CH1 R17). The version is `0.1.0` until the last behaviour commit of this spec, and `0.2.0` from then on (CH1 R16).

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes".

**Making a corporate customer.**

```
POST /operator/channels/corporate-customers
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "corporateCustomerId": "harbour-traders" }
```

| Field | Holds |
|---|---|
| `corporateCustomerId` | A string that must be there: the id, in the form of R7. |

| The use case answers | The route answers |
|---|---|
| Made | `200`, `{ "outcome": "made" }` |
| Already there | `200`, `{ "outcome": "alreadyThere" }` |
| Text that is no id of R7 | `400`, `invalidRequest`, with a `detail` that names the field |
| "Try again later" (CH2 R9) | `503`, `unavailable` |

**Giving an account to a corporate customer.**

```
POST /operator/channels/corporate-customers/harbour-traders/accounts
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "accountNumber": "99-0001-0000002-000" }
```

| Field | Holds |
|---|---|
| `corporateCustomerId`, in the path | The id, in the form of R7. |
| `accountNumber` | A string that must be there: the account's number, in its one spelling. |

| The use case answers | The route answers |
|---|---|
| Given | `200`, `{ "outcome": "given" }` |
| Already given | `200`, `{ "outcome": "alreadyGiven" }` |
| Given to another | `200`, `{ "outcome": "givenToAnother" }`. It does not say to whom. |
| No feed | `200`, `{ "outcome": "noFeed" }` |
| Unknown corporate customer | `200`, `{ "outcome": "unknownCorporateCustomer" }`: an answer about the bank's business is a result (ADR 0007 point 23) |
| Text that is no id of R7, or no account number | `400`, `invalidRequest`, with a `detail` that names what was wrong |
| "Try again later" (CH2 R9) | `503`, `unavailable` |

So an operator lets a client read an account in four requests, in this order: a corporate customer, a feed (CH2 R62), the account given, and a credential issued, whose secret the client presents ([CH7](ch7-credentials-and-what-the-bank-reports.md) R20).

### Configuration

CH3 adds no setting to a host.

What CH3 adds for a test run:

| Variable | Holds | When absent |
|---|---|---|
| `MYBANK_TEST_BANK` | The address at which a running `bank-api` serves the outward contract, such as `http://localhost:14410` (R35). | The test of R35 is skipped. |
| `MYBANK_TEST_BANK_CREDENTIAL` | The secret of a credential of that bank. | The same. |
| `MYBANK_TEST_BANK_ACCOUNTS` | Account numbers that the credential may use, with commas between them. | The same. |

### What the first consumer needs, and what meets it

For each need in sections 2 to 4 and 6 of [../consumers/mywealth.md](../consumers/mywealth.md). "Its adapter" is the consumer's own adapter for this bank, which is not in this repository. Nothing here is built for that consumer: each row is a rule that holds for every client.

| Need | Met by | Left to its adapter |
|---|---|---|
| It only pulls (section 2, rule 1). | The feed route is a `GET`, answered at once from the store (R24). | |
| The cursor is an opaque string (rule 2). | `cursor`, at most 200 characters, never to be parsed (R2, R18). | To keep 200 characters. |
| An id that never repeats and never changes (rule 3). | `entryId` (CH2 R30). | Nothing: 35 characters are within its 100. |
| A page may be sent again, and a line that was sent does not change (rule 4). | R23; CH2 R11. | To store a page's entries and its cursor together. |
| A payment is idempotent, and its outcome comes from the feed (rules 5 and 6). | CH4. The entry has `endToEndId` for it. | |
| On trouble an error, never an empty page, and the cursor does not move (rule 7). | `feedStopped`, `unknownCursor` and `internalError` are errors, and an error carries no cursor (R19, R22; ADR 0006 point 36). An empty page means only R21. | |
| One credential for each connection (rule 8). | The credential, which is issued to one corporate customer (R11). | |
| A value date (section 3). | `valueDate`: a business date of the bank, with no time zone. | Whether it goes on reading the date as a UTC date is its own decision. |
| A direction. | `direction`, `CRDT` or `DBIT`. | To read the two codes. |
| An amount and a currency, the currency being the account's. | `amount`, with the amount as text and the currency beside it. Every entry of a feed is in the feed's currency (CH2). | To read the object, and the text as a number. |
| The counterparty's name and full account. | `counterparty`, from CH4 and CH5. An entry with no payment behind it has none: every entry of the baseline is one. | To take an entry that has none. |
| A reference, which the bank does not read. | `reference`, from CH4 and CH5, as it was given. | To take an entry that has none. |
| The end-to-end id on a debit. | `endToEndId`, from CH4. | To send an instruction id of at most 35 characters. |
| A return of and a return reason. | `returnOf`, and `returnReason` as one of ISO's codes, from CH5. An entry by which the bank took one of its own back has a return of and no reason. | To take a reason as a code, and a return with none. |
| A kind: ordinary or interest. | `kind`: `ordinary`, `interest`, `tax`, and open. | What it does with `tax`, and with a kind it does not know. |
| One entry it cannot read stops the whole page. | Six fields are on every entry (R4), and the body of every result is held to the description (R33). | To treat the other five as fields that may be absent. |
| A new cursor with every page, also an empty one, and whether there is more. | `cursor` and `hasMore` (R20, R21). | |
| The balance as at the cursor, which may be negative. | `statementBalance` (R20, R21; CH2 R31). | To read the object. |
| The lines it recognises (section 4). | A credit with no return of; a debit with its end-to-end id; a credit or a debit with a return of. An undoing shows as the third or the fourth of its lines, by its direction. A withdrawal of the baseline is "any other debit". | |
| A wrong credential, an account not known, and a bank that cannot answer now are told apart (section 6). | `401`; `404` with `unknownAccount`; `503` with `feedStopped`, and `500`. A cursor it cannot use is `400` with `unknownCursor`. | By status alone it cannot tell `unknownAccount` from `unknownRoute`, nor `unknownCursor` from `invalidRequest`. The kind tells. |
| At most 100 lines for each pull. | `limit`, from 1 to 100. | |

## Test list

Tests are in these projects.

- `Channels.Tests`: the domain code, with no database; the use cases, against a test database, with feeds that the canned backend of CH2 fills through a run of intake and a `TimeProvider` that the test controls; the frame, against routes that the test makes up, as in CH1; and the operator routes, through the operator frame.
- `Contract.Tests`: the checks of the contract's files, with no bank; and the contract tests, against the bank under test (R29), once for each backend (R36). Every response passes the check of CH1 R27 and R33 before a test looks at it, and every feed is pulled through the reference consumer.
- `SchemaApplicator.Tests`: the script tests find the new script and the new model by themselves (SK2 R31, CH2 R13).
- `Hosts.Tests`: what the hosts compose.

Unless a test says otherwise, "the feed" is a feed of an account in NZD that is given to the caller, with five entries, all served: credits of 100.00, 50.00 and 25.00 and debits of 30.00 and 20.00, in the order credit, debit, credit, debit, credit, so that the statement balances are 100.00, 70.00, 120.00, 100.00 and 125.00.

### R1, R6 The contract's files

In `Contract.Tests`, with no bank:

- Every check of CH1 R1 to R11 runs on the real files and finds nothing. This is the test of CH1 R12, and it holds with the contract change in the tree.
- The description has the operation `listEntries`, `GET /v1/accounts/{accountNumber}/entries`, with the result `EntryPage`. The test names no version and counts no operation ([CH4](ch4-payment-instructions.md) R55).
- `listEntries` has examples, and each is valid under `EntryPage` in the closed reading. The test counts none ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R41).
- **Values that must pass and values that must not**, as in CH1 R7 and R8. `Cursor` takes `AQAAAAcAAAAAAAAAAA` and a text of 200 characters, and refuses an empty text, a text of 201, and a text with `/`, `+`, `=` or a space. `Entry` takes an entry with the six fields, and one with all eleven. It refuses one without `kind`; a `direction` of `credit`; an `amount` that is a number; a `bookingDate` with a time; a `returnReason` of five characters; and a `counterparty` without `account`. In the closed reading it refuses a `kind` of `fee` and a field `note`. In the open reading it takes both.

### R37 The proofs of CH1's checks

In `Contract.Tests`. This comes before the contract change is in the tree (see "Behaviour commits"), so it is shown on both states of the files:

- Every proof of CH1 R12 passes on the files of `0.1.0`, and passes again with the contract change of this spec in place.
- A proof that changes the described version, the landed version or a heading of the changelog reads the version it changes from the copy, and passes on both states.
- For review: no proof replaces the text `paths: {}`, and none names a version of the real files.

### R7, R9 Making a corporate customer

In `Channels.Tests`, the type:

- `harbour-traders`, `a` and a text of 35 small letters, digits and hyphens make an id.
- None is made of: an empty text; a text of 36; `Harbour`; `harbour traders`; `harbour_traders`; `harbour.traders`; a text with `ā`.

The use case, against a test database:

- For a new id it answers made, and the row has the operator's name and the time of the `TimeProvider`.
- For the same id again it answers already there, and the row is as it was, with the first operator's name and the first time.
- Two calls at once for one id: one answers made and the other already there, and there is one row.
- **By rights** (R28): connected as `mybank_channels`, an update of a row of `channels.CorporateCustomer` is refused, and so is a delete. The row is as it was.
- The check constraint refuses an insert of `Harbour` made around the use case.

### R8, R10 Giving an account

The use case, against a test database:

- For a corporate customer that is there and a feed that is given to nobody, it answers given, and the row has the operator's name and the time.
- The same again answers already given, and the row is as it was.
- For another corporate customer and the same account it answers given to another, and the row is as it was.
- For an account that has no feed it answers no feed. For an id that no corporate customer has it answers unknown corporate customer. For an id that no corporate customer has and an account with no feed: unknown corporate customer.
- Two calls at once for one account and two corporate customers: one answers given and the other given to another, and there is one row.
- One corporate customer is given two accounts, in NZD and in USD, and both rows are there.
- **By rights** (R28): an update and a delete of a row of `channels.CorporateCustomerAccount` are refused.

### R12 The operator routes

In `Channels.Tests`, with the table of `Channels` in the operator frame and a test database:

- `POST /operator/channels/corporate-customers` with `harbour-traders` answers `200`, `{ "outcome": "made" }`, and again `{ "outcome": "alreadyThere" }`. `MadeBy` is the name of the credential.
- With `Harbour`, and with no `corporateCustomerId`, it answers `400`, `invalidRequest`, and the store holds no such row.
- `POST /operator/channels/corporate-customers/harbour-traders/accounts` with an account that has a feed answers `given`, and again `alreadyGiven`. For another corporate customer it answers `givenToAnother`, and the body names nobody.
- With an account that has no feed: `noFeed`. Under `/operator/channels/corporate-customers/nobody-here/accounts`: `unknownCorporateCustomer`.
- With `9900010000002000` as the account number, and with `Harbour` in the path: `400`, `invalidRequest`, and no row is written.
- With no good credential each route answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: both routes are under `/operator/channels/`, and each has its row in `docs/operator-routes.md`.

In `Hosts.Tests`: at the contract's address both paths answer `404` with no body.

### R11, R13, R14 The frame

In `Channels.Tests`, with routes that the test makes up:

- A route is given the corporate customer id of the caller: with two credentials of two corporate customers, each request gets its own.
- A route that gives back the error `unknownAccount` is answered `404`, with the body of CH1 R18, no `detail`, and the two headers of CH1 R17. One that gives back `invalidRequest` with a `detail` has that `detail` in the body.
- A route that names the parameters `cursor` and `limit` is given both values, one alone, or neither.
- `?page=2` answers `400`, `invalidRequest`, with a `detail` that names `page`, and the route was not called. So do `?limit=1&limit=2`, and `?Cursor=x`.
- `?cursor=` gives the route a cursor that is there and empty.
- `?cursor=a%2Fb` gives the route `a/b`.
- A request with no good credential and `?page=2` answers `401`: the credential comes first.

### R18, R19 The cursor

In `Channels.Tests`, the domain code:

- The start of feed 7 is written `AQAAAAcAAAAAAAAAAA`. The place after sequence number 2 of feed 7, with the entry id `6c9b19cb967b563d9d96b341ad4a89a7`, is written `AQAAAAcAAAAAAAAAAjZjOWIxOWNiOTY3YjU2M2Q5ZDk2YjM0MWFkNGE4OWE3`.
- Reading each gives the place back. So for a feed id of 2,147,483,647, for a sequence number of 9,223,372,036,854,775,807, and for an entry id of 35 characters with a hyphen, which is written in 64 characters.
- **Cannot be read**: an empty text; `abc`; a text with `.` or `~`; the first text with `=` after it; a text whose first byte is 2; 12 bytes; 49 bytes; 13 bytes with the sequence number 1; 14 bytes with the sequence number 0; a sequence number below 0; an entry id with a space; and a text whose last character has bits that base 64 does not use, so that it decodes to the bytes of a good cursor and is not the text those bytes are written as.

The use case, against a test database:

- The cursor of another feed, given to the same caller, is unknown. So is the start of another feed.
- A cursor that names sequence number 3 with the entry id of entry 4 is unknown.
- A cursor that names an entry above the serving limit is unknown: the test moves the serving limit no further than 3, and builds the cursor of entry 4 with the domain code.
- A cursor that names sequence number 6 of a feed with five entries is unknown.
- Each answers `unknownCursor`, and the log has one entry of level `Warning` with the corporate customer id and the account number.
- No cursor and the cursor of the start give the same page.

### R16, R17 The order, and `unknownAccount`

The use case and the route, against a test database:

- For an account with no feed: unknown account. For a feed that is given to nobody: the same. For a feed that is given to another corporate customer: the same.
- The three responses differ in nothing but the `traceId`.
- An unknown account with an unreadable cursor is unknown account: the account comes before the cursor.
- An account number of `9900010000002000` answers `invalidRequest`, with a `detail` that names `accountNumber`, for a caller that has no account too: the form comes before the account.
- `limit` of `0`, `101`, `-1`, `+5`, `05`, `1.0`, `ten` and an empty value each answer `invalidRequest`, with a `detail` that names `limit`. `1` and `100` do not.
- A cursor of 201 characters, an empty one, and one with a space answer `invalidRequest`, with a `detail` that names `cursor`. A cursor of 200 letters answers `unknownCursor`.

### R20, R21, R23, R25 A page

The use case, against a test database:

- From the start, with no limit: the five entries in order, `hasMore` false, the cursor of the place after the fifth, and a statement balance of 125.00 NZD.
- With a limit of 2: the first two, `hasMore` true, a balance of 70.00. With the new cursor and a limit of 2: the third and fourth, `hasMore` true, 100.00. Then the fifth, `hasMore` false, 125.00.
- With a limit of 5: all five, and `hasMore` false. `hasMore` is true only when an entry is left.
- **An empty page.** With the cursor after the fifth: no entries, `hasMore` false, the same cursor text, 125.00. For a feed with no entry, from the start: no entries, the cursor of the start, 0.00 NZD, and for a feed in JPY `0`.
- **The serving limit.** With the serving limit at 3 and five entries in the store: from the start the page has three entries, `hasMore` false, and the balance of the third. With the cursor after the third: an empty page. Nothing of the fourth is in any response.
- **A page of 100.** A feed of 101 entries, with no limit: 100 entries and `hasMore` true, then one and `hasMore` false.
- **The same again** (R23). Each request above, made twice, gives the same page. After a run of intake has added two entries and moved the serving limit: the cursor after the second, with a limit of 2, gives the same two entries as before; the cursor after the fifth, which gave an empty page, now gives the two new ones.
- **What an entry holds** (R4, R5, R25). A credit of 100.00 NZD: `CRDT`, `"100.00"`, `NZD`, its two dates as the store has them, `ordinary`. A debit: `DBIT`. An entry of the kind interest, and one of the kind tax: `interest`, `tax`. An amount in JPY is written with no decimal places. An entry made from an undoing has `returnOf`, the entry id of the entry it undoes, the other direction, and that entry's amount and kind. No entry has `endToEndId`, `counterparty`, `reference` or `returnReason`, and no field is `null`.
- **A balance below zero** is written with a minus sign: a feed whose first entry is a debit of 10.00 has the balance `"-10.00"`.

### R22 A stopped feed

The use case, against a test database, with a feed whose serving limit is 3 and which a run has stopped:

- With the cursor after the third: `feedStopped`. From the start, for a feed that stopped before its first check agreed: `feedStopped`.
- From the start: the three entries, `hasMore` false. With the cursor after the first and a limit of 1: the second, `hasMore` true.
- The response of `feedStopped` has no `detail`, and holds neither the reason of the stop nor a balance.
- Another feed of the same caller is served as always.
- After a run whose check agrees: the cursor after the third gives the entries that were held back.
- An unknown cursor on a stopped feed is `unknownCursor`.

### R24 Answered from the channel store alone

- The use case is made without an implementation of the port: the test gives it none, and every test above passes.
- A page is read while another connection holds the update lock of CH2 R31 on the feed's row, inside an open transaction: the read does not wait.
- Connected as `mybank_channels`, the reads succeed, which shows that they stay in the `channels` module schema (ADR 0002 point 32).

### R26 The time of the last check that agreed

In `Channels.Tests`, with intake against the canned backend:

- A feed that has had no run has no `LastAgreedCheckAt`, and its page has no `checkedDateTime`.
- After a run whose check agrees at 03:14:15.900 UTC, the column holds that time, and the page has `2026-12-22T03:14:15Z`: cut down, not rounded up.
- After a later run that agrees and appends nothing, the column holds the later time, and a page with an old cursor has the later time too.
- After a run whose check does not agree, the column holds the time of the last check that agreed, and a page below the serving limit has that time.
- A feed whose first run does not agree has no time.

### R27, R28 The script

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `Channels` agrees with the database, with the two tables and the new column (CH2 R13). The rights of R28 are tested with R9 and R10.

### R29 to R32, R36 The bank under test

In `Contract.Tests`:

- The bank under test starts: `/health` of both hosts answers `200`, with `channels:backend` `healthy`.
- The tests of CH1 R27 run against it and pass: with no credential and with a wrong one, `GET /v1/accounts` answers `401`; with a good one, `GET /v1/accounts`, `POST /v1/payments` and `GET /v2/accounts` answer `404`, `unknownRoute`.
- **The test backend**, for each implementation: a new account is one the bank can start a feed for; a credit and a debit become two entries in that order; the balance it tells is the statement balance of the last page; and each hook does what the table of R30 says, seen through the feed.
- A wait that is not met fails after 30 seconds with the last response in its message. This is proved with a wait of one second for an entry that never comes.

### R33 The body of every result

In `Contract.Tests`, with no bank: the five results of R33, each a failure that names the place in the body; and each example of `listEntries`, which is none.

### R34 The reference consumer

In `Contract.Tests`, with no bank: the reference consumer is given a made-up bank, which is a function from a request to a response that the test wrote.

- It sends no cursor at first, and then the cursor it was last given, character for character.
- After a result it holds the entries and the new cursor. After an error, and after a response with no body, it holds what it held and its cursor is the one before.
- **It refuses**: a page with an entry id it holds; a page with an entry id that another reference consumer of the run holds; a second page whose balance is off by one cent; an entry in USD in a feed whose balance is in NZD; a `returnOf` that names an entry it does not hold; and a `returnOf` that names an entry of the same direction.
- It takes a page with a field it does not know, an entry with a kind it does not know, and an entry with no `counterparty`.
- **Asked again**: a made-up bank that gives the same entries passes; one that gives them in another order, one that changes an amount, and one that leaves one out are each refused. One that gives more after them passes.

### R2 to R6, R15 to R23 The feed, as a client sees it

In `Contract.Tests`, against the bank under test. Each test makes its accounts in the test backend, starts their feeds and gives them to `first` through the operator routes, and pulls with the reference consumer.

- **History.** An account with 12 movements: pulled from the start with a limit of 5, three pages of 5, 5 and 2 entries, then an empty page. There is one entry for each movement, in the order they were booked, each with the direction, the amount, the value date and the booking date it was booked with. The statement balance of the first page is the sum of its entries, and that of the last is the balance the test backend tells. `hasMore` is true, true, false, false. The empty page has the cursor and the balance of the page before it.
- **A page asked for again.** The reference consumer asks again for every cursor it held, and nothing is refused.
- **More arrives.** After the empty page, a credit is booked. A pull with the same cursor, repeated as R32 says, gets one entry, and `checkedDateTime` is not earlier than before.
- **An undoing.** The third movement, a credit, is undone. The feed gains a debit whose `returnOf` is the entry id of the third entry, for its amount, with no `returnReason`. Every earlier page, asked for again, is the same. The last statement balance is the balance the test backend tells.
- **A movement dated in the past.** A credit with a value date three days before the business date becomes the last entry, with that value date and the business date as its booking date.
- **Interest and tax.** An interest credit and a tax debit become entries of the kinds `interest` and `tax`.
- **The other currency.** An account in USD: its entries and its balance are in USD. The feed of the caller's NZD account is as it was.
- **A new feed.** An account with no movement: an empty page, 0.00 in its currency, and, once a check has agreed, a `checkedDateTime`.
- **`unknownAccount`.** With the credential `first`: an account number that the test backend never had; an account with a feed that is given to nobody; an account that is given to `second`. The three bodies differ in nothing but the `traceId`. `second` reads its own account.
- **`invalidRequest`.** `?page=2`; `?limit=0`; `?limit=1&limit=2`; `?cursor=`; a cursor of 201 characters; and the path `/v1/accounts/9900010000002000/entries`. Each has a `detail`.
- **`unknownCursor`.** A cursor of the caller's other account; a text of 60 letters; and a cursor that the bank gave, with its last character changed. After each, the reference consumer's own cursor still gets its page.
- **A stopped feed.** Three movements are pulled. The hook makes the balance differ, and a fourth movement is booked. A pull at the end, repeated as R32 says, gets `503`, `feedStopped`, and never an empty page. From the start the three entries come as before, with `hasMore` false. The feed of another account is served. `/health` of `bank-api` is `degraded`. The hook puts the balance right: a pull at the end then gets the fourth entry.
- **A method the route does not have.** `POST` to the feed route answers `405`, `unknownRoute`, with `Allow: GET`.
- **The version.** Every response of this list carried `MyBank-Contract-Version` with the landed version.

With a bank under test of its own:

- **The backend goes away.** After a feed is pulled to its end, the hook takes the backend out of reach. The feed is pulled again from the start, and every page is the one stored. At the end the answer is an empty page, with the status `200`. Two pulls three seconds apart have the same `checkedDateTime`. The backend comes back and a credit is booked: the entry comes, and `checkedDateTime` has moved.
- **`bank-worker` is stopped.** The feed is served as before, from the start to an empty page.
- **Both hosts stop and start.** The reference consumer goes on from the cursor it has: an empty page, and then the entry of a movement that was booked while the hosts were down.

### R35 Against a bank that is already running

- Without `MYBANK_TEST_BANK` the test is reported as skipped, with a reason that names it. With it and without one of the other two: skipped, with a reason that names that one.
- With the three set: by hand, in step 5 of the list below.

### R38, R39

No automated test. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank (CH9 R40).
2. The four `curl` requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, give it the account, and issue a credential for it. Each of the first three, sent again, says that it was so.
3. With the secret of that credential, `GET http://localhost:14410/v1/accounts/99-0001-0000002-000/entries?limit=50` answers `200` with 50 entries and `hasMore` true. With the cursor of that page: 15 entries, `hasMore` false, and a statement balance of 390,609.25 NZD, which is what Fineract gives for the account (CH9, test list). With that cursor: an empty page, with the same cursor and the same balance.
4. A feed is started for a second corporate account, and is given to nobody. For that account, and for a third corporate account that has no feed, the request answers `404`, `unknownAccount`, and the two bodies differ in nothing but the `traceId`.
5. With `MYBANK_TEST_BANK`, `MYBANK_TEST_BANK_CREDENTIAL` and `MYBANK_TEST_BANK_ACCOUNTS` set, the test of R35 passes and writes one line for the account: 65 entries, and 390,609.25.
6. The legacy bank is stopped, by the legacy tooling. Step 3 gives the same three pages. After a minute the `checkedDateTime` of the empty page is the one it was.
7. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes, after every commit but a red one.

Done before this spec was accepted, in the change that brings it to `master`: R37. It is a change under `tests/Contract.Tests/` alone, to the support of proofs and to one test, and it changes no check and no production code. It has no red of its own: every proof passed before it on the files of `0.1.0`, and was shown to pass after it on both states of the files. Without it the contract change of R1 does not pass `build-and-test`. The user agreed on 2026-12-22 that this change carries it.

1. **The script and its rights** (R27, R28). The red commit has the script without its two `DENY` lines, the model, and the tests of R28, which write their rows themselves and fail because an update succeeds. The green commit adds the lines. A script may change until it reaches `master` (ADR 0002 point 15).
2. **Making a corporate customer** (R7, R9). Red, then green.
3. **Giving an account** (R8, R10). Red, then green.
4. **The two operator routes** (R12). The table of `Channels`, and the rows of `docs/operator-routes.md`. Red, then green.
5. **The frame: who asks, the query, and an error from a route** (R11, R13, R14). The declaration of a route changes here. Red, then green.
6. **The cursor** (R18). Red, then green.
7. **The time of the last check that agreed** (R26, in intake). CH2 R43 changes here. Red, then green.
8. **A page** (R16, R17, R19 to R21, R23 to R25). The use case, with a stopped feed served as one that is not. Red, then green.
9. **A stopped feed** (R22). Red, then green.
10. **The contract's files, and the body of every result** (R1, R6, R33). First, in a commit of their own, the tests of the test list's "R1, R6". They have no red: the files they read came with this spec. Then R33: red, then green.
11. **The reference consumer** (R34), against made-up banks. Red, then green.
12. **The bank under test, and the test backend** (R29 to R32, R36). `Contract.Tests` references `FineractStandIn`. The tests of CH1 R27 move to the bank under test, and CH1 R29 changes here. Red, then green: the tests of the test backend fail against an implementation that books nothing. No route gives a feed yet, so here they see the bank through `/health` alone: a feed that stops and starts again, and a backend that goes and comes back. The tests of the test backend that look through the feed come with step 13.
13. **The feed route** (R2 to R6, R15, and the contract tests of the feed). The route joins the route table, `bank-api` serves it, and the landed version becomes `0.2.0`, in `Channels` and in `docs/contracts/README.md` (CH1 R16). The red commit has the contract tests, and the tests of the test backend that look through the feed. They fail on `404`, `unknownRoute`. This is the commit after which the description and the code agree (CH1 R28).
14. **Against a bank that is already running** (R35). No red: the test is shown to be skipped without each variable, and to assert, by one expected value changed and not committed, against the bank of the steps shown by hand.
15. **Wiring: how to work** (R38, R39). The root `README.md`, and the seven steps shown by hand.

Packages used: none new. `Channels` declares none, and reads and writes base 64 with the base class library.

CH3 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.2.0`, the changelog, the five examples of `listEntries`, and "Described". "Landed" stays `0.1.0`. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Corporate customer id" and "Test backend". Changed rows: "Corporate customer", "Credential", "Cursor", "Return", "Stand-in credential" and "Reference consumer". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, rows 4, 6, 18 and 19: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Before this spec is accepted | This spec | "What was found while this spec was written": the names of ISO's elements, as held against ISO's schema. |
| When this spec is accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 2: the corporate customer's record and the accounts it may use are built by CH3, and the credential stays CH7's. Points 36 and 40: the form of a cursor, and when one is unknown, as built. "What is left open": a page carries the time of the last check that agreed; the reference consumer is built. |
| When this spec is accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 49: the direction of an entry is the second field that holds ISO's codes. Point 52: the greatest length of a cursor is 200. Point 67: the contract tests start both hosts, set the bank up through operator routes, and reach a backend's state through the test backend. "What is left open": the time of the last check that agreed; the reference consumer. |
| When this spec is accepted | [../roadmaps/README.md](../roadmaps/README.md) | Section 7, question 2: decided. |
| When this spec is accepted | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the rows on the balance of a page, the incremental pull, the two kinds of line, the value date, and the classes of failure name what the contract now has. |
| When this spec is accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | The tracking table, and "Current work". |
| Before step 1 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | Test list, R16, R25 and R28: the test that the description has no operation goes, and the proofs stand on any description (R37). |
| Step 4 | `docs/operator-routes.md` | The two routes of R12. |
| Step 5 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | "It leaves these to later items", and R25: a route is given the credential's name and the query, and may give back an error (R13, R14). |
| Step 7 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R43, and the table `channels.Feed`: the time of the last check that agreed (R26). |
| Step 12 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | R27 and R29: the bank under test, and one run for each backend (R29, R36). |
| Step 13 | `docs/contracts/README.md` | "Landed" is `0.2.0`. |
| Step 15 | Root `README.md` | What R39 lists. |
| When CH3 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
