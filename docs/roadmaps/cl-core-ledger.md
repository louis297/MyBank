---
title: "CL: Core ledger"
status: note
language: en
created: 2026-12-24
updated: 2026-12-25
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/overview.md
  - docs/operator-routes.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
---

# CL: Core ledger

**Open since 2026-12-24.** This roadmap was written on the same day, before the closing demo of CH had been shown, and opened when CH had closed (section 7, row 1).

The third roadmap after bootstrap, and the first that builds the new core. It builds the books: the new core's business date, its GL and its posting engine, customers and accounts, postings to an account, back-dated postings, holds, account freezes and account states, and the two proofs that the books are whole, the trial balance and the comparison of the subledger with the GL. At its end the new core can keep accounts and record what happens on them. It pays no interest yet (PE), and it is not behind the channel layer (MG1).

In section 7, a row marked "Open" is a choice made in the spec the row names, or by the user, and the suggestion in such a row is only a suggestion.

## 1. Assessment

**Is this one piece of work?** Yes. Everything here is the new core's own books, in two projects, `Core.Ledger` and `Core.Accounts`, and one module schema, `core`. It ends in one demonstration (section 3). It is large: seven items. It is the first roadmap with a table in `core`, the first with a transaction that two projects share, and the first whose rules are the bank's own and not another system's: there is no Fineract to observe here and no consumer to satisfy, only the invariants of a ledger.

**Does it need a new ADR first?** Not before CL1. The foundation ADRs were written with this roadmap in view, and each says what it leaves to it. The shape of a posting, the rules of a value date and the way balances are kept are an ADR of their own, [ADR 0008](../adr/0008-postings-value-dates-and-balances.md), which was accepted on 2026-12-24, before the CL3 spec was written (section 7, row 2).

| Settled | Where |
|---|---|
| The new core is one module of several core projects, with one module schema and the ledger at the bottom. Only `Core.Ledger` writes a posting, and it refuses one only for a reason of bookkeeping. `Core.Accounts` decides whether a posting to an account is allowed, under an update lock on the account. | ADR 0001 points 16 to 19 |
| A table of `core` belongs to one core project. A transaction may span core projects, as one connection and one transaction. | ADR 0001 points 20 and 21; ADR 0002 point 24 |
| `Core.*` references nothing above it. Nothing but the new-core adapter, the hosts and the migration tool references `Core.*`. | ADR 0001 points 5, 7 and 8 |
| Domain code is kept apart by namespace, and a use case is tested against a database. | ADR 0001 points 13 to 15 |
| Append-only tables are kept so by the database. | ADR 0002 point 13 |
| A transaction is short and calls nothing outside. An update lock before a write that rests on a read. One order of locks. A use case that lost a lock is run again. | ADR 0002 points 38 to 42 |
| A read that needs one picture, such as the trial balance, is one statement or a `SNAPSHOT` transaction. | ADR 0002 point 40 |
| The new core's business date: who keeps it, its two states, the business date lock, the booking date that no caller passes in, the calendar modes, what is refused while a date is due or closing, its history. | ADR 0003 points 20 to 37 |
| How tests get a business date, and that a test which closes one asks for a fresh database. | ADR 0003 points 39 and 40 |
| `Currency` and `Money`, an amount's columns, that nothing converts, that the ledger takes only `Money`, and that no GL account exists for rounding differences. | ADR 0004 points 1 to 15, 22 and 32 |
| What an operator route is, where it is served, and what makes a repeat harmless. | ADR 0007 |

| Left to | What | By |
|---|---|---|
| CL1 | The business date, its two states, the calendar modes, and a close with no steps between its start and its finish. How the step that sets the first business date is run locally. How a close is asked for in fast-forward. The plumbing that carries one transaction across two core projects. | ADR 0003 points 24 and 38, and "What is left open"; ADR 0001 point 21 |
| CL1 | The new core's business date, its state and its calendar mode in each host's health check and telemetry. | ADR 0003 point 41 |
| CL2, CL3 | Which currencies the new core keeps accounts and GL balances in. | ADR 0004 point 4 |
| CL3 | The shape of a posting. Whether a GL account holds one currency or a balance for each. | ADR 0004, Context and "What is left open" |
| CL3, CL4 | The rules for a posting's value date. | ADR 0003 point 22 |
| CL3 | Whether settling through clearing needs a booking between GL accounts in the new core. | CH5 R19 |
| CL2 | The account number rules of the new core, with the bank and branch numbers of the legacy bank. | LG2 R22 |

**What LG and CH taught.** The map of roadmaps listed CL's items before Fineract had been looked at and before the channel layer was built. Neither is a dependency of CL: the new core is shaped by its own domain, not by Fineract and not by the outward contract (ADR 0001, Consequences). But both showed what a core has to be able to do, and what goes wrong in one that cannot.

| Learned | Where | What it changes |
|---|---|---|
| Fineract undoes a transaction by marking it in place. Only its journal shows that anything happened, and an adapter has to read the journal to find it. | LG6 R33, R34; CH9 R14 to R17 | In the new core a reversal is a posting that names the posting it reverses. Nothing is marked, and nothing has to be found. |
| Fineract's ids, dates and running balances have three orders, and a reader's position needs a place and an id to be safe. | LG6 R20, R52, R63; CH9 R20 to R22 | The lines of one account get an order of recording of the core's own, with no gaps, taken under the account's lock, as the channel store takes a sequence number (ADR 0005 point 10). A reader's position is then one number. |
| One response of Fineract is not one picture, and the adapter reads the balance between two looks at the journal. | LG6 R51, R61, R64; CH9 R23 | The new core gives an account's lines and its balance as one picture, from one snapshot (ADR 0002 point 40). |
| What every adapter must keep: activity that only grows and is given again the same, one source reference for one piece, an undoing after its movement, a booking date that is the business date of recording, and a business date that never moves back. | CH2 R26; CH8 R18; ADR 0005 points 18, 22 and 28 | MG1 builds the new-core adapter. CL builds a core in which each of these holds by construction (principle 5). |
| One booking for one booking reference, however often it is asked for. Fineract gives this only through a look before every write. | CH4 R33, R35, R36; LG6 R24 to R26, R56 | A posting carries a reference that its caller gives, unique for good. The same reference with the same content is answered as the first posting was, and makes none (section 7, row 14). |
| A refusal is not remembered behind the port, and an `Idempotency-Key` that remembers one is a poor fit. | CH4 R33; LG6 R30 | A refusal of the new core records nothing. |
| A backend refuses a booking for one of five reasons, and an adapter must never guess which. Fineract's HTTP status does not say. | CH10 R5 and R6; LG6 R9, R70 to R72 | Every refusal of the new core names its reason, and "try again later" is never one of them (principle 7). |
| A hold in Fineract is listed among an account's transactions and lowers the running balance beside it. | LG6 R40, R41 | A hold is not a posting, is in no list of postings, and changes no balance: only the available balance (glossary). |
| Fineract takes a write on a closed date, and its business date goes wherever it is told. | LG4 R12; LG6 R11, R46 | ADR 0003 points 21, 22 and 33 already rule both out. CL1 builds them. |
| A change dated before an interest posting makes Fineract reverse that posting and make it anew. | LG6 R35 | The new core never remakes a posting. CL4 says what the ledger answers about a past date, so that PE2 can book the difference as a new posting (section 7, row 21). |
| Fineract's GL account has no currency, and the legacy bank gives each currency GL accounts of its own. | LG2 R3 and R4 | The first candidate for the question that ADR 0004 leaves to CL3 (section 7, row 11). |
| In Fineract the other side of every deposit and withdrawal is the GL account `Settlement`. | LG2 R9; LG6 R41 | The same shape is the first candidate in the new core: the answer to CH5 R19 (section 7, row 13). |
| The legacy bank's account numbers have the bank number `99`, the branch `0001` and a base below `0990000`. Its customer numbers are `C` and six digits. | LG2 R21 to R23; LG3 R5 | A migrated account keeps its number, so CL2 has the same rule in code of its own, and has to issue numbers that a migration will not meet (section 7, row 16). |
| A sequence number is taken under an explicit lock, never from `IDENTITY`. A use case is run again after a lost lock. An operator route records a request that `bank-worker` takes up. | CH2 R6 and R9; ADR 0005 point 10; CH5 R11 and R14 | The techniques are built and proven. CL uses them and invents none. |
| With Fineract behind the bank nothing happens at a time of day, so the bank's time zone was never built. | CH5 R20; ADR 0003, amendment of 2026-12-23 | The rule for when a business date is due is the first that needs it (section 7, row 8). |

