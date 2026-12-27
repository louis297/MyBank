---
title: "CH: Channel layer"
status: note
language: en
created: 2026-12-21
updated: 2026-12-27
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/consumers/mywealth.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/contracts/README.md
---

# CH: Channel layer

**Closed on 2026-12-24.** Every item has landed, CH1 to CH11, the closing demo (section 3) has been shown, and the next roadmap is the Core ledger (CL).

The second roadmap after bootstrap. It builds the part of the bank that outlasts every core: the outward contract, the channel store, the payments module and the backend port, with Fineract as the first backend behind them. At its end a corporate customer's system can pull the statement feed of its accounts and pay out of them, and nothing it holds will change when MG and CO put the new core behind the same contract.

In section 7, a row marked "Open" is a choice made in the spec the row names, and the suggestion in such a row is only a suggestion.

## 1. Assessment

**Is this one piece of work?** Yes. Everything here is what a corporate customer's system sees of the bank, and what stands between that and a core. It ends in one demonstration (section 3). It is large: eleven items, of which the last, CH11, is not waited for (section 7, row 31). It is the first roadmap with business code under `src/`, the first with a table, the first with a route, and the first in which the bank itself talks to a system it does not control.

**Does it need a new ADR first?** No (section 7, row 1). ADR 0005 and ADR 0006 were written for this roadmap, and the other four foundation ADRs each say what they leave to it. What they left open about Fineract, LG6 has since verified.

| Settled | Where |
|---|---|
| Where the backend port lives, who uses it, what it carries, and that nothing spans it. | ADR 0001 points 29 to 32 |
| The two hosts and what each runs: routes in `bank-api`, intake and the sending of payments in `bank-worker`. | ADR 0001 points 23 to 26 |
| One module schema for each module, no transaction across two, and work that crosses to another system done in steps that are safe to repeat. | ADR 0001 points 33 to 36; ADR 0002 points 38 to 42 |
| Append-only tables are kept so by the database. | ADR 0002 point 13 |
| The channel layer and the payments module keep no business date. Every date they pass on is the backend's. | ADR 0003 points 16 to 19 |
| The money type, what happens to an amount with too many decimal places, and how an amount is written on the wire. | ADR 0004 points 6, 16 and 34 to 38 |
| Which module keeps which record; the four ids; the feed, intake, the backend balance check, the serving limit, the stopped feed, the cursor, the idempotency record. | ADR 0005 points 1 to 50 |
| The form of the contract, its version, what may change, HTTP, results and errors, names and values, how the contract tests keep it. | ADR 0006 points 1 to 70 |

| Left to | What | By |
|---|---|---|
| CH1 | The frame of the contract description, the header that carries the version, the stand-in for a credential, the tool that checks a response, how an account is named, which characters a text may hold. | ADR 0006 points 12, 62 and 70, and "What is left open" |
| CH2 | `Currency` and `Money`. The fields of a statement entry and the reading side of the backend port. Which accounts have a feed and how one starts. The entry that corrects a fault of the store. How an alert is raised. | ADR 0004 point 42; ADR 0005 points 9, 16 and 59, and "What is left open" |
| CH2, now CH9 (section 7, row 3) | How the Fineract adapter finds an undoing, keeps its position safe, gets one consistent picture, and learns Fineract's business date. The hosts' configuration for Fineract, and the business date in a health check. | ADR 0005, "What is left open"; ADR 0003 point 41 and "What is left open"; ADR 0001 point 43 |
| CH3 | The size of a page, the form and greatest length of a cursor, and whether a page says when the feed last agreed with the backend. | ADR 0005, "What is left open"; ADR 0006 point 52 |
| CH4 | The fields that "the same content" compares. The booking side of the backend port, and how the Fineract adapter carries a booking reference. How long an instruction may stay without an answer. The reasons of a rejection. | ADR 0005 points 46 to 48; ADR 0003 point 35 |
| CH4 to CH6 | The states of a payment instruction and the rules of clearing. Calendars of working days. | ADR 0005, Context; ADR 0003 point 15 |
| CH7 | The mechanism of a credential. What the bank reports about its feeds and its backend. | ADR 0006 points 62 to 66; ADR 0005, "What is left open" |
| CH8 | The end-of-day statement as camt.053 XML. | ADR 0006, Context |

One direction was settled nowhere when this roadmap was written, and more than one roadmap relies on it: operator routes. ADR 0001 point 23 says that a spec may add one, and ADR 0006 point 3 says that none is part of the outward contract. [ADR 0007](../adr/0007-operator-routes.md) now says how one is named, where it is served, who may call it, and where its code lives. CH2 adds the first, and CH5 needs several (section 7, row 2).

**What LG taught.** The map of roadmaps listed CH's items before Fineract had been looked at. This is what has been learned since, and what it changes here.

| Learned | Where | What it changes |
|---|---|---|
| An undo marks a transaction in place and adds none. Fineract's journal only grows, and shows an undoing as new journal entries. | LG6 R33, R34, R62 | The adapter cannot find an undoing by reading the transactions after a position. The journal is the first candidate for where it reads history (section 7, row 14). |
| A change dated before an interest posting makes Fineract reverse that posting and make it anew, with new ids and perhaps another amount. | LG6 R35 | One change in Fineract can be several items of activity: an undoing and a new movement for each posting that was made anew. |
| Ids, dates and running balances have three orders. No transaction was seen to become visible after one with a higher id, which is not proof. | LG6 R20, R27, R52, R63 | The intake position needs more than "the highest id read". |
| One response is not one picture, and a running balance is not a balance. | LG6 R51, R61, R64 | The adapter takes the balance from the account's summary, and has to show that the activity and the balance it hands over agree. |
| A hold is listed among an account's transactions, lowers the running balance, and has no journal entry. | LG6 R40, R41 | A hold and its release are not activity (ADR 0005 point 27). The adapter leaves them out, wherever it reads. |
| The external id of a savings transaction is unique for good, an undone one included, and a transaction is read by it through its account. | LG6 R24 to R26, R56 | The booking reference travels as the external id. A booking whose outcome is unknown is looked for before it is asked again. |
| An `Idempotency-Key` remembers a refusal, and is kept with the kind of request, not with the account. | LG6 R28 to R30, R57 | A key is a poor carrier for a debit that may be refused for lack of money (section 7, row 20). |
| The HTTP status does not say what happened. A conflict of concurrent writes has booked nothing. | LG6 R9, R10, R59 | The port's three outcomes (booked, refused for a business reason, try again later) come from Fineract's error codes. |
| Every deposit and withdrawal books against the GL account `Settlement`. A transfer between accounts is refused, and would keep no external id. | LG6 R41, R45, R50; LG2 R3 | Every booking the bank asks of Fineract is one movement on one account. Nothing in CH is a transfer in Fineract. |
| The generator's transactions carry a generator reference as their external id, and the checks of LG6 carry `CHK-` ids. | LG3; LG6 R4 | An external id is not always a booking reference. The adapter has to tell the bank's own from the rest (CH4). |
| Fineract has no closing and takes a write on a closed date. Its business date moves only when the legacy tooling advances it, and nothing ties it to the real calendar. | LG4 R12, R13, R15; LG6 R11 | With Fineract behind it the bank is never refused because a day is closing. And a settlement window cannot be a time of day alone (section 7, row 22). |
| An amount with too many decimal places is rounded without a word. | LG6 R14, R58 | No amount reaches Fineract but through `Money`. |
| The baseline's corporate accounts hold 35 business dates of plain deposits, withdrawals and holds. None names a counterparty. The corporate products pay no interest. | LG3 R6, R12, R15; LG2 R7 | A feed's first entries have no counterparty and no end-to-end id, and the contract has to say which fields may be absent (section 7, row 18). |
| Once anything but the generator has written to Fineract, it is not the baseline. | LG roadmap, principle 2 | Every run of the bank against a real Fineract starts from a baseline that was rebuilt or restored, and ends with a Fineract that is thrown away. |

**Are the prerequisites in place?** Yes, with one debt.

