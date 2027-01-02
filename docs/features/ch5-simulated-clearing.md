---
title: "CH5: Simulated clearing"
status: accepted
language: en
created: 2026-12-23
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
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
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/co2-the-change-of-backend.md
---

# CH5: Simulated clearing

The sixth item of the [CH roadmap](../roadmaps/ch-channel-layer.md) in the order of building. It relies on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for which module keeps which record and for what a booking reference is, on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written and how a repeat is made harmless, on [ADR 0003](../adr/0003-clock-and-business-date.md) for what the payments module may know of a date and of a time of day, on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for how a field and a code set are written, on [CH4](ch4-payment-instructions.md) for the payments module, the booking side of the backend port and what intake copies onto an entry, and on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) and [CH3](ch3-the-statement-feed.md) for intake, the operator frame and the feed.

## Summary

CH5 gives an accepted payment somewhere to go, and lets money arrive. The bank's stand-in for interbank clearing is built in the payments module: an operator stands for the other banks, and what leaves the bank and what arrives is settled in settlement windows.

It adds:

- the contract change to version `0.4.0`: no route and no field, but the rules of two sorts of entry that the feed now has, an inward payment and a payment that came back, and the return reasons that the bank gives. It is written with this spec, in [../contracts/v1/](../contracts/v1/), and is accepted with it (ADR 0006 point 14);
- in `Payments`: inward payments, with the payer's name and full account; settlement windows and their batches; the record that an outward payment comes back, with its return reason; the states of a payment after it was accepted, `sent` and `returned`; the bookings that wait for a window; and clearing, the work of `bank-worker` that carries a window out;
- the first operator routes of `Payments`, four of them: inject an inward payment, say that an outward payment comes back, ask for a settlement window, and read a window;
- in what the payments module says of a booking: the payer of an inward payment, and for a credit that sends a payment back, the booking it returns and the return reason;
- in `Channels`: intake gives the entry of such a credit its return of and its return reason, and the feed writes `returnReason`. One column on a statement entry;
- under `tests/`: the tests of clearing against the canned booking backend, the reference consumer's rules for the two sorts of entry, and the contract tests of what a consumer relies on of them.

When CH5 has landed, the repository has these new files:

```
database/schema/
  0006_simulated_clearing.sql
  0007_entry_return_reason.sql
```

It adds no project and no package. Nothing of the backend port and nothing of the Fineract adapter changes: CH4 built the credit with the debit (CH4 R31).

It leaves these to later items:

- the return of an inward payment by the corporate customer, and a recall: CH6. It finds the payer in the record that CH5 keeps, and its debits are bookings like those here;
- a settlement window at a time of day and a calendar of working days (the bank's time zone as configuration and as a type came with [CL1](cl1-business-date-and-clock.md), for the new core alone: R20): the first item that has to settle with nobody asking, which is CO1 ([MG1](mg1-the-new-core-as-the-second-backend.md) R27; R20);
- a booking between GL accounts when a window settles: none is made (R19; [MG1](mg1-the-new-core-as-the-second-backend.md) R27). The new core's half was settled before: it books nothing when a window settles (ADR 0008 point 44), and [CL3](cl3-the-gl-and-the-posting-engine.md) builds no booking for it;
- a clearing that delivers by itself a payment whose payee is at this bank: a later candidate, with the clearing house as a service of its own ([../overview.md](../overview.md), section 7). Until then an operator delivers it (R7);
- what the bank reports of a booking of clearing that the backend never makes, beyond a log entry: CH7;
- reading one inward payment, or one payment that comes back, through an operator route: CH10 ([CH roadmap](../roadmaps/ch-channel-layer.md), section 5). CH5 reads a window (R21);
- a credit that a backend refuses, for an account that is closed or blocked, that it does not have, or in another currency: CH10 (CH4, "It leaves these to later items");
- how a payment that came back is written in camt.053: CH8.

### The choices the roadmap left

The CH roadmap left these to this spec (item CH5, and section 7, rows 22, 23 and 24).

| Choice | Decided | Rule |
|---|---|---|
| What makes a settlement window happen (row 22) | An operator asks for one, through an operator route, and `bank-worker` carries it out. In CH nothing else makes a window happen. | R11, R14, R20 |
| A window at a time of day | Not built. With Fineract behind the bank no business date follows the real calendar (LG4 R13), so a time of day says nothing about the bank's day. The first item that has a backend on the real calendar adds a second asker of the same window, by the clock, and says how the payments module learns which holds. | R20 |
| The calendar of working days | None is built. A window happens when it is asked for, whatever the day. New Zealand's clearing has settled on every day of the year since 26 May 2023, so the item that builds the window at a time of day has no calendar to bring unless it finds a reason for one. | R20 |
| What a window does | It takes everything that waits in clearing as its batch. The accepted payments of the batch are sent. The credits of the batch are booked: the inward payments, and the payments that come back. It is settled when every credit of its batch is booked. | R15 to R17 |
| When an inward payment is booked | At the next settlement window after it was injected, not at the injection. So are the credits of payments that come back. | R10, R16 |
| Who decides that a payment comes back | An operator, who stands for the payee's bank: by the payment id, with a return reason. Only a payment that was sent can come back. It comes back in whole, and once. | R12 |
| The return reasons | ISO 20022's codes for return reasons. The bank knows six today and takes no other from an operator: `AC01`, `AC04`, `AC06`, `AG01`, `MD07` and `MS03`. | R5 |
| A payee at this bank (row 23) | No path of its own, as suggested. The bank does not look at a payee's account, so the payment is sent through clearing like any other. Clearing delivers nothing by itself: what arrives on the payee's account is the inward payment that an operator injects. | R7 |
| What settlement books in the backend (row 24) | Nothing more, as suggested. A window asks the backend for the credits of what arrives, and for nothing else. The port gets no booking between GL accounts. | R19 |
| The states of a payment after it was accepted | `sent`, when a window has taken it, and `returned`, when the credit that sends it back is booked. They are in the row of state that CH4 made, with the window. | R13 |
| The entry of an inward payment | A credit entry with the payer as `counterparty`, and the `reference` when one came. It has no `endToEndId` and no `returnOf`. | R3 |
| The entry of a payment that came back | A credit entry whose `returnOf` is the payment's debit entry, with a `returnReason`, and with the `endToEndId`, the `counterparty` and the `reference` of that debit entry. | R4 |
| The contract change | Version `0.4.0`. The entry of `0.2.0` has every field these entries need, so no schema changes. The description gains the rules of the two sorts of entry and the list of return reasons, and `returnReason` is served for the first time. | R1, R2 |
| How a repeat of an operator's request is made harmless | By a request id, on each of the three `POST` routes: each asks for an event. A request that the bank answers with a no records nothing and uses up no request id. | R8 |
| How an operator learns what a window did | By the route that reads a window: its state, how many payments it sent, how many credits it has, and how many of them are not booked yet. | R21 |
| How often `bank-worker` looks for work of clearing | Every 10 seconds, unless the configuration says otherwise. | R14 |
| Two at work on clearing | One application lock for all of clearing. Only `bank-worker` asks a backend for a credit of clearing, and one tick at a time. | R14 |
| What stops a feed | One more item cannot be taken in: a movement whose booking returns a booking that no entry of the feed carries. | R30 |

### What was found while this spec was written

Nothing was sent to Fineract for this spec. One thing was tried on a SQL Server, on 2026-12-23, and two things were read outside the repository on the same day.

- **The entry already has every field.** The roadmap asks for a contract change "if the entry of CH3 does not already have every field these entries need". It has: `counterparty`, `reference`, `returnOf` and `returnReason` are in the description from `0.2.0`, and one example of `0.2.0` already shows an inward payment and a payment that came back. What the description lacks is what a client may rely on of such entries, and which return reasons the bank gives. That is the contract change (R1, R2).
- **The example of `0.2.0` was written before the rule.** In `examples/listEntries/paymentAndReturn.response.json` the credit that sends the payment back has the payment's `endToEndId` and its payee, and no `reference`, though the debit entry has one. R4 says that such a credit carries all three, so the example gains the reference.
- **Nothing of Fineract changes.** The port's booking takes a credit (CH4 R31), the adapter books one as a deposit that carries the booking reference (CH4 R35 to R39), the stand-in takes it (CH4 R49), and a legacy-bank check of CH4 books one on a real Fineract (CH4 R51). CH5 is the first caller. So LG6 gains no rule for this spec.
- **`Payments` cannot look at an account.** It may not reference `Channels` or `Core.Accounts` (ADR 0001 point 5), and the port has no question "is there such an account, and in which currency". So an operator's inward payment for an account that the backend does not have, or in another currency than the account's, is recorded, and its credit is never booked: the Fineract adapter answers such a booking "try again later" (CH4 R37). CH2 took the same for a feed that an operator starts for an account that is not there (CH2 R40). "What these rules do not see" says what this leaves, and what would close it. The user accepted the spec on 2026-12-23 with this left open.
- **The bank has no name for the payer of a payment between two of its own customers.** An instruction names the payee and not the payer, and the channel layer keeps no name of a corporate customer (CH3 R7). And `Payments` cannot tell that a payee's account is at this bank: it is a text with no fixed spelling (CH4 R11). So a clearing that delivered such a payment by itself would have to make up half of the entry. This is why R7 leaves the delivery to an operator, who types the payer as any other bank's clearing message would give it.
- **The first consumer reads an end-to-end id as its own.** It parses the end-to-end id of a line as a GUID ([../consumers/mywealth.md](../consumers/mywealth.md), section 3), and refuses a whole page for one line it cannot read. A payer's end-to-end id is the payer's, in the payer's form. So an inward payment has none on its entry, and the operator's request has no field for one (R3, R9).
- **Intake reads "undone" from any return of.** Today a movement counts as undone when some entry of the feed has it as its return of (`IntakeRun`, and CH2 R37 and R39). Until CH5 only an entry made from an undoing has a return of, so the two are the same. From CH5 on, a credit that sends a payment back has one too. R31 makes "undone" mean undone by an undoing, so that a hand's undo of a debit that has already come back is still taken in, and the backend balance check still agrees.
- **What is known of a booking assumed an instruction.** `payments.Booking` has a payment id that must be there, and what the payments module says of a booking has an end-to-end id that must be there (CH4 R26). An inward payment has neither. The table gets a second parent, and the end-to-end id may be absent (R22, R26).
- **A unique constraint counts two nulls as equal.** `UQ_Booking_PaymentId_Direction` would let one inward payment have a credit and refuse the second. The script puts two filtered unique indexes in its place. It was run on SQL Server, in one transaction, on a database that the scripts `0002` to `0005` had built and that held an instruction: the column `PaymentId` was made nullable with its foreign key in place, the indexes were made after a `GO`, and each constraint under "Tables" refused what it is there to refuse.
- **ADR 0007 already names both events.** Its point 31 gives "an inward payment, a settlement window" as requests that ask for an event and need a request id. A request for a window has no content beside its request id, so the same request id always gets the first answer and never `requestIdReused`.
- **The operator frame reads an object no deeper.** A route names a field as an object, and reads what is in it itself (CH2 R58). The route of an inward payment has two: `amount` and `payer` (R9).
- **The operator frame has the kind `requestIdReused`, and no route can give it.** The kind is in the frame's list from CH2, and what answers a route gives back a result, `invalidRequest` or "try again later" (CH2 R61). R24 adds the fourth.
- **New Zealand's clearing settles every day.** ADR 0003 says so "from memory; CH5 checks it". Payments NZ's own pages say that from 26 May 2023 its participants process electronic payments on every day of the year, weekends and public holidays included, under the project it calls SBI365. So nothing in New Zealand's clearing asks for a calendar of working days (R20).
- **The return reasons exist.** The six codes of R5 were read in the tables of ISO's return reasons that several banks and payment services publish, which agree on each: `AC01` `IncorrectAccountNumber`, `AC04` `ClosedAccountNumber`, `AC06` `BlockedAccount`, `AG01` `TransactionForbidden`, `MD07` `EndCustomerDeceased` and `MS03` `NotSpecifiedReasonAgentGenerated`. ISO's own file was not read: its site refuses an automated request, as it did for CH3 and CH4. The user accepted the six codes with this spec. The element that carries the code in `camt.053.001.08` was checked by CH3.

## Rules

The words of CH1, CH2, CH3, CH4 and CH9 hold here: the frame, a problem; activity, a movement, a page, a run, a tick; the operator frame, an operator's name; the caller, the bank under test, the test backend, the reference consumer; an instruction, the record, an answer, a booking, the canned booking backend; the adapter, the stand-in. Words added below.

- **Clearing** is the work of R14: what `bank-worker` does for simulated clearing.
- A **window** is a settlement window, as R11 records it. Its **batch** is what it takes at its cut-off (R15).
- An **inward payment** is one that an operator injected (R10). Its **payer** is the name and the account that the operator gave.
- A **return** is the record that an outward payment comes back (R12). It is not a statement entry here: where an entry is meant, the rule says "the entry".
- A **clearing booking** is a booking that waits for a window: the credit of an inward payment, or the credit of a return.
- A **request id** is the id of ADR 0007 point 31, in the form of R8.
- The **clearing lock** is the lock of R14.

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.4.0`.** The contract change of this spec is four things in `docs/contracts/`: the description at `0.4.0`, the entry `0.4.0` of the changelog, the example `listEntries/paymentAndReturn.response.json` with the reference on its last entry, and `0.4.0` under "Described" in the table of versions. They are written with this spec and are a build contract when this spec is accepted. The description is the source of truth for the shapes. Where the two disagree on a shape, the description is right and this spec is corrected. | ADR 0006 points 14 and 69; CH roadmap, principle 1 | Contract tests (CH1 R1 to R11) |
| R2 | **What changes on the wire.** No route, no schema and no field is added, and none changes its form. Three things are new for a client: the feed has entries of two sorts that it did not have, which R3 and R4 describe; `returnReason` is written for the first time; and the description promises more of an entry than `0.3.0` did. A promise made stronger is a compatible change (ADR 0006 point 16), so the version is a minor one. | ADR 0006 points 11 and 16; CH3 R4 | Contract tests |
| R3 | **An inward payment in the feed** is one credit entry, made from the movement that its credit booked. It has the six fields of every entry, with the kind `ordinary`; `counterparty`, which is the payer, by the name and the account that came with the payment; and `reference`, when one came. It has no `endToEndId`, no `returnOf` and no `returnReason`. The bank writes the payer and the reference as they were given, code point for code point. | CH3 R4; ADR 0005 points 5, 8 and 25; ADR 0006 points 58 and 60; CH roadmap, item CH5 | Contract tests |
| R4 | **A payment that came back, in the feed,** is one credit entry, made from the movement that the credit of its return booked. Its `returnOf` is the entry id of the payment's debit entry, which is an entry of the same feed. It has the amount of that entry, and its `endToEndId`, its `counterparty` and its `reference` when it has one: the instruction id, the payee and the text of the instruction. It has `returnReason`, the code of R5. Its kind is `ordinary`. A payment comes back in whole, and at most once: no second entry with a `returnReason` names the same debit entry. An entry made from an undoing has no `returnReason`, as before (CH3 R4). | ADR 0005 points 6, 8, 23 and 25; ADR 0006 points 48 and 49; CH3 R4; CH roadmap, item CH5 | Contract tests |
| R5 | **The return reasons.** `returnReason` is a code of ISO 20022's external code set for return reasons, 1 to 4 letters and digits, as ISO writes it. It is not an enumeration of the description: the description lists the codes the bank gives today, and says that the list grows and what a client does with a code it does not know. The payments module holds the list once, as the table "The return reasons" under "Domain types" has it: `AC01`, `AC04`, `AC06`, `AG01`, `MD07` and `MS03`. It takes no other code from an operator, so a code that was typed wrong is not on an entry for ever. A real clearing would hand the bank whatever code the other bank gave. The list is widened, by a contract change, when one is needed. From CH6 on the bank gives two more, `MS02` and `FOCR`, for an inward payment that went back. It gives them itself, and takes neither from an operator ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R6). | ADR 0006 point 49; CH3 R5; CH4 R5, as the pattern | Tests; contract tests |
| R6 | **What the description says in prose.** The section "Payments in the feed" of the description's introduction holds the rules that no schema can express. Each is kept by a contract test: an inward payment is a credit entry with a `counterparty` and no `endToEndId`; a payment that came back is a credit entry whose `returnOf` is the payment's debit entry, with that entry's amount, `endToEndId`, `counterparty` and `reference`, and with a `returnReason`; a payment comes back in whole and at most once; neither sort of entry comes before a settlement window has passed, and no request of a client makes one come sooner; a debit entry says that the money has left the account, not that the payee has it; and an entry by which the bank took one of its own back has a `returnOf` and no `returnReason`. | ADR 0006 point 4; ADR 0005 point 58 | Contract tests |

### Simulated clearing

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **What simulated clearing is.** The payments module stands for the clearing between this bank and every other, and an operator stands for the other banks. The operator does three things, each through an operator route of R25: injects an inward payment (R10), says that an outward payment comes back (R12), and asks for a settlement window (R11). Clearing does nothing by itself: no payment comes back and no money arrives unless an operator said so, and no rule reads a payee's account to decide either. A payment whose payee is at this bank has no path of its own. It is debited, sent and, if the operator says so, returned like any other, and what arrives on the payee's account is an inward payment that an operator injects. The bank keeps no link between the two. From CH6 on an operator does a fourth thing, for the payer's bank: it recalls an inward payment, and the bank gives the money back when the account holds it ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R21). | CH roadmap, item CH5 and section 7, row 23; ADR 0007 points 5 and 6; CH4 R11 | Tests; review |
| R8 | **A request id** is 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly: the form of an instruction id. An operator makes it up. It is unique among the requests of one route, and a key of the database keeps it so. Each of the three use cases of R10 to R12 begins, in its one transaction, by reading the record that its route has under the request id. When there is one with the same content, the answer is the first answer, and nothing is written. When there is one with other content, the answer is "request id reused", nothing is written, and one entry of level `Warning` is logged. Of two requests at once with one request id, one writes, and the other is refused by the unique key, reads the record, and is answered as a repeat. A request that is answered with a no (R12) writes nothing and uses up no request id: nothing was done that a repeat could do twice. A record is kept for ever. | ADR 0007 points 29, 31 and 32; ADR 0005 point 43, as the pattern | The database; tests |
| R9 | **The form of an inward payment.** The request names the account to pay into, an amount, a payer with a name and an account, and perhaps a reference. It is refused with `invalidRequest`, and a `detail` that names the field, before anything is read from the database, when: the request id is outside the form of R8; the account number is outside its one spelling; `amount` is not an object with exactly the two strings `amount` and `currency`; the currency is no currency of CH2 R1; the amount is not read in that currency by CH4 R8, which reads none of more than 21 characters ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R11), or is zero or below; `payer` is not an object with exactly the two strings `name` and `account`; the payer's name has more than 140 characters, the payer's account more than 34, or the reference more than 140; or any of the three is empty or holds a character that the schema `Text` does not allow. A length is counted in Unicode code points. Nothing is trimmed, cut or changed. The bank makes no other check: not of the payer, and not whether the account exists, has a feed, or is in that currency. The request has no field for an end-to-end id. | ADR 0007 points 22 and 24; ADR 0006 points 55 and 58; ADR 0004 points 7 and 16; CH4 R11, as the pattern | Tests |
| R10 | **Injecting an inward payment.** `Payments` has a use case that is given the request of R9 and the operator's name, and reads the system time from the `TimeProvider`. In one transaction of the `payments` module schema, after the read of R8, it writes three rows and nothing else: the inward payment, with a new inward payment id, the request id, the content, the operator's name and the time; the booking of its credit, with a new booking reference; and the clearing booking of that reference, in the state `waiting`. It answers **recorded**, with the inward payment id. It asks no backend, so `bank-api` needs none for it. The content that R8 compares is the account number, the amount as money, the payer's name, the payer's account, and the reference, which both have or both lack; a text is compared exactly, as CH4 R18 says. An inward payment id is made as a payment id is (CH4 R16), and is never shown to a client. | ADR 0005 points 2, 6 and 47; ADR 0007 points 31, 33 and 38; ADR 0002 point 38 | The database; tests |
| R11 | **Asking for a settlement window.** `Payments` has a use case that is given a request id and the operator's name. In one transaction, after the read of R8, it writes one row: the window, with the next window number, the request id, the operator's name, the system time, and the state `requested`. It answers **recorded**, with the window number. A request for a window has no content, so the same request id always gets the first answer. A window that is recorded is not taken back (ADR 0007 point 37). Any number of windows may be recorded and not yet carried out: the first takes what waits, and the next takes what has come since, which may be nothing. `bank-api` carries no window out. | ADR 0007 points 31 and 33 to 37; ADR 0001 points 23 and 25 | The database; tests |
| R12 | **Saying that an outward payment comes back.** `Payments` has a use case that is given a request id, a payment id, a return reason and the operator's name. A request id outside the form of R8, a payment id that is not 1 to 35 letters, digits and hyphens, and a return reason that is not a code of R5 are refused with `invalidRequest` before anything is read. In one transaction, after the read of R8, it answers the first of these that holds. **Unknown payment**: no instruction has the payment id. **Not an outward payment**, from CH6 on: the payment id is that of a return instruction, whose payment has gone back to its payer and never comes back again ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R19). **Already returned**: a return is recorded for the payment, under another request id. **Not sent**, with the state: the instruction is `received`, `accepted` or `rejected`, so it has not left the bank. Otherwise the instruction is `sent`, and the use case writes three rows: the return, with the payment id, the request id, the return reason, the operator's name and the time; the booking of its credit, with a new booking reference, for the payment; and the clearing booking of that reference, in the state `waiting`. It answers **recorded**. The credit is for the account and the amount of the instruction: a payment comes back in whole. The primary key of the return is the payment id, so of two requests at once for one payment, one writes and the other is answered already returned. The state of the instruction stays `sent` until the credit is booked (R16). The content that R8 compares is the payment id and the return reason. | ADR 0005 points 2, 4, 6 and 47; ADR 0007 points 23, 31 and 38; CH roadmap, item CH5 | The database; tests |
| R13 | **The states.** An instruction's row of state (CH4 R23) gets two states more, and the window that brought it there. From `accepted` it goes to `sent`, when a window takes it, and from `sent` to `returned`, when the credit of its return is booked. It goes no other way: never back, never from `rejected` anywhere, and never from `accepted` to `returned`. The row holds the window number from `sent` on: that of the window that sent it. A clearing booking has a row of state of its own: `waiting` from the transaction that records it, `settling` when a window takes it, with that window's number, and `booked` when the backend has made it, or from CH10 on `refused`, with the reason, when the backend will not ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R13). A window is `requested`, then `settling` from its cut-off, then `settled`. None of the three ever goes back. Nothing reads an answer from a state, as before. From CH6 on this holds for a return instruction too, but that `sent` is its last state: it is never `returned` ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R19). This changes CH4 R23. | ADR 0005 points 2 and 50; CH4 R23; CH roadmap, item CH5 | The database; tests |
| R14 | **Clearing** runs in `bank-worker` and nowhere else. The first tick is when the host has started, and the next begins one interval after the one before it has ended. The interval is `Payments:Clearing:Interval`, and is 10 seconds when the configuration gives none. A tick that finds the booking gate closed ends at once and has changed nothing: no window is cut off, no booking is asked for and no window is settled ([CO2](co2-the-change-of-backend.md) R17). Otherwise a tick first takes the clearing lock: one exclusive application lock (`sp_getapplock`) with a fixed name, owned by the session, without waiting. When the lock is not free the tick ends and has changed nothing. It holds one connection from the lock to the release, and every transaction of the tick is made on that connection. Under the lock it does, in this order: the cut-off of each window that is `requested`, the lowest number first (R15); the bookings (R16); and the settling of each window that R17 lets settle. The lock is released when the tick ends, and SQL Server releases it when the connection ends, however that happens. So a window is carried out once, however often its row is seen and however many `bank-worker`s run. A failure on one window or one booking ends neither the tick nor the host. Every wait goes through the `TimeProvider`. When the host is asked to stop, clearing begins no other step, and brings the one it is at to its end, with the limit of 20 seconds that completion has (CH4 R24). A step that is cut off leaves what the table of R18 says. A failure of a tick once the host was asked to stop, which is not the cancellation itself, is logged at level `Error` as it is at any other time, and clearing ends as a stop ends it, with no fault of its own: a read of the store that the stop cuts off is such a failure, and so is a backend that throws as it is cut off. With no backend, clearing runs no tick (R34). | ADR 0001 points 23, 25 and 26; ADR 0007 point 35; ADR 0005 point 48; ADR 0003 point 6; CH4 R20 and R24, as the pattern | Tests |
| R15 | **The cut-off** of a window is one transaction. It gives the window's number to every clearing booking that is `waiting`, which becomes `settling`; and to every instruction whose state is `accepted`, which becomes `sent`. It moves the window to `settling` and writes the system time as its cut-off. These are the window's **batch**: what was waiting when the transaction ran, whenever it was recorded. What comes a moment later is for the next window. An instruction that is `sent` has left the bank: nothing more is asked of anyone for it, and from then on it can come back (R12). The transaction changes a window only while it is `requested`, so a second cut-off of one window does nothing. From CH6 on an instruction whose state is `accepted` may be a return instruction: it is sent and counted like any other ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R19). | ADR 0005 points 2 and 48; ADR 0007 point 35; ADR 0002 point 38 | Tests |
| R16 | **The bookings.** For each clearing booking that is `settling`, by the number of its window and then by its booking reference, at most 100 in a tick, on from the one that the worker asked for last and round again from the lowest window ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R9), one after the other: clearing asks the port to book a credit, on the account and for the amount of the inward payment or of the returned payment's instruction, under the booking reference, with no transaction open. When the port answers **booked**, one transaction moves the clearing booking to `booked` and, when the booking is the credit of a return, moves the instruction from `sent` to `returned`. When it answers **try again later**, the clearing booking stays as it is, one entry of level `Warning` is logged, from CH10 on what the port said is kept ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R16), and clearing goes on to the next: the booking is asked for again in each round, which is the next tick when no more than 100 are `settling`, with the same booking reference, for as long as it takes. A credit that the port answers **refused** ends: from CH10 on one transaction moves the clearing booking to `refused`, with the reason, and it is never asked for again ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R13 to R15). A refusal for lack of money alone is a fault, since no credit needs any: it is logged at level `Error`, nothing is written, and the booking stays `settling`. A credit is given up for nothing but a refusal, and never marked `booked` without the backend. | ADR 0005 points 47 and 48; ADR 0003 points 17 and 35; ADR 0002 point 38; CH4 R31 to R33 | Tests |
| R17 | **A window is settled** when it is `settling` and no clearing booking of its batch is `settling`: one transaction moves it to `settled` and writes the system time. A window whose batch has no clearing booking is settled in the tick of its cut-off. A window does not wait for another: one that is kept from settling by a booking that the backend does not make keeps no later window from its cut-off, and no payment from being sent. | ADR 0005 point 2; CH roadmap, principle 3 | Tests |
| R18 | **A stop after each step leaves nothing half done.** The table "A window that stops" below says what the store and the backend hold after a stop at each place, and what the next tick then does. There is no step that undoes anything. | CH roadmap, principle 3; ADR 0002 point 38 | Tests |
| R19 | **What a settlement books.** A window asks the backend for the credits of R16 and for nothing else. It books nothing for a payment that it sends: that payment was debited when it was accepted (ADR 0005 point 48). It books nothing between GL accounts. In Fineract the other side of every deposit and every withdrawal is the GL account `Settlement` (LG6 R41), so that account already holds what has gone into clearing less what has come out, and it is the legacy bank's settlement account. The port stays as CH4 left it. The new core books nothing of its own when a window settles either: money that comes in or leaves is booked against the settlement account of its currency when an account is credited or debited (ADR 0008 points 43 and 44), and [CL3](cl3-the-gl-and-the-posting-engine.md) builds no booking for a window. For a window the new-core adapter is asked for the credits of R16 and for nothing else, like every adapter ([MG1](mg1-the-new-core-as-the-second-backend.md) R27). | CH roadmap, section 7, row 24; LG6 R41; ADR 0005 point 5; ADR 0008 points 43 and 44 | Review; tests |
| R20 | **No time of day, and no calendar.** In CH a window happens when an operator asks for one, and at no other time. The payments module reads no time of day, keeps no business date and asks the port for none: every booking of a window is dated by the backend (CH4 R31). The bank's time zone is configuration, and a type, from [CL1](cl1-business-date-and-clock.md) on, for the new core alone: the payments module reads neither, and a settlement window at a time of day still waits for a backend on the real calendar. No calendar of working days is built: a window that is asked for is carried out, whatever the day. ADR 0003 point 12 stands for a backend whose business date follows the real calendar: a window at a time of day comes as a second asker of R11, beside the operator, and with it how the payments module learns whether the backend follows the real calendar. MG1 can put such a backend behind the bank, and MG builds no window at a time of day: it comes with CO1 ([MG1](mg1-the-new-core-as-the-second-backend.md) R27). | CH roadmap, section 7, row 22; ADR 0003 points 12, 15 and 17, and Consequences; LG4 R13 | Architecture test (SK4); review |
| R21 | **Reading a window.** `Payments` has a use case that is given a window number and reads, in one statement and with no lock: the window's state, who asked for it and when, when it was cut off and when it was settled, how many instructions it sent, how many clearing bookings its batch has, how many of them are still `settling`, and from CH10 on how many are `refused` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R23). For a number that no window has, it answers **unknown window**. This is how an operator learns the outcome of a window (ADR 0007 point 36). What became of one inward payment or of one return is read from its window: a booking that is not made keeps the last number above zero. | ADR 0007 points 30 and 36 | Tests |
| R22 | **What is known of a booking.** What the payments module says of a booking reference (CH4 R26) now covers the credits of clearing, and has one thing more, the return reason. For the debit of an instruction it says what it said, with no return reason. For the credit of an inward payment: the account number, the direction credit and the amount of the inward payment; no end-to-end id; the payer's name and account as the counterparty; the reference, or none; no booking returned; and no return reason. For the credit of a return: the account number and the amount of the instruction, and the direction credit; the instruction id as the end-to-end id; the payee as the counterparty; the reference of the instruction, or none; the booking reference of the instruction's debit as the booking it returns; and the return reason. The end-to-end id may now be absent. A booking reference is known from the transaction that records it, whatever its state, and what is said of it never changes. It is still read in one statement, with no lock. This changes CH4 R26. From CH6 on it covers the debit of a return instruction and the debit of a recall too: each has the payer as its counterparty, and returns the credit of the inward payment, with a return reason ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R29). | ADR 0005 points 4, 5, 8 and 25; CH4 R26 | Tests |
| R23 | **What is logged and counted.** One entry of level `Information` each when an inward payment is recorded, with the inward payment id, the account number, the amount as `250.00 NZD` and the operator's name; when a return is recorded, with the payment id and the return reason; when a window is recorded, with its number; at a cut-off, with the window's number and the two counts of its batch; when a clearing booking is booked, with the inward payment id or the payment id; and when a window is settled. The meter `MyBank.Payments` has two counters more: `mybank.payments.clearing.bookings.booked`, which goes up by 1 with each clearing booking that is booked, with the attribute `inwardPayment` or `return`; and `mybank.payments.clearing.windows.settled`. CH10 adds a third counter, and an entry of level `Error`, for a credit that is refused ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R15). No log entry holds a payer's name, a payer's account or a reference. | CH4 R25; ADR 0007 point 39 | Tests |

A window that stops (R18). "The next tick" is the next tick of clearing that gets the clearing lock.

| The work stops | The store then holds | The backend holds | The next tick |
|---|---|---|---|
| Before the transaction of R11 has committed | No window | Nothing | Finds nothing. The operator's repeat records the window. |
| After it, and before the cut-off | The window, `requested`. What waits, still waiting | Nothing | Makes the cut-off. |
| After the cut-off, and before a credit is asked for | The window and its clearing bookings, `settling`. Its payments, `sent` | Nothing | Asks the port for each credit. |
| While the port is asked, or after its answer was lost | The same | The credit, or nothing | Asks the port with the same booking reference. A credit that was booked is found and is not booked again (CH4 R33). |
| After the port has answered booked, and before `booked` is written | The same | The credit | Asks the port, which answers booked, and writes `booked`, and `returned` for a return. |
| After the port has answered refused, and before `refused` is written | The same | Nothing | Asks the port, and writes what it is then told (CH10 R13). |
| After every clearing booking of the batch is `booked` or `refused`, and before the window is settled | The window, `settling` | Every credit of the batch | Settles the window. |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **The table of `Payments`.** `Payments` gives its operator routes in one public table (CH2 R61), which holds the four routes of R25, each under `/operator/payments/`. `bank-api` hands it to the operator frame beside the table of `Channels`, and `bank-worker` hands the frame none. `Payments` maps no route itself. What answers an operator route may now give back one thing more: **request id reused**, which the frame writes as `409`, `requestIdReused`, with no `detail`. The kind is in the frame's list from CH2. This changes CH2 R61. | ADR 0007 points 7, 25, 41 and 43 to 45; CH2 R61 | Tests |
| R25 | **The four routes.** `POST /operator/payments/inward-payments` calls the use case of R10. `POST /operator/payments/returned-outward-payments` calls that of R12. `POST /operator/payments/settlement-windows` calls that of R11. `GET /operator/payments/settlement-windows/{windowNumber}` calls that of R21, and is refused with `invalidRequest` for a value in the path that is not a whole number from 1 to 2147483647, in digits. Each `POST` is given the operator's name by the frame, has a request id, and is harmless to repeat by it (R8). Each route does nothing but call its use case and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. A response of these routes may hold a payment id, an inward payment id and a window number, and holds no booking reference. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the routes (CH2 R63), and a form that a request id may have. | ADR 0007 points 7, 9, 22 to 26, 28 to 31, 36, 46 and 48; CH2 R62, as the pattern | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **The script of the payments module.** `database/schema/0006_simulated_clearing.sql`, owned by `Payments`, creates the four tables `payments.SettlementWindow`, `payments.InwardPayment`, `payments.OutwardReturn` and `payments.ClearingBooking`, and changes two. On `payments.Booking` the payment id may be null, there is an inward payment id, exactly one of the two is there, and each parent has one booking for each direction at most. On `payments.PaymentState` there are the two states of R13 and the window number, which is there exactly when the state is `sent` or `returned`. It changes no row: every booking and every state that CH4 wrote stays as it is. The `DbContext` of `Payments` maps the eight tables. | ADR 0002 points 14 to 17 and 22; ADR 0005 point 2 | Script tests (SK2 R31 to R39; CH2 R12 and R13) |
| R27 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on `payments.InwardPayment` and on `payments.OutwardReturn` to `payments_module`, and `DELETE` on `payments.SettlementWindow` and on `payments.ClearingBooking`. So the module login can record an inward payment and a return, and can never change or remove one, and can never remove a window or a clearing booking. The denials of CH4 R28 stand: a booking is still written once. | ADR 0002 point 13; ADR 0005 points 2 and 50 | The database; tests |
| R28 | **The script of the channel layer.** `database/schema/0007_entry_return_reason.sql`, owned by `Channels`, adds one column to `channels.StatementEntry`, which may be null: `ReturnReason`. A check keeps it to an entry that was made from a movement, has a return of and carries a booking reference. It changes no row, and an entry that is in the store keeps null for ever. The `DbContext` of `Channels` maps it. | ADR 0002 points 14 to 17; ADR 0005 points 11 and 13; CH3 R4 | Script tests; the database; tests |

### Intake and the feed

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **The return of, from a booking.** When what the payments module says of a movement's booking (CH4 R43) names a booking that it returns, intake finds the entry of the same feed that carries that booking reference: in the store, or earlier in the same page. The entry made from the movement gets that entry's entry id as its return of, and the return reason as its return reason, beside what CH4 R44 gives it. It is still an entry made from a movement, with the movement's own direction, amount, dates, kind and source reference (CH2 R36). An entry made from the credit of an inward payment has the booking reference, the counterparty and the reference when there is one, and no end-to-end id, no return of and no return reason. The copies are made when the entry is appended and are never read from the payments module again. This adds to CH4 R44. | ADR 0005 points 4, 11, 23 and 25 | Tests |
| R30 | **One more item that cannot be taken in.** A movement whose booking returns a booking reference that no entry of the feed carries, or that an entry of the feed carries in the movement's own direction (`itemReturnsUnknown`). It stops the feed as CH2 R39 says: nothing of the page is taken in, and the position does not move. A backend gives an account's activity in the order in which it recorded it (CH2 R26), and the debit of a payment is booked before the payment can come back, so its entry is there before the credit is read. The reason is the sign of a store that does not fit the backend beside it. This adds to CH2 R39 and to CH4 R45. | ADR 0005 points 21 and 25; CH2 R39 | Tests |
| R31 | **Undone means undone by an undoing.** A movement of the feed has been undone when the feed has an entry made from an undoing whose return of is the movement's entry. An entry made from a movement, whatever its return of, undoes nothing. So an undoing of a debit that has already come back is taken in, and so is an undoing of the credit that sent it back: each is activity of the backend, and the statement balance has to follow it. A second undoing of one movement still cannot be taken in (`itemUndoneTwice`). This changes what CH2 R37 and R39 read, not what they say. | ADR 0005 points 22 and 23; CH2 R37 and R39 | Tests |
| R32 | **Serving it.** The feed route writes `returnReason` for an entry whose column holds one, in the form of the description, and leaves it out when the column is null. `returnOf` is written from its column as before, for an entry made from an undoing and for one of R29 alike. This changes CH3 R4 and its table "The fields of an entry". | CH3 R4 and R25; ADR 0006 point 60 | Tests; contract tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **Composing.** `bank-api` composes the three use cases of R10 to R12 and the reading of R21, and hands the operator frame the table of R24. It carries no window out and asks no backend for a credit. `bank-worker` composes clearing, with the booking side of the backend that `Backend:Name` names (CH9 R1). `Payments:Clearing:Interval` is a time span as .NET reads one, from 1 second to 1 hour, in the configuration of `bank-worker`. A value outside that form is a problem that names the variable, and with a problem `bank-worker` does not start, as CH2 R50 says. `bank-api` does not read it. | ADR 0001 points 5 and 23 to 25; ADR 0007 points 33, 34 and 45; SK3 R13 | Architecture test (SK1 R7); tests |
| R34 | **A host with no backend.** A `bank-api` that has no backend still takes the three requests of R10 to R12 and answers the read of R21: each reads and writes its module's schema alone. A `bank-worker` that has no backend runs no tick of clearing, and its one entry of CH2 R49 says so too. A window that is recorded then stays `requested` until a `bank-worker` with a backend runs. | CH2 R49; CH4 R48 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **The bank under test** (CH3 R29) runs clearing every second. A contract test injects an inward payment, says that a payment comes back and asks for a window through the operator routes of R25, at the operator listener, and learns that a window is settled by the route that reads it, which it asks as CH3 R32 says a client waits. It never writes to the database and never reads it (CH3 R31). The test backend needs nothing new: its count of the movements that the bank asked for (CH4 R52) now also counts the credits of clearing, and its hooks do to a credit what they do to a debit. | CH3 R29 to R32; CH4 R52; ADR 0006 point 67 | Contract tests |
| R36 | **The reference consumer knows the two sorts of entry.** It refuses a page, which fails the test, when: an entry has a `returnReason` and no `returnOf`; a credit entry with no `returnOf` has an `endToEndId`; an entry with a `returnReason` is not a credit entry, or its `returnOf` names an entry that is not a debit entry with an `endToEndId`; such an entry differs from the debit entry it returns in the amount, the `endToEndId`, the `counterparty` or the `reference`; or two entries with a `returnReason` name one entry. It can say which of the instructions it holds have come back, and with which reason. The rules of CH3 R34 and CH4 R53 stand: a credit entry with a `returnOf` may carry the `endToEndId` of the debit entry, as CH4 R53 already allows. From CH6 on an entry with a `returnReason` may also be a debit entry, whose `returnOf` names the credit entry of an inward payment; and the entry that a `returnOf` with a `returnReason` names has no `returnOf` of its own ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R39). | CH3 R34; CH4 R53; ADR 0005 point 58; ADR 0006 point 23 | Contract tests |
| R37 | **The run against a bank that is already running** (CH3 R35) stays a run of reads. It holds every entry to the rules of R36, none of which needs an instruction. | CH3 R35; CH4 R54 | Contract tests; by hand |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R38 | **The local run.** The AppHost does not change: `bank-worker` has the default interval of R14, and an operator reaches the four routes at the local operator listener (CH2 R64). A legacy bank that clearing has booked a credit on is not the baseline, as after any booking of the bank (CH4 R56). | CH2 R64; CH4 R56; CH9 R41 and R42 | By hand |
| R39 | **Documents.** The root `README.md` says: what simulated clearing is and that nothing arrives before a settlement window; the three requests by hand, and the read of a window; the setting of R33; and what a `bank-worker` with no backend does with a window. `docs/operator-routes.md` gets what R25 says. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **An inward payment that the backend will never book.** Until CH10. From then on its credit ends `refused`, and its window settles ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R13 and R14). An account number that was typed wrong and still has the form of one, and an amount in another currency than the account's, are recorded (R9). The Fineract adapter answers the credit "try again later" for both, with a line at level `Error` (CH4 R37). The clearing booking stays `settling`, its window is never settled, and clearing asks again at every tick, for good. Nothing else waits for it (R17), and the read of a window shows it (R21). The health check `payments:waiting` shows that a clearing booking waits too long and since when, and not which ([CH7](ch7-credentials-and-what-the-bank-reports.md) R32). An operator cannot take it back (ADR 0007 point 37). What would close this is a refusal of the port for a booking on an account that the backend does not have, or has in another currency, and a state for an inward payment that was refused. That changes what CH4 does with such a debit as well, so it is not made here. CH10 makes it.
- **A tick that is long.** A hundred credits that are never booked keep no later one from being asked for ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R9). But a tick asks for its 100 one after the other, and when the backend answers none, each may take the time limit of a request. The round makes no tick shorter.
- **A wrong payer.** The bank keeps the payer as the operator typed it, and serves it. Nothing checks a name, an account or a reference.
- **Whether the operator's two requests fit together.** An operator who says that a payment comes back and also injects an inward payment for the same money has credited the account twice. Clearing is whatever the operator says (R7).
- **A payment that came back and was undone, or the other way.** A hand in Fineract can undo the debit of a payment that an operator also returns. The account is then credited twice, and the feed says so: two entries have the debit entry as their `returnOf`, one with a `returnReason` and one without (R31). The payments module is not told of an undoing: the instruction stays `sent` or `returned`.
- **How long a payment can come back.** For as long as the bank exists. A real clearing has a time limit, and simulated clearing has none.
- **The order within a batch.** The credits of a batch are asked for by their booking references, which are random. Two inward payments for one account may be booked in either order, and their entries follow the order in which the backend recorded them.
- **A window on a date that has ended.** A window is carried out when it is asked for, so a batch may be booked on a later business date than the one on which it was asked for. Each credit has the date that the backend gave it. No window belongs to a business date (R20).
- **How long a window takes.** Up to one interval of clearing before the cut-off, and then one request to the backend for each credit, one after the other. A backend that is slow makes a tick long, and the next tick begins one interval after it has ended.
- **An inward payment for an account with no feed.** It is booked, and no entry is made, since there is no feed to hold one. A feed that is started later takes the account's activity in from its first movement (CH2 R27), and the entry then has its payer.
- **What a client does with a return reason.** That a consumer maps a code to a reason of its own, and takes a code it does not know as "returned", is its own to keep. The reference consumer takes any code.
- **Whether an ISO code is the right one for a case.** The operator chooses the code. The bank holds only the list.

## Domain types

### In `Payments`

In the namespace `Domain` of `Payments`. They are given values and give values back, and reach no database and no port (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The request id | Text | The form of R8. Matched exactly. |
| The content of an inward payment | The account number, the amount, the payer's name and account, the reference or none | R10: when two contents are the same. |
| The return reason | Text | One of the codes of the table below. Text that is no such code makes none. |
| What may follow a state | A state of an instruction, of a clearing booking or of a window, and the next | R13: whether the second may follow the first. |
| What is known of a booking | What CH4 lists, with an end-to-end id or none, and a return reason or none | R22 |

The return reasons (R5). "ISO's name" is the name of the code in ISO 20022's external code set for return reasons.

| Code | ISO's name | An operator gives it when the payee's bank says |
|---|---|---|
| `AC01` | `IncorrectAccountNumber` | The payee's account number is wrong, or there is no such account. |
| `AC04` | `ClosedAccountNumber` | The payee's account is closed. |
| `AC06` | `BlockedAccount` | The payee's account is blocked. |
| `AG01` | `TransactionForbidden` | The payee's account may not take such a payment. |
| `MD07` | `EndCustomerDeceased` | The payee has died. |
| `MS03` | `NotSpecifiedReasonAgentGenerated` | It gave no reason. |

The use cases that reach the database or the port are not domain code: injecting an inward payment, asking for a window, recording a return, reading a window, clearing, and what is known of a booking. Each is tested against a database, with the canned booking backend where it asks one (ADR 0001 point 15).

### In `Channels`

| Calculation | Given, beside what CH2 and CH4 list | Gives back, beside what CH2 and CH4 list |
|---|---|---|
| Taking a page in | For each booking reference that a booking of the page returns: the entry of the feed that carries it, with its direction, or that none does. For each entry that the page names: whether an entry made from an undoing returns it | For each entry, its return of and its return reason, or none. Or the first item that cannot be taken in, with the reason of R30 |

## Tables

All text is matched exactly, in the binary collation. No column has a default. A text of n code points is a column of `nvarchar(2n)` (ADR 0002 point 8).

### `payments.SettlementWindow`

One row for each settlement window that an operator asked for. Its three first columns after the number are written once. Its state changes (R13).

| Column | Type | Null | Holds |
|---|---|---|---|
| `WindowNumber` | `int`, `IDENTITY` | No | The window number. The primary key, `PK_SettlementWindow`. A number may be missing: a transaction that failed used one up. |
| `RequestId` | `nvarchar(35)` | No | The request id of the operator's request. Unique, `UQ_SettlementWindow_RequestId`. |
| `RequestedBy` | `nvarchar(35)` | No | The operator's name. |
| `RequestedAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `State` | `nvarchar(10)` | No | `requested`, `settling` or `settled`. |
| `CutOffAt` | `datetimeoffset` | Yes | The system time of the cut-off. There from `settling` on. |
| `SettledAt` | `datetimeoffset` | Yes | The system time at which the window was settled. There when it is `settled`. |

### `payments.InwardPayment`

One row for each inward payment that an operator injected. Written once (R27).

| Column | Type | Null | Holds |
|---|---|---|---|
| `InwardPaymentId` | `nvarchar(35)` | No | The inward payment id (R10). The primary key, `PK_InwardPayment`. |
| `RequestId` | `nvarchar(35)` | No | The request id. Unique, `UQ_InwardPayment_RequestId`. |
| `AccountNumber` | `nvarchar(19)` | No | The account to pay into. |
| `Amount` | `decimal(19,4)` | No | The amount, above zero. |
| `Currency` | `char(3)` | No | The currency of `Amount`. |
| `PayerName` | `nvarchar(280)` | No | The payer's name, as it came. |
| `PayerAccount` | `nvarchar(68)` | No | The payer's account, in full, as it came. |
| `Reference` | `nvarchar(280)` | Yes | The reference, as it came. Null when there was none. |
| `InjectedBy` | `nvarchar(35)` | No | The operator's name. |
| `InjectedAt` | `datetimeoffset` | No | The system time at which the row was written. It decides nothing. |

### `payments.OutwardReturn`

One row for each outward payment that comes back. Written once (R27).

| Column | Type | Null | Holds |
|---|---|---|---|
| `PaymentId` | `nvarchar(35)` | No | The instruction that comes back. The primary key, `PK_OutwardReturn`, so a payment comes back once. `FK_OutwardReturn_PaymentInstruction`. |
| `RequestId` | `nvarchar(35)` | No | The request id. Unique, `UQ_OutwardReturn_RequestId`. |
| `ReturnReason` | `nvarchar(4)` | No | The code of R5. |
| `RequestedBy` | `nvarchar(35)` | No | The operator's name. |
| `RequestedAt` | `datetimeoffset` | No | The system time at which the row was written. |

### `payments.Booking`

Changed (R26). Every row that CH4 wrote keeps its payment id, and has null in the new column.

| Column | Type | Null | Holds |
|---|---|---|---|
| `PaymentId` | `nvarchar(35)` | Yes, from CH5 | The instruction the booking is for: its debit, or the credit that sends it back. Null for the booking of an inward payment. |
| `InwardPaymentId` | `nvarchar(35)` | Yes | The inward payment the booking is for. `FK_Booking_InwardPayment`. `CK_Booking_Payment`: exactly one of the two is there. |
| `Direction` | `nvarchar(6)` | No | `debit` or `credit`. Unique with each parent that is there, `IX_Booking_PaymentId_Direction` and `IX_Booking_InwardPaymentId_Direction`: an instruction has one debit and one credit at most, and an inward payment has one credit. From CH6 on an inward payment may have a debit too: that of its recall ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R31). |