**Are the prerequisites in place?** Yes.

- Every item of CH has landed, CH11 among them, so nothing of CH11 is left for this roadmap to take over (CH roadmap, section 7, row 31). CH closed on 2026-12-24, when its closing demo had been shown.
- The eight ADRs are `accepted`, ADR 0008 among them since 2026-12-24. What CL finds wrong or unfinished in one is added under its "Amendments" (principle 12). CL1 does not need ADR 0008.
- The solution skeleton has what CL builds on: the two core projects, the `core` module schema with its role and its login, the schema applicator, the test database, the architecture test, and the checks of who owns a table and of each model against the database.
- `Primitives` has `Currency`, `Money` and `BusinessDate`. `Platform` makes a module's `DbContext`, runs a use case in one transaction, and has the operator frame.
- A machine that builds and tests CL needs the .NET SDK and Docker. It needs no Fineract and no legacy bank, for any test or for the closing demo.

## 2. Starting point

- `Core.Ledger` and `Core.Accounts` exist as project files and nothing else: no code, no reference, no test project. Nothing references them, and no host composes them.
- The database has the module schema `core`, the role `core_module` and the login `mybank_core`, and no table in `core`. Both hosts hold the connection string of the new core and report `database:core` in their health check, as they have since the skeleton (ADR 0002 point 10). The eleven schema scripts after the first belong to `Channels` and `Payments`.
- The new core has no business date. The only business date the bank knows is Fineract's, which the backend watch reports (CH9 R26 to R29).
- `Platform` carries a connection and a transaction for the contexts of one project. Nothing yet joins the `DbContext`s of two projects in one transaction (ADR 0001 point 21). Its application lock is exclusive only, and the business date lock is taken in shared mode by every change (ADR 0003 point 22).
- `Primitives` has no type for the bank's time zone, and no host is configured with one. `UnroundedAmount` and rounding do not exist, and CL does not need them.
- Every operator route is under `/operator/channels/` or `/operator/payments/`. None is under `/operator/core/`.
- The account number on the backend port, `AccountNumber` in `Backends.Port`, is a spelling: its check digits are not looked at (CH2 R17). `Core.Accounts` may not reference that project. The only code that knows the check is the legacy tooling's, which shares none with the bank (LG2 R20 and R21).
- The glossary has the terms of the ledger, of customers and accounts, and of time. They were fixed before the design that fills them in, and the specs of CL sharpen them.
- The only backend is Fineract. `Backends.NewCore` does not exist, and no part of the channel layer or of the payments module knows that a new core is being built.

## 3. Goal

At the end the new core keeps a bank's books by its own rules: it has a business date that only its own close moves, customers with accounts in two currencies, and a ledger that only appends, in which every posting balances for each currency and the subledger agrees with the GL. Nothing above the new core has changed.

**The closing demo.** On a machine with the .NET SDK and Docker, with no Fineract running. The bank is started locally on an empty database, with no backend. Every step is taken by an operator, through operator routes, by hand (section 7, row 5).

1. **The first business date.** Before it is set, both hosts are up and report that the new core has no business date, and a change to the new core is refused. An operator sets the first business date, in fast-forward. Both hosts then report the date, that it is open, and the calendar mode. The step asked for again with another date, or with the other calendar mode, is refused.
2. **The chart of accounts.** The new core keeps accounts in NZD and in USD, and has the GL accounts that this roadmap books to, each of them empty. A GL account in a currency that the core does not keep is refused.
3. **Customers and accounts.** Two customers are opened. The first is given an account in NZD and one in USD, the second an account in NZD. Each account number has the bank number `99` and the branch `0001` and passes the check. The same number with one digit changed is refused wherever an operator names an account by it.
4. **Postings.** Each account is credited from the settlement account of its currency, and money is moved from one NZD account to the other. Each posting has the business date as its booking date. Each of these is refused with its reason and leaves no record: lines that do not balance; lines in two currencies that balance only when the two are added; a GL account that does not exist; an amount of USD to an account in NZD; a debit of more than the account holds. A posting that is sent again under the reference of an earlier one makes no second posting.
5. **A reversal.** The transfer of step 4 is reversed. The reversal is a new posting that names the transfer and has its lines with the sides exchanged. Both balances are what they were before the transfer, and the transfer is still there, unchanged. A second reversal of it is refused.
6. **The business date moves.** An operator asks for the close of the business date, and `bank-worker` carries it out. Both hosts report the next calendar day, open. This is done for several dates. A posting made afterwards has the new booking date.
7. **A back-dated posting.** An account is credited with a value date three days before the business date. The posting's booking date is the business date. The balance of the account on each of those three days is now higher by the amount, and so is its balance today. Asked as the books stood at the close of an earlier business date, each of those balances is what it was. A value date after the business date is refused, and so is one before the account was opened.
8. **Holds, account freezes and account states.** A hold is placed: the balance is the same and the available balance is lower. A debit above the available balance is refused, and goes through once the hold is released. An account freeze that blocks debits refuses a debit and takes a credit, until it is lifted. An account that holds money cannot be closed. Emptied, it is closed, takes no posting and no hold from then on, and its history is still read. An account is made dormant, and does what its spec says of a dormant account.
9. **The books.** The trial balance is asked for, for each currency: total debits equal total credits, and no figure adds NZD to USD. For each currency, the balances of the accounts add up to the balance of the GL account they stand under. The trial balance of a business date that has closed is asked for again and is the same as when it was first asked for, although the posting of step 7 has a value date before it.
10. **The hosts stop and start.** Both hosts are stopped and started. The business date, its state and every balance are as they were. Nothing moved the business date while the hosts were down.
11. **The ledger only appends.** The tests show that the database refuses the module login an update and a delete of a posting, of a posting line, and of a row of the business date's history.
12. **Random business.** One test books some thousands of postings, reversals and back-dated postings on many accounts, in two currencies, across several business dates, from a seed. After it, every posting balances for each currency, the trial balance balances, and the subledger agrees with the GL.
13. **The rest of the bank.** Every test passes in CI, and none needed a Fineract. The architecture test holds the references of ADR 0001 point 5 with both core projects in use. Nothing under `docs/contracts/` changed, the contract version is the one CH left, and the contract tests of CH pass as they did.