- LG is closed. The baseline is rebuilt by one command and restored from a backup.
- The six foundation ADRs are `accepted`. What CH finds wrong or unfinished in one is added under its "Amendments" (principle 10).
- The solution skeleton is there: the module projects, the hosts, the schema applicator, the test database and the architecture test.
- LG left three things (LG roadmap, section 7, row 19): behaviour checks that assert less than their rule, a `restore` that takes a manifest it should refuse, and a range of rules in an amendment of ADR 0005. Section 7, row 5 says when each is done.
- [../consumers/mywealth.md](../consumers/mywealth.md) was read from MyWealthV2 at commit `de70dfd8`. Before the CH1 spec is accepted, the user says whether that is still the commit to read.
- A machine that builds and tests CH needs the .NET SDK and Docker. A run against a real Fineract needs the legacy bank as well, with about 2 GB of memory more.

## 2. Starting point

- `Primitives`, `Backends.Port`, `Backends.Fineract`, `Payments` and `Channels` exist and are empty. `Platform` has not been created. The hosts compose no module: `bank-api` serves its health checks and nothing else, and `bank-worker` runs no work.
- The database has the module schemas `channels` and `payments`, with their roles, and no table. No project has a `DbContext`. The architecture test's check of who owns a table, and the script test that compares a model with the database, are not built: there has been nothing for them to read (ADR 0001 point 44, ADR 0002 point 31).
- `docs/contracts/` does not exist, and neither does `Contract.Tests`.
- Nothing in the bank's solution can reach Fineract. No host has a base URL or a credential for it, and no file outside `legacy/` may name a path into `legacy/` (SK1 R9).
- The legacy bank exists. Its baseline holds 35 business dates, from 2026-11-01 to 2026-12-05, and Fineract's business date is the day after. It has three corporate customers with six accounts, one in NZD and one in USD each, found in Fineract by their account numbers (LG2 R24, LG3 R6). Fineract's API listens at `14480`.
- What Fineract does is written down in LG6, rule by rule, and LG6 R54 to R64 say what a writer and a reader must keep.
- The glossary has the terms of statements, payments and the outward contract. This roadmap adds "operator route".

## 3. Goal

At the end, a corporate customer's system can do through the outward contract everything that [../consumers/mywealth.md](../consumers/mywealth.md) lists, against a bank whose core is Fineract. Nothing it is given names Fineract or comes from one of Fineract's ids.

**The closing demo.** On a machine with the .NET SDK and Docker. The legacy bank is the baseline, rebuilt or restored, and is running. The bank is started locally on an empty database, and is given Fineract's address and credential as configuration. An operator makes one corporate customer of the channel layer, with a credential and its two accounts. Every step a client takes goes through the outward contract, by hand.

1. **History.** Intake takes in what the baseline holds for the two accounts. Pulled from the start, page after page, the feed of the NZD account has one entry for each deposit and each withdrawal Fineract has for it, and none for a hold. The statement balance of the last page is the balance Fineract gives for the account. A pull with the last cursor gets an empty page with the same cursor and the same balance. A pull with an earlier cursor gets the same page as before.
2. **An inward payment.** An operator injects one for the NZD account, with a payer and a reference, and asks for a settlement window. A credit entry appears, with the payer's name and account and the reference as given.
3. **An outward payment.** The client sends a payment instruction and is answered accepted, with a payment id. A debit entry appears whose end-to-end id is the instruction id. The same instruction sent again gets the same answer, and Fineract holds one withdrawal for it. The same instruction id with another amount gets `instructionIdReused`. An instruction for more than the account holds is answered rejected, with a reason, and is answered so again when it is sent again. No entry appears for it.
4. **A returned outward payment.** An operator asks for a settlement window, which sends the payment of step 3, says that the payment comes back, and asks for a second window. A credit entry appears whose return of is the debit entry of step 3, with a return reason.
5. **A return of an inward payment.** The client returns the entry of step 2, naming its entry id and no payee. A debit entry appears whose return of is that entry. An operator then injects a second inward payment, asks for the settlement window that brings it, and recalls it, and a debit entry appears whose return of is the second credit entry.
6. **The other currency.** One inward and one outward payment on the USD account. Its feed and its balance are its own.
7. **The backend changes its history.** By hand, through Fineract's API, a deposit of the baseline is undone and a deposit is booked with a date three days back. The feed gains a debit entry whose return of is the entry of the undone deposit, and a new last entry with a value date in the past. Every page pulled before is the same when it is pulled again.
8. **The business date moves.** The legacy tooling advances Fineract by one day while the bank runs. Both hosts report the new business date. A payment instruction sent afterwards ends in an entry with the new booking date.
9. **The end-of-day statement.** For the business date that step 8 ended, the client asks for the NZD account's end-of-day statement and gets a camt.053 document that is valid under ISO 20022's schema. It holds the entries of that date, those of steps 2 to 7 among them, and its closing balance is a statement balance of the feed. Asked for again, it is the same document. For the business date that is still open the client gets an error and no part of a statement (section 7, row 28).
10. **The backend goes away.** Fineract is stopped. The feed is served as before, and a pull at its end gets an empty page, not an error. A payment instruction gets `unavailable`. The hosts report that the backend cannot be reached, and since when.
11. **The backend comes back.** Fineract is started. The instruction of step 10, sent again with the same instruction id, is answered accepted. Fineract holds one withdrawal for it, and its debit entry appears.
12. **The hosts stop and start.** Both hosts are stopped and started. The client goes on from the cursor it has.
13. **The sums.** Over everything that was pulled: no entry id occurs twice, the statement balance of each page is that of the page before plus the entries between, and the last statement balance of each account is the balance Fineract gives for it.
14. **The contract tests.** They pass, in CI, against the Fineract adapter with a stand-in for Fineract's API (ADR 0006 point 67), and no test needed a running Fineract. The version that `docs/contracts/README.md` gives as landed is the one every response carried.

A stopped feed is not staged by hand: with a Fineract that works and an adapter that reads it rightly, nothing makes the two balances differ. The contract tests show it, through the test hook of the stand-in.

The reference consumer (section 7, row 6) is run against the bank after each step that changes a feed, as CH3 R35 says. Each run stands by itself. It pulls each feed from the start to an empty page, asks again for every cursor that it held in that run, reads the end-of-day statements, and writes one line for each account. It sends nothing but `GET` requests, and keeps nothing from one run to the next. Its last run shows step 13, but for the balance that Fineract gives, which is compared by hand with the last balance on its line. Two things it cannot show, and they are shown by hand: that the pages pulled before step 7 are the same after it, and that a cursor kept from before step 12 goes on after it.

## 4. Principles

1. **The contract comes first.** A route or a wire shape changes in this order: the contract description, its examples, the version and the changelog, with the spec; then the contract tests, which fail; then the handler (ADR 0006 point 69).
2. **Nothing a client sees is Fineract's.** No id, no field, no text of an error, no order. Only `Backends.Fineract` knows a Fineract name or shape. The test is ADR 0001 point 12: deleting the Fineract adapter needs no change in `Channels` or `Payments`.
3. **The backend is another system, and may be slow or gone at any step.** Every flow that crosses the backend port is a list of steps, each in a transaction of its own and each safe to repeat (ADR 0002 point 38). A spec lists them, says what a stop after each one leaves, and has a test for each stop.
4. **An error is never an empty page, and a doubt is never served.** When the bank cannot answer, it says so. An entry goes out only when its feed has agreed with the backend at or after it (ADR 0005 point 29).
5. **A spec cites and does not repeat.** A rule names the ADR point it carries out and the LG6 rule it relies on. It adds what they leave out: fields, tables, routes, the test list.
6. **What the bank believes about Fineract is a rule of LG6.** When the adapter needs something of Fineract that LG6 does not say, the rule is added to LG6 in the same change, with its behaviour check or the reason it has none. Nothing is built on a guess.
7. **No automated test needs a running Fineract.** Intake is tested against canned activity in the port's terms. The adapter is tested against canned responses in the wire shape Fineract documents. The contract tests run against a stand-in for Fineract's API. A run against a real Fineract is opt-in and never part of CI (section 7, row 16).
8. **The bank is built and tested alone.** The consumer document is an input. No test needs MyWealth, and no code or document under `src/`, `tests/` or `docs/contracts/` names it.
9. **Nothing is built before it is needed.** `Platform`, `Money`, a table, a piece of scheduled work and an operator route each arrive with the item that first uses them. The outbox is not expected in CH at all (section 6).
10. **A mistake found in an ADR is put right by an amendment**, in the same change as the spec that found it.
11. **Below `1.0.0` the contract may change in any way, and every change is still a version.** Each contract change has a changelog entry that names its item (ADR 0006 points 12 and 15).
12. **The bank asks Fineract for bookings and for nothing else.** It opens no customer and no account there, moves no business date (ADR 0003 point 18), starts no job, and never writes to Fineract's database.