The account and the amount of a booking are those of its instruction or of its inward payment. The booking that a credit returns is the debit of the same instruction: the store needs no column for it.

### `payments.ClearingBooking`

One row for each booking that waits for a settlement window, or waited for one. Its rows change (R13).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BookingReference` | `nvarchar(35)` | No | The booking. The primary key, `PK_ClearingBooking`. `FK_ClearingBooking_Booking`. |
| `State` | `nvarchar(10)` | No | `waiting`, `settling` or `booked`, and from [CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R41 on `refused`. |
| `WindowNumber` | `int` | Yes | The window whose batch the booking is in. `FK_ClearingBooking_SettlementWindow`. There from `settling` on. |
| `Since` | `datetimeoffset` | No | The system time at which the booking came into this state. |
| `RefusalReason` | `nvarchar(20)` | Yes | Why the backend refused the booking, on a row that is `refused` (CH10 R13 and R41). |

`IX_ClearingBooking_State` is over `State` and `WindowNumber`, for the bookings that a tick asks for and for the counts of a window.

### `payments.PaymentState`

Changed (R26).

| Column | Type | Null | Holds |
|---|---|---|---|
| `State` | `nvarchar(10)` | No | `received`, `accepted`, `rejected`, `sent` or `returned`. |
| `WindowNumber` | `int` | Yes | The window that sent the payment. `FK_PaymentState_SettlementWindow`. There exactly when the state is `sent` or `returned`. |

### `channels.StatementEntry`

One column more (R28). Every row that was written before has null in it.

| Column | Type | Null | Holds |
|---|---|---|---|
| `ReturnReason` | `nvarchar(4)` | Yes | The return reason, on the entry of a credit that sends a payment back. `CK_StatementEntry_ReturnReason`. |

From CH5 on, `ReturnOf` is also there on an entry made from a movement (R29). The table "The fields of a statement entry" of CH2 says so when the code does.

### The scripts

```sql
-- owner: Payments
-- Simulated clearing: settlement windows, inward payments, outward payments that come back,
-- and the bookings that wait for a window (CH5).