What step 6 cannot show by hand, the tests show: that a change which arrives while a business date is closing is refused with "try again later", and that a close and the postings in flight wait for each other through the business date lock.

## 4. Principles

1. **The ledger only appends.** A posting and a posting line are inserted once and never updated or deleted. The database denies both to the module login (ADR 0002 point 13), and every item that adds an append-only table has the test that is refused. A correction is a reversal and a new posting.
2. **Every posting balances for each currency, and only `Core.Ledger` writes one.** No use case, operator route, test fixture or later migration writes a row of a posting by another path (ADR 0001 point 18). The database cannot keep the balance of a posting, so one piece of code does.
3. **A posting to an account goes through `Core.Accounts`.** It decides by the account's state, an account freeze and the available balance, under an update lock on the account, in the transaction of the posting (ADR 0001 point 19). The architecture test cannot see this rule (ADR 0001, "What is left open"), so review keeps it.
4. **No date comes from a clock, and no caller passes a booking date.** The ledger reads the business date itself, in the posting's transaction, under the business date lock (ADR 0003 point 22). A value date is given by the caller and checked against the business date.
5. **The new core knows nothing above it, and can do what every backend must.** No type, table or rule of `Core.*` is taken from the outward contract, from the backend port or from Fineract (ADR 0001 points 7 and 9). What ADR 0005 points 18, 22, 28 and 47 ask of every backend is still met, in the core's own words: an account's lines in one order of recording that only grows, a reversal that names what it reverses, lines and balance as one picture, and one posting for one reference of the caller. MG1 then writes an adapter and changes no table of the ledger.
6. **One use case is one transaction, and locks have one order.** The business date lock first, then accounts in ascending order of their ids, then anything else (ADR 0002 point 41). A spec whose use case takes a lock names it and its place in the order.
7. **A refusal is an answer with a reason, and it records nothing.** There are three kinds, and a caller can always tell them apart: a refusal for a reason of bookkeeping, from the ledger; a refusal for a reason of the bank's business, from `Core.Accounts`; and "try again later", when the business date is not taking business or a lock was lost (ADR 0003 point 33, ADR 0002 point 42). A spec lists the reasons of its refusals.
8. **Every test that posts asserts the invariants.** After its own outcome it checks that each posting it made balances for each currency, that the trial balance balances, and that the subledger agrees with the GL. The check is written once, for every test project of the new core.
9. **A comparison has two paths.** The subledger is compared with the GL only if the two figures were kept by different code in different tables (section 7, row 19). A sum of posting lines compared with another sum of the same lines proves nothing ([../overview.md](../overview.md), section 5).
10. **An operator route is one more caller.** The demo is driven through operator routes, and each can do only what the rules allow any caller (ADR 0007 point 3): none passes a booking date in, posts past `Core.Accounts`, or closes a date that the ledger would not close. An item adds the routes that an operator or the closing demo needs, and no more.
11. **Nothing is built before it is needed.** No product, no rate, no `UnroundedAmount`, no step of EOD, no outbox, no adapter. An account has no product until PE1. A close has no steps until PE3.
12. **A spec cites and does not repeat, and a mistake found in an ADR is put right by an amendment**, in the same change as the spec that found it.
13. **Nothing above the new core changes.** CL changes no route, no wire shape and no table of `Channels` or `Payments`, and the outward contract gets no version. The hosts compose the new core beside the modules they have, and what they did before they still do.

## 5. Items

CL1 to CL6 keep the numbers and the subjects that the ADRs name them by. CL7 is new: it is the part of CL3 that is `Core.Accounts`' and not the ledger's (section 7, row 3). The order is in section 8.

### CL1 Business date and clock

- The hosts compose the new core: the first use of the connection string of `core`, and the first `DbContext` of a core project. The plumbing in `Platform` that carries one connection and one transaction from one core project's `DbContext` to the next (ADR 0001 point 21, ADR 0002 point 24).
- The first tables of `core`, owned by `Core.Ledger`: the record of the first business date and the calendar mode, which is one row, written once and never changed, and the history of the business date, in which each change of state is a new row (ADR 0003 points 25 and 37).
- The step that sets the first business date, on an empty core, naming the date and the calendar mode. How it is run locally (section 7, row 6). What the new core answers before it has a business date.
- The two states, open and closing, and the business date lock: shared for every change, exclusive for a change of state (ADR 0003 points 21 and 22). The lock in shared mode is new in `Platform`.
- What every later use case calls: the business date, read in the use case's own transaction, and the refusal "try again later" when the date is not taking business (ADR 0003 points 23 and 33).
- A close with no steps between its start and its finish. How it is asked for in fast-forward, and which host carries it out (section 7, row 7).
- The real calendar: when a business date is due, the EOD start time, the bank's time zone as configuration and as a type, and whether `bank-worker` looks for a date that is due (section 7, row 8).
- What each host reports of the new core's business date, its state and its calendar mode (ADR 0003 point 41; section 7, row 9).
- The fixture that gives a test a first business date, in `Testing` (ADR 0003 points 39 and 40).
- No posting. After this item the new core has a day and nothing to book on it.

### CL3 The GL and the posting engine