## 5. Items

CH1 to CH8 keep the numbers and the subjects that the ADRs name them by. CH9 is new: it is the part of CH2 that knows Fineract (section 7, row 3). CH10 and CH11 were added on 2026-12-23, when the first nine had landed and the whole was read once more against its documents (section 7, rows 30 and 31). The order is in section 8.

### CH1 The frame of the outward contract

- `docs/contracts/`: its `README.md`, and `v1/` with the contract description, the changelog and the examples (ADR 0006 points 8 to 10). How an example file is named. The contract starts at `0.1.0`.
- What every route shares, in the description: the error and the error kinds of ADR 0006 point 43, the object that holds an amount and its currency, the forms of ids, dates, instants and text, the rules for a client (ADR 0006 point 23), and how a credential is presented, as a stand-in (ADR 0006 point 62).
- The header that carries the contract version (ADR 0006 point 12; section 7, row 7).
- How an account is named in a path and in a body, and which characters a text may hold (section 7, row 9).
- What ADR 0006 says from memory about OpenAPI 3.1, RFC 9457 and ISO 20022 is checked against their texts, and the ADR is amended where it was wrong.
- `Contract.Tests`: the tests that need no running bank (the description is valid, every example is valid under it, every error kind has an example), and the frame of those that do: `bank-api` started as a process, and every response checked against the description. The tool that does the checking is chosen here.
- In `Channels` and `bank-api`: the first module composed in a host. What any request under `/v1/` gets before there is a route: `unauthenticated`, `unknownRoute`, `internalError`, each as a problem details body, with `Cache-Control: no-store` and the version header.
- Whether a check compares the description with the last landed version and finds a breaking change (section 7, row 8).
- No business route. Whether the frame needs a route of its own to be tested is section 7, row 10.

### CH2 The channel store, the backend port and intake

- `Currency`, `Money` and `BusinessDate` in `Primitives` (ADR 0004 point 42, ADR 0003 point 14).
- `Platform`, with its first content: a connection as a module login, the mapping of money to columns, and the running again of a use case that lost a deadlock (ADR 0002 points 24 and 42, ADR 0004 point 15).
- The first tables, in the `channels` module schema, and the first `DbContext`. With them: the architecture test's check of who owns a table (ADR 0002 point 33), the script test that compares a model with the database (ADR 0002 point 31, ADR 0004 point 40), and the test that a module login is refused an update or a delete of a statement entry.
- The reading side of the backend port, in `Backends.Port`: the activity after a position, in pages, each with the position after it; an item that is a movement or the undoing of one; what a movement carries; the balance that comes with the last page; the backend's business date; and how "cannot be reached" is told from an answer.
- The channel store: feeds, statement entries with their entry ids, sequence numbers and statement balances, source references, the intake position, the serving limit, and the result of every backend balance check.
- Intake, the first scheduled work in `bank-worker`: how often it runs, one run for a feed at a time, a page taken in whole or not at all, each piece of activity once, nothing skipped, an undoing and a back-dated movement as new last entries (ADR 0005 points 16 to 26).
- The backend balance check, the serving limit and the stopped feed (ADR 0005 points 27 to 31). How an alert is raised (section 7, row 13).
- How a feed is started, for which account and by whom (section 7, row 11). This may be the first operator route.
- The entry that corrects a fault of the store: what it would be, and whether it is built now (section 7, row 12).
- What a host does when it is given no backend. Until CH9 there is none to give it.
- All of it is tested against canned activity in the port's terms: a page that arrives twice, a run stopped after each step, an undoing, a back-dated movement, an item that cannot be taken in, a balance that differs (ADR 0005 point 58). Nothing in this item knows Fineract.

### CH9 The Fineract adapter: reading

- The hosts' configuration for Fineract: its base URL, its tenant and a credential. None enters git (ADR 0001 point 43). How a local run is given them without a path into `legacy/` (section 7, row 17). Which backend is behind the port is configuration (ADR 0001 point 28).
- The adapter's own client for Fineract's API, in `Backends.Fineract`. It shares no code with the legacy tooling (ADR 0001 point 48). It tells a refusal from a failure by Fineract's error code (LG6 R9), and reads a number as a decimal from its text (ADR 0004 point 38, LG6 R13).
- An account is found by its account number, which Fineract holds as the account's external id (LG2 R24).
- Fineract's history as activity that only grows (ADR 0005 point 22): where it is read from, in which order, and what the intake position is. How an undoing is found, and a posting made anew. What is not activity: a hold, a release, an interest posting of zero (section 7, row 14).
- One consistent picture of the activity and the balance (ADR 0005 point 28).
- Fineract's business date, reported through the port, and by each host in its health check and its telemetry (ADR 0003 points 17 and 41).
- When Fineract "cannot be reached": the time limit of a request, and what the adapter does with a response it cannot read.
- The canned responses, and the stand-in for Fineract's API that the contract tests run against (section 7, row 15).
- The opt-in checks against a real legacy bank. In this item they only read: the feeds of the six corporate accounts are taken in from the baseline, and each ends at the balance Fineract gives (section 7, row 16).
- With this item the bank meets a real Fineract for the first time: started locally beside the legacy bank, it takes in the history of an account. What the legacy tooling may still do to a legacy bank that the bank writes to is section 7, row 29.

### CH3 The statement feed

- The contract change: the route of the feed, and the page with its entries, its cursor, whether there is more, and the statement balance as at the cursor. Every field of an entry, with the ISO 20022 element it is taken from or the note that it is the bank's own. Which fields are always present, and which kinds an entry has (section 7, rows 18 and 19). Which enumerations are open. The size of a page, and the form and greatest length of a cursor.
- The corporate customer as the channel layer knows it, and the accounts it may use: the record that says whose feed is whose (section 7, row 4). `unknownAccount` for an account that is not there and for one that is another's (ADR 0006 point 65).
- The handler, in `Channels`, answered from the `channels` module schema alone (ADR 0005 point 11): a page, an empty page, `feedStopped`, `unknownCursor`, and the same entries for the same cursor (ADR 0005 points 32 to 41).
- The contract tests of the behaviour a consumer relies on, as far as the feed goes (ADR 0005 point 58), and the test hooks that put a backend into a state: a feed stopped, the backend out of reach.
- The reference consumer, if it is built (section 7, row 6).
- For each need in sections 2 to 4 and 6 of [../consumers/mywealth.md](../consumers/mywealth.md): the field or the rule that meets it, or the reason it is left to the consumer's adapter.

### CH4 Payment instructions

- The contract change: the route that takes a payment instruction, its fields, the answer accepted or rejected, the reasons of a rejection, and `instructionIdReused`.
- The first tables in the `payments` module schema: what was received, the payment id, the answer, the booking references, and the state of an instruction. What was received and what was answered are append-only (ADR 0005 point 50).
- The booking side of the backend port: a debit or a credit of one account, under a booking reference, with three outcomes: booked, refused for a business reason, or try again later (ADR 0003 point 35). One booking for one booking reference, however often it is asked (ADR 0005 point 47).
- The Fineract adapter's booking: a withdrawal or a deposit that carries the booking reference (section 7, row 20). A booking with no answer is looked for before it is sent again (LG6 R56). A conflict is sent again (LG6 R59). The form of a booking reference, so that the adapter tells the bank's own from a generator reference and from anything else found in the same field.
- The answer, given in the request (ADR 0005 point 48): the steps, a stop after each, two requests at once, and what "the same content" compares (ADR 0005 point 46).
- In `bank-worker`: an instruction left without an answer is brought to one. After how long.
- Intake asks the payments module what it knows of a booking reference and copies it onto the entry: the end-to-end id, the counterparty, the reference (ADR 0005 point 25). A booking reference the payments module does not know stops the feed (ADR 0005 point 21).
- Which checks of a payee the bank makes, and which reasons a rejection can have (section 7, row 21).
- After this item an accepted instruction is debited and has its debit entry. It goes nowhere yet: that is CH5.

### CH5 Simulated clearing