CREATE TABLE payments.SettlementWindow
(
    WindowNumber int IDENTITY(1,1) NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CutOffAt datetimeoffset NULL,
    SettledAt datetimeoffset NULL,
    CONSTRAINT PK_SettlementWindow PRIMARY KEY (WindowNumber),
    CONSTRAINT UQ_SettlementWindow_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_SettlementWindow_State CHECK (
        (State = N'requested' AND CutOffAt IS NULL AND SettledAt IS NULL)
        OR (State = N'settling' AND CutOffAt IS NOT NULL AND SettledAt IS NULL)
        OR (State = N'settled' AND CutOffAt IS NOT NULL AND SettledAt IS NOT NULL))
);

CREATE TABLE payments.InwardPayment
(
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayerName nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayerAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    InjectedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    InjectedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_InwardPayment PRIMARY KEY (InwardPaymentId),
    CONSTRAINT UQ_InwardPayment_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_InwardPayment_Amount CHECK (Amount > 0),
    CONSTRAINT CK_InwardPayment_Texts CHECK (
        DATALENGTH(RequestId) > 0 AND DATALENGTH(PayerName) > 0 AND DATALENGTH(PayerAccount) > 0
        AND (Reference IS NULL OR DATALENGTH(Reference) > 0))
);

CREATE TABLE payments.OutwardReturn
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ReturnReason nvarchar(4) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_OutwardReturn PRIMARY KEY (PaymentId),
    CONSTRAINT FK_OutwardReturn_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT UQ_OutwardReturn_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_OutwardReturn_Texts CHECK (DATALENGTH(RequestId) > 0 AND DATALENGTH(ReturnReason) > 0)
);