- The currencies the new core keeps GL balances in, and the chart of accounts: what a GL account is, its type, its currency, and how one is opened (section 7, rows 11 and 12). A GL account is never deleted.
- The shape of a posting (section 7, row 13): what it carries as a whole, and its posting lines, each a debit or a credit of `Money` against one GL account and, where it applies, one account, which the ledger knows by its id alone (ADR 0001 point 18).
- The posting engine, in `Core.Ledger`: one use case that records a posting whole or not at all. It refuses a posting that does not balance for each currency, that names a GL account which does not exist or is of another currency than a line's amount, or that comes when the business date is not taking business. It refuses for no other reason.
- The booking date, which the ledger sets, and the value date, which the caller gives. In this item a value date is the business date: CL4 opens the past.
- The caller's reference, and what a repeat is answered (section 7, row 14).
- A reversal of a posting that touches only GL accounts: a new posting that names the first (section 7, row 15).
- The balance of a GL account, in its currency, as the ledger answers it. How it is kept is section 7, row 19.
- The database refuses an update and a delete of a posting and of a posting line. A posting has at least two lines, and no line has an amount of zero or below (ADR 0004 point 7).
- The check that is written once for every later test: each posting balances for each currency (principle 8).
- All of it is `Core.Ledger`'s. Nothing in this item knows a customer or an account's state.

### CL2 Customers and accounts

- The first tables of `Core.Accounts`. A foreign key may point from one of them to a table of `Core.Ledger`, never the other way (ADR 0002 point 17).
- A customer: its customer number, which the core issues, its kind and its name. What else a customer holds, and what may change (section 7, row 17).
- An account: a current or savings account of one customer, in one currency for its whole life (ADR 0004 point 5), opened on the business date. Which currencies the core keeps accounts in.
- The account number rules, replaceable, with New Zealand's first: the form, the check, the bank number `99` and the branch `0001` of LG2 R22, and how the core issues a number that a migrated account will not have (section 7, row 16). The rule is code of the bank's own and shares none with the legacy tooling (ADR 0001 point 48).
- What stands where a product will be, and which GL account an account stands under (section 7, row 18).
- An account is opened with no money. After this item an account exists and nothing can be booked on it: that is CL7.

### CL7 Postings to an account

- A posting to an account goes through `Core.Accounts` (ADR 0001 point 19): the update lock on the account, the check, and the posting, in one transaction with the ledger's own writes (ADR 0002 point 39).
- The use cases: a credit and a debit of one account against a GL account, and a transfer between two accounts of one currency, which takes its two locks in ascending order (ADR 0002 point 41). Which GL accounts may be the other side (section 7, row 13).
- The balance of an account and its available balance. In this item they are equal: holds come with CL5. How the balance is kept (section 7, row 19).
- The reasons of a refusal of the bank's business, as far as this item has them: the account does not hold the money, the account is not there, the amount is in another currency than the account's. CL5 adds the states.
- The order of recording of an account's lines, with no gaps (principle 5).
- The caller's reference on a posting to an account, and what a repeat is answered, also when two arrive at once.
- A reversal of a posting to an account: who may ask, and whether it is refused when the money is no longer there (section 7, row 15).
- The second check for every later test: the subledger agrees with the GL (principle 8).

### CL4 Back-dated postings, and the balance on any date

- The rules of a value date (section 7, row 20): how far back it may lie, that it is never after the business date, and what it may not come before.
- A back-dated posting is appended like any other. Its booking date is the business date, and nothing earlier changes (glossary).
- The balance of an account on any date, by value date. What the ledger answers about a past date as the books stood at the close of an earlier business date (section 7, row 21).
- The value date of a reversal, and the reversal of a back-dated posting.
- What a back-dated debit is checked against.
- The reads that PE2 will need over many accounts at once are named here and built there (ADR 0001 point 20).

### CL5 Holds, account freezes and account states

- A hold: an amount set aside on an account, which lowers the available balance and moves no money. Placing and releasing one, and what its record is (section 7, row 23). A hold is not a posting, and is in no list of postings.
- The available balance, from this item on: the balance less the holds (section 6, on an overdraft).
- An account freeze: one that blocks debits, and one that blocks all activity. Placing and lifting one.
- The states of an account: open, dormant, closed. What each takes and refuses, and how an account moves from one to the next (section 7, row 22). A closed account accepts no more postings, and its history stays.
- The reasons of a refusal that this item adds, each told apart from the others: the account is closed, the account is blocked.
- Every change of this item reads the business date in its own transaction, though it posts nothing (ADR 0003 point 23).

### CL6 The subledger against the GL, and the trial balance

- The trial balance: every GL account's balance on a date, for each currency, with total debits equal to total credits. Which date it is by, and that the trial balance of a closed business date never changes (section 7, row 24).
- The comparison of the subledger with the GL: for each GL account that accounts stand under, the sum of the accounts' balances equals the GL account's balance. What it compares, so that it has two paths (principle 9; section 7, row 19).
- Both are one consistent picture: one statement, or a `SNAPSHOT` transaction (ADR 0002 point 40).
- What happens when one of them fails: what the bank reports, and whether a close goes on (section 7, row 25).
- The operator routes that read both.
- The test of step 12 of the closing demo.

## 6. Not doing

| Left out | Where it goes |
|---|---|
| Products, rates, tiers, day count, a calendar of working days | PE1. An account of CL has no product (section 7, row 18). |
| Accrual, interest payment, `UnroundedAmount` and rounding | PE2 (ADR 0004 point 42). |
| What interest does about a back-dated posting | PE2. CL4 gives the balances it needs (section 7, row 21). |
| The steps of EOD, a run that is resumed, catch-up as a demonstration | PE3. CL1's close has no steps. |
| RWT, a customer's tax data, what is reported to Inland Revenue | PE4. |
| The rule that makes an account dormant, and DCS | PE5. CL5 builds the state and what it does. |
| The new-core adapter, `Backends.NewCore`, and the new core behind the channel layer | MG1. Until then no payment instruction and no feed touches the new core. |
| The contract tests against the new core | MG1 (ADR 0006 point 67). |
| A settlement window at a time of day | The first item that puts a backend on the real calendar behind the bank (CH5 R20). |
| The migration transit account, opening postings and the load | MG5. The transit account will be one more GL account, opened as CL3 opens any. |
| A customer that the legacy bank has twice, missing fields, cleansing | MG6. |
| An overdraft and an overdraft limit, fees and charges | Not planned. The bank is deposit side only, and the legacy bank's products have neither (LG2 R8). The available balance is the balance less the holds. |
| Foreign exchange, and a posting that moves value from one currency to another | Out of scope (ADR 0004 point 5). |
| A hold for a payment | Never (ADR 0005 point 48). The holds of CL5 are the core's own. |
| Closing the books of a month or a year, and moving income and expense to equity | Not planned. |
| Joint accounts, signatories, customer due diligence | Not planned. |
| Internal events and the outbox | The first item that needs one (ADR 0001 point 41). None in CL is expected to. |
| A change to the outward contract, to `Channels`, to `Payments` or to the backend port | None (principle 13). |
| A change under `legacy/` | None. |
| An operator console | A later candidate ([../overview.md](../overview.md), section 7). |
| Anything on the VPS, and a first business date there | CO1 and CO3 (ADR 0003 point 29). |

## 7. Decisions and questions