- The states of a payment after it was accepted, kept apart from what was received and answered (ADR 0005 point 50).
- Settlement windows, the calendar of working days, and what makes a window happen (section 7, row 22).
- An inward payment injected by an operator: the payer's name and full account number and the reference, kept by the payments module; a credit booked under a booking reference; an entry that carries them.
- A returned outward payment: who decides that a payment comes back, the credit that is booked, and the entry whose return of is the payment's debit entry, with a return reason from ISO 20022's code set (ADR 0006 point 49).
- A payee whose account is at this bank (section 7, row 23).
- What a settlement books in the backend, if anything, beyond the movements on customers' accounts (section 7, row 24).
- The operator routes of clearing.
- The contract change, if the entry of CH3 does not already have every field these entries need.

### CH6 Return of an inward payment, and recalls

- The contract change: the route by which a corporate customer returns an inward payment, naming the credit entry and no payee, with an instruction id.
- The channel layer finds the entry and tells the payments module which booking reference it carries. The payments module finds the payer (ADR 0005 point 4).
- The answer: accepted, or rejected because the entry is not an inward payment of this account, has been sent back already, or the account does not hold the money. Whether a part may be returned (section 7, row 25).
- The debit entry, whose return of is the credit entry.
- A recall: a debit that an operator injects at the request of the payer's bank, with the same return of. What happens when the money is no longer there, or the customer has already returned the payment.
- The idempotency record, as for a payment instruction (ADR 0005 point 44).

### CH7 Credentials, and what the bank reports

- The mechanism of a credential (section 7, row 26), in place of the stand-in of CH1, by a contract change (ADR 0006 points 62 to 66).
- Issuing, replacing and withdrawing a credential: the bank's own work, by an operator, off the contract. Replacing one changes nothing that a client holds (ADR 0005 point 42).
- How the bank keeps what it needs to check a credential. No secret enters git, a log or an error.
- What the bank reports, in its health checks and its telemetry: whether the backend can be reached and when it last answered; for each feed, whether it is stopped and when its check last agreed.
- After this item the user may declare `1.0.0`. The suggestion is to wait for CH10 (section 7, row 27).

### CH8 The end-of-day statement as camt.053

- The contract change: a route that gives one account's statement for one business date, as a camt.053 XML document, built from the channel store alone.
- What the statement of a business date holds, when an entry with an earlier value date can still arrive, and from when a statement is given (section 7, row 28).
- The mapping from each field of an entry to its camt.053 element is in the contract description already (ADR 0006 point 47). This item turns a balance's sign into ISO's indicator.
- The closing demo shows it in step 9.

### CH10 What a backend refuses, and what an operator can see and put right

CH closes after this item. Two of its parts change what a client is told, so it comes before `1.0.0`.

- **More that the backend port can refuse.** Today a booking is refused for one reason, that the account does not hold the money. A booking on an account that is closed or blocked, on an account the backend does not have, or in another currency than the account's is answered "try again later", and is asked for again for good (CH4 R37 and R39; CH5, "What these rules do not see"). The port gets a refusal for each of these, for a debit and for a credit. The Fineract adapter tells them by Fineract's error codes, and LG6 gains a rule, with its check, for each code it does not have yet (principle 6).
- **The contract change that follows.** The `rejectionReason` of a payment instruction and of a return instruction for each of them. The set is open, and the spec chooses the codes from ISO 20022's external code set. `AC04` or `AC05` for a closed account and `AC06` for a blocked one are the candidates.
- **An end for an inward payment that can never be booked.** A credit that the backend refuses for good gives its clearing booking a state in which it ends, so that its settlement window settles and `payments:waiting` is healthy again. The operator is told which payment it was, and why. What this means for the credit of a returned outward payment is part of the spec: that money is the customer's.
- **What an operator can read.** Which feeds there are, which are stopped, since when and why; which payments, inward payments and recalls wait, since when, and what the backend last said; which corporate customers there are, and which accounts each may use. Today `/health` gives numbers, and the rest is in the log or in the database. Each is a read by an operator route (ADR 0007).
- **What an operator can put right.** A feed that was started in the wrong currency can never start again and never be removed (CH2 R28), and an account that was given to the wrong corporate customer stays with it (CH3 R8). The spec says how each is withdrawn, as a new record and not as a change to an old one, and what a client sees that had read the feed. Whether the correcting entry of CH2 R51 is built now is the spec's to decide.
- **A check for breaking changes** of the contract description (section 7, row 8), so that it is there when `1.0.0` is declared.
- **A business date that jumps.** When the backend's business date moves on by more than a few days at once, the next check that agrees ends every date before it, for good (CH8, "What these rules do not see"). An alert is raised instead, and no date ends until an operator has said that the move is right. How many days are too many is the spec's to say. The first business date that a feed meets is not a jump.

### CH11 Work that holds up other work, and small corrections

CH does not wait for this item. What is not done of it when CH closes is taken over by the roadmap that opens next (section 7, row 31).

- **A slow feed holds up the others.** A tick of intake ends when the last of its runs has ended, and the next begins one interval after that (CH2 R32). So one feed for which the backend answers slowly, or whose history is read from the start again, makes every other feed late by as much.
- **A hundred that never end hold up the rest.** A tick of completion takes the 100 instructions, and the 100 recalls, that wait longest, and a tick of clearing the 100 credits. When 100 can never be answered, nothing after them is taken up (CH4 and CH5, "What these rules do not see"). CH10 makes this rarer and does not end it.
- **Five small corrections.**
  1. An amount that a client sends with very many zeros at its end is longer than the 21 characters that the description allows. The bank reads the zeros as nothing and takes the instruction all the same.
  2. A path parameter is decoded twice: once by the server and once by the frame that looks for the route. A text such as `%2541` is read as `A`, and not as `%41`. Both frames do so.
  3. A path with empty segments, such as `//v1//accounts/…`, is served as if they were not there, and so is a method in lower case. The description has neither.
  4. The row of state of a return debit is brought to its end by a write that does not look at the state it changes from. The locks above it keep two writers apart. Clearing names, in every write of a state, the state that it changes from (CH5 R13), and this write should too.
  5. When `bank-worker` dies just after the transaction that stops a feed, the alert of CH2 R46 is not raised: the next run finds the feed stopped for the same reason and says nothing. `/health` still shows it.
- **Three things that belong elsewhere**, named here so that nobody looks for them in CH:
  - a limit on how often a client may call: when one is needed (ADR 0006 point 44);
  - where TLS ends: CO1;
  - a route for the status of one payment: a later candidate ([../overview.md](../overview.md), section 7).

## 6. Not doing

| Left out | Where it goes |
|---|---|
| The new core as a backend, and `Backends.NewCore` | MG1. The contract tests then run against both. |
| MyWealth's adapter for this bank, and any run with MyWealth | MyWealth's own repository ([README.md](README.md), section 6). |
| Opening a customer or an account in a backend | Not on the backend port. The corporate accounts are the generator's (LG3 R6). The new core opens its own in CL2. |
| A hold for a payment | Never: an accepted instruction is debited at once (ADR 0005 point 48). A hold in Fineract is not activity. |
| A route for a balance, an available balance or the status of a payment | Not planned. The balance comes with each page, and a payment's outcome with the feed. A status query is a later candidate ([../overview.md](../overview.md), section 7). |
| A push to a consumer | Never on this contract (ADR 0006 point 29). A later candidate as a contract of its own. |
| A real clearing house, New Zealand's file formats, Confirmation of Payee | Later candidates ([../overview.md](../overview.md), section 7). |
| Foreign exchange | Out of scope. A payment is in the currency of its account. |
| Interest and tax on a corporate customer's account under RWT | PE ([README.md](README.md), section 7, question 5), where the user decided on 2026-12-26 for two entries, the interest and the tax. The corporate products of the legacy bank pay no interest. Where Fineract posts interest or tax to an account that has a feed, CH shows what Fineract booked. |
| Internal events and the outbox | The first item that needs one (ADR 0001 point 41). None in CH is expected to: `Channels` calls `Payments`, and both call the port. |
| Dirty data, and undone or back-dated transactions in the baseline | MG6. CH's tests make their own as canned activity, and the closing demo makes two by hand. |
| A change to the legacy tooling | None but the debt of section 7, row 5, and a rule added to LG6 with its check (principle 6). |
| A limit on how often a client may call | When one is needed (ADR 0006 point 44). |
| The base URL on the VPS, where TLS ends, container images of the hosts | CO1. |
| Moving the two stores in a migration, and the change of backend | CO2. |
| Routing by account | CX2. |
| An operator console | A later candidate. Operator routes are called by hand ([../overview.md](../overview.md), section 7). |
| A second major version of the contract | When a breaking change is needed after `1.0.0`. |