ALTER TABLE payments.Booking DROP CONSTRAINT UQ_Booking_PaymentId_Direction;

ALTER TABLE payments.Booking ALTER COLUMN PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL;

ALTER TABLE payments.Booking ADD
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_Booking_InwardPayment FOREIGN KEY (InwardPaymentId)
        REFERENCES payments.InwardPayment (InwardPaymentId),
    CONSTRAINT CK_Booking_Payment CHECK (
        (PaymentId IS NOT NULL AND InwardPaymentId IS NULL)
        OR (PaymentId IS NULL AND InwardPaymentId IS NOT NULL));

GO

CREATE UNIQUE INDEX IX_Booking_PaymentId_Direction
    ON payments.Booking (PaymentId, Direction)
    WHERE PaymentId IS NOT NULL;

CREATE UNIQUE INDEX IX_Booking_InwardPaymentId_Direction
    ON payments.Booking (InwardPaymentId, Direction)
    WHERE InwardPaymentId IS NOT NULL;

CREATE TABLE payments.ClearingBooking
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WindowNumber int NULL,
    Since datetimeoffset NOT NULL,
    CONSTRAINT PK_ClearingBooking PRIMARY KEY (BookingReference),
    CONSTRAINT FK_ClearingBooking_Booking FOREIGN KEY (BookingReference)
        REFERENCES payments.Booking (BookingReference),
    CONSTRAINT FK_ClearingBooking_SettlementWindow FOREIGN KEY (WindowNumber)
        REFERENCES payments.SettlementWindow (WindowNumber),
    CONSTRAINT CK_ClearingBooking_State CHECK (
        (State = N'waiting' AND WindowNumber IS NULL)
        OR (State IN (N'settling', N'booked') AND WindowNumber IS NOT NULL))
);

CREATE INDEX IX_ClearingBooking_State ON payments.ClearingBooking (State, WindowNumber);

ALTER TABLE payments.PaymentState DROP CONSTRAINT CK_PaymentState_State;

ALTER TABLE payments.PaymentState ADD
    WindowNumber int NULL,
    CONSTRAINT FK_PaymentState_SettlementWindow FOREIGN KEY (WindowNumber)
        REFERENCES payments.SettlementWindow (WindowNumber),
    CONSTRAINT CK_PaymentState_State CHECK (
        (State IN (N'received', N'accepted', N'rejected') AND WindowNumber IS NULL)
        OR (State IN (N'sent', N'returned') AND WindowNumber IS NOT NULL));

DENY UPDATE, DELETE ON payments.InwardPayment TO payments_module;
DENY UPDATE, DELETE ON payments.OutwardReturn TO payments_module;
DENY DELETE ON payments.SettlementWindow TO payments_module;
DENY DELETE ON payments.ClearingBooking TO payments_module;
```

```sql
-- owner: Channels
-- Why a payment came back, on the entry of the credit that sent it back (CH5).

ALTER TABLE channels.StatementEntry ADD
    ReturnReason nvarchar(4) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_StatementEntry_ReturnReason CHECK (
        ReturnReason IS NULL
        OR (DATALENGTH(ReturnReason) > 0 AND ReturnOf IS NOT NULL
            AND BookingReference IS NOT NULL AND MadeFrom = N'movement'));
```

The `GO` line is needed, as in the script of CH4: an index over a column that the same batch adds is refused. The unique constraint of CH4 on `PaymentId` and `Direction` goes because a unique constraint takes two nulls as equal, and an index that is unique only among the rows that have a value is what both parents need.

`WindowNumber` is an `IDENTITY` column: a window number may have a gap, so ADR 0002 point 17 allows it, and the next number then needs no lock of its own.

No key of the database ties the state of an instruction to its return, or the state of a window to those of its batch: each pair is in two tables. The tests assert both. No key ties an entry's return reason to the return of the payments module: that crosses two module schemas (ADR 0001 point 34).

## Routes and wire shapes

### The feed

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. Version `0.4.0` adds no shape to it. This section shows the two sorts of entry.

An inward payment (R3):

```json
{
  "entryId": "1678360789cf84139e88815b3e10fd19",
  "direction": "CRDT",
  "amount": { "amount": "250.00", "currency": "NZD" },
  "bookingDate": "2026-12-07",
  "valueDate": "2026-12-07",
  "kind": "ordinary",
  "counterparty": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
  "reference": "INV 20417"
}
```

A payment, and the entry by which it came back (R4):

```json
{
  "entryId": "3a3b35e28ce04b52238cc76bf947d8b0",
  "direction": "DBIT",
  "amount": { "amount": "600.00", "currency": "NZD" },
  "bookingDate": "2026-12-07",
  "valueDate": "2026-12-07",
  "kind": "ordinary",
  "endToEndId": "5f0c2b9e7a4d4c1f8e3a6b7d9c0e1f2a",
  "counterparty": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" },
  "reference": "Order 88"
}
```

```json
{
  "entryId": "4fe425d6b235e7e3f72d03ca8d273654",
  "direction": "CRDT",
  "amount": { "amount": "600.00", "currency": "NZD" },
  "bookingDate": "2026-12-08",
  "valueDate": "2026-12-08",
  "kind": "ordinary",
  "endToEndId": "5f0c2b9e7a4d4c1f8e3a6b7d9c0e1f2a",
  "counterparty": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" },
  "reference": "Order 88",
  "returnOf": "3a3b35e28ce04b52238cc76bf947d8b0",
  "returnReason": "AC04"
}
```

What an entry of the feed is, by its fields, from `0.4.0` on. CH6 adds the debit entries that send an inward payment back.

| The entry has | It is | Since |
|---|---|---|
| `CRDT`, no `returnOf`, a `counterparty` | An inward payment | CH5 |
| `DBIT`, no `returnOf`, an `endToEndId` | The debit of a payment instruction | CH4 |
| `CRDT`, a `returnOf` and a `returnReason` | A payment that came back | CH5 |
| A `returnOf` and no `returnReason` | An entry by which the bank took an earlier one back | CH2 |
| None of these | A movement that no payment through the bank stands behind: the generator's, interest, tax, a hand's | CH2 |

Where the store has `returnReason` (R32): the column `ReturnReason`, which R29 fills.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" from the store (CH2 R9), each of the four answers `503`, `unavailable`.

**Injecting an inward payment.**

```
POST /operator/payments/inward-payments
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-12-23-inward-1",
    "accountNumber": "99-0001-0000002-000",
    "amount": { "amount": "250.00", "currency": "NZD" },
    "payer": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
    "reference": "INV 20417"
  }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: the request id, in the form of R8. |