| # | Topic | State |
|---|---|---|
| 1 | **When CL opens.** The map says that a roadmap file is written when its roadmap opens, after the one before it has closed, because its items depend on what the earlier work taught. This file was written one step sooner: every item of CH had landed, so what CH taught was known, and only CH's closing demo was left. CL does not open, and no spec of CL is accepted, before CH has closed. Opening is a change of its own to [../README.md](../README.md), "Current work", and to [README.md](README.md). | Decided 2026-12-24. CH closed and CL opened on that day. |
| 2 | **An ADR on the ledger.** Three things are left to CL by name and are relied on by more than this roadmap: the shape of a posting, the rules of a value date, and how balances are kept. PE2 works out interest from them, MG1 reads them through an adapter, and MG5 loads through them. ADR 0001 says that the public interface of `Core.Ledger` is costly to change once other core projects stand on it. Suggestion: one ADR, 0008, on postings, value dates and balances, written while CL1 is built and accepted before the CL3 spec. It would settle rows 11, 13 to 15 and 19 to 21 as directions, and the specs would fix the tables. The other way is LG's: the rules stay in the specs of CL3, CL7 and CL4, and a later spec cites them (LG roadmap, section 7, row 2). CL1 needs no new ADR either way. | Decided 2026-12-24: an ADR. [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) was accepted on 2026-12-24, before the CL3 spec was written, and rows 11, 13 to 15 and 19 to 21 are settled with it. |
| 3 | **The items.** CL1 to CL6 are the items of the map, with the numbers the ADRs name them by. CL3 is cut in two. The GL and the posting engine are `Core.Ledger`'s, know no customer and refuse only for a reason of bookkeeping. A posting to an account is `Core.Accounts`', with its lock, its check and its reasons of a refusal, on the other side of the wall that ADR 0001 points 18 and 19 draw. The new item is CL7, so that no number moves. Where a document written before this roadmap leaves a posting to an account, the available balance or a transfer to CL3, it is CL7's. | Decided 2026-12-24, when CL opened. |
| 4 | **The order: the ledger before accounts.** CL1, CL3, CL2, CL7, CL4, CL5, CL6. `Core.Accounts` references `Core.Ledger`, and an account stands under a GL account, so the chart of accounts comes first. | Decided 2026-12-24, when CL opened. |
| 5 | **How the closing demo is driven.** The new core has no route on the outward contract and is behind no port before MG1. Suggestion: by operator routes under `/operator/core/` (ADR 0007 points 7 and 44), called by hand. Each item adds the routes its use cases need for the demo and for an operator, with a request id where a repeat would be a second event (ADR 0007 point 31), and adds them to [../operator-routes.md](../operator-routes.md). A use case that only code will call, such as a read over many accounts, gets none. | Decided 2026-12-24, when CL opened. Each spec lists its routes. |
| 6 | **How the first business date is set locally, and what a core without one answers.** ADR 0003 point 24 asks for an explicit step that names the date and the calendar mode. Suggestion: an operator route that is harmless by what it asks for: the same date and mode again changes nothing, and another date or mode is refused. Until it has been called, the hosts start, report that the new core has no business date, and every change to the new core gets "try again later". The other ways are an argument of the AppHost and a command that runs and exits. | Decided 2026-12-24 by the [CL1 spec](../features/cl1-business-date-and-clock.md), as suggested: an operator route that gives the real calendar unless fast-forward is named (R10, R26). A core without a first business date reports the state `none`, and its health check stays `healthy` (R24, R29). |
| 7 | **How a close is asked for in fast-forward.** Suggestion: as ADR 0007 points 34 to 36 say, with the example they give. An operator route records a request to close the business date it names. `bank-worker` takes it up, and the ledger decides: on the real calendar a date that is not due is refused, and the refusal is the recorded outcome. A second route reads the outcome. A request that names a date which has closed already changes nothing. | Decided 2026-12-24 by the [CL1 spec](../features/cl1-business-date-and-clock.md), as suggested, with one request for a business date at most and no request id. A request for a date that is not the business date is answered with a no and records nothing (R19 to R22). |
| 8 | **The real calendar in CL1.** ADR 0003 point 38 gives CL1 both calendar modes, and says that the real calendar is not used before `bank-worker` looks for a date that is due. It leaves the interval of that look to PE3. Suggestion: CL1 builds the rule in the ledger for both modes, with the EOD start time and the bank's time zone as configuration and as a type in `Primitives` (ADR 0003 points 11 to 13 and 26), and builds the look in `bank-worker` too: it is the taking up of row 7 with the worker as the one who asks, and catch-up is that same rule (ADR 0003 point 32). The interval is then a setting that PE3 may change, and ADR 0003 is amended. The other way: the ledger's rule only, tested with a `TimeProvider` that a test controls, and no database on the real calendar outside a test until PE3. | Decided 2026-12-24 by the [CL1 spec](../features/cl1-business-date-and-clock.md), as suggested: the whole of the real calendar, with the settings `Bank:TimeZone`, `Core:Eod:StartTime` and `Core:Eod:Interval`, which is 10 seconds unless the configuration says otherwise (R1, R11, R20, R28). |
| 9 | **What reports the new core's business date.** ADR 0003 point 41 speaks of "the backend in use", and before MG1 that is never the new core. Suggestion: a health check of the new core's own, beside `channels:backend`, with the date, its state, the calendar mode and, on the real calendar, the days behind. With Fineract behind the bank a host then reports two business dates, each under its own name. | Decided 2026-12-24 by the [CL1 spec](../features/cl1-business-date-and-clock.md), as suggested: the health check `core:business-date` in both hosts, `degraded` while the core has a business date and is not taking business on it. The gauges are recorded by `bank-worker` alone (R23, R24). |
| 10 | **Tests of the business date lock.** A close and a posting in flight wait for each other, and a posting that arrives while a date is closing is refused. Both need two transactions at once in one test. Suggestion: the CL1 spec names these tests and says how each holds a transaction open without waiting for real time (ADR 0003 point 39). | Decided 2026-12-24 by the [CL1 spec](../features/cl1-business-date-and-clock.md): a test holds a transaction open by a signal of its own, and reads from `sys.dm_tran_locks` that another waits (R32). |
| 11 | **One currency for a GL account, or a balance for each** (ADR 0004, "What is left open"). Suggestion: one currency for a GL account, as in the legacy bank (LG2 R4). The two charts then map account for account, MG5 compares two trial balances line by line, and a line's currency is checked against its GL account when it is posted. The cost is a chart that is as many times longer as the bank has currencies. | Decided 2026-12-24, as suggested: ADR 0008 points 1 to 5. |
| 12 | **How the chart of accounts and the currencies get into a core.** They are reference data, and a schema script may insert reference data that code needs in order to run (ADR 0002 point 17). But a test makes its own data with fresh ids (ADR 0002 point 28), and the chart is the bank's, not the code's. Suggestion: a GL account is opened by a use case, through an operator route, and is never changed or deleted. The local bank's chart is what CL books to and no more: for each of NZD and USD, a settlement account and the GL account for customer deposits, with the numbers of LG2 R3. Interest expense and tax payable arrive with PE2 and PE4, and the migration transit account with MG5. Which currencies the core keeps accounts in follows from the chart, or is a record of its own. | Decided 2026-12-24 by the [CL3 spec](../features/cl3-the-gl-and-the-posting-engine.md). A GL account is opened by a use case, through an operator route, as suggested, and nothing of it ever changes (R8, R9). The currencies are a record of their own, the ledger currencies, which an operator adds to in the same way, and a GL account is opened only in one of them (R7). No schema script inserts either. The local bank's chart has one GL account more for each currency than the suggestion: `3010`, capital, an equity account, because customer deposits takes no posting before CL7 and a posting needs two GL accounts (R29). |
| 13 | **The shape of a posting, and the other side of a customer's money** (ADR 0004, Context; CH5 R19). What a posting carries as a whole: what it says it is, so that an adapter can later tell an ordinary movement from interest and from tax (CH2 R20), a text, who or what asked for it, the system time, the posting it reverses. The types of a GL account and which side raises its balance. Suggestion for the other side: money that comes from clearing or goes to it is booked against a settlement account of its currency, as Fineract books it (LG6 R41), so the new core needs no booking between GL accounts when a settlement window settles, and the port needs none either. | Decided 2026-12-24, as suggested: ADR 0008 points 6 to 13 and 43 to 46. The types of a GL account are in its point 2. Which GL accounts a credit or a debit of an account may have on its other side was left to CL7. Decided 2026-12-24 by the [CL7 spec](../features/cl7-postings-to-an-account.md): any GL account that has no subledger and is in the currency of the money, which the caller names. The ledger refuses another, and the core keeps no record that says which GL account is a settlement account (R15). |
| 14 | **The caller's reference.** Suggestion: every posting carries a reference that its caller gives, unique among all postings for good, kept so by a key. The same reference with the same content is answered as the first posting was, and nothing is posted. The same reference with other content is refused. A refused posting uses no reference up, since nothing is recorded (principle 7). The form of the reference is the core's own, and wide enough for a booking reference (CH4 R16). | Decided 2026-12-24, as suggested: ADR 0008 points 14 to 20. |
| 15 | **A reversal.** Suggestion: a posting is reversed whole and at most once, by a posting whose lines are its lines with the sides exchanged, and a key keeps it to once. A reversal is never reversed: what a wrong reversal took away is booked again as a new posting. A reversal has the value date of the posting it reverses, so that the balance on every date is as if neither had been (CL4). A reversal that touches an account goes through `Core.Accounts`. It is refused on a closed account, and it is not refused for lack of money: it corrects the bank's own books, and a balance may be negative (ADR 0004 point 7). | Decided 2026-12-24, as suggested: ADR 0008 points 21 to 27. Who may ask for a reversal stays with the CL7 spec. Decided 2026-12-24 by the [CL7 spec](../features/cl7-postings-to-an-account.md): one use case of `Core.Accounts` reverses every posting, whether or not it names an account, and gives the engine the line numbers of the reversal's lines. In CL an operator asks for it, at the route that the ledger had, which moves to `Core.Accounts`; the ledger's use case of a GL reversal goes, with the answer "names an account" (R5, R6, R16). In CL7 a reversal has no reason of the bank's business. |
| 16 | **The account number.** Three questions. Where the type lives: `Core.Accounts` may not reference `Backends.Port`, whose `AccountNumber` is a spelling only. Suggestion: `Core.Accounts` has the rule and the check in its domain code, the port keeps its spelling, and MG1 maps one to the other; moving one type into `Primitives` is the other way, and would give the check to `Payments` too (CH roadmap, section 7, row 21). How the rule is replaceable: suggestion, a type in domain code for each market's rule, chosen by reference data, with a second rule in the tests to show that nothing but the rule knows the form. Which numbers the core issues: the legacy bank uses bases below `0990000` with a suffix that the generator chooses (LG2 R23, LG3 R6), so the suggestion is that the new core issues from a range of serials the legacy bank leaves free, and MG2 confirms it. Bases from `0990000` up have other weights at a real bank (LG2 R21) and are not issued. | Decided 2026-12-24 by the [CL2 spec](../features/cl2-customers-and-accounts.md). The type and the check are domain code of `Core.Accounts`, as suggested, and share no code with the port or with the legacy tooling (R9, R10). The rule is one interface with two questions, whether a text spells an account number and which account number a serial gives, and the tests have a second rule (R9). It is chosen by what the hosts compose, and not by reference data: a core has one rule (R17). The core issues the serials `050000` to `098999`, each account with a serial of its own and the suffix `000`, so the base does not stand for the customer as it does in the legacy bank (R10). That range is free while the legacy bank has at most 45,454 customers, and MG2 confirms it. |
| 17 | **What a customer is.** A customer number, a kind (a person or an organisation) and a name are what the legacy bank has (LG3 R5 to R7). Suggestion: CL2 builds these and no more, with a customer number in the form of the legacy bank's, from a range it does not use. Whether a name may change, and how the change is recorded, is the spec's. Tax data is PE4's, and what a migrated customer keeps is MG2's. | Decided 2026-12-24 by the [CL2 spec](../features/cl2-customers-and-accounts.md). A customer number, a kind and a name, as suggested (R5). The core issues `C100001` to `C999999`, and the legacy bank's numbers end at `C090000` (R6). A name is one text, also for a person. Nothing of a customer changes in CL, its name included, and the database refuses an update: how a change is recorded is for the item that needs one (R2, R5). Opening is harmless to repeat by a request id (R7). |
| 18 | **What stands where a product will be.** An account runs under a product (glossary), and products are PE1's, with the direction of the reference still to be drawn (ADR 0001 point 22). Suggestion: an account of CL names its currency and the GL account it stands under, and nothing else of a product. PE1 says how an account gets a product, and what the accounts of CL get. | Decided 2026-12-24 by the [CL2 spec](../features/cl2-customers-and-accounts.md). As suggested: the request names the GL account and the currency, and an account holds nothing else of a product, and no word that says current or savings (R11, R12). A foreign key keeps the account to a GL account of its own currency that has a subledger, by a new key of the GL account (R1, R3). The core keeps accounts in the currencies in which its chart has such a GL account, and has no other record of them. The row of an account is written once: what changes of an account is kept beside it, by CL7 and CL5 (R2). |
| 19 | **How balances are kept, and what the subledger comparison compares.** The glossary says that balances are derived from postings, and ADR 0001 point 19 checks an available balance under an update lock. If a posting line names its GL account and its account, then the sum of the accounts' lines under a GL account is that GL account's own lines: the comparison would compare a thing with itself (principle 9). Suggestion: `Core.Accounts` keeps each account's balance as a record of its own, moved in the transaction of the posting, under the lock it already holds; `Core.Ledger` answers a GL account's balance from its posting lines; and CL6 compares the two, which were kept by two projects in two tables (ADR 0001 point 20). A GL account's balance is not kept as a figure that every posting updates: all postings to customer deposits would then wait for each other, and ADR 0003 point 22 says that postings do not. Whether the ledger keeps a total for each closed business date is part of the choice. | Decided 2026-12-24, as suggested: ADR 0008 points 36 to 40. What the comparison reports stays with the CL6 spec. Decided 2026-12-24 by the [CL7 spec](../features/cl7-postings-to-an-account.md): the kept balance is in a row of its own for each account, the balance row, with the account's last line number. The opening of the account writes it, the lock on an account is taken on it, and every posting that names the account updates it (R2, R8 to R10). The comparison is built as a check of the tests, which every test that posts runs (R24). |
| 20 | **The rules of a value date.** Suggestion: a value date is never after the business date, and never before the date on which the account was opened. CL sets no other limit on how far back it may lie; PE2 may set one, by the interest that has been paid. A posting with a value date in the future is not built. A back-dated debit is checked against the available balance as it is now, and a balance on a past date may go below zero by it: what that means for interest is PE2's. | Decided 2026-12-24, as suggested: ADR 0008 points 28 to 33. It adds that no value date is before the core's first business date. Proposed 2026-12-25 by the [CL4 spec](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md), a `draft`: a GL posting, a credit, a debit and a transfer are each given a value date or none, and a reversal none. The ledger refuses one that is after the business date or before the first business date, each for a reason of bookkeeping, and `Core.Accounts` refuses one that is before the opening date of an account, for a reason of the bank's business, before it looks at the money (R2, R3, R9). The value date is part of the content by which a repeat is told (R4). A back-dated debit is checked against the available balance as it is now, and against nothing else (R10). No schema script is added, and the tests' two checks look for the rules that the database does not keep (R1, R16). Decided when that spec is accepted. |
| 21 | **What the balance on a date answers.** Two dates are in play: the value date asked about, and the business date as at which the books are read. Suggestion: the ledger answers both forms. The balance on a value date as the books stand now is what a person asks. The balance on a value date as the books stood at the close of a business date is what PE2 needs in order to book the interest that a back-dated posting changes, as a new posting and never by remaking an old one. Both are read from postings that never change, so both give the same answer whenever they are asked. | Decided 2026-12-24, as suggested: ADR 0008 points 34 and 35. Proposed 2026-12-25 by the [CL4 spec](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md), a `draft`: the ledger adds up the lines of one account up to a value date, in both forms, and says which business dates it answers for; `Core.Accounts` gives the balance, for a value date from the opening date of the account to the business date, or to the closed business date that is named (R7, R12). Nothing is kept for a past date. Two operator routes read it (R14). The reads over many accounts at once are named for PE2, and not built. Decided when that spec is accepted. |
| 22 | **What each state and each account freeze takes, and how they reach the port.** Suggestion: a closed account takes nothing; an account freeze of debits refuses a debit and a hold, and takes a credit; one of all activity refuses both; closing needs a balance of zero and no hold. What a dormant account takes, and what makes it active again, is the spec's to say: in CL an operator makes an account dormant, and the rule that does so by itself is PE5's. The refusals are told apart so that MG1 can give them as `accountClosed` and `accountBlocked` (CH10 R5) without a guess. | Open. The CL5 spec decides. |
| 23 | **A hold.** Suggestion: placed and released by an operator, each in whole, with a reason. A hold that is placed and the release of it are two records, each written once. A hold has no end date in CL. A hold above the available balance is refused. Nothing of the payments module places one (ADR 0005 point 48). | Open. The CL5 spec decides. |
| 24 | **Which date the trial balance is by.** Suggestion: by booking date. The trial balance of a business date is the books as they stood when that date closed, so it never changes afterwards, whatever is back-dated later. A trial balance of the open business date is the books as they stand. A trial balance by value date is not built. | Open. The CL6 spec decides. |
| 25 | **When the books do not agree.** A trial balance that does not balance, or a subledger that differs from its GL account, means a defect in the core. Suggestion: CL6 builds both as reads that an operator asks for, with a health check that is degraded and an alert, as for a stopped feed (CH2 R46 and R47), and no close is held up in CL. PE3 decides whether EOD runs them as a step and stops on a difference. | Open. The CL6 spec decides. |
| 26 | **The cost of the tests.** A test that closes a business date asks for a fresh database (ADR 0003 point 40), and CL has many. Suggestion: measure with CL1. If a full run grows past a minute or two, the template database of ADR 0002, "What is left open", is built as work of its own, outside the items. | Decided 2026-12-24. Measured on 2026-12-24, on a developer's machine, with `dotnet test` at the root and one test server: 304 to 310 seconds before the tests of CL1's ledger, and 291 seconds with all of CL1, for 3,367 tests. So a full run was past a minute or two before CL opened, and CL1 made it no longer. Measured again on the same day, with CL3 and CL2 landed: 363 seconds. That run made 556 test databases, 1.5 a second, and the test server is close to its limit there: with 24 asked for at a time, it makes and drops 1.7 to 1.9 a second when each is provisioned and applied to, and 5.1 to 6.1 a second when each is restored from a backup of a template. A test that asks for an empty database gains nothing from a template. CI's tests were split into groups on the same day (SK1 R11), which shortens CI's run and not a developer's. Decided on 2026-12-24: the template database is built, as work of its own, before CL7 (SK2 R26 and R27). With it a full run takes 211 seconds, for 3,763 tests, measured on the same day while another project's tests ran on the machine for part of the time. |
| 27 | **Trust-style accounts and RWT** ([README.md](README.md), section 7, question 5). Not CL's. An account of CL pays no interest, so nothing in CL books an interest entry or a tax entry on any account. | Stays open for PE. |