## 7. Decisions and questions

| # | Topic | State |
|---|---|---|
| 1 | **No new ADR is written before CH.** The roadmap is written first. ADR 0005 and ADR 0006 are its ground, and what they leave open they leave to an item by name (section 1). | Decided 2026-12-21. |
| 2 | **Operator routes.** How one is named and described, who may call it locally and on the VPS, which project holds its code, how a request that needs `bank-worker` reaches it (ADR 0001 point 25), and whether a repeat is harmless. CH2, CH5, CH6 and CH7 need them, and so will CL1, PE3 and CO1. That is a rule for more than one roadmap, so it is an ADR and not a rule of the first spec that meets it. It is written before the first spec that adds an operator route is accepted: CH2's, or CH5's if CH2 starts a feed another way. CH1 needs none. | Decided 2026-12-21: an ADR. An amendment of ADR 0001 point 23, made by the first spec to meet it, was the other way. The CH2 spec starts a feed by an operator route (CH2 R28), so the ADR came before the CH2 spec was accepted: [ADR 0007](../adr/0007-operator-routes.md), accepted 2026-12-22. |
| 3 | **The items.** CH1 to CH8 are the items of the map, with the numbers the ADRs and the consumer document name them by. CH2 is cut in two. The store, the port and intake know nothing of Fineract and are tested against canned activity. The adapter's reading is another kind of work, tested against canned responses and against LG6's rules. The new item is CH9, so that no number moves. Where a document written before this roadmap leaves something of the Fineract adapter's reading, of the hosts' configuration for Fineract, or of the business date in a health check to CH2, it is CH9's. The Fineract adapter's booking stays in CH4. | Decided 2026-12-21. The amendments that say so are made with the CH9 spec (section 9). |
| 4 | **Where the corporate customer's record is built.** ADR 0005 point 2 leaves the corporate customer, its credential and the accounts it may use to CH7. The feed needs to know whose account is whose, and a payment instruction needs the channel layer's id for the corporate customer (ADR 0005 point 3). So CH3 builds the record and binds the stand-in credential to it. CH7 changes how a credential is presented and checked, and adds issuing, replacing and withdrawing. | Decided 2026-12-21. ADR 0005 is amended with the CH3 spec. In the CH3 spec: the record is a corporate customer id that an operator gives, an account that has a feed is given to one corporate customer, once, and a stand-in credential belongs to the corporate customer whose id is its name (CH3 R7 to R12). |
| 5 | **What LG left** (LG roadmap, section 7, row 19). (a) The behaviour checks that assert less than their rule are made whole, and (b) `restore` refuses a manifest that names a dump twice. Both are changes under `legacy/`, made under the LG specs as they stand, test-first, and run once against a real Fineract. They are done before the CH9 spec is accepted, because CH9 is where the bank first relies on them. (c) The Fineract adapter is bound by LG6 R54 to R64, and R65 is for MG8: the CH9 and CH4 specs cite the rules themselves. | Decided 2026-12-21. (a) and (b) were done on 2026-12-22. |
| 6 | **The reference consumer** ([README.md](README.md), section 7, question 2). Suggestion: build it in CH3, as code of `Contract.Tests`. It pulls by cursor, keeps every entry, never parses a cursor, sends an instruction again with the same id, and checks what a consumer relies on. The contract tests of ADR 0005 point 58 are then written with it, and the closing demo runs it from step 1 to step 12. CO4 and CX need it in any case. | Decided in the CH3 spec: built, as suggested, as a class of `Contract.Tests`. Every contract test that pulls a feed pulls through it, and one test runs it against a bank that is already running, when three environment variables say so (CH3 R34 and R35). CH4 adds the sending of instructions. That run reads each feed from its start and keeps no cursor for the next, so section 3 says what of the closing demo is shown by hand. |
| 7 | **CH1's small choices.** The name of the version header: suggestion, `MyBank-Contract-Version`. The stand-in for a credential: suggestion, a secret in the `Authorization` header with the scheme `Bearer`, which keeps ADR 0006 point 64. How an example file is named. The tool that checks a response against an OpenAPI 3.1 description. | Decided in the CH1 spec: the header is `MyBank-Contract-Version` (CH1 R17); the stand-in is a secret under the scheme `Bearer`, held in the configuration of `bank-api` (CH1 R19 and R20); an example is named by its route's `operationId` and a case, or by its error kind (CH1 R10); the tools are `Microsoft.OpenApi.YamlReader` and `LateApexEarlySpeed.Json.Schema` (CH1 R26). |
| 8 | **A check for breaking changes** (ADR 0006, "What is left open"). Suggestion: CH1 adds one that compares the description with that of the last landed version. Below `1.0.0` it reports and does not fail. | Decided in the CH1 spec: not in CH1. Below `1.0.0` a breaking change is allowed, and before CH3 there is no landed version to compare with. The item that takes the contract to `1.0.0` builds the check, or says why not. Decided 2026-12-23: CH10 builds it. It compares the description with a copy of the landed one, which the folder keeps, and fails from a landed version of `1.0.0` on; below that it reports, as suggested (CH10 R35 to R38). |
| 9 | **How an account is named on the wire, and which characters a text may hold.** Suggestion: the account number in its one spelling, with hyphens, and no other spelling accepted. A name with a macron must pass. | Decided in the CH1 spec: as suggested, in the schemas `AccountNumber` and `Text` of the contract description (CH1 R8). A text holds any character of any script but a control character, a line or paragraph separator, U+FFFE and U+FFFF. |
| 10 | **Whether the frame has a route.** With no route, the contract tests of CH1 can show `unauthenticated` and `unknownRoute`, and no result at all. Suggestion: no route. A result is first shown by CH3. | Decided in the CH1 spec: no route (CH1 R27). |
| 11 | **Where a feed starts.** Suggestion: at the account's first activity, with a starting balance of zero, always. A feed that starts partway is not built (ADR 0005, "What is left open"). So the first entries of a corporate account's feed are the baseline's deposits and withdrawals. | Decided in the CH2 spec: as suggested (CH2 R27). A feed is started by an operator, through the operator route `POST /operator/channels/feeds`, and a repeat is harmless (CH2 R28 and R62). |
| 12 | **The entry that corrects a fault of the store** (ADR 0005 points 14 and 16). Suggestion: CH2 says what it would be and builds none. It is built when a fault needs one. | Decided in the CH2 spec: as suggested. An operator appends one, to a stopped feed, with a reason (CH2 R51). Not built by CH10 either: no fault that needs one has been met (CH10 R30). |
| 13 | **How an alert is raised.** Suggestion: a log entry and a metric when a feed stops, and the host's health check degraded while one is stopped. No message is sent to anyone. CH7 adds what the bank reports for each feed. | Decided in the CH2 spec: as suggested. The log entry is of level `Error`, the metric is the counter `mybank.channels.feed.stops`, and the check is `channels:feeds`, with the new status `degraded`, under which `/health` still answers `200` (CH2 R46 and R47). |
| 14 | **How the adapter reads Fineract's history.** Three things at once: how an undoing is found, what the intake position is, and how the activity and the balance are one picture. Suggestion: read the journal entries of the GL account `Customer deposits`, which only grows, shows an undoing as new entries and has nothing for a hold (LG6 R34, R41), and name each entry's transaction for the rest. The other way is the list of transactions, read again from the start on every run. Either way the spec says what keeps the position safe against an entry that is numbered early and seen late (LG6 R52), and the backend balance check catches what was missed. | Decided in the CH9 spec: the journal, as suggested. The adapter reads the journal entries that name the account on the GL account its product names, in the order of their ids, and an undoing is an entry on the other side (CH9 R14 to R17). The position is a place in that list and the id of the entry there. Every read begins at that entry, and when it is no longer at its place the journal is read again from its start, which intake's "each piece of activity once" makes harmless (CH9 R20 to R22). The balance is read between two looks at the end of the journal (CH9 R23). LG6 gains R67 and R68, each with a behaviour check, before the spec is accepted (CH9 R43). |
| 15 | **The stand-in for Fineract's API.** The contract tests follow a payment from the instruction to its entry, so a stand-in that only plays back responses is not enough: it has to hold accounts and transactions, and answer as Fineract does. Each thing it does is tied to a rule of LG6. It lives under `tests/`, shares nothing with the stand-in of the legacy tooling's tests (ADR 0001 point 48), and has the test hooks of ADR 0006 point 67. | Decided in the CH9 spec: as said here. It is the library `FineractStandIn`, which references nothing under `src/`, and its own tests hold it to canned responses of a real Fineract (CH9 R31 to R34). CH4 adds the bookings. |
| 16 | **Runs against a real Fineract.** Suggestion: one environment variable of the bank's own names Fineract's address, as `MYBANK_LEGACY_TEST_FINERACT` does for the legacy tooling. With it set, the adapter's checks run against the legacy bank, and those that write need a second variable (LG6 R2). Without it they are skipped and say so. CI never sets it. Whether the contract tests can be run against a real Fineract as well is part of the same choice. | Decided in the CH9 spec: two variables, `MYBANK_TEST_FINERACT` for the base address and `MYBANK_TEST_FINERACT_PASSWORD`. A test that uses them is a legacy-bank check, and in CH9 it only reads (CH9 R36 to R38). The contract tests are not run against a real Fineract (CH9 R39). |
| 17 | **How a local run is given Fineract's address and credential.** The password is in the legacy tooling's local password store, outside the repository (LG1 R12 to R14), and the AppHost may not name a path into `legacy/`. Suggestion: two parameters of the AppHost, which a person fills once and Aspire keeps in its secrets store (SK3 R18). A bank user of Fineract's own, with fewer rights than the tooling's, is not made in CH: it would be reference data. | Decided in the CH9 spec: two parameters of the AppHost, `fineract-base-url` and `fineract-password`, asked for only when the AppHost is started with `--fineract`. Without the argument the bank starts with no backend (CH9 R40). |
| 18 | **What a page and an entry carry.** Whether a page gives the instant of the feed's last check that agreed. Suggestion: yes (ADR 0005, "What is left open"). Which fields of an entry are always present: an entry with no payment behind it has no counterparty, no reference and no end-to-end id, and the first consumer refuses a whole page for one entry it cannot read. | Decided in the CH3 spec: a page gives the instant, as `checkedDateTime`, which is of the feed at the time of the answer (CH3 R3 and R26). Six fields are on every entry: the entry id, the direction, the amount, the booking date, the value date and the kind. The end-to-end id, the counterparty, the reference, the return of and the return reason are there only when the bank knows them (CH3 R4). |
| 19 | **The kinds of an entry.** The first consumer knows an ordinary movement and interest. Fineract also books withholding tax, as a transaction of its own. Suggestion: the kind is an open enumeration with a value for tax, and the description says that a client treats a kind it does not know as a movement it cannot classify. | Decided in the CH3 spec: as suggested. The kinds are `ordinary`, `interest` and `tax`. The direction is closed and holds ISO's codes `CRDT` and `DBIT` (CH3 R5). |
| 20 | **How the Fineract adapter carries a booking reference.** Suggestion: as the external id alone, with a look by external id before any repeat (LG6 R25, R56). No `Idempotency-Key`: it would remember a refusal for lack of money that the payments module has to be free to record as the one answer (LG6 R30). | Decided in the CH4 spec: as suggested. The booking reference is `MB-` and 32 hexadecimal digits, carried as the external id alone, and the adapter looks for it before every write (CH4 R16, R35 and R36). It reads the reference back from the transaction, by one read for each deposit and withdrawal of a page (CH4 R40), for which LG6 gains R69, with its behaviour check, in the first step of the build (CH4 R42). A refusal is not remembered behind the port: the payments module's recorded answer is what remembers it, and one application lock keeps two from asking for the same booking at once (CH4 R20, R21 and R33). |
| 21 | **The checks of a payee, and the reasons of a rejection.** Whether the bank checks the form and the check digits of a payee's account number. `Payments` may not reference `Core.Accounts`, so a check would be code of its own or a type in `Primitives`. Which reasons there are, and whether they are ISO 20022's codes (ADR 0006 point 49). The first consumer knows five and treats any other as "refused". | Decided in the CH4 spec: the bank makes no check of a payee beyond the form of its name and its account as texts, and a payee that cannot be paid comes back through clearing, in CH5 (CH4 R11). The reason of a rejection is a code of ISO 20022's external code set for status reasons, an open set. CH4 gives one, `AM04`, when the account does not hold the money (CH4 R5). |
| 22 | **What makes a settlement window happen.** ADR 0003 point 12 makes a window a time of day in the bank's time zone. Fineract's business date is not on the real calendar (LG4 R13), so by the clock a day of the legacy bank could have no window, or many. Suggestion: a window is asked for by an operator while the backend's business date does not follow the real calendar, and happens at its time of day when it does. How the payments module knows which holds is part of the choice. | Decided in the CH5 spec: in CH a window happens when an operator asks for one, through an operator route, and `bank-worker` carries it out (CH5 R11 and R14). Nothing in CH happens at a time of day: with Fineract behind the bank no business date follows the real calendar. So the bank's time zone and a calendar of working days are not built, and the payments module does not have to know which holds. ADR 0003 point 12 stands for a backend on the real calendar: the first item that puts one behind the bank adds the window at a time of day, as a second asker of the same window, and says how the payments module learns which holds (CH5 R20). ADR 0003 is amended. |
| 23 | **A payee at this bank.** Suggestion: no path of its own. The payment goes through simulated clearing like any other, and clearing delivers it as an inward payment to the payee's account. Two corporate customers then pay each other with nothing new. | Decided in the CH5 spec: no path of its own, as suggested. The bank does not look at a payee's account, and simulated clearing delivers nothing by itself: what arrives on the payee's account is an inward payment that an operator injects (CH5 R7). The bank has no name for the payer of such a payment, and `Payments` cannot tell that a payee's account is at this bank. |
| 24 | **What settlement books in the backend.** In Fineract the other side of every deposit and withdrawal is the GL account `Settlement` (LG6 R41), so its balance is already what has gone into clearing less what has come out. Suggestion: a settlement books nothing more in CH. Whether the port needs a booking between GL accounts is then left to CL3 and MG1. | Decided in the CH5 spec: as suggested. A window asks the backend for the credits of what arrives, and for nothing else (CH5 R19). |
| 25 | **A return in part, and a recall that finds no money.** Suggestion: a return of an inward payment is for the whole amount, once. A recall that the account cannot cover is not booked, and the operator is told. | Decided in the CH6 spec: as suggested. An inward payment goes back in whole and at most once, by a return instruction of the corporate customer or by a recall, and a key of the database keeps it to once (CH6 R5 and R14). A recall is asked by an operator and answered in the request: when the account does not hold the money nothing is booked, and the operator is told `notCovered`, which is the bank's answer for good (CH6 R23 and R24). A recall of a payment that the customer has sent back is told `alreadyReturned`. Neither a return nor a recall waits for a settlement window. |
| 26 | **The mechanism of a credential.** OAuth2 client credentials, mutual TLS, or a secret that the client presents with each request ([../overview.md](../overview.md), section 4.3). Suggestion: decide with CO1 in view. Mutual TLS fixes where TLS ends, and OAuth2 makes the bank an issuer of tokens. | Decided in the CH7 spec: a secret that the client presents with each request, in the header `Authorization` with the scheme `Bearer`, as the stand-in was presented (CH7 R2). The bank makes the secret when an operator issues a credential for a corporate customer, gives it once, and keeps only its hash (CH7 R8 and R15). A credential does not expire: an operator withdraws it, which holds from the next request, and replaces one by issuing a second, of which a corporate customer may have one beside the first (CH7 R9, R12, R17 and R18). OAuth2 would put a token route on the contract that ADR 0006 does not allow, and mutual TLS would decide where TLS ends, which is CO1's, and end the plain local run. Operator credentials stay configuration. |
| 27 | **Version `1.0.0` of the outward contract.** Until it is declared a contract change may break a client, and from then on a breaking change needs a new major version (ADR 0006 points 15 to 17). The user declares it, not before CH7. Suggestion: when CH8 has landed, as the last contract change before the closing demo. CH8 is the first use of the mapping from each field of an entry to camt.053, and a field it finds wrong is put right at no cost below `1.0.0`. CH8 landed on 2026-12-23 and found none wrong. The suggestion is now: when CH10 has landed. It adds reasons to an open set, which would break nobody, and it builds the check that a declared version needs. | Open. The user decides. |
| 28 | **CH8, and the statement of a day.** CH8 is built in CH, and CH closes after it. One question is left to its spec. A statement of one business date is a served record, which never changes, and an entry with an earlier value date can arrive after the statement was served (ADR 0005 point 23). Suggestion: a statement holds the entries whose booking date is its date, whatever their value dates, as a bank's statement does. Fineract gives every transaction, and every undoing, the business date it had when it recorded it (LG6 R11, R34), so the entries of one booking date follow each other in the feed, and the statement's opening and closing balances are statement balances. A statement is given only for a date the backend has ended, once a backend balance check has agreed after that. Before then the request gets an error. The channel store then has to know which business date the backend had at a check: CH8 adds that, if no earlier item has. | Decided 2026-12-21: CH8 is built before CH closes. Decided in the CH8 spec, accepted on 2026-12-23: a statement holds the entries of one run of the feed, from the place where the date before ended to the place where its own date ends, and in every expected case these are the entries whose booking date is the date, as suggested (CH8 R9 and R15). It is decided by places in the feed and not by a search for a date, because the store may hold an entry whose booking date is earlier than that of the entry before it: such an entry is in the statement of the first date that had not ended when it came, and no statement changes (CH8 R18). A tick of intake asks the backend for its business date before it reads, the check keeps that date, and a check that agreed ends every date before it, a date with no entry too (CH8 R12 to R14). The statement of a date that has not ended gets the new error `statementNotReady`, or `feedStopped` while the feed is stopped, and a date before an account's first statement gets `unknownStatement` (CH8 R25). The result is an XML document, the one result of the contract that is not JSON (CH8 R3). |
| 29 | **The generator after the channel layer has written.** The generator plans a withdrawal against the balance its own plan gives (LG3 R11). After a payment has left a corporate account, `book` may ask Fineract for money that is not there. Suggestion: once the bank has written to a legacy bank, that legacy bank is advanced and not booked. The closing demo does so in step 8. | Decided in the CH9 spec: as suggested. In CH9 the bank only reads, so every verb of the tooling does what it did, and a baseline stays the baseline. From the bank's first write, in CH4, that legacy bank is advanced and never booked. Nothing in the tooling enforces it (CH9 R42). After a `rebuild` or a `restore` of the legacy bank, the bank's database is reset (CH9 R41). |
| 30 | **CH10 is added, and CH closes after it.** With all nine items landed, the code and the documents of CH were read against each other. The faults that were found are mended and the lines that were untrue are corrected. What was left are things that several specs leave to "the item that first needs it", and no item did: a refusal for an account that is closed, blocked or unknown, an end for an inward payment that cannot be booked, and what an operator can read and put right. MG and CO put another core behind the same port, so the port's refusals are better settled before MG builds on them. | Decided 2026-12-23. The closing demo is shown when CH10 has landed. The CH10 spec was accepted on 2026-12-23. |
| 31 | **CH11 is written down, and CH does not wait for it.** Nothing in the closing demo needs it, and at six feeds nothing it holds has been seen to go wrong. When CH closes, what is not done of it goes to the roadmap that opens next, by name. A limit on calls, TLS and the status of one payment are not its work: CH11 says where each belongs. | Decided 2026-12-23. The CH11 spec was accepted on 2026-12-24. |