| `accountNumber` | A string that must be there: the account to pay into, in its one spelling. |
| `amount` | An object that must be there, with the two strings `amount` and `currency` and no other member: the amount, above zero, as ADR 0006 point 55 writes money. |
| `payer` | An object that must be there, with the two strings `name` and `account` and no other member: a text of at most 140 and one of at most 34. |
| `reference` | A string that may be left out: a text of at most 140. |

| The use case answers | The route answers |
|---|---|
| Recorded | `200`, `{ "outcome": "recorded", "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a" }`. A repeat with the same content gets the same. |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form (R9) | `400`, `invalidRequest`, with a `detail` that names the field, such as `payer.account` |

**Saying that an outward payment comes back.**

```
POST /operator/payments/returned-outward-payments
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-23-return-1", "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "returnReason": "AC04" }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: the request id. |
| `paymentId` | A string that must be there: the payment id that the bank gave in the answer to the instruction. |
| `returnReason` | A string that must be there: a code of R5. |

| The use case answers | The route answers |
|---|---|
| Recorded | `200`, `{ "outcome": "recorded" }`. A repeat with the same content gets the same. |
| Unknown payment | `200`, `{ "outcome": "unknownPayment" }` |
| Not an outward payment | `200`, `{ "outcome": "notAnOutwardPayment" }`. The payment id is a return instruction's. From CH6 on ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R19). |
| Already returned | `200`, `{ "outcome": "alreadyReturned" }` |
| Not sent | `200`, `{ "outcome": "notSent", "state": "accepted" }`, with the state that the instruction has: `received`, `accepted` or `rejected` |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form, or a code that R5 lacks | `400`, `invalidRequest`, with a `detail` that names the field |

**Asking for a settlement window.**

```
POST /operator/payments/settlement-windows
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-23-window-1" }
```

| The use case answers | The route answers |
|---|---|
| Recorded | `200`, `{ "outcome": "recorded", "windowNumber": 3 }`. A repeat gets the same number. |
| A request id outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading a settlement window.**

```
GET /operator/payments/settlement-windows/3
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "windowNumber": 3,
  "state": "settled",
  "requestedBy": "local",
  "requestedDateTime": "2026-12-23T01:02:03Z",
  "cutOffDateTime": "2026-12-23T01:02:09Z",
  "settledDateTime": "2026-12-23T01:02:10Z",
  "paymentsSent": 1,
  "bookings": 2,
  "bookingsNotBooked": 0,
  "bookingsRefused": 0
}
```

| Field | Holds |
|---|---|
| `windowNumber`, in the path and in the result | The window number: a whole number, in the path in digits. |
| `state` | `requested`, `settling` or `settled`. |
| `requestedBy`, `requestedDateTime` | The operator's name, and the instant of the request, as ADR 0006 point 54 writes one. |
| `cutOffDateTime`, `settledDateTime` | Each is left out until the window has it. |
| `paymentsSent` | How many instructions the window sent. |
| `bookings`, `bookingsNotBooked`, `bookingsRefused` | How many clearing bookings the batch has, how many of them are still `settling`, and how many the backend refused (CH10 R23). |

| The use case answers | The route answers |
|---|---|
| The window | `200`, as above |
| Unknown window | `200`, `{ "outcome": "unknownWindow" }` |
| A value in the path that is no window number | `400`, `invalidRequest`, with a `detail` that names it |

So an operator makes money arrive in two requests, an inward payment and a window, and sends a payment back in four: a window that sends it, the return, a window that books its credit, and a read of that window or a look at the feed.

### Configuration

What CH5 adds to `bank-worker`:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Payments:Clearing:Interval` | `Payments__Clearing__Interval` | The wait between two ticks of clearing (R14, R33). | `00:00:10` |

### What the first consumer needs, and what meets it

For each need in sections 3, 4 and 8 of [../consumers/mywealth.md](../consumers/mywealth.md) that is about money that arrives or comes back. "Its adapter" is the consumer's own adapter for this bank, which is not in this repository. Nothing here is built for that consumer: each row is a rule that holds for every client.

| Need | Met by | Left to its adapter |
|---|---|---|
| A credit with no return of is an inward payment, and is matched by its reference, which the bank must not parse or check (sections 3 and 4). | R3. The reference is kept and served as it came (R9, R29). | |
| The counterparty of a credit is the payer, with the account in full. | R3: the payer, as the operator gave it. | To mask the account. |
| A credit whose return of points to the debit line of a payment means that the payment came back. | R4. Every payment that comes back has exactly one such entry. | |
| A return reason, as text. | `returnReason`, a code of four characters (R5). | To take a code as its text, or to map it. |
| The end-to-end id of a line is parsed as a GUID. | An inward payment has no `endToEndId` (R3). The entry of a payment that came back has the instruction id that the consumer itself sent (R4). | |
| Every accepted payment ends in a line, and a clearing failure is a credit line with a return of (section 8). | The debit entry comes from CH4. A payment that the payee's bank will not take comes back as R4 says, after it was debited and sent. No payment is accepted and then refused without an entry. | |
| A debit whose return of points to the credit line of an inward payment. | CH6. | |

## Test list

Tests are in these projects.

- `Payments.Tests`: the domain code, with no database; the use cases and clearing, against a test database and the canned booking backend, with a `TimeProvider` that the test controls; and the operator routes, with the table of `Payments` in the operator frame. A test of clearing, which reads every window and every clearing booking of the store, asks for a fresh database.
- `Channels.Tests`: intake, against the canned backend of CH2 and a payments module on the same test database; and the feed route.
- `Contract.Tests`: the checks of the contract's files, with no bank; the reference consumer, against made-up banks; and the contract tests, against the bank under test, once for each backend.
- `SchemaApplicator.Tests`, `Architecture.Tests`, `Platform.Tests`, `Hosts.Tests`: the scripts and the models, the references, the frame's fourth answer, and what the hosts compose.

Unless a test says otherwise: "the account" is an account in NZD; "the inward payment" is one of 250.00 NZD for the account, from the payer `Aroha Ngāta`, account `12-3456-0123456-000`, with the reference `INV 20417`, under a request id drawn for the test; "the instruction" is the one of CH4's test list, for 600.00 NZD; and "a window" is asked for under a request id drawn for the test. A test of a rule about amounts uses JPY and KWD as well as NZD (ADR 0004 point 41).

### R1, R6 The contract's files

In `Contract.Tests`, with no bank:

- Every check of CH1 R1 to R11 runs on the real files and finds nothing.
- The example `listEntries/paymentAndReturn.response.json` is valid under `EntryPage`, in the closed reading, and its last entry has the `endToEndId`, the `counterparty` and the `reference` of the entry that its `returnOf` names.
- The description's introduction has a section "Payments in the feed", and lists each code of R5. The test names no version.
- **Values that must pass and values that must not.** `Entry` takes an entry with a `returnOf` and a `returnReason` of `AC04`, and one with a `returnOf` alone. It refuses a `returnReason` of five characters, and one that is empty.

### R8 to R10 Injecting an inward payment

In `Payments.Tests`:

- **A first request.** The store holds one inward payment with the request id, the five things of the content, an inward payment id of 32 hexadecimal digits, the operator's name and the test's system time; one booking of the direction `credit` for it, with a booking reference in the form of CH4 R16; and one clearing booking of that reference, `waiting`, with no window. The answer is recorded, with the id. The canned booking backend was not asked.
- **The same again.** The same request is answered recorded with the same id. The store holds one inward payment, one booking and one clearing booking.
- **Written another way.** An amount of `250.5` first and `250.50` then is the same request.
- **Other content.** After the inward payment, each is answered "request id reused", and the store is as it was: another account; 250.01; the payer's name with a full stop more; the payer's account with its last digit changed; another reference; and no reference. One entry of level `Warning` for each.
- **Another request id** with the same content is a second inward payment, with another id.
- **Two at once.** Twenty calls at once with one request: one inward payment, and every call is answered recorded with the same id.
- **The form** (R9). Each is refused with a text that names the field, and the store holds nothing for it: a request id of 36 characters, and one with `_`; the account number `9900010000002000`; an `amount` with a member `note`, and one without `currency`; the currency `XXX`; the amounts `0`, `-1.00`, `10.505` and `1e2`; `1050.5` of JPY; a `payer` without `account`, and one with a member `bank`; a payer's name of 141 characters; a payer's account of 35; a reference of 141; an empty reference; and a payer's name with a line feed.
- A payer's name of 140 characters outside the basic plane is taken, and the store holds it code point for code point. `Te Whānau Trading Company` is kept as it came.
- **The log.** One entry of level `Information`, with the inward payment id and `250.00 NZD`, and none that holds `Aroha` or `INV 20417`.

### R11, R21 Asking for a window, and reading one

In `Payments.Tests`, on a fresh database:

- **A first request.** The store holds one window, `requested`, with the request id, the operator's name and the test's system time. The answer is recorded, with the number.
- **The same again** is answered recorded with the same number, and the store holds one window.
- **Another request id** records a second window, with a higher number.
- **Two at once.** Twenty calls at once with one request id: one window, and every call gets its number.
- **Reading.** The window is read as `requested`, with the operator's name and the time, no cut-off and no settling, and three counts of zero. For the number 2147483647: unknown window.
- **The read waits for no lock**: it is answered while another connection holds the clearing lock and an open transaction on the window's row.

### R13 to R18 Clearing

In `Payments.Tests`, on a fresh database, with clearing composed into a small host of the test's and a canned booking backend that books:

- **The first tick** comes when the host has started, and the next when the test has moved the time on by the interval, and not before.
- **No window, no work.** With an accepted instruction and the inward payment recorded, ten ticks change nothing: the instruction is `accepted`, the clearing booking is `waiting`, and the backend was not asked.
- **A window.** After a window is asked for and one tick: the window is `settled`, with a cut-off and a settling time; the instruction is `sent`, with the window's number; the clearing booking is `booked`, with the window's number; and the canned booking backend was asked for one credit of 250.00 NZD on the account, under the booking reference of the inward payment.
- **What a batch is.** An instruction that is `received`, and one that is `rejected`, are not touched by a cut-off. An inward payment that is recorded after the cut-off is `waiting` after the tick, and is in the batch of the next window.
- **An empty window** is `settled` in the tick of its cut-off, with three counts of zero.
- **Two windows that wait.** With two windows `requested`, one tick cuts off both, the lower number first: the first has the batch, and the second has none.
- **JPY and KWD.** An inward payment of `1050` JPY, and one of `1.234` KWD, are asked of the backend as those amounts.
- **Try again later.** With a backend that says "try again later": the clearing booking stays `settling`, the window stays `settling`, and the log has one entry of level `Warning`. For ten ticks the credit is asked for at each, with the same booking reference. At the eleventh the backend books, the booking is `booked`, and the window is `settled`.
- **One that is never booked keeps nothing else back.** With a backend that says "try again later" for one account and books for another: the credit of the other account is `booked` in the same tick. A second window is cut off and settled, and an instruction that it took is `sent`. The first window stays `settling`, and its read gives one booking that is not booked.
- **Refused.** With a backend that answers a credit refused: nothing is written, the log has one entry of level `Error`, and the booking is `settling`.
- **At most 100 a tick.** With 120 inward payments in one batch, 100 credits are asked for at the first tick and 20 at the next, and the window is settled at the second.
- **One after the other.** With five credits on one account, the canned booking backend is never inside two calls at once.
- **Stopped after each step** (R18). The test ends the work at each row of the table "A window that stops", by cancelling it or by an exception from the canned booking backend. After each, the store holds what the table says. The next tick then brings the window to `settled`, and the canned booking backend never held two credits for one booking reference.
- **The clearing lock.** While the test holds the lock, a tick changes nothing. A tick whose connection the test closes leaves a lock that the next tick gets. Two workers on one database, each ticking a hundred times with windows asked for between: every window is cut off once, and every credit is asked for by one worker at a time.
- **A failure on one** does not end the tick: with a canned booking backend that throws for one credit, the others are booked.
- **Stopping.** With two credits in a batch, the host is asked to stop while clearing waits inside the canned booking backend for one. The backend then books: that credit is `booked`, the host stops, and the backend was not asked for the other. With a backend that does not answer, the host stops when the test has moved the time on by 20 seconds, and not before, and the credit is `settling`.
- **A failure as the host stops.** The host is asked to stop while clearing waits inside the canned booking backend, which throws an exception that is no cancellation when it is cut off after 20 seconds: the host stops, the work of clearing ended with no fault, the log has one entry of level `Error`, that of a tick that failed, and the credit stays `settling`. The same when the host is asked to stop while clearing waits where it reads the windows, at a table that the test holds.
- **No backend.** No tick comes, and a window that is asked for stays `requested`.
- **The states never go back.** The calculation of R13 says yes to `accepted` to `sent`, `sent` to `returned`, `waiting` to `settling`, `settling` to `booked`, `requested` to `settling` and `settling` to `settled`, and no to every other pair, among them: `sent` to `accepted`, `returned` to `sent`, `rejected` to `sent`, `accepted` to `returned`, `booked` to `settling`, and `settled` to `settling`. No use case of this spec writes a state that the calculation refuses: a tick that finds an instruction `returned` leaves it so.
- **The invariants**, asserted after every test of this list that writes: every clearing booking has a booking; every booking has exactly one parent; an instruction is `returned` exactly when the credit of its return is `booked`; an instruction that is `sent` or `returned` has an answer `accepted`; a window that is `settled` has no clearing booking that is `settling`; and no booking reference occurs twice.
- **The counters** went up by 1 for each clearing booking that was booked, with its attribute, and for each window that was settled. The test listens to the meter `MyBank.Payments`.
- **The log** has an entry of level `Information` for the cut-off, with the two counts, and none of any test holds a payer's name, a payer's account or a reference.

### R5, R12 A payment that comes back

In `Payments.Tests`, with a canned booking backend that books:

- **The return reasons.** Each of the six codes of R5 makes a return reason. None is made of: `AM04`; `ac04`; `AC4`; `AC044`; an empty text.
- **Not sent.** For an instruction that is `accepted`: not sent, with `accepted`, and the store holds no return and no new booking. The same for one that is `rejected`, with `rejected`.
- **Unknown payment.** For a payment id that no instruction has.
- **Recorded.** After a window has sent the instruction: recorded. The store holds one return with the payment id, the request id, `AC04`, the operator's name and the time; one booking of the direction `credit` for the payment; and one clearing booking of it, `waiting`. The instruction is still `sent`.
- **The same again** is answered recorded, and the store holds one return. **Other content**, with `AC06` under the same request id: "request id reused".
- **Already returned.** Another request id for the same payment: already returned, and the store is as it was. So with twenty calls at once under twenty request ids: one is recorded, and nineteen are answered already returned.
- **A no uses up nothing.** A request that was answered not sent is sent again, under the same request id, after a window has sent the instruction: recorded.
- **The form.** A payment id of 36 characters, and the reason `XX99`, are refused before anything is read.
- **The credit.** After a second window and one tick: the canned booking backend was asked for one credit of 600.00 NZD on the instruction's account, under the new booking reference, which is not the debit's; the clearing booking is `booked`; and the instruction is `returned`, with the number of the window that sent it.
- **Try again later** for the credit: the instruction stays `sent`, and is `returned` at the tick at which the backend books.
- **The answer stands.** After the payment came back, the instruction sent again by its client is answered `accepted`, with the same payment id (CH4 R19).

### R22 What is known of a booking

In `Payments.Tests`:

- For the booking reference of the inward payment's credit: the account number, `credit`, 250.00 NZD, no end-to-end id, the payer's name and account, `INV 20417`, no booking returned and no return reason. For an inward payment with no reference: no reference.
- For the booking reference of a return's credit: the instruction's account number, `credit`, 600.00 NZD, the instruction id, the payee's name and account, `Order 88`, the booking reference of the instruction's debit, and `AC04`.
- For the debit of an instruction: what CH4 says, with no return reason.
- Each is known while its clearing booking is `waiting`, and the same when it is `booked`.
- For three references, of a debit, of an inward payment and one that is not known: three answers, in the order asked.

### R24, R25 The operator routes

In `Payments.Tests`, with the table of `Payments` in the operator frame and a test database:

- `POST /operator/payments/inward-payments` with the body of "Routes and wire shapes" answers `200`, with `recorded` and an `inwardPaymentId`, and again the same. `InjectedBy` is the name of the credential.
- With another amount under the same request id it answers `409`, `requestIdReused`, with no `detail`.
- With `"amount": "250.00"`, with a member `note` in `payer`, and without `requestId`, it answers `400`, `invalidRequest`, with a `detail` that names what was wrong, and the store holds no such row.
- `POST /operator/payments/settlement-windows` answers `recorded` with a `windowNumber` that is a JSON number, and again the same number.
- `GET /operator/payments/settlement-windows/{windowNumber}` answers `found` with the fields of "Routes and wire shapes", and no `cutOffDateTime` while the window is `requested`. For a number that no window has: `unknownWindow`. For `three`, `0` and `-1` in the path: `400`, `invalidRequest`.
- `POST /operator/payments/returned-outward-payments` answers `unknownPayment`, `notSent` with the `state`, `recorded` and `alreadyReturned`, each as R12 says, and `400` for the reason `XX99`.
- With no good credential each route answers `401`, and nothing is written. `GET /operator/payments/inward-payments` answers `405`, `unknownRoute`, with `Allow: POST`.
- No response of this list holds the text of a booking reference.
- The test of the tables (CH2 R61) passes: the four routes are under `/operator/payments/`, and each has its row in `docs/operator-routes.md`.

In `Platform.Tests`: a made-up route that gives back "request id reused" is answered `409`, `requestIdReused`, with the body of an error and no `detail`.

In `Hosts.Tests`: at the contract's address the four paths answer `404` with no body.

### R26 to R28 The scripts

In `SchemaApplicator.Tests`, by the tests that are there: both scripts keep SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the models of `Payments` and of `Channels` agree with the database (CH2 R13).

In `Payments.Tests`, as `mybank_payments`:

- An inward payment, a return, a window and a clearing booking are inserted. An `UPDATE` of the inward payment is refused with SQL Server's error 229, and so is a `DELETE` of it. The same for the return. A `DELETE` of the window and of the clearing booking is refused, and an `UPDATE` of the state of each succeeds.
- The database refuses: a second inward payment with one request id; a second return for one payment id; a second credit for one inward payment; a second credit for one instruction; a booking with no parent, and one with two; a clearing booking for a booking reference that no booking has; a clearing booking that is `settling` with no window; a window that is `settled` with no settling time; an instruction that is `sent` with no window, and one that is `accepted` with one; a state `settled` for an instruction; an inward payment of zero; and a payer's name that is empty.
- Two inward payments each have a credit: the two rows have no payment id, and neither is refused.
- An instruction, its debit and its state, written as CH4 writes them, are still taken.

In `Channels.Tests`, as `mybank_channels`:

- An entry is inserted with a return of, a booking reference and a return reason. The database refuses a return reason on an entry with no return of, on one with no booking reference, and on one made from an undoing, and an empty one.

### R29 to R32 Intake, and the feed

In `Channels.Tests`, with the canned backend, a payments module on the same test database, and inward payments and returns that the test recorded through it:

- **An inward payment.** A credit movement that carries the booking reference of the inward payment's credit becomes an entry with the booking reference, the payer's name and account as the counterparty, and the reference, and with no end-to-end id, no return of and no return reason.
- **A payment that came back.** After the entry of an instruction's debit, a credit movement that carries the booking reference of the return's credit becomes an entry whose return of is the debit entry's entry id, with the return reason `AC04`, the instruction id, the payee and `Order 88`. The statement balance after it is the one before the debit.
- **In one page.** The debit and the credit that sends it back, in one page: both are taken in, and the return of is the first's entry id.
- **`itemReturnsUnknown`.** The credit of a return on a feed that has no entry for the debit: nothing of the page is taken in, the position has not moved, and the feed is stopped with that reason and the item's source reference. The same when the entry that carries the debit's booking reference is a credit.
- **The booking still has to fit.** The credit of a return as a movement of 600.01, and as a debit: `itemBookingDiffers`, as CH4 R45 says.
- **Undone means undone by an undoing** (R31). After the debit and the credit that sends it back, an undoing of the debit is taken in: a third entry, a credit, whose return of is the debit entry, with no return reason. A second undoing of the debit cannot be taken in: `itemUndoneTwice`. An undoing of the credit that sent the payment back is taken in: a debit entry whose return of is that credit entry.
- **Each piece of activity once.** The same page again appends nothing.
- **The page of the feed** (R32). The entry of the payment that came back is written with `returnOf`, `returnReason`, `endToEndId`, `counterparty` and `reference`. The entry of the inward payment has `counterparty` and `reference`, and no `endToEndId`. An entry made from an undoing has `returnOf` and no `returnReason`. No field is `null`, and no response holds a booking reference. A page with these entries is valid under `EntryPage` in the closed reading.

### R33, R34 The hosts

In `Hosts.Tests`, with a stand-in as Fineract:

- `bank-worker` with `Payments__Clearing__Interval` of `soon`, of `00:00:00` and of `01:00:01` exits with `2`, and what it wrote names the variable. With `00:00:01` it starts.
- **End to end.** With a corporate customer, a feed and the account given: the inward payment is injected at the operator listener of `bank-api`, and a window is asked for. Within a few ticks of `bank-worker` the read of the window gives `settled`, the stand-in holds one deposit of 250.00 whose external id has the form of a booking reference, and the feed route gives a credit entry with the payer as `counterparty`.
- **No backend.** `bank-api` with no `Backend__Name` answers the injection and the request for a window with `recorded`. `bank-worker` with no backend says that it runs no clearing, and the window is read as `requested`.

### R36 The reference consumer

In `Contract.Tests`, with a made-up bank, as in CH3 and CH4:

- It takes a page with an inward payment, and one with a payment and the credit that sends it back.
- **It refuses**: a `returnReason` on an entry with no `returnOf`; a credit entry with no `returnOf` and an `endToEndId`; a `returnReason` on a debit entry; a `returnReason` on an entry whose `returnOf` names a credit entry, and on one whose `returnOf` names a debit entry with no `endToEndId`; the credit of a payment of 600.00 with the amount 599.99, with another `endToEndId`, with another counterparty's account, and without the `reference` that the debit entry has; and two entries with a `returnReason` that name one debit entry.
- It takes an entry with a `returnOf` and no `returnReason` that names a debit entry which another entry returns with a `returnReason`.
- It takes a `returnReason` it does not know.
- It names the instructions that have come back, each with its reason.

### R2 to R7, R35 Money that arrives and comes back, as a client sees it

In `Contract.Tests`, against the bank under test. Each test makes its accounts in the test backend with a credit of 1,000.00, starts their feeds and gives them to `first` through the operator routes, and sends and pulls with the reference consumer.

- **An inward payment.** The inward payment is injected, and a window is asked for. The feed gains a credit entry of 250.00 with the payer as `counterparty` and `INV 20417` as `reference`, and with no `endToEndId` and no `returnOf`, repeated as CH3 R32 says. The statement balance after it is 1,250.00, which is the balance the test backend tells.
- **Nothing before a window.** After the inward payment is injected, ten pulls over ten seconds get no new entry. Then a window is asked for, and the entry comes.
- **The same request again.** The injection sent a second and a tenth time gets the same `inwardPaymentId`. After a window, the count of CH4 R52 is one, and the feed has one credit entry.
- **A name with a macron** comes back code point for code point: the payer `Te Whānau Trading Company`.
- **A payment that comes back.** The instruction is answered `accepted`. A window is asked for and read until it is `settled`. The return is recorded with `AC04`, and a second window is asked for. The feed has the debit entry of CH4, and gains a credit entry of 600.00 whose `returnOf` is the debit entry's `entryId`, with `returnReason` `AC04` and the `endToEndId`, the `counterparty` and the `reference` of the debit entry. The statement balance after it is 1,000.00. The reference consumer names the instruction as come back, with `AC04`.
- **Before it was sent.** The return of a payment that no window has taken is answered `notSent`, and no credit entry ever comes for it: the test asks for a window, then pulls to an empty page after a later inward payment's entry has come.
- **Once.** A second return of the same payment, under another request id, is answered `alreadyReturned`. After a window the feed has one credit entry for the payment, and the count of CH4 R52 is two: the debit and one credit.
- **The answer stands.** After the payment came back, the instruction sent again is answered `accepted`, with the same payment id.
- **An inward payment, and then a payment out of it.** On an account with 100.00, an instruction for 300.00 is answered `rejected`. After an inward payment of 250.00 and a window, the same amount under a new instruction id is answered `accepted`.
- **Two corporate customers.** `first` pays 600.00 to the account number of `second`. An operator asks for a window, injects an inward payment of 600.00 for the account of `second`, and asks for a window. The feed of `first` has the debit entry, and the feed of `second` has a credit entry with the payer that the operator gave. Neither feed has anything of the other.
- **The other currency.** An inward payment in USD on the caller's USD account: its credit entry is in USD, and the NZD account has no new entry.
- **A stopped feed.** The hook of CH3 R30 stops the feed. An inward payment is injected and a window is settled. The pull at the end of the feed gets `feedStopped` until the hook puts the balance right, and then the credit entry.
- **Every answer is checked.** Every page of this list is valid under `EntryPage` in the closed reading (CH3 R33), and every response of the contract carried `MyBank-Contract-Version` with the landed version.
- **No backend's word.** No response of the contract in this list holds the text of a booking reference, an inward payment id, a window number or the name of a backend.

With a bank under test of its own:

- **The backend goes away.** The inward payment is injected, the backend goes away, and a window is asked for. The read of the window gives `settling`, with one booking that is not booked, and goes on giving it. The feed is served meanwhile. The backend comes back: the window is `settled`, the count of CH4 R52 is one, and the credit entry comes.
- **An answer that is lost.** With the hook of CH4 R52, the credit of the inward payment is booked and its answer is lost. The window is settled at a later tick, the count is one, and one credit entry comes.
- **Both hosts stop and start.** After an inward payment is injected and a window is asked for, the hosts are stopped at once and started. The window is settled, the count is one, and the reference consumer goes on from its cursor to the credit entry.

### R37 to R39

No automated test of their own, beyond the run of CH3 R35 with the rules of R36. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The four `curl` requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, give it the account, and issue a credential for it.
2. The request of "Injecting an inward payment" answers `200`, `recorded`, with an `inwardPaymentId`. Sent again, it answers the same. With the amount `250.01` under the same request id it answers `409`, `requestIdReused`.
3. Two minutes later the feed of the account has no new entry: nothing arrives before a window.
4. The request of "Asking for a settlement window" answers `recorded`, with the `windowNumber` 1. Within twenty seconds the read of window 1 gives `settled`, with no payment sent, one booking, and none that is not booked.
5. Within a minute the feed ends with a credit entry of 250.00, with `Aroha Ngāta` and her account as `counterparty` and `INV 20417` as `reference`. The statement balance of the last page is 390,859.25, which is what Fineract gives for the account.
6. The payment instruction of CH4's "Routes and wire shapes" answers `accepted`, with a payment id. The request of "Saying that an outward payment comes back", with that payment id, answers `notSent`, with the state `accepted`.
7. A second window. Its read gives one payment sent. The same request of step 6 now answers `recorded`. The feed has the debit entry of 600.00, and no credit for it.
8. A third window. Within a minute the feed ends with a credit entry of 600.00 whose `returnOf` is the debit entry's `entryId`, with `returnReason` `AC04`, the instruction id as `endToEndId`, `Harbour Supplies Ltd` as `counterparty` and `Order 88` as `reference`. The statement balance is 390,859.25 again.
9. The return of the same payment under another request id answers `alreadyReturned`.
10. The search of the account's transactions, by a request of `legacy/README.md`, shows a deposit of 250.00 and a deposit of 600.00, each with an external id that begins with `MB-`, beside the withdrawal of 600.00.
11. `stop`, by the legacy tooling. A second inward payment, and a fourth window: its read gives `settling`, with one booking that is not booked. `start`. Within a minute the read gives `settled`, and Fineract holds one deposit for it.
12. `git status` shows no new file, and no file of the repository holds a secret.
13. The legacy bank is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`.

1. **The tables of clearing and their rights** (R26, R27). The red commit has the script without its four `DENY` lines and without the two unique indexes of `payments.Booking`, the model, and the tests of the database, which fail because an update of an inward payment succeeds and a second credit for one instruction is taken. The green commit adds them.
2. **Injecting an inward payment** (R8 to R10, and R23 for it). Red, then green.
3. **Asking for a window, and reading one** (R11, R21). Red, then green.
4. **Clearing: the cut-off, the credits, and a stop after each step** (R13 to R20, and R23 for them; R33 and R34 for `bank-worker`). `bank-worker` composes clearing. CH4 R23 changes here. Red, then green.
5. **A payment that comes back** (R5, R12, and what R16 does for a return). Red, then green.
6. **What is known of a booking** (R22). CH4 R26 changes here. Red, then green.
7. **The entry's column** (R28). The red commit has the script without its check constraint, the model, and the tests of the database, which fail because a return reason is taken on an entry with no return of. The green commit adds it.
8. **Intake gives the return of and the return reason** (R29 to R31). CH2 R37 and R39 and CH4 R44 and R45 change here. Red, then green.
9. **The feed writes the return reason** (R32). CH3 R4 changes here. Red, then green.
10. **The operator routes of `Payments`** (R24, R25, and R33 and R34 for `bank-api`). The frame's fourth answer, the table, and `docs/operator-routes.md`. CH2 R61 changes here. Red, then green.
11. **The contract's files** (R1, R6). No red: the files they read came with this spec.
12. **The reference consumer knows the two sorts of entry** (R36), against made-up banks. Red, then green.
13. **Money that arrives and comes back, as a client sees it** (R2 to R7, R35, and the contract tests). The bank under test runs clearing, and the landed version becomes `0.4.0`, in `Channels` and in `docs/contracts/README.md` (CH1 R16). The red commit has the contract tests, which fail because no entry comes: the bank under test does not run clearing yet. This is the commit after which the description and the code agree.
14. **Wiring: how to work** (R37 to R39). The root `README.md`, and the thirteen steps shown by hand.

Packages used: none that the projects do not have.

CH5 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.4.0`, the changelog, the example, and "Described". "Landed" stays `0.3.0`. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Payer", "Inward payment id", "Return reason", "Sent", "Batch" and "Clearing booking". Changed rows: "Simulated clearing", "Settlement window", "Settlement account", "Inward payment", "Returned outward payment", "Working day" and "Reference consumer". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, rows 22, 23 and 24: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec was accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 12, point 15 and "What is left open": in CH a settlement window happens when an operator asks for one, and none is at a time of day; the bank's time zone, the window at a time of day and any calendar of working days wait for the first backend on the real calendar (R20). "Alternatives considered": that New Zealand's clearing settles on every day of the year, since 26 May 2023, is checked. |
| When this spec was accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 2: the inward payments, the windows and their batches, and which payment a return sends back, as built. Points 21 and 25: one more item that cannot be taken in; an inward payment has no end-to-end id. Point 48: `bank-worker` sends an accepted payment on when a window takes it. Point 50: the states `sent` and `returned`, and that a window and a clearing booking have a state too. |
| When this spec was accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 49: the return reason is served, with the six codes that the bank gives. Point 16: a version that only makes promises stronger is a minor one. |
| When this spec was accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Points 25, 31 and 34 to 36, as first used: a request that is answered with a no uses up no request id; a request with no content never gets `requestIdReused`; what became of an inward payment is read from its window; a route may give back "request id reused". |
| When this spec was accepted | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the row on the one send call, and the line under the table, name what a clearing failure now is: a credit line with a `returnOf` and a `returnReason` (R4). |
| When this spec was accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | Section 3, steps 2 and 4 of the closing demo: the settlement windows that an operator asks for. Section 7, rows 22 to 24, section 9 and the tracking table. "Current work". |
| Step 1, step 6 | [ch4-payment-instructions.md](ch4-payment-instructions.md) | The table `payments.Booking`: the second parent (R26). R26: what is known of the credits of clearing, the end-to-end id that may be absent, and the return reason (R22). |
| Step 4 | [ch4-payment-instructions.md](ch4-payment-instructions.md) | R23, and the table `payments.PaymentState`: the states `sent` and `returned`, and the window; and that the row of state is no longer the only row of the payments module that changes (R13). |
| Step 7, step 8 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | The table `channels.StatementEntry`, and "The fields of a statement entry": `ReturnReason`, and a return of on an entry made from a movement (R28, R29). R37 and R39: what "undone" reads, and the reason of R30. |
| Step 8 | [ch4-payment-instructions.md](ch4-payment-instructions.md) | R44 and R45: the return of and the return reason that intake copies, and the fourth reason (R29, R30). |
| Step 9 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | R4, and the table "The fields of an entry": `returnReason` is written, from its column (R32). |
| Step 10 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R61: what answers a route may give back "request id reused" (R24). |
| Step 10 | [../operator-routes.md](../operator-routes.md) | The four routes of R25, each with its `curl` request, and a form for a request id. |
| Step 12 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md), [ch4-payment-instructions.md](ch4-payment-instructions.md) | CH3 R34 and CH4 R53: what the reference consumer now knows (R36). |
| Step 13 | `docs/contracts/README.md` | "Landed" is `0.4.0`. |
| Step 14 | Root `README.md` | What R39 lists. |
| When CH5 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