## 8. Order and tracking

CL1, CL3, CL2, CL7, CL4, CL5, CL6.

- CL1 needs nothing but the skeleton. Every later item needs it: each of their use cases reads the business date in its own transaction.
- CL3 needs CL1. It is `Core.Ledger`'s alone.
- CL2 needs CL1, and CL3 for the GL account that an account stands under. If the CL2 spec leaves that GL account to CL7, CL2 and CL3 need nothing of each other.
- CL7 needs CL2 and CL3: it is where the two core projects first share a transaction.
- CL4 and CL5 need CL7 and not each other. CL4 is placed first because it changes what a balance is, and CL5 builds the available balance on it.
- CL6 needs CL7, and is placed last so that its random test covers back-dated postings, holds and closed accounts.

One thing is not an item and has a place in the order: ADR 0008 is accepted before the CL3 spec (section 7, row 2). It was accepted on 2026-12-24.

A spec is written when the item before it is close to landed. The CL1 spec was written first, on 2026-12-24, before CL opened. It was accepted on the same day, when CH had closed (section 7, row 1). The CL3 spec was written on 2026-12-24, when CL1 had landed, and was accepted on the same day. The CL2 spec was written on 2026-12-24, when CL3 had landed, and was accepted on the same day. The CL7 spec was written on 2026-12-24, when CL2 had landed, and was accepted on the same day. The CL4 spec was written on 2026-12-25, when CL7 had landed. It is a `draft`.