## 8. Order and tracking

CH1, CH2, CH9, CH3, CH4, CH5, CH6, CH7, CH8, CH10. CH11 has no place in the order: CH closes with it or without it.

- CH1 and CH2 need nothing of each other. CH1 is placed first because every later item makes a contract change into its frame. The CH2 spec may be written while CH1 is built.
- CH9 needs CH2: it implements the port that CH2 defines.
- CH3 needs CH1 and CH2, and CH9 for its contract tests, which run against a backend.
- CH4 needs CH3 and CH9. CH5 needs CH4. CH6 needs CH5.
- CH7 needs only CH3 and could be built sooner. It is placed late because nothing before the closing demo needs more than the stand-in.
- CH8 needs only CH3. It is placed late: nothing else waits for it, and by then every kind of entry it has to write exists.
- CH10 needs CH4 to CH8: it changes what each of them does with a booking, a feed or a date that cannot go on.
- CH11 needs nothing of CH10. Its part on the hundred that never end is smaller once CH10 has landed.

Two things are not items and have a place in the order. The ADR on operator routes (section 7, row 2) is accepted before the first spec that adds an operator route: it is ADR 0007, accepted on 2026-12-22. The debt of row 5 was paid on 2026-12-22, before the CH9 spec was accepted, and the same change under `legacy/` added the two rules that the CH9 spec asks of LG6, R67 and R68, with their behaviour checks (CH9 R43).

A spec is written when the item before it is close to landed. The CH1 spec is written first.

| Item | Spec | State |
|---|---|---|
| CH1 The frame of the outward contract | [ch1-the-frame-of-the-outward-contract.md](../features/ch1-the-frame-of-the-outward-contract.md), `accepted` | Landed |
| CH2 The channel store, the backend port and intake | [ch2-the-channel-store-the-backend-port-and-intake.md](../features/ch2-the-channel-store-the-backend-port-and-intake.md), `accepted` | Landed |
| CH9 The Fineract adapter: reading | [ch9-the-fineract-adapter-reading.md](../features/ch9-the-fineract-adapter-reading.md), `accepted` | Landed |
| CH3 The statement feed | [ch3-the-statement-feed.md](../features/ch3-the-statement-feed.md), `accepted` | Landed |
| CH4 Payment instructions | [ch4-payment-instructions.md](../features/ch4-payment-instructions.md), `accepted` | Landed |
| CH5 Simulated clearing | [ch5-simulated-clearing.md](../features/ch5-simulated-clearing.md), `accepted` | Landed |
| CH6 Return of an inward payment, and recalls | [ch6-return-of-an-inward-payment-and-recalls.md](../features/ch6-return-of-an-inward-payment-and-recalls.md), `accepted` | Landed |
| CH7 Credentials, and what the bank reports | [ch7-credentials-and-what-the-bank-reports.md](../features/ch7-credentials-and-what-the-bank-reports.md), `accepted` | Landed |
| CH8 The end-of-day statement as camt.053 | [ch8-the-end-of-day-statement-as-camt-053.md](../features/ch8-the-end-of-day-statement-as-camt-053.md), `accepted` | Landed |
| CH10 What a backend refuses, and what an operator can see and put right | [ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md](../features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md), `accepted` | Landed |
| CH11 Work that holds up other work, and small corrections | [ch11-work-that-holds-up-other-work-and-small-corrections.md](../features/ch11-work-that-holds-up-other-work-and-small-corrections.md), `accepted`. CH did not wait for it | Landed |

States: not started, spec draft, spec accepted, landed.

CH closed on 2026-12-24, when its closing demo had been shown. Version `1.0.0` of the outward contract had not been declared (section 7, row 27).

## 9. Documents each item will change

A change to an `accepted` ADR is an amendment (principle 10). A contract change is the description, its examples, the version and the changelog together (ADR 0006 point 14).