| Item | Spec | State |
|---|---|---|
| CL1 Business date and clock | [cl1-business-date-and-clock.md](../features/cl1-business-date-and-clock.md), `accepted` | Landed |
| CL3 The GL and the posting engine | [cl3-the-gl-and-the-posting-engine.md](../features/cl3-the-gl-and-the-posting-engine.md), `accepted` | Landed |
| CL2 Customers and accounts | [cl2-customers-and-accounts.md](../features/cl2-customers-and-accounts.md), `accepted` | Landed |
| CL7 Postings to an account | [cl7-postings-to-an-account.md](../features/cl7-postings-to-an-account.md), `accepted` | Landed |
| CL4 Back-dated postings, and the balance on any date | [cl4-back-dated-postings-and-the-balance-on-any-date.md](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md), `draft` | Spec draft |
| CL5 Holds, account freezes and account states | None yet | Not started |
| CL6 The subledger against the GL, and the trial balance | None yet | Not started |

States: not started, spec draft, spec accepted, landed.

## 9. Documents each item will change

A change to an `accepted` ADR is an amendment (principle 12). No item changes anything under `docs/contracts/` (principle 13).

| Item | Document | Change |
|---|---|---|
| Opening | [../README.md](../README.md), [README.md](README.md), this file, the root `README.md` | CL is open. In this file, the first line of the text says since when. |
| Before CL3 | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), and [../adr/README.md](../adr/README.md) | Postings, value dates and balances (section 7, row 2). Accepted on 2026-12-24, with the amendments its point 53 lists. |
| CL1 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md) | Point 24: how the step is run locally. Points 11 to 13: the bank's time zone, if CL1 builds it. Points 31 and 38: who builds the look for a date that is due, and its interval. Point 41: what reports the new core's business date. "What is left open": how a close is asked for in fast-forward. |
| CL1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | ADR 0001 point 21 and ADR 0002 point 24: the plumbing of one transaction over two core projects, as built. ADR 0001 point 46: what `Testing` gives a test of the new core. |
| CL1 | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../operator-routes.md](../operator-routes.md) | Points 34 to 36, as first used by the new core. The first routes under `/operator/core/`. |
| CL1 | [../guides/local-run.md](../guides/local-run.md), [../guides/host-configuration.md](../guides/host-configuration.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | How a local bank is given its first business date and how a date is closed. The settings CL1 adds. What the health checks say of the new core. |
| CL1 | [../glossary.md](../glossary.md) | The rows of "Time", as built: "Business date", "Closing", "Calendar mode", "Fast-forward", "Due", "Business date lock". |
| CL3 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md) | Point 4 and "What is left open": the currencies the new core keeps, and whether a GL account holds one. |
| CL3 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | ADR 0001 point 18: the reasons of bookkeeping, as built. ADR 0002 point 13: the first append-only tables of `core`. |
| CL3 | [../features/ch5-simulated-clearing.md](../features/ch5-simulated-clearing.md) | "What these rules do not see": the new core's half of what R19 leaves to CL3 and MG1. |
| CL3 | [../overview.md](../overview.md) | Section 4.4: the rows that are fixed by "CL roadmap" name the spec or the ADR that fixes them. |
| CL3 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | "Posting", "Posting line", "GL account", "Reversal", "Settlement account", and "Reference data" for the new core. The routes of the chart and of a posting. |
| CL3 | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0007 point 31, as first used by a posting: a repeat that is harmless by the posting reference. ADR 0008: what its points 5, 10, 15, 20 and 50 and its "What is left open" leave to CL3, as the spec decides them. |
| CL2 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | "Customer", "Customer number", "Account", "Account number", as built. The routes that open a customer and an account. |
| CL2 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0001 points 20 and 21, as first used by a second core project. ADR 0002 points 13, 17, 39 and 41: the tables that are written once, the first foreign key from `Core.Accounts` to `Core.Ledger`, the first rows that a script inserts, and the lock on a series. ADR 0004 point 4: the currencies that the new core keeps accounts in. ADR 0007 point 31, as first used by the new core with a request id. ADR 0008 points 3, 30 and 36: how an account names its GL account, the date on which it was opened, and that its row is written once. |
| CL7 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | ADR 0001 points 19 to 21, and ADR 0002 points 39 and 41, as first used: the lock, the check, the order of locks, and who keeps a balance. ADR 0002 points 13, 17, 24 and 40: the table that is updated in place, the rows that its script inserts, and the picture. |
| CL7 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0004 point 13: the currency of a kept balance. ADR 0007 points 23, 31 and 41: the kind of a refusal's reason, a repeat that is harmless by the posting reference, and where the route of a reversal is. ADR 0008: what its points 20, 27 and 46 leave to CL7, and its points 12, 17, 21, 25, 26, 36, 41, 48 and 50, as built. |
| CL7 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | "Balance", "Available balance", "Ledger" and "Subledger", by what section 7, row 19, gives. The routes of a credit, a debit and a transfer, of a reversal, and of the lines of an account. |
| CL4 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../glossary.md](../glossary.md) | Points 22 and 23: where the rules of a value date are, and what taking the business date gives. "Value date", "Back-dated posting" and "Balance", as built, and "Opening date". |
| CL4 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0001 points 18 to 20: the two reasons of bookkeeping more, the opening date, and the ledger's read of one account up to a value date. ADR 0007 point 31: the value date in the content of a repeat. ADR 0008 points 16, 28 to 30, 33 to 35, 47, 48, 50 and 52, as built. |
| CL4 | [../operator-routes.md](../operator-routes.md), [../overview.md](../overview.md) | The field `valueDate` of the routes that post, and the two routes that read a balance on a value date. Section 4.4: the row that leaves the value date in the past to CL4. |
| CL5 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | "Hold", "Account freeze", "Dormant account", "Closed account" and "Available balance", as built. The routes of a hold, an account freeze and a change of state. |
| CL6 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | Point 40, as first used. "Trial balance" and "Subledger", as built. The two reads. |
| Each item | [../README.md](../README.md), this file | "Current work", and the table of section 8, when a spec is accepted and when it lands. |
| Each item | [../glossary.md](../glossary.md) | Any term a spec needs and the glossary lacks. |
| Closing | [../README.md](../README.md), [README.md](README.md), this file, the root `README.md` | CL is closed, and PE is next. In this file, the first line of the text says when CL closed. |