| Item | Document | Change |
|---|---|---|
| Before CH2 | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), and [../adr/README.md](../adr/README.md) | Operator routes (section 7, row 2). Accepted on 2026-12-22, with the amendments its point 53 lists. |
| CH1 | `docs/contracts/` | Created: `README.md`, and `v1/` with the description at `0.1.0`, the changelog and the examples of the error kinds. |
| CH1 | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md) | Point 12: the header. Point 62: the stand-in. Point 67: the tool. "What is left open": what was said from memory, as checked; the characters of a text; how an account is named; the check for breaking changes. |
| CH1 | [../README.md](../README.md) | "Layout": `contracts/` is no longer empty. |
| CH2 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | Point 5, if `Platform` or the port needs a reference the table lacks. Point 44: the check of who owns a table, as built. |
| CH2 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | Points 31 and 33, where building the two checks shows them wrong or unfinished. |
| CH2 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md) | Point 42: `Currency` and `Money` are built by CH2. |
| CH2 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md) | Point 9: which accounts have a feed. "What is left open": where a feed starts, the correcting entry, how an alert is raised. |
| CH9 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md) | What they leave to CH2 about the Fineract adapter is CH9's (section 7, row 3). "What is left open": how the adapter learns the business date, finds an undoing, keeps its position safe and gets one picture, as built. |
| CH9 | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md) | Point 67: what the stand-in for Fineract's API is. |
| CH9 | [../features/lg6-verifying-fineracts-behaviour.md](../features/lg6-verifying-fineracts-behaviour.md) | A rule, with its check, for each thing the adapter needs of Fineract that LG6 lacks (principle 6). |
| CH9 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | Point 9: the check that Fineract's name stays in the adapter. Points 28 and 43: the settings that name a backend and Fineract, and the AppHost's argument. Point 46: the Fineract stand-in, a second library under `tests/`. |
| CH9 | [../features/sk3-hosts-and-the-local-run.md](../features/sk3-hosts-and-the-local-run.md), [../features/ch2-the-channel-store-the-backend-port-and-intake.md](../features/ch2-the-channel-store-the-backend-port-and-intake.md) | SK3 R7 and R10, CH2 R48 and R49: the hosts reference the adapter and are given a backend by configuration, and the health check `channels:backend` carries the business date. |
| CH3 | `docs/contracts/` | The feed: a new minor version. |
| CH3 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md) | Point 2: the corporate customer's record is built by CH3 (section 7, row 4). "What is left open": the instant of the last check that agreed; the reference consumer. |
| CH3 | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md) | Point 49: the direction of an entry holds ISO's codes. Point 52: the greatest length of a cursor. Point 67: the contract tests start both hosts and reach a backend's state through the test backend. "What is left open": the time of the last check that agreed; the reference consumer. |
| CH3 | [../features/ch1-the-frame-of-the-outward-contract.md](../features/ch1-the-frame-of-the-outward-contract.md), [../features/ch2-the-channel-store-the-backend-port-and-intake.md](../features/ch2-the-channel-store-the-backend-port-and-intake.md) | CH1 R25, R27, R29 and the test list: what a route is given and gives back, the bank under test, one run for each backend, and proofs that stand on any description. CH2 R43 and the table `channels.Feed`: the time of the last check that agreed. |
| CH3 | [../operator-routes.md](../operator-routes.md) | The two routes that make a corporate customer and give it an account. |
| CH3 | [README.md](README.md), [../glossary.md](../glossary.md) | Section 7, question 2, and the row "Reference consumer": decided. |
| CH3, CH4, CH5, CH6, CH7 | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8: each row whose answer the contract now gives. The document is changed only in what it says of the bank. |
| CH4 | `docs/contracts/` | Payment instructions: a new minor version. |
| CH4 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md) | "What is left open": how the adapter carries a booking reference. Point 46: what "the same content" compares. Point 47: a refusal is not remembered behind the port. Point 48: after how long `bank-worker` takes up an instruction with no answer. Points 21 and 50: more items that cannot be taken in, and the state of an instruction. |
| CH4 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md) | ADR 0003 point 35: the three answers of a booking. ADR 0004 points 11 and 36: the reading of an amount. ADR 0006 points 43, 49 and 50: the kinds first served, the reason of a rejection, and the payment id. |
| CH4 | [../features/lg6-verifying-fineracts-behaviour.md](../features/lg6-verifying-fineracts-behaviour.md) | R69: a transaction read by its id shows its external id, with its behaviour check (principle 6). |
| CH5 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md) | Point 12 and "What is left open": what makes a settlement window happen, and the calendar of working days (section 7, row 22). |
| CH5 | [../glossary.md](../glossary.md) | The rows "Settlement window", "Simulated clearing" and "Settlement account", as built. |
| CH5 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md) | ADR 0005 points 2, 21, 25, 48 and 50: what the payments module keeps of clearing, the states `sent` and `returned`, and one more item that cannot be taken in. ADR 0006 points 16 and 49: the return reason is served. ADR 0007 points 25, 31 and 34 to 36: the request id and the work for `bank-worker`, as first used. |
| CH5 | [../operator-routes.md](../operator-routes.md) | The four operator routes of the payments module. |
| CH5, CH6 | `docs/contracts/` | The fields of a return, and the route of CH6: new minor versions. |
| CH6 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md) | ADR 0005 points 2, 4, 44 to 46, 48 and 50: what the payments module keeps of a return instruction and of a recall, and the state of a debit that would send an inward payment back. ADR 0006 points 48 and 49: the fields of a return instruction, two more reasons of a rejection and two more return reasons. ADR 0007 points 23, 33 and 36: the first operator route that asks a backend. |
| CH6 | [../operator-routes.md](../operator-routes.md) | The route by which an operator recalls an inward payment. |
| CH7 | `docs/contracts/` | How a credential is presented. Then `1.0.0`, when the user declares it. |
| CH7 | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../overview.md](../overview.md) | Points 15, 17, 43, 62 and 66, and section 4.3: the mechanism, what a request gets whose credential could not be checked, and issuing, replacing and withdrawing. "Alternatives considered": OAuth2 client credentials and mutual TLS. |
| CH7 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md) | Point 2: what the channel store keeps of a credential. "What is left open": what the bank reports about its feeds. |
| CH7 | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md) | ADR 0007 points 17, 26, 31 and 39: the one response that holds a secret, and the repeat that is not given it again. ADR 0003 point 41: since when the backend has given no answer. |
| CH7 | [../operator-routes.md](../operator-routes.md) | The three routes that issue, list and withdraw credentials. |
| CH8 | `docs/contracts/`, [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md) | The statement's route, and what the ADR leaves open about camt.053. Points 26 and 33: one result is an XML document. Points 43 and 44: two more error kinds. Points 47, 56 and 67: the mapping as first used, the sign of a balance, and what a document is held to. |
| CH8 | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | ADR 0005 points 2, 22, 27 to 30 and 58: the statement day, the business date that a check keeps, what an adapter keeps of a booking date, and what a consumer relies on. ADR 0003 point 17: what the channel store records of the backend's business date. ADR 0001 point 46: `Testing` holds ISO's schema. |
| CH8 | [../features/ch1-the-frame-of-the-outward-contract.md](../features/ch1-the-frame-of-the-outward-contract.md), [../features/ch2-the-channel-store-the-backend-port-and-intake.md](../features/ch2-the-channel-store-the-backend-port-and-intake.md), [../features/ch3-the-statement-feed.md](../features/ch3-the-statement-feed.md), [../features/ch9-the-fineract-adapter-reading.md](../features/ch9-the-fineract-adapter-reading.md) | CH1 R6, R10, R23, R25 and R27: a result that is a document. CH2 R24, R26, R32, R34, R42 and R43: the business date of a tick, and the dates that a check ends. CH3 R13 and R33 to R35: a document from a route, its check, and the reference consumer. CH9 R25: what the adapter keeps of a booking date. |
| CH10 | `docs/contracts/` | More values of `rejectionReason`: version `0.8.0`. The landed description, `v1/openapi.landed.yaml`. |
| CH10 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md) | ADR 0003 points 17 and 35: which business dates the bank took as right, and what a refusal can say. ADR 0005 points 2, 9, 27 to 30, 48 and 50: how a feed and an account are withdrawn, the dates that are not ended after a jump, and how an inward payment ends that cannot be booked. ADR 0006 points 10 and 49 and "What is left open": the landed description, the reasons, and the check for breaking changes. ADR 0007 points 3, 31 and 37, as first used. |
| CH10 | [../features/lg6-verifying-fineracts-behaviour.md](../features/lg6-verifying-fineracts-behaviour.md) | A rule, with its check, for each refusal of Fineract that it lacks (principle 6). |
| CH10 | [../operator-routes.md](../operator-routes.md) | The reads, and the routes that withdraw. |
| CH11 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md) | ADR 0004 point 36: the greatest length of the text of an amount. ADR 0005 points 17, 30 and 48: the pace of a feed, who tells of a stop, and the rounds of waiting work. ADR 0006 points 19 and 30, and ADR 0007 point 25: four cases that the description never had are refused, with no version. |
| CH11 | The specs whose rules it changes | CH1 R21. CH2 R32, R46, R57 and R61. CH3 R13. CH4 R8, R11 and R24. CH5 R9 and R16. CH6 R14, R16, R24 and R27. CH8 R12. CH10 R32 and R33. Each is changed in the commit that makes its new text true. |
| Each item | [../README.md](../README.md), this file | "Current work", and the table of section 8, when a spec is accepted and when it lands. |
| Each item | `docs/contracts/README.md` | The version described and the version landed. |
| Each item | [../glossary.md](../glossary.md) | Any term a spec needs and the glossary lacks. |
| Closing | [../README.md](../README.md), [README.md](README.md), this file, the root `README.md` | CH is closed, and which roadmap is next. In this file, the first line of the text says when CH closed. |
