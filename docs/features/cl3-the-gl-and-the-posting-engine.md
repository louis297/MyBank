---
title: "CL3: The GL and the posting engine"
status: accepted
language: en
created: 2026-12-24
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/operator-routes.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/lg2-reference-data.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# CL3: The GL and the posting engine

The second item of the [CL roadmap](../roadmaps/cl-core-ledger.md) in its order, after CL1. It relies on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) for what a GL account holds, the shape of a posting and of a posting line, the posting reference, a reversal, the balance of a GL account and the reasons of a refusal; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 16 to 21 for the wall around the ledger; on [ADR 0002](../adr/0002-database-and-schema-management.md) for schema scripts, append-only tables, keys and locks; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) for `Currency`, `Money` and an amount's columns; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written; and on [CL1](cl1-business-date-and-clock.md) for the business date, taking it, the module transaction and the operator routes of `Core.Ledger`.

The user accepted this spec on 2026-12-24, when CL1 had landed.

## Summary

CL3 gives the new core its books. After it the new core has a chart of accounts in the currencies that the bank chose, and one piece of code that records a posting whole or not at all, and refuses one only for a reason of bookkeeping. A posting can be asked for twice and is made once, and a posting can be reversed, by a new posting. Nothing in it knows a customer: after CL3 the bank's own books can be kept, and no account exists yet.

It adds:

- in `Platform`: a second way to run a use case in a module transaction, which runs it once more when a unique key refused what it wrote; and a list as a field of an operator route's body;
- the second schema script of the new core, with four tables of `Core.Ledger`: the ledger currencies, the GL accounts, the postings and the posting lines, none of which the module login can update or delete;
- in `Core.Ledger`: the use cases that keep a currency and open a GL account; the read of the chart; the posting engine, which is two operations, posting and reversing; the use case by which a posting that touches only GL accounts is asked for (the one for its reversal went to `Core.Accounts` with [CL7](cl7-postings-to-an-account.md) R6); the read of a posting; and the balance of a GL account, as the books stand and as they stood at the close of a business date;
- eight operator routes under `/operator/core/`, of which [CL7](cl7-postings-to-an-account.md) R6 moves that of a reversal, with its use case, to `Core.Accounts`;
- in both hosts: the posting engine and the reads composed, and in `bank-api` the use cases that the routes call. No setting and no health check is added;
- in `Testing`: the ledger currencies of a test database, a GL account and a posting reference of a test's own, and the check that the ledger is whole.

When CL3 has landed, the repository has one new file, `database/schema/0014_chart_and_postings.sql`, and no new folder. It adds no project and no package, and no project gets a new reference. `Core.Accounts` stays an empty project.

It leaves these to later items:

- customers, accounts and account numbers, which GL account an account stands under, and which currencies the core keeps accounts in: CL2. By R7 they are among the ledger currencies;
- the update lock on an account, the taking of a line number, the kept balance, a posting to an account and its reasons of a refusal, and a reversal of a posting that names an account: CL7 (ADR 0008 point 52). CL3 fixes the columns of a line that names an account, and writes what it is given for them (R18);
- which GL accounts a use case of CL may name as the other side of a customer's money, and so anything that knows a GL account as the settlement account: CL7 (ADR 0008 point 46). In CL3 a settlement account is a GL account like any other;
- a value date that a caller gives, and the two reasons of a refusal about it: [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) (R2 and R3), which has built them. In CL3 no caller gave one (R11);
- the balance of an account, on any date: CL7 and CL4;
- the trial balance, and the comparison of the subledger with the GL: [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md), which has built the first in this project (CL6 R4);
- totals for a closed business date (ADR 0008 point 39): none is built until a read is measured to need one;
- the kinds of posting beyond an ordinary movement: [PE2](pe2-accrual-and-interest-payment.md) R14 for interest, which has built them, PE4 for tax, [MG3](mg3-the-load-path-in-the-new-core.md) R4 for the balance that is brought from elsewhere (R12);
- the opening posting of a GL account, which a load asks for: [MG3](mg3-the-load-path-in-the-new-core.md) R9, which has built it;
- the record of a batch, by which a batch number loads once: [MG5](mg5-load-and-the-migration-reconciliation.md) R9 to R12, which has built it. Beginning and ending a batch are two use cases of the ledger that post nothing, run in the way of R1;
- any posting that the bank makes by itself. In CL3 only an operator and the tests ask for one.

### The choices the roadmap and ADR 0008 left

The CL roadmap left row 12 of its section 7 to this spec, and ADR 0008 left what its points 5, 15 and 20 and its "What is left open" name.

| Choice | Decided | Rule |
|---|---|---|
| Which currencies the new core keeps GL balances in (ADR 0004 point 4; row 12) | A record of its own: the ledger currencies. An operator adds one, and none is ever removed. A GL account is opened only in a ledger currency. | R7, R9 |
| How the currencies and the chart get into a core (row 12) | By two use cases, each behind an operator route, as suggested. No schema script inserts a currency or a GL account: the chart is the bank's and not the code's, and a test needs currencies and GL accounts that no bank has. | R3, R7, R9 |
| What a GL account holds beside what ADR 0008 gives it | A GL account number, a name, the business date on which it was opened, and who opened it. Nothing of it ever changes, the name included. | R8 |
| How a GL account is numbered (ADR 0008 point 5) | By the operator who opens it: 1 to 20 capital letters, digits and hyphens. No code reads anything from the number. | R8 |
| Which GL account may have accounts under it | Only a liability, as ADR 0008 point 4 says of them, and a check of the database keeps it. | R5, R8 |
| The local bank's chart (row 12) | For each of NZD and USD: `1010` settlement and `2010` customer deposits, with the numbers of LG2 R3, as suggested, and one more, `3010` capital, an equity account. With the two of the suggestion no posting could be shown before CL7: customer deposits has accounts under it, and CL3 posts to no account. The chart is opened by hand, as the guide says, and is in no code. | R29 |
| The form of a posting reference (ADR 0008 point 15) | 1 to 35 letters, digits and hyphens, matched exactly: what a booking reference is made of, though the new core does not know one. | R11 |
| The form of an operator's references (ADR 0008 point 15) | They begin with `OP-`. The routes of this item refuse any other. | R25 |
| The first posting kind (ADR 0008 point 10) | `movement`: an ordinary movement of money. It is the only kind in CL3. | R12 |
| How the caller names the posting to reverse | By its posting id. | R19 |
| A repeat that arrives while the business date is not taking business (ADR 0008, "What is left open") | It is answered from the posting that exists, as ADR 0008 point 17 says. The posting was made, and to tell its caller to try again later would keep that from it for as long as a close or a catch-up lasts. | R13, R15 |
| What "the same content" compares | The kind, the value date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R4) and the lines, place by place: the GL account, the side, the money and the account. The order of the lines counts. Who asks, the narrative and a line number do not. | R15 |
| Whether a caller can tell a repeat from the first time | Yes: "already posted" in place of "posted", with the same id and dates. `Core.Accounts` will need it, so that a repeat moves no kept balance. | R13, R15 |
| Two requests at once under one reference (ADR 0008 point 20) | The key lets one be written. The use case of the other is run once more, finds the posting, and is answered as a repeat or refused. | R1, R16 |
| The order of the reasons of a refusal | Fewer than two lines; then a currency that does not balance; then the lines against the chart, in the order of their places. The first that holds is the answer. | R14 |
| What the database keeps of a posting line, beyond rights | That its amount is in the currency of its GL account, and that it names an account exactly when its GL account has a subledger: each by one foreign key over more than one column. | R5 |
| The id of an account as the ledger holds it | `AccountId`, a whole number from 1, a type of the ledger's public interface. CL2 gives each account one. | R18 |
| A reversal of a posting that names an account, before CL7 | The operation answers "names an account" and writes nothing. It is not a reason of bookkeeping, and CL7 replaces it. | R19 |
| How an operator's posting is made harmless to repeat | By its posting reference, which does what a request id does (ADR 0007 point 31). The posting is the record. The same reference with other content is a result, `refused`, and not the error `requestIdReused`. | R25 |
| Where a posting is logged | By the use case that ran the transaction, after it has committed. The engine logs nothing: its caller's transaction may still be rolled back. | R23 |
| The check of ADR 0008 point 50 | CL3 builds the part that needs no account, in `Testing`, read in one `SNAPSHOT` transaction. CL7 adds the rest. | R28 |

### What was found while this spec was written

No code was changed for this spec. The script under "Tables" was run on the test server, SQL Server 2022, on 2026-12-24, in a database made for the trial and dropped after it, and three things more were tried there. The rest was read in the repository.

- **The script does what it is there for.** As a member of `core_module`, each table took a good row. A GL account in a currency that is no ledger currency was refused with error 547, and so were a subledger on an asset, the type `Asset`, a line in USD against a GL account in NZD, a line that names no account against a GL account with a subledger, a line that names an account against one without, an account with no line number, an amount of zero and one below it, the side `Debit`, a value date after the booking date, and a posting that reverses a posting with a higher id. A second GL account with one number and a second posting under one reference were refused with error 2627. A second line for one account and one line number, and a second reversal of one posting, were refused with error 2601. An `UPDATE` and a `DELETE` of each of the four tables were refused with error 229.
- **A transaction is granted the business date lock a second time at once.** A transaction that held the lock in shared mode asked for it again in shared mode while a request in exclusive mode waited behind it: `sp_getapplock` answered `0` after no wait. So the engine can take the business date itself, whatever its caller took before, and a close that waits does not hold it up (R13).
- **The loser of a key waits, is refused, and then reads the winner's row.** A second `INSERT` under the posting reference of a first that had not committed waited for it. When the first committed, the second was refused with error 2627. Its transaction was still open, and its next statement read the row of the first, under `READ_COMMITTED_SNAPSHOT`. So a use case that is run again after it lost a key finds the record that won (R1, R16).
- **An id of `IDENTITY` has gaps.** After two inserts that were refused, the next posting had the id 4 after the id 1. ADR 0002 point 17 allows `IDENTITY` for a number that may have gaps, and nothing reads an order from a posting id (R17).
- **`Platform` runs nothing again for a lost key in a module transaction.** `Payments` and `Channels` each run a use case once more after a lost key (CH5 R8), for a use case with one context. A posting is written in a module transaction, which has no such way yet. R1 adds it to `Platform`, once, for every core project.
- **The operator frame reads no list.** A field of a body is a string, a whole number, a true-or-false or an object (CH2 R58). A posting has lines. R2 adds the list.
- **A column cannot be named `Text`.** The script tests refuse the word `text` in a script (CH2 R12). The text for a person that ADR 0008 point 8 gives a posting is the **narrative**, in the column `Narrative`.
- **The first value date in the past comes with CL3.** No caller gives a value date before CL4. But a reversal has the value date of the posting it reverses (ADR 0008 point 24), so a posting that is reversed on a later business date gives the books their first posting whose value date is before its booking date. Both dates are columns from the start.
- **A second kind of repeat.** ADR 0007 point 31 knows two ways to make a `POST` harmless: by what it asks for, and by a request id whose record the module keeps. A posting has a reference that is unique for good, and the posting is its own record. So the routes of R25 take no request id, and ADR 0007 is amended with what they do.
- **The suggested chart allows no posting before CL7.** A posting needs two GL accounts of one currency that take a line without an account. Of a settlement account and customer deposits only the first does. So the local bank's chart has a third GL account for each currency (R29).
- **ADR 0008 point 50 asks the check for what a key can keep.** That each line's amount is in the currency of its GL account is kept by a foreign key over the GL account and the currency, and the trial showed it. The check of R28 still reads it, as one line.

## Rules

The words of CL1 hold here: the ledger, the business date, taking the business date, taking business, a module transaction, a use case, "try again later", an operator's name. Words added below.

- **A ledger currency** is a currency that the new core keeps its books in (R7).
- **The chart** is the GL accounts of the new core.
- A GL account **has a subledger** when accounts stand under it (ADR 0008 point 3).
- **The posting engine** is the two operations that write a posting: **posting** (R13) and **reversing** (R19).
- **A line as asked** is what a caller gives of a posting line (R11).
- **The place** of a line is its number among the lines of its posting, from 1, in the order in which the caller gave them. It is not the line number, which counts the lines of one account (glossary).
- **A refusal** is the engine's answer for a reason of bookkeeping (R14). It records nothing.
- **A repeat** is a request under the posting reference of a posting that exists (R15).
- **The narrative** is the text for a person that a posting may carry (ADR 0008 point 8).
- **A GL posting** is a posting none of whose lines names an account.

### `Platform`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **A key that is lost.** `Platform` runs a use case in a module transaction in a second way, for a use case that reads the record it is about to write and then writes it. It is the run of CL1 R3, with one thing more. When a unique key of the database refuses what the use case wrote, which SQL Server tells by its errors 2627 and 2601, nothing of that run stays, and the use case is run once more, from its start, in a fresh module transaction. The request that won the key has committed by then, so the read of the second run finds its record. The second run is a run of CL1 R3 like the first, with its own three tries for a lock that is lost. A key that is lost in the second run too reaches the caller as it is: a fault. The run of CL1 R3 itself stays as it is, and runs nothing again for a lost key. This is what `Payments` and `Channels` do for a request that is recorded once (CH5 R8), written for a module transaction. It adds to CL1 R3. | ADR 0008 point 20; ADR 0002 points 24 and 42; CL1 R3; CH5 R8, as the pattern | Tests |
| R2 | **A list in a request.** A field of an operator route's body may be of a fifth type: a list, which is a JSON array. The frame checks that the value is an array, and of what is in it one thing only: it reads the body as JSON in which no object has a field twice, so a field that is there twice in an item is refused by the frame, with `invalidRequest` and a `detail` that says so and names neither the field nor the item. The route reads each item, and refuses with `invalidRequest`, before it calls anything, an item of another JSON type than it expects, and in an item that is an object a field that it does not know, one that must be there and is not, and a `null`. An empty list is a list. This adds to CH2 R58. | ADR 0007 points 22 and 24; CH2 R58 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R3 | **The script.** `database/schema/0014_chart_and_postings.sql`, owned by `Core.Ledger`, creates four tables in the module schema `core`: `core.LedgerCurrency`, `core.GlAccount`, `core.Posting` and `core.PostingLine`. It inserts no row: no schema script keeps a currency, opens a GL account or writes a posting. If another script has taken the number `0014` on `master` first, this one takes the next free number (ADR 0002 point 14). | ADR 0002 points 14 to 17; CL roadmap, section 7, row 12 | Script tests (SK2 R31 to R39; CH2 R12) |
| R4 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on each of the four tables to `core_module`. So the module login can keep a currency, open a GL account and write a posting with its lines, and can never change or remove any of them. | ADR 0002 point 13; ADR 0008 points 5 and 13; CL roadmap, principle 1 | The database; tests |
| R5 | **What the database keeps of the books**, beside the rights. There is one row for a currency, and one GL account for a GL account number. A GL account is in a ledger currency, has one of the five types, and has a subledger only when it is a liability. There is one posting for a posting reference, and one reversal for a posting at most. A reversal names a posting with a lower id than its own. A value date is not after its booking date. A posting line is a `debit` or a `credit` of an amount above zero, at a place from 1, and there is one line for a posting and a place. The currency of a line is the currency of its GL account. From [CL2](cl2-customers-and-accounts.md) on an account, which is `Core.Accounts`', stands under a GL account of its own currency that has a subledger, by a foreign key to a third unique key of the GL account (CL2 R1, R3). A line names an account and a line number exactly when its GL account has a subledger, and there is one line for an account and a line number. The database does not keep these: that a posting has at least two lines and balances for each currency; that the places of a posting run from 1 with no gap; that a reversal has the lines of the posting it names, with the sides exchanged, and its kind and its value date; that no reversal names a reversal; that a booking date was the business date; and that the line numbers of an account have no gap. One piece of code keeps the first five (R13, R17, R19), and the check of R28 holds every test to them. The last is `Core.Accounts`' (CL7). | ADR 0008 points 1 to 7, 14, 22 and 47, and "What is left open"; ADR 0002 points 13 and 17 | The database; R13 to R19; the check of R28 |
| R6 | **The model.** `LedgerDbContext` maps the four tables beside the three of CL1, and no other. A currency, an amount, a business date and an instant are mapped as CH2 R7 says: the amount of a posting line is read back with the currency of its own row. The type of a GL account, the side of a line and the posting kind are written as the words under "Tables", matched exactly. A posting kind that the code does not know fails when it is read. This changes CL1 R7. | ADR 0002 point 22; ADR 0004 points 12, 13 and 15; CH2 R7 and R13; CL1 R7 | Script tests (CH2 R13); tests |

### The chart

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **Ledger currencies.** The new core keeps its books in its ledger currencies. Each is one row: the currency, the business date on which it was added, the name of who added it, and the system time. A GL account is opened only in a ledger currency (R9), so every posting line is in one, and so is every account from CL2 on. The ledger has a use case, **keeping a currency**, that is given a `Currency` and the name of who asks. In one module transaction (R1) it takes the business date (CL1 R13), and gives "try again later" when the core is not taking business. It answers **already kept** when the currency is a ledger currency, and otherwise writes the row: **kept**. Of two at once for one currency, one writes, and the other is answered already kept. Any currency that `Primitives` has can be kept, and a code that it does not have makes no `Currency`. A ledger currency is never removed. No schema script, no host at its start and no setting keeps one: which currencies a bank keeps is the bank's reference data, and a test keeps those that it needs (R27). | ADR 0004 points 2 to 5; ADR 0008 point 1; ADR 0002 point 17; CL roadmap, section 7, row 12 | The database; tests |
| R8 | **A GL account** holds a GL account number, a name, a type, a currency, whether it has a subledger, the business date on which it was opened, the name of who opened it, and the system time. The **GL account number** is 1 to 20 characters, each a capital letter `A` to `Z`, a digit or a hyphen, matched exactly, and no two GL accounts have one. The operator who opens the GL account gives it. No code reads anything from it: not a currency, not a type. The name is 1 to 70 characters, none of them a control character, kept as it was given, and nothing decides by it. The type is `asset`, `liability`, `equity`, `income` or `expense`, and says which side raises the balance: a debit for an asset and an expense, a credit for the other three. The currency is a ledger currency. Only a liability has a subledger. Nothing of a GL account ever changes, its name included, and a GL account is never closed or removed. The core also gives it an id, which posting lines hold, and which is in no answer of the ledger: outside its tables a GL account is named by its number. | ADR 0008 points 1 to 5; ADR 0004 point 5; LG2 R3 and R4 | The database; tests |
| R9 | **Opening a GL account.** The ledger has a use case that is given a GL account number, a name, a type, a currency, whether the GL account has a subledger, and the name of who asks. In one module transaction (R1) it takes the business date, and gives "try again later" when the core is not taking business. It answers the first of these that holds. **Already open**: the chart has a GL account with this number, and with this name, this type, this currency and the same answer about a subledger. **Open otherwise**, with what that GL account holds: the chart has one with this number, and it differs in any of the four. **Not a ledger currency.** **No subledger for this type**: a subledger is asked for, and the type is not `liability`. Otherwise it writes the GL account, with the business date as the date on which it was opened: **opened**. The request names a state, "the chart has this GL account", so a repeat is harmless by what it asks for. Of two at once for one number, one writes, and the other is run once more and answered already open or open otherwise. A GL account that was opened wrongly stays, with no lines, and the right one is opened under another number. | ADR 0008 points 3 to 5; ADR 0007 points 3 and 31; CL roadmap, section 7, row 12 | The database; tests |
| R10 | **Reading the chart.** The ledger's public interface has two reads that take no lock and change nothing. One gives the ledger currencies, in the order of their codes, each with the business date, the name and the system time of its row; and every GL account, in the order of the GL account numbers as the binary collation orders them, each with what R8 lists but its id. The other is given a GL account number and gives that GL account, or **unknown GL account**. A core that has no business date has no ledger currency and no GL account: every change takes the business date first. | ADR 0007 point 30; ADR 0001 point 20 | Tests |

### A posting

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **What a caller gives of a posting.** A posting reference; a posting kind (R12); the name of who asks; a narrative, or none; and its lines, in an order. Of each line: the GL account number, the side, `debit` or `credit`, and a `Money` greater than zero. A line that names an account also gives the account and its line number (R18). The caller also gives a value date, or none ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R2): the posting counts from it, and from its booking date when there is none. It gives no booking date. A **posting reference** is 1 to 35 characters, each a letter `A` to `Z` or `a` to `z`, a digit or a hyphen, matched exactly: `abc` and `ABC` are two references. Who asks is a text of 1 to 35 characters, none of them outside the basic plane of Unicode, so that 35 of them fit the columns that hold it: an operator's name, or the name of the part of the bank that asks. The narrative is 1 to 140 characters, none of them a control character, kept as it was given. A text is counted as ADR 0006 point 58 counts one. Each of these is a type of the ledger's domain code, and a value outside its form makes none. So the engine is never given one: a route refuses it with `invalidRequest` (R25), and in code it is a mistake of the caller and not a refusal. Each kind of caller makes its references in a form of its own, which its spec names (ADR 0008 point 15): an operator's begin with `OP-` (R25), and those of a taking on with `OPN-` ([MG3](mg3-the-load-path-in-the-new-core.md) R8). | ADR 0008 points 6, 8, 11, 14, 15 and 28; ADR 0004 points 7 and 10; ADR 0003 point 22 | Tests |
| R12 | **The posting kind** is one of a closed list in the ledger's code. In CL3 the list has one value, `movement`: an ordinary movement of money, which is money that comes into the bank, leaves it, or moves inside it. Whatever is neither interest nor tax is one. From [PE2](pe2-accrual-and-interest-payment.md) R14 on it has three: `accrual` is the posting of a day's accrued interest between interest expense and interest payable, which names no account, and `interest` is an interest payment into an account. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R14 a posting of the kind `accrual` may also be that of interest adjustments: what back-dated postings changed of the interest of past days, between the same GL accounts, up or down; or that of an interest write-off (PE6 R19). [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R6 adds a fourth: `tax` is the tax that was withheld from an interest payment, from an account to a tax payable. [MG3](mg3-the-load-path-in-the-new-core.md) R4 adds a fifth: `opening` is the posting by which a balance comes into the books that was kept elsewhere before, against a migration transit account. The caller gives the kind, and the engine decides nothing by it. The database holds the word and not the list. A reversal has the kind of the posting it reverses. | ADR 0008 points 10 and 24; CH2 R20, as what a reader will ask | Tests |
| R13 | **Posting.** The ledger's public interface has one operation that records a posting whole or not at all. It is given the module transaction of the use case that calls it, and what R11 lists. It commits nothing and rolls nothing back: the run of the use case does. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date (CL1 R13), whoever calls it and whatever that caller took before. (2) It reads the posting that holds the posting reference. When there is one, the answer is R15's: **already posted**, or a refusal. That is so whatever the state of the business date. (3) When the core is not taking business, it answers **not taking business**, with the reason of CL1 R12, and its caller gives "try again later". (4) It answers **refused**, with the first reason of R14 that holds, the value date held against the business date that step 1 took and against the first business date, which step 1 gives too. (5) It writes the posting and its lines (R17), and answers **posted**, with the posting id, the booking date and the value date. Nothing is written before step 5. The one date that the operation is given is the value date as asked: no caller gives a booking date. A posting **for a close**, which EOD alone makes, goes through the same steps with taking the closing date in place of step 1 and **not closing**, with its reason, in place of the answer of step 3 ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R6): it is given the date that the run is closing, and is booked on it only while that date is closing. No other code of the bank writes a row of a posting or of a posting line, and the engine writes none but by these steps and those of R19. | ADR 0008 points 6 to 9, 13, 16 to 19, 47 and 49; ADR 0001 point 18; ADR 0003 points 22, 23 and 33; CL1 R13; CL roadmap, principles 2, 4 and 7 | Tests; review, for a posting that is written by another path |
| R14 | **The reasons of bookkeeping**, in the order in which posting looks for them. `tooFewLines`: the posting has fewer than two lines. `unbalanced`, with the currencies that do not balance: for a currency among the lines, the debits do not add up to the credits. This is domain code, and reads nothing. Then the value date as asked, when there is one ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3): `valueDateAfterBusinessDate`, with the business date, when it is after the business date; and `valueDateBeforeFirstBusinessDate`, with the first business date, when it is before that. Then each line against the chart, in the order of the places, and for a line the first of these: `unknownGlAccount`, with the place and the GL account number, when the chart has no such GL account; `wrongCurrency`, with the place and the currency of the GL account, when the line's money is in another; `unexpectedAccount`, with the place, when the line names an account and its GL account has no subledger; `missingAccount`, with the place, when it names none and its GL account has one. Beside these, `referenceUsed` is R15's, and `unknownPosting`, `isAReversal` and `alreadyReversed` are reversing's (R19). There is no other reason: none is about a customer, an account's state, or money that is not there. A refusal names one reason and what it found. It writes no row, so it uses no posting reference up: the same reference posts when what was wrong has been put right. | ADR 0008 points 7, 19 and 47 to 49; ADR 0001 point 18; ADR 0004 point 5; CL roadmap, principle 7 | Tests |
| R15 | **A repeat.** A request under the posting reference of a posting that exists is answered from that posting. With the same content it is answered **already posted**, with the id, the booking date and the value date of the posting that exists: what the first request was told, but for the word that says the posting was there. Nothing is written. With other content it is refused, `referenceUsed`, with the id of the posting that holds the reference, and that posting is untouched. For posting, the content is the kind, the value date and the lines. A request with a value date has the content of a posting with that value date, and a request with none that of a posting whose value date is its booking date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R4). The lines are the same when there is the same number of them, and at each place the same GL account, the same side, the same money, and the same account or none. The order of the lines counts. A posting that is a reversal never has the content of a request to post. For reversing, the content is the posting that the request names. Who asks, the narrative and a line number are not content. A repeat is answered so whatever has happened since, on whatever business date it comes, and also when the core is not taking business: the posting was made, and that is the answer. | ADR 0008 points 16 to 18, and "What is left open"; ADR 0004 point 36 | Tests |
| R16 | **Two at once.** Of two requests at once under one posting reference, the key of the reference lets one be written. The other waits for the first, is refused by the key when the first has committed, and its use case is run once more (R1). Its second run finds the posting at step 2, and is answered by R15. It never gets a fault. So every use case that calls the engine is run in the way of R1. Of two reversals at once of one posting, under two references, the key of R5 lets one be written, and the second run of the other is refused, `alreadyReversed`. Postings under different references do not wait for each other: each holds the business date lock in shared mode, and no posting changes a row that another needs. | ADR 0008 points 20 and 22; ADR 0003 point 22; ADR 0002 point 39 | The database; tests |
| R17 | **What is written.** One row for the posting: its id, which the database gives; the posting reference; the kind; the booking date, which is the business date that step 1 took; the value date, which is the one that was asked for, and the booking date when none was ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R2); the system time, read once from the `TimeProvider`; who asked; the narrative, when there is one; and no posting that it reverses. One row for each line: its place; its GL account; its side; its amount and currency; whether its GL account has a subledger; and its account and line number, when it names an account. Nothing else is written: no balance, no total, no state. A posting id only grows and may have gaps, and no rule reads an order from it. | ADR 0008 points 8, 9, 12, 13, 28, 38 and 39; ADR 0003 points 2 and 22; ADR 0002 point 17 | The database; tests |
| R18 | **A line that names an account.** The ledger knows an account by its id alone: an `AccountId`, a whole number from 1, which is a type of the ledger's public interface, and which `Core.Accounts` gives each account (CL2). A line against a GL account that has a subledger names one account, and carries the line number that `Core.Accounts` took for it: a whole number from 1. The ledger writes both as they are given. It does not ask whether the account exists, whether it stands under that GL account, or whether the number is the next one: it cannot (ADR 0008, "What is left open"). A key keeps one line for an account and a line number, and a second is a fault, not a refusal. In CL3 no caller but a test gives such a line. CL7 builds the lock on the account, the taking of the number and the kept balance, and from then on only `Core.Accounts` gives one. | ADR 0008 points 3, 12 and 37; ADR 0001 points 18 and 19; ADR 0002 point 17 | The database; tests; review, from CL7 on |
| R19 | **Reversing.** The ledger's public interface has a second operation, which records the reversal of one posting. It is given the module transaction, a posting reference, the id of the posting to reverse, the name of who asks, a narrative or none, and, for each line of that posting that names an account, the line number that the line of the reversal takes, with its place ([CL7](cl7-postings-to-an-account.md) R5). It is given no lines, no kind and no date. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date. (2) It reads the posting that holds the posting reference. When there is one, the answer is R15's: **already posted** when that posting is the reversal of the posting named, and otherwise refused, `referenceUsed`. (3) **Not taking business.** (4) **Refused**, with the first of these: `unknownPosting`, when no posting has the id; `isAReversal`, when that posting is itself a reversal; `alreadyReversed`, with the id of its reversal, when a posting reverses it. (5) It looks at the line numbers. When they are not for exactly the places whose lines name an account, it throws, and writes nothing: that is a mistake of the calling code, and not a refusal. The answers of the steps before it are given whatever the numbers are. (6) It writes a posting with the reference, the kind of the posting it reverses, the business date as its booking date, the value date of the posting it reverses, the system time, who asked, the narrative, and the id of the posting it reverses; and for each line of that posting a line at the same place, against the same GL account, of the same money, on the other side, which names the same account, with the line number that was given for its place, or none. It answers **posted**, with the id and the two dates. A posting that was booked on an earlier business date is reversed with a value date before the booking date of its reversal. | ADR 0008 points 21 to 27 and 47; ADR 0001 point 19 | The database, for one reversal of a posting; tests |
| R20 | **The use case of a GL posting.** A posting that touches only GL accounts may go to the ledger directly (ADR 0001 point 19), and the ledger has a use case for it, which is what a route of R25 calls. **A GL posting** is given a posting reference, lines that name no account, a value date or none ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R6), a narrative or none, and the name of who asks. In a module transaction of its own (R1) it posts them, with the kind `movement`. It gives back what the engine answered, and gives "try again later" for "not taking business" and for a lock that was lost. It cannot name an account, so a GL posting with a line against a GL account that has a subledger is refused, `missingAccount`. No use case of the ledger reverses: every reversal, also that of a GL posting, is asked for at `Core.Accounts` ([CL7](cl7-postings-to-an-account.md) R6 and R16). [MG3](mg3-the-load-path-in-the-new-core.md) R9 adds a second use case of the ledger that posts: the opening posting of a GL account, against the migration transit account that its caller names, with the kind `opening`. A load calls it, and no route does. Every other caller of the engine comes with its own spec. | ADR 0001 points 18 and 19; ADR 0008 point 26; CL roadmap, principle 10 | Tests |
| R21 | **Reading a posting.** The ledger's public interface has two reads that take no lock and change nothing: one by a posting id, one by a posting reference. Each gives the posting, or **unknown posting**. Given a module transaction, a read is made in it, and takes no connection of its own; given none, it is made on a connection of its own ([CL7](cl7-postings-to-an-account.md) R13 and R16). A posting is given with its id, its reference, its kind, its two dates, its system time, who asked, and its narrative; with the id of the posting it reverses, when it is a reversal; with the id of the posting that reverses it, when one does; and with its lines in the order of their places, each with the GL account number, the side, the money, and the account and line number when it names an account. All of it but the posting that reverses it is the same whenever it is read. | ADR 0008 points 9 and 16; ADR 0007 point 30; ADR 0001 point 20 | Tests |
| R22 | **The balance of a GL account.** The ledger's public interface has a read that is given a GL account number, and either nothing more or a business date. It takes no lock. It gives the GL account, the sum of its debit lines, the sum of its credit lines, and its balance, each a `Money` in the currency of the GL account. The balance is the lines on the side that raises it less the lines on the other side (R8), and may be below zero. A GL account with no line has a balance of zero. With no date it is **as the books stand**: over every line that has been recorded, read in one statement. With a business date `D` it is **as the books stood at the close of `D`**: over the lines of the postings whose booking date is on or before `D`. It then answers the first of these that holds. **Unknown GL account.** **Unknown business date**: the core has not had the date `D`. **Not closed**, with the business date: `D` is the business date. Otherwise the figures, which are the same whenever they are asked for afterwards: no later posting gets a booking date that has closed. It answers so also for a GL account that was opened after `D`, with figures of zero: the trial balance of `D`, which is of every GL account at once, leaves such a GL account out ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R5). The ledger keeps no figure for it: each answer is added up from the posting lines. Since [PE2](pe2-accrual-and-interest-payment.md) R30 the read as the books stand is also given a picture of its caller (CL7 R1), and is then part of it. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R7 there is a read beside it, of **the lines of a GL account of one posting kind**: the sum of the debit lines and the sum of the credit lines whose posting has the kind, over every line that has been recorded, or over those that were booked from one business date to another. The engine decides nothing by a kind still: the read finds what a caller asks for. | ADR 0008 points 2, 35, 38 and 39; ADR 0002 point 40; ADR 0004 points 5 to 7 | Tests |
| R23 | **What is logged.** One entry of level `Information` each: when a currency is kept, with the currency and who asked; when a GL account is opened, with its number, its type, its currency and who asked; when the use case of R20 has posted, with the posting id, the reference, the kind, the booking date, the value date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R13), the number of lines and who asked; and when it was refused, with the reference and the reason. A refusal with `referenceUsed` is logged at level `Warning`. Each is logged by the use case, after its transaction has committed. The engine logs nothing: the transaction that it writes in is its caller's, and may still be rolled back. No entry holds a connection string. What is logged of a reversal is [CL7](cl7-postings-to-an-account.md) R20's. CL3 adds no metric. | CL1 R23, as the pattern; CH5 R8 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **The table of `Core.Ledger`** (CL1 R25) gets the seven routes of R25, each under `/operator/core/`, beside the four that it has: eleven in all. From [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R16 on two more read the trial balance, and it holds thirteen. An eighth, that of a reversal, was in it until [CL7](cl7-postings-to-an-account.md) R6 moved it to the table of `Core.Accounts`. Nothing else of the table changes. This changes CL1 R25. | ADR 0007 points 7, 41 and 43 to 45; CH2 R61; CL1 R25 | Tests |
| R25 | **The seven routes.** `POST /operator/core/ledger-currencies` calls the use case of R7. `POST /operator/core/gl-accounts` calls that of R9. `GET /operator/core/gl-accounts` gives the first read of R10. `GET /operator/core/gl-accounts/{glAccountNumber}` gives the balance of R22 as the books stand, and `GET /operator/core/gl-accounts/{glAccountNumber}/balances/{businessDate}` as they stood at the close of the date. `POST /operator/core/postings` calls the GL posting of R20, with the value date that the request gives, or none ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R14). `GET /operator/core/postings/{postingId}` gives the read of R21 by id. Each `POST` is given the operator's name by the frame, as who asks. The first two `POST` routes are harmless to repeat by what they ask for: each names a state. The third is harmless to repeat by the posting reference, which does for a posting what a request id does for another event (ADR 0007 point 31): the same reference with the same content is told the posting that the first made, and nothing is posted. It takes no request id, and the ledger keeps no record of a request: the posting is the record. The same reference with other content is a result, `refused` with `referenceUsed`, and never the error `requestIdReused`. A request that is refused records nothing. A posting reference of this route begins with `OP-`: it is `OP-` and then 1 to 32 letters, digits and hyphens. Another is refused with `invalidRequest`, so an operator never takes a reference that another kind of caller makes. A value outside its form is refused with `invalidRequest` before anything is read: a currency that `Primitives` does not have, a GL account number, a name, a type, a side, an amount, a narrative, a posting reference, a posting id or a date. An amount of zero or below is outside its form. A posting id is written as digits, with no sign and no leading zero. Each route does nothing but call the ledger and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the routes (CH2 R63). | ADR 0007 points 3, 7 to 9, 22 to 24, 28 to 31, 38, 46 and 48; ADR 0008 points 14 to 19; CL roadmap, section 7, row 5 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **Composing.** Both hosts compose, with the ledger: the posting engine (R13, R19) and the reads of R10, R21 and R22. `bank-api` also composes the use cases of R7, R9 and R20, which its routes call. `bank-worker` runs nothing new: nothing of CL3 is scheduled work. No setting is added, and no health check. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches the ledger. This adds to CL1 R27. | ADR 0001 points 23 and 24; CL roadmap, principle 13; CL1 R27 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **The fixture.** `Testing` gives a test database its ledger currencies by the use case of R7, through the ledger's public interface, as the module login, under the name `test-fixture`. The shared test database of a run has the four currencies of `Primitives` as ledger currencies from the moment it is made: NZD, USD, JPY and KWD. A fresh test database has none unless the test asks for some, and it can have some only with a first business date. `Testing` also gives a test a GL account of its own, opened by the use case of R9 with a number that no other test has, and a posting reference of its own. A test that posts does so through the engine or through a use case that calls it. A test that gives a line an account of its own making (R18) does so on a fresh test database, so that the shared one holds no line of an account that nobody opened. A test that needs an account that somebody opened is given one by [CL2](cl2-customers-and-accounts.md) R18, under a liability with a subledger that `Testing` opens in this way, or that the test gives; and one that needs an account that holds money by [CL7](cl7-postings-to-an-account.md) R23. A product of a test's own stands under such a liability too, or under one that the test gives ([PE1](pe1-products.md) R23), and one that pays interest names an expense and a liability with no subledger that `Testing` opens too, or two that the test gives ([PE2](pe2-accrual-and-interest-payment.md) R36). No fixture writes a row of the four tables past the ledger. | ADR 0002 points 27 to 29; ADR 0004 point 41; CL roadmap, principle 2; CL1 R30 | Tests |
| R28 | **The check of the ledger.** `Testing` holds one check, written once, that a test runs on a database after its own assertions. It reads the tables itself, as the module login, in one `SNAPSHOT` transaction, and not through the ledger, whose code it checks. It fails, with a message that names the posting, when: a posting has fewer than two lines; for a currency among the lines of a posting the debits do not add up to the credits; the places of a posting do not run from 1 with no gap; a line's currency is not that of its GL account; a line names an account and its GL account has no subledger, or names none and it has one; a posting's value date is after its booking date, or before the first business date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R16); its booking date is not a date of the history of the business date, or is after the business date; a reversal names a reversal; or a reversal has not the kind, the value date and the lines of the posting it names, place for place, with the sides exchanged. It also fails, with a message that names the GL account, when a GL account was opened before its currency was kept, and when a posting has a booking date before the date on which the GL account of one of its lines was opened ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R18): the trial balance of a closed business date relies on both. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R34) it also fails, with a message that names the posting, for one of the kind `opening` that has not two lines, names more than one account, has a value date that is not its booking date, reverses a posting or is reversed, or has a reference that is not one of an opening posting (MG3 R8); and for one of another kind whose reference begins with `OPN-`, but for the posting of the kind `accrual` of a page's opening accrued interest. Every test of `Core.Ledger.Tests` that posts runs it, and with it the check of the history (CL1 R31). On the shared test database it reads what every test of the run has written. Three kinds of test write a row of the four tables past the ledger, each into a fresh database that no other test reads: the tests of what the database refuses (R4, R5); the test of this check, which writes what the engine never would; and, from CL6 on, a test that needs books which differ or a posting that the engine would not record at that moment ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R18). The rest of ADR 0008 point 50, the line numbers, the kept balances and the subledger, is a check of its own beside this one ([CL7](cl7-postings-to-an-account.md) R24). Every test that posts runs both. A test that gives a line an account of its own making runs this one without the other: such an account has no balance row. The check of the products stands beside the two ([PE1](pe1-products.md) R24): a test that opens a product, changes rates or opens an account runs it. This adds to CL1 R31. | ADR 0008 point 50; ADR 0002 point 40; CL roadmap, principle 8; CL1 R31 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **The local run.** The AppHost changes nothing. After a reset the new core has no ledger currency and no GL account, and an operator makes the chart by hand, when the first business date is set. The local bank's chart is eight requests: the ledger currencies NZD and USD, and for each of the two currencies `<CUR>` the GL accounts `1010-<CUR>`, `Settlement (<CUR>)`, an asset; `2010-<CUR>`, `Customer deposits (<CUR>)`, a liability with a subledger; and `3010-<CUR>`, `Capital (<CUR>)`, an equity account. Since [PE2](pe2-accrual-and-interest-payment.md) (R39) the chart is twelve requests, with `5010-<CUR>`, `Interest expense (<CUR>)`, an expense, and `2020-<CUR>`, `Interest payable (<CUR>)`, a liability with no subledger, for each currency. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R31) it is fourteen, with `2030-<CUR>`, `Withholding tax payable (<CUR>)`, a liability with no subledger, for each. The first two, and the last, have the numbers and the names of the legacy bank's (LG2 R3), so that the two charts map account for account. The third is what the bank's owner paid in. The legacy bank has no such GL account, and the chart of a database that a migration loads into has none either: it is that of [MG2](mg2-data-profiling-and-the-mapping-spec.md) R32, with `2040-<CUR>` for the balances of closed accounts and the migration transit account `1090-<CUR>`, `Migration transit (<CUR>)`, an asset with no subledger ([MG3](mg3-the-load-path-in-the-new-core.md) R36). | CL roadmap, section 7, row 12; LG2 R3; ADR 0008 points 43 and 44; CL1 R34 | By hand |
| R30 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how a local bank gets its chart. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: the chart, a posting, a reversal, and the balance of a GL account. `docs/operator-routes.md` gets what R25 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A posting that is written by another path.** Nothing but review finds code of `Core.Ledger` that writes a row of a posting outside the engine. The module login may insert into both tables, and the architecture test sees no difference between two pieces of code of one project (ADR 0001, "What is left open").
- **That a posting balances is kept by code.** No key and no constraint sees more than one row (ADR 0008, Context). The engine keeps it, and the check of R28 after every test.
- **Whether an account exists.** The ledger writes the account and the line number that it is given (R18). That nothing but `Core.Accounts` gives one is kept by review, from CL7 on.
- **A GL account that was opened wrongly.** It stays for good, with its name and its type, and takes postings like any other. Nothing closes a GL account or marks one as not to be used.
- **A ledger currency that was added wrongly** stays too. With no GL account in it, it does nothing.
- **What an operator may post.** An operator can make any GL posting that balances, between any GL accounts without a subledger, alone and with no second person: every operator may do everything (ADR 0007 point 19). A wrong one is reversed, and both stay in the books.
- **The type of a GL account decides a sign and nothing else.** Nothing keeps an asset from a credit balance, or a liability from a debit balance.
- **A settlement account is not known as one.** In CL3 it is a GL account whose name says so. Which GL account a credit of an account may have on its other side is CL7's.
- **The form of another caller's references.** The routes keep an operator to `OP-`. Nothing keeps code that calls the engine from a reference that begins so, but its own spec.
- **The lines in another order.** The same lines under the same reference in another order are other content, and are refused.
- **A refusal is not remembered** (ADR 0008 point 19). The same request may be refused today and posted tomorrow.
- **The clock, read twice.** The engine takes the business date itself. A use case of a later item that took it before, on the real calendar, a moment before the date was due, may be told `due` by the engine a moment after. Nothing is written, and its caller is told to try again later.
- **A posting of very many lines** is one long transaction under the business date lock, and a close waits for it. The engine sets no limit. A route's body is at most 65,536 bytes (CH2 R58), which is a few hundred lines.
- **A posting in two currencies** is allowed, and only an operator and the tests make one. A defect that glued two postings into one would pass every check (ADR 0008, "What is left open").
- **A balance is added up each time.** The balance of a GL account is a sum over its lines, and as the books stood at a close it also reads the posting of each line. Both grow slower as the history grows. The totals of ADR 0008 point 39 are the way out, and are not built.
- **A sum past fifteen digits.** A `Money` holds at most 15 digits before the point (ADR 0004 point 9), and so does one line. The lines of a GL account can add up to more, and the read of its balance then fails.
- **A balance while a date closes.** A read is answered whatever the state of the business date. In CL3 a close writes no posting, so the read sees nothing half done. PE3 says what a read may rely on once EOD has steps.
- **The check on the shared test database** reads what every test wrote, so one test's defect can fail another test.

## Domain types

### In `Core.Ledger`

In the namespace `MyBank.Core.Ledger.Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The GL account number | A text | R8: 1 to 20 capital letters, digits and hyphens. |
| The type of a GL account | `Asset`, `Liability`, `Equity`, `Income` or `Expense` | Written `asset`, `liability`, `equity`, `income`, `expense`. It gives the side that raises the balance, and whether it may have a subledger (R8). |
| The side | `Debit` or `Credit` | Written `debit` and `credit`. It gives the other side. |
| The posting reference | A text | R11: 1 to 35 letters, digits and hyphens. |
| The posting kind | `Movement` | Written `movement` (R12). |
| Who asks | A text | R11: 1 to 35 characters, none outside the basic plane. |
| The narrative, and the name of a GL account | A text | 1 to 140 characters, and 1 to 70, none a control character (R8, R11). |
| The posting id, the account id, the line number | A whole number | Each is 1 or above. |
| What a caller gives of a posting | What R11 lists, and a value date or none | [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R2: no booking date is among it. |
| The value date of a posting | A value date as asked, and the booking date | [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R2: the one asked for, and the booking date when none was. |
| The reason about a value date | A value date as asked, the business date and the first business date | [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3: one of its two reasons, or none. |
| A line as asked | A GL account number, a side, a `Money`, and an account with its line number or neither | R11: the money is above zero. |
| Whether lines balance | Lines | R14: the currencies whose debits and credits differ, in the order of their codes. None, when the lines balance. |
| The first reason to refuse a posting | Lines, the value date as asked, the business date, the first business date, and the GL accounts of the chart that the lines name | R14: the first reason that holds, in its order, or none. |
| The same content | What a caller gives of a posting, and a posting with its lines | R15: whether the kind, the value date and the lines are the same, the lines place by place. |
| The lines of a reversal | The lines of a posting | R19: the same lines with each side exchanged. |
| The balance of a GL account | A type, the sum of the debit lines, the sum of the credit lines | R22: the balance, which may be below zero. |
| The reason of a refusal | One of the reasons of R14, R15 and R19, with what it found | Written as the words of R14. |

The answers of the ledger's public operations are public types of `Core.Ledger`: what keeping a currency and opening a GL account answer (R7, R9), the chart (R10), what posting and reversing answer (R13, R19), a posting as it is read (R21), and the balance of a GL account (R22). The types of this table that a caller gives or is given are public too, `AccountId` among them. `Core.Accounts` and every later core project name them. The operations themselves reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

## Tables

All text is matched exactly, in the binary collation, but the name of a GL account and a narrative, which nothing matches. No column has a default.

### `core.LedgerCurrency`

One row for each ledger currency, written once by the use case of R7, and never changed or removed (R4).

| Column | Type | Null | Holds |
|---|---|---|---|
| `Currency` | `char(3)` | No | The currency's code. The primary key, `PK_LedgerCurrency`. |
| `KeptOn` | `date` | No | The business date on which the currency was added. |
| `KeptBy` | `nvarchar(35)` | No | The name of who added it. |
| `KeptAt` | `datetimeoffset` | No | The system time at which the row was written. |

### `core.GlAccount`

One row for each GL account, written once by the use case of R9, and never changed or removed (R4).

| Column | Type | Null | Holds |
|---|---|---|---|
| `GlAccountId` | `int`, `IDENTITY` | No | The id that the database gives. The primary key, `PK_GlAccount`. Posting lines hold it. |
| `GlAccountNumber` | `nvarchar(20)` | No | The GL account number (R8). Unique, by `UQ_GlAccount_GlAccountNumber`. |
| `Name` | `nvarchar(140)` | No | The name: at most 70 characters. |
| `GlAccountType` | `nvarchar(9)` | No | `asset`, `liability`, `equity`, `income` or `expense`. |
| `Currency` | `char(3)` | No | The currency, which is a ledger currency: `FK_GlAccount_LedgerCurrency`. |
| `HasSubledger` | `bit` | No | Whether accounts stand under it. 1 only for a liability: `CK_GlAccount_HasSubledger`. |
| `OpenedOn` | `date` | No | The business date on which it was opened. |
| `OpenedBy` | `nvarchar(35)` | No | The name of who opened it. |
| `OpenedAt` | `datetimeoffset` | No | The system time at which the row was written. |

`UQ_GlAccount_GlAccountId_Currency_HasSubledger` is a second unique key, over the id, the currency and the subledger. It says nothing new of a GL account. It is there for the foreign key of a posting line to point to.

`UQ_GlAccount_GlAccountNumber_Currency_HasSubledger` is a third, over the GL account number, the currency and the subledger. It says nothing new either. `0015_gl_account_number_key.sql` adds it, with [CL2](cl2-customers-and-accounts.md) R1, for the foreign key of an account to point to.

### `core.Posting`

One row for each posting, written once by the engine (R17, R19), and never changed or removed (R4).

| Column | Type | Null | Holds |
|---|---|---|---|
| `PostingId` | `bigint`, `IDENTITY` | No | The posting id. The primary key, `PK_Posting`. |
| `PostingReference` | `nvarchar(35)` | No | The posting reference. Unique, by `UQ_Posting_PostingReference`. |
| `PostingKind` | `nvarchar(20)` | No | The posting kind, as its word: `movement`. The table holds no list of the words (R12). |
| `BookingDate` | `date` | No | The business date on which the posting was recorded. |
| `ValueDate` | `date` | No | The value date. Never after the booking date: `CK_Posting_ValueDate`. |
| `RecordedAt` | `datetimeoffset` | No | The system time at which the posting was recorded. It decides no order and no date. |
| `AskedBy` | `nvarchar(35)` | No | Who asked for it. |
| `Narrative` | `nvarchar(280)` | Yes | The narrative: at most 140 characters. Null when the caller gave none. |
| `ReversesPostingId` | `bigint` | Yes | The posting that this one reverses: `FK_Posting_Posting`. Null for a posting that is no reversal. It is lower than `PostingId`, and one posting at most holds a given value: `IX_Posting_ReversesPostingId`. |

### `core.PostingLine`

One row for each posting line, written once with its posting, and never changed or removed (R4).

| Column | Type | Null | Holds |
|---|---|---|---|
| `PostingId` | `bigint` | No | The posting: `FK_PostingLine_Posting`. |
| `Place` | `int` | No | The place of the line in its posting, from 1. With `PostingId` the primary key, `PK_PostingLine`. |
| `GlAccountId` | `int` | No | The GL account. |
| `Side` | `nvarchar(6)` | No | `debit` or `credit`. |
| `Amount` | `decimal(19,4)` | No | The amount, above zero. |
| `Currency` | `char(3)` | No | The currency of the amount, which is the currency of the GL account. |
| `HasSubledger` | `bit` | No | What the GL account of the line says of a subledger. |
| `AccountId` | `bigint` | Yes | The account that the line names. There exactly when `HasSubledger` is 1. |
| `LineNumber` | `bigint` | Yes | The line number among the lines of that account. There exactly when `AccountId` is. With it unique: `IX_PostingLine_AccountId_LineNumber`. |

`FK_PostingLine_GlAccount` points from `GlAccountId`, `Currency` and `HasSubledger` to the second unique key of `core.GlAccount`. So a line cannot say another currency, or another answer about a subledger, than its GL account does, and `CK_PostingLine_AccountId` then ties the account to that answer. `AccountId` has no foreign key: accounts are `Core.Accounts`', and no foreign key points from a table of the ledger to one of its (ADR 0002 point 17).

### The script

```sql
-- owner: Core.Ledger
-- The new core's books: the ledger currencies, the chart of accounts, and postings with their posting lines (CL3).
-- Nothing here is ever updated or deleted.

CREATE TABLE core.LedgerCurrency
(
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    KeptOn date NOT NULL,
    KeptBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    KeptAt datetimeoffset NOT NULL,
    CONSTRAINT PK_LedgerCurrency PRIMARY KEY (Currency),
    CONSTRAINT CK_LedgerCurrency_KeptBy CHECK (DATALENGTH(KeptBy) > 0)
);

CREATE TABLE core.GlAccount
(
    GlAccountId int IDENTITY(1,1) NOT NULL,
    GlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Name nvarchar(140) NOT NULL,
    GlAccountType nvarchar(9) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_GlAccount PRIMARY KEY (GlAccountId),
    CONSTRAINT UQ_GlAccount_GlAccountNumber UNIQUE (GlAccountNumber),
    CONSTRAINT UQ_GlAccount_GlAccountId_Currency_HasSubledger UNIQUE (GlAccountId, Currency, HasSubledger),
    CONSTRAINT FK_GlAccount_LedgerCurrency FOREIGN KEY (Currency) REFERENCES core.LedgerCurrency (Currency),
    CONSTRAINT CK_GlAccount_GlAccountNumber CHECK (DATALENGTH(GlAccountNumber) > 0),
    CONSTRAINT CK_GlAccount_Name CHECK (DATALENGTH(Name) > 0),
    CONSTRAINT CK_GlAccount_GlAccountType CHECK (GlAccountType IN (N'asset', N'liability', N'equity', N'income', N'expense')),
    CONSTRAINT CK_GlAccount_HasSubledger CHECK (HasSubledger = 0 OR GlAccountType = N'liability'),
    CONSTRAINT CK_GlAccount_OpenedBy CHECK (DATALENGTH(OpenedBy) > 0)
);

CREATE TABLE core.Posting
(
    PostingId bigint IDENTITY(1,1) NOT NULL,
    PostingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PostingKind nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BookingDate date NOT NULL,
    ValueDate date NOT NULL,
    RecordedAt datetimeoffset NOT NULL,
    AskedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Narrative nvarchar(280) NULL,
    ReversesPostingId bigint NULL,
    CONSTRAINT PK_Posting PRIMARY KEY (PostingId),
    CONSTRAINT UQ_Posting_PostingReference UNIQUE (PostingReference),
    CONSTRAINT FK_Posting_Posting FOREIGN KEY (ReversesPostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_Posting_PostingReference CHECK (DATALENGTH(PostingReference) > 0),
    CONSTRAINT CK_Posting_PostingKind CHECK (DATALENGTH(PostingKind) > 0),
    CONSTRAINT CK_Posting_ValueDate CHECK (ValueDate <= BookingDate),
    CONSTRAINT CK_Posting_AskedBy CHECK (DATALENGTH(AskedBy) > 0),
    CONSTRAINT CK_Posting_Narrative CHECK (Narrative IS NULL OR DATALENGTH(Narrative) > 0),
    CONSTRAINT CK_Posting_ReversesPostingId CHECK (ReversesPostingId IS NULL OR ReversesPostingId < PostingId)
);

CREATE UNIQUE INDEX IX_Posting_ReversesPostingId
    ON core.Posting (ReversesPostingId)
    WHERE ReversesPostingId IS NOT NULL;

CREATE TABLE core.PostingLine
(
    PostingId bigint NOT NULL,
    Place int NOT NULL,
    GlAccountId int NOT NULL,
    Side nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    AccountId bigint NULL,
    LineNumber bigint NULL,
    CONSTRAINT PK_PostingLine PRIMARY KEY (PostingId, Place),
    CONSTRAINT FK_PostingLine_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT FK_PostingLine_GlAccount FOREIGN KEY (GlAccountId, Currency, HasSubledger)
        REFERENCES core.GlAccount (GlAccountId, Currency, HasSubledger),
    CONSTRAINT CK_PostingLine_Place CHECK (Place >= 1),
    CONSTRAINT CK_PostingLine_Side CHECK (Side IN (N'debit', N'credit')),
    CONSTRAINT CK_PostingLine_Amount CHECK (Amount > 0),
    CONSTRAINT CK_PostingLine_AccountId CHECK (
        (HasSubledger = 0 AND AccountId IS NULL AND LineNumber IS NULL)
        OR (HasSubledger = 1 AND AccountId IS NOT NULL AND LineNumber IS NOT NULL AND AccountId >= 1 AND LineNumber >= 1))
);

CREATE INDEX IX_PostingLine_GlAccountId ON core.PostingLine (GlAccountId, PostingId) INCLUDE (Side, Amount);

CREATE UNIQUE INDEX IX_PostingLine_AccountId_LineNumber
    ON core.PostingLine (AccountId, LineNumber)
    WHERE AccountId IS NOT NULL;

DENY UPDATE, DELETE ON core.LedgerCurrency TO core_module;
DENY UPDATE, DELETE ON core.GlAccount TO core_module;
DENY UPDATE, DELETE ON core.Posting TO core_module;
DENY UPDATE, DELETE ON core.PostingLine TO core_module;
```

The balance of a GL account is read through `IX_PostingLine_GlAccountId`: the lines of one GL account, with the side and the amount of each. As the books stood at a close, the read also takes the booking date of each line's posting, by the primary key of `core.Posting`. The two dates are on the posting and not on its lines: a posting has one of each, for all of its lines (ADR 0008 point 28). The index on an account and its line number is the one that CL7 reads an account's lines by.

## Routes and wire shapes

CL3 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" each of the three `POST` routes answers `503`, `unavailable`. That is the answer while the new core has no business date, while its business date is closing, and on the real calendar while it is due, to every request but the repeat of a posting, which is told the posting that exists (R15).

An amount is the object of ADR 0006 point 55, as on every route of the bank: `{ "amount": "100.00", "currency": "NZD" }`. A posting id is a string of digits. A date is `yyyy-MM-dd`, and an instant is written as ADR 0006 point 54 writes one.

**Keeping a currency.**

```
POST /operator/core/ledger-currencies
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "currency": "NZD" }
```

| The use case answers | The route answers |
|---|---|
| Kept | `200`, `{ "outcome": "kept" }` |
| Already kept | `200`, `{ "outcome": "alreadyKept" }`. A repeat gets this. |
| A code that is no currency of the system | `400`, `invalidRequest`, with a `detail` that names the field |

**Opening a GL account.**

```
POST /operator/core/gl-accounts
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "glAccountNumber": "2010-NZD",
    "name": "Customer deposits (NZD)",
    "glAccountType": "liability",
    "currency": "NZD",
    "hasSubledger": true
  }
```

| Field | Holds |
|---|---|
| `glAccountNumber` | A string that must be there: 1 to 20 capital letters, digits and hyphens. |
| `name` | A string that must be there: 1 to 70 characters, none a control character. |
| `glAccountType` | A string that must be there: `asset`, `liability`, `equity`, `income` or `expense`. |
| `currency` | A string that must be there: the code of a currency. |
| `hasSubledger` | `true` or `false`, and it must be there: whether accounts stand under the GL account. |

| The use case answers | The route answers |
|---|---|
| Opened | `200`, `{ "outcome": "opened" }` |
| Already open | `200`, `{ "outcome": "alreadyOpen" }`. A repeat gets this. |
| Open otherwise | `200`, `{ "outcome": "openOtherwise", "name": "Customer deposits (NZD)", "glAccountType": "liability", "currency": "NZD", "hasSubledger": true }`, with what the GL account of that number holds |
| Not a ledger currency | `200`, `{ "outcome": "notALedgerCurrency" }` |
| No subledger for this type | `200`, `{ "outcome": "noSubledgerForType" }` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading the chart.**

```
GET /operator/core/gl-accounts
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "ledgerCurrencies": [
    { "currency": "NZD", "keptDate": "2026-11-01", "keptBy": "local", "keptDateTime": "2026-12-24T01:02:03Z" }
  ],
  "glAccounts": [
    {
      "glAccountNumber": "1010-NZD",
      "name": "Settlement (NZD)",
      "glAccountType": "asset",
      "currency": "NZD",
      "hasSubledger": false,
      "openedDate": "2026-11-01",
      "openedBy": "local",
      "openedDateTime": "2026-12-24T01:02:10Z"
    }
  ]
}
```

Both lists are always there, and are empty in a core with no chart. The ledger currencies are in the order of their codes, and the GL accounts in the order of their numbers. No balance is given here: the list of every GL account's balance is the trial balance ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R4).

**The balance of a GL account, as the books stand.**

```
GET /operator/core/gl-accounts/1010-NZD
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "glAccountNumber": "1010-NZD",
  "name": "Settlement (NZD)",
  "glAccountType": "asset",
  "currency": "NZD",
  "hasSubledger": false,
  "openedDate": "2026-11-01",
  "openedBy": "local",
  "openedDateTime": "2026-12-24T01:02:10Z",
  "debits": { "amount": "1000000.00", "currency": "NZD" },
  "credits": { "amount": "250.00", "currency": "NZD" },
  "balance": { "amount": "999750.00", "currency": "NZD" }
}
```

| Field | Holds |
|---|---|
| `debits`, `credits` | The sum of the debit lines and of the credit lines of the GL account. Neither is below zero. |
| `balance` | The lines on the side that raises the balance, less the lines on the other side. It carries its own sign (ADR 0006 point 56). |

| The read answers | The route answers |
|---|---|
| The GL account and its figures | `200`, as above |
| Unknown GL account | `200`, `{ "outcome": "unknownGlAccount" }` |
| A value in the path that is no GL account number | `400`, `invalidRequest`, with a `detail` that names it |

**The balance of a GL account, as the books stood at the close of a business date.**

```
GET /operator/core/gl-accounts/1010-NZD/balances/2026-11-01
  Authorization: Bearer <the secret of an operator credential>
```

The result is the one above, with one field more: `"businessDate": "2026-11-01"`, the date at whose close the books stood so.

| The read answers | The route answers |
|---|---|
| The GL account and its figures | `200`, as above, with `businessDate` |
| Unknown GL account | `200`, `{ "outcome": "unknownGlAccount" }` |
| Unknown business date | `200`, `{ "outcome": "unknownBusinessDate" }` |
| Not closed | `200`, `{ "outcome": "notClosed", "businessDate": "2026-11-05" }`, with the business date |
| A value in the path that is no GL account number, or no date | `400`, `invalidRequest`, with a `detail` that names it |

**A GL posting.**

```
POST /operator/core/postings
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "postingReference": "OP-2026-12-24-capital-1",
    "narrative": "Capital paid in",
    "lines": [
      { "glAccountNumber": "1010-NZD", "side": "debit", "amount": { "amount": "1000000.00", "currency": "NZD" } },
      { "glAccountNumber": "3010-NZD", "side": "credit", "amount": { "amount": "1000000.00", "currency": "NZD" } }
    ]
  }
```

| Field | Holds |
|---|---|
| `postingReference` | A string that must be there: `OP-` and 1 to 32 letters, digits and hyphens. The operator makes it up, new for each posting. |
| `valueDate` | A string that may be left out: a date, from which the posting counts. Left out, it counts from its booking date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md), "Routes and wire shapes"). |
| `narrative` | A string that may be left out: 1 to 140 characters, none a control character. |
| `lines` | A list that must be there. It may be empty or hold one line: the ledger then refuses the posting. Each item is an object with exactly the three fields below. |
| `glAccountNumber`, of a line | A string: a GL account number. |
| `side`, of a line | A string: `debit` or `credit`. |
| `amount`, of a line | An object: an amount above zero, with its currency. |

The route has no field for a posting kind, a booking date, an account or a line number. The kind of a posting that an operator asks for is `movement`.

| The use case answers | The route answers |
|---|---|
| Posted | `200`, `{ "outcome": "posted", "postingId": "17", "bookingDate": "2026-11-01", "valueDate": "2026-11-01" }` |
| Already posted | `200`, `{ "outcome": "alreadyPosted", "postingId": "17", "bookingDate": "2026-11-01", "valueDate": "2026-11-01" }`. A repeat gets this, on any later day. |
| Refused | `200`, `{ "outcome": "refused", "reason": "unbalanced", "currencies": ["NZD"] }`, with the fields of its reason, as the table below says |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field, and for a line its place. A field that is there twice in a line is the frame's to refuse, and its `detail` names neither (R2) |

| `reason` | Fields beside it |
|---|---|
| `tooFewLines` | None. |
| `unbalanced` | `currencies`: the codes of the currencies that do not balance, in the order of the codes. |
| `valueDateAfterBusinessDate` | `businessDate`: the business date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3). |
| `valueDateBeforeFirstBusinessDate` | `firstBusinessDate`: the first business date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3). |
| `unknownGlAccount` | `line`, the place of the line, a number from 1; and `glAccountNumber`. |
| `wrongCurrency` | `line`; and `currency`, the currency of the line's GL account. |
| `unexpectedAccount`, `missingAccount` | `line`. |
| `referenceUsed` | `postingId`: the posting that holds the reference. |

**A reversal.** `POST /operator/core/reversals` is a route of `Core.Accounts` ([CL7](cl7-postings-to-an-account.md) R21, "Routes and wire shapes"), for a posting that names an account and for one that names none.

**Reading a posting.**

```
GET /operator/core/postings/17
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "postingId": "17",
  "postingReference": "OP-2026-12-24-capital-1",
  "postingKind": "movement",
  "bookingDate": "2026-11-01",
  "valueDate": "2026-11-01",
  "recordedDateTime": "2026-12-24T01:03:00Z",
  "askedBy": "local",
  "narrative": "Capital paid in",
  "reversedByPostingId": "18",
  "lines": [
    { "glAccountNumber": "1010-NZD", "side": "debit", "amount": { "amount": "1000000.00", "currency": "NZD" } },
    { "glAccountNumber": "3010-NZD", "side": "credit", "amount": { "amount": "1000000.00", "currency": "NZD" } }
  ]
}
```

| Field | Holds |
|---|---|
| `narrative` | Left out when the posting has none. |
| `reversesPostingId` | Only on a reversal: the posting that it reverses. |
| `reversedByPostingId` | Only on a posting that has been reversed: its reversal. |
| `lines` | In the order of their places. A line that names an account also has `accountId`, a string of digits, and `lineNumber`, a number. A posting that the route above makes has no such line; one that `Core.Accounts` makes has ([CL7](cl7-postings-to-an-account.md)). |

| The read answers | The route answers |
|---|---|
| The posting | `200`, as above |
| Unknown posting | `200`, `{ "outcome": "unknownPosting" }` |
| A value in the path that is no posting id | `400`, `invalidRequest`, with a `detail` that names it |

## Test list

Tests are in these projects.

- `Platform.Tests`: the run that is made once more after a lost key, against a test database, with the two small `DbContext`s of the tests of CL1 R3; and the list, with a route of the test's own in the operator frame.
- `Core.Ledger.Tests`: the domain code, with no database; the use cases, the engine and the reads, each against a database; and the operator routes, with the table of `Core.Ledger` in the operator frame.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script and the model; the references.
- `Testing.Tests`: the fixture and the check of the ledger.
- `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise, it runs on the shared test database, whose business date is 2030-01-01, in fast-forward, and whose ledger currencies are NZD, USD, JPY and KWD (R27). It opens GL accounts of its own and makes posting references of its own, so it meets no other test. When it posted, it runs the check of R28 and the check of the history after its own assertions. In a test, **cash** is an asset, **capital** an equity account and **deposits** a liability with a subledger, each in NZD and each opened for that test; "cash in USD" is the same in another currency. "A core in fast-forward" is a fresh test database whose first business date is 2027-03-01, with the ledger currency NZD. "On the real calendar" and "a start alone" are what they are in the test list of CL1.

### R1 A key that is lost

In `Platform.Tests`:

- **Run once more.** A use case reads a row by its key, and writes it when it is not there. Two are begun together, and the test holds each after its read, so both have read nothing. One ends well. The other is run a second time, in a fresh module transaction, reads the row of the first, and writes nothing. There is one row.
- Nothing of the first run stays: a second row, which the use case wrote before it lost the key, is not there afterwards.
- A use case that loses the key in its second run too gives its caller the exception of the key, after two runs.
- A use case that loses a deadlock in its second run is run again, and ends well.
- Run in the way of CL1 R3, a use case that loses a key is run once, and its caller gets the exception.

### R2 A list in a request

In `Platform.Tests`, with a route that names one list:

- `[]`, `[1]` and `[{"a": 1}, "b"]` reach the route, each as a list with its items.
- A string, a number, an object and `null` in the place of the list are answered `400`, `invalidRequest`, with a `detail` that names the field, and the route is not called. So is a body without the list, when it must be there.
- A list in the place of a string is answered the same.

### R3 to R6 The script, the rights and the model

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `LedgerDbContext` agrees with the database, with the amount of a posting line and its currency as CH2 R7 marks them, and its project owns the seven tables (CH2 R13).

In `Core.Ledger.Tests`, as `mybank_core`, on a fresh test database, with rows that the test writes itself:

- A ledger currency, a GL account, a posting and two posting lines are inserted.
- An `UPDATE` and a `DELETE` of each of the four are refused with SQL Server's error 229.
- **The chart.** These are refused: a second row for a currency; a GL account in a currency that is no ledger currency; a second GL account with one number; the type `Asset`; an asset with a subledger; a GL account with an empty name.
- **A posting.** These are refused: a second posting under one reference; a value date after the booking date; a second reversal of one posting; a posting that names an id above its own as the posting it reverses; a reversal of an id that no posting has.
- **A line.** These are refused: a second line at one place of a posting; the place 0; the side `Debit`; an amount of zero, and one below it; a line in USD against a GL account in NZD; a line that names no account against a GL account with a subledger, written with either answer about a subledger; a line that names an account against a GL account without one, written with either answer; an account with no line number, and a line number with no account; an account 0; and a second line for one account and one line number.
- As `mybank_channels`: a `SELECT` from `core.Posting` is refused.

### R7, R10 Ledger currencies

On a core in fast-forward that the test asked for with no ledger currency:

- **Kept.** Keeping NZD answers kept. The row holds the currency, the business date 2027-03-01, the name and the test's instant.
- The same again answers already kept, also under another name, and the row is as it was.
- JPY and KWD are kept. The read of the chart gives the three in the order JPY, KWD, NZD.
- **Two at once.** Two that keep USD, begun together: one answers kept, the other already kept, and there is one row.
- After a start alone, keeping USD gives "try again later", and there is no row. So it does on a fresh database with no first business date.

### R8 to R10 The chart

- **Opened.** Opening `T-…`, an asset in NZD with no subledger, answers opened. The row holds what was given, the business date, the name and the instant. The read of that number gives the same.
- The same again answers already open, also under another name, and there is one row.
- **Open otherwise.** The same number with another name, with another type, with another currency, and with the other answer about a subledger each answer open otherwise, with what the GL account holds, and nothing changes.
- A liability with a subledger is opened. An asset, an equity account, an income account and an expense account with a subledger are each answered no subledger for this type.
- **Not a ledger currency.** On a core in fast-forward, which keeps NZD alone, a GL account in USD is answered so, and is opened once USD is kept.
- **The number.** `1010-NZD`, `A` and a number of 20 characters make a GL account number. The empty text, 21 characters, `1010-nzd`, `1010 NZD` and `1010_NZD` make none.
- **The name.** A name of 70 characters is taken, and one of 70 characters that are each outside the basic plane. The empty text, 71 characters, and a name with a line feed make none.
- **Two at once.** Two that open one number with one content, begun together: one answers opened, the other already open. With two contents: one opened, the other open otherwise, with the content that won.
- After a start alone, opening gives "try again later".
- The read of the chart gives the test's GL accounts in the order of their numbers, and none of them has an id. The read of a number that the chart does not have answers unknown GL account.
- The side that raises the balance is the debit for an asset and an expense, and the credit for the other three.

### R11, R12 What a caller gives

Domain code, with no database:

- `OP-1`, `MB-0123456789abcdef0123456789abcdef` and a text of 35 letters make a posting reference. The empty text, 36 characters, `OP 1`, `OP_1` and `OP-é` make none. `abc` and `ABC` are two references.
- A line as asked is made of NZD 0.01, and of none of NZD 0.00 and NZD -1.00.
- A line is made with an account and a line number, and with neither. With one of the two it is not made. An account 0 and a line number 0 make none.
- A name of 35 characters is one of who asks. The empty text, 36 characters, and a text with a character outside the basic plane are none.
- A narrative of 140 characters is made. The empty text, 141 characters, and a text with a tab make none.
- The words of the five types, of the two sides and of the three kinds ([PE2](pe2-accrual-and-interest-payment.md) R14) are read back to their values, and `Movement` and `asset ` are read to none.
- **Whether lines balance.** Debit 100.00 and credit 100.00 in NZD balance. So do debit 100.00, credit 60.00 and credit 40.00. Debit 100.00 and credit 99.99 give NZD. Debit NZD 100.00 and credit USD 100.00 give NZD and USD, in that order. Four lines that balance in NZD and in USD balance. Lines in JPY of 100 and in KWD of 1.005 balance, each against its own.

### R13, R14, R17 Posting

- **Posted.** A posting of two lines, debit cash 100.00 and credit capital 100.00, answers posted, with an id and the dates 2030-01-01 and 2030-01-01. The row of the posting holds the reference, `movement`, both dates, the test's instant, the name and the narrative, and no posting that it reverses. The two rows of its lines have the places 1 and 2, in the order that was given, each with its GL account, side, amount and currency, and no account.
- A posting with no narrative holds none.
- A posting of three lines is posted, and so is one of four lines in NZD and USD that balances in each. A posting in JPY holds 100, and one in KWD holds 1.005.
- **Refused**, each with its reason and what it found, and each leaving no row: no line, and one line: `tooFewLines`. 100.00 against 99.99: `unbalanced`, NZD. Debit cash 100.00 and credit cash in USD 100.00: `unbalanced`, NZD and USD. A GL account number that the chart lacks at the second place: `unknownGlAccount`, 2, and the number. Debit cash USD 100.00 and credit capital USD 100.00: `wrongCurrency`, 1, NZD. Credit deposits with no account: `missingAccount`, with the place. Debit cash with an account: `unexpectedAccount`, with the place.
- **The order.** One line that is also against an unknown GL account is `tooFewLines`. Two lines that do not balance, one of them against an unknown GL account, are `unbalanced`. Two lines that are each wrong against the chart give the reason of the first place.
- **A refusal uses no reference up.** After a refusal for an unknown GL account, the same reference with a good GL account is posted.
- **Not taking business.** On a core in fast-forward, after a start alone, posting answers not taking business, `closing`, and writes nothing. On a fresh database with no first business date it answers `noBusinessDate`. On the real calendar, with the clock at the instant the date is due, it answers `due`.
- **The booking date moves.** On a core in fast-forward a posting has the booking date 2027-03-01. After a close, the next has 2027-03-02.
- **Nothing stays of a run that fails.** A use case that posts and then throws leaves no row of the posting, and its reference is free.
- **Postings do not wait for each other.** Two use cases that have each posted are held open by the test at once (CL1 R32). Neither waited, and both postings are there when they end.
- **A close waits for a posting in flight.** On a core in fast-forward a use case that has posted is held open. A start of a close is begun, and `sys.dm_tran_locks` shows its request for the business date lock as waiting. The test lets the use case end. The start answers started, and the posting has the booking date 2027-03-01.
- **A posting that arrives meanwhile is refused.** With the first use case held and the start waiting, a second use case posts, and is shown as waiting. The test lets the first end. The second is told not taking business, `closing`, and has written nothing.
- A use case that took the business date itself and then posts is not held up: the engine takes the date again in the same transaction, at once.
- What a caller gives of a posting has one date, the value date, and reversing is given none: read by reflection. The value date is tested by [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md), R2 and R3 of its test list.

### R15, R16 A repeat, and two at once

- **Already posted.** The posting of two lines, asked for again under its reference, answers already posted, with the id and the dates of the first. There is one posting. So it is under another name and with another narrative.
- **On a later day.** On a core in fast-forward, a posting of 2027-03-01 that is asked for again after a close answers already posted, with the booking date 2027-03-01.
- **Other content.** Under the same reference, each of these is refused `referenceUsed`, with the id of the first, and writes nothing: another amount; the two sides exchanged; another GL account; one line more; and the same two lines in the other order.
- A request that is unbalanced, under the reference of a posting, is `referenceUsed` and not `unbalanced`.
- **While the date is closing.** On a core in fast-forward, after a posting and a start alone: the same again answers already posted; other content under its reference is `referenceUsed`; and a new reference is not taking business.
- **Two at once, one content.** Two GL postings under one reference with one content, begun together and held by the test until both have read that no posting holds the reference: one answers posted, the other already posted with the same id, and there is one posting.
- **Two at once, two contents.** The same with two amounts: one answers posted, the other is refused `referenceUsed`, and the posting has the amount of the first.

### R18 A line that names an account

On a core in fast-forward, so that the shared test database holds no line of an account that nobody opened:

- A posting of debit cash 100.00 and credit deposits 100.00, with the account 7001 and the line number 1 on the second line, is posted. The row of that line holds 7001 and 1, and the row of the first holds neither. Read back, the line has both.
- A second posting that gives the account 7001 the line number 1 again throws, and writes nothing. With the line number 2 it is posted.
- The same lines under the same reference with another line number are already posted. With another account they are `referenceUsed`.

### R19 Reversing

- **Posted.** After the posting of two lines, its reversal answers posted. The row of the reversal holds its own reference, `movement`, the id of the first, and its own name and narrative. Its two lines have the places, the GL accounts and the amounts of the first, with credit where the first has debit and debit where it has credit. The balances of cash and of capital are what they were before the first. The first posting reads as it did, and now names its reversal.
- **On a later day.** On a core in fast-forward, a posting of 2027-03-01 is reversed after two closes. The reversal has the booking date 2027-03-03 and the value date 2027-03-01.
- A posting of four lines in two currencies is reversed, line for line.
- **Refused**, each leaving no row: an id that no posting has, `unknownPosting`; the id of a reversal, `isAReversal`; a posting that has been reversed, under a new reference, `alreadyReversed`, with the id of its reversal.
- **A repeat.** The same reference and the same posting again answer already posted, with the id and the dates of the reversal. The reference of the reversal with another posting to reverse is `referenceUsed`. So is a reversal under the reference of a posting that is no reversal, and a request to post under the reference of a reversal.
- **With line numbers.** The tests of a posting with a line that names an account are those of [CL7](cl7-postings-to-an-account.md) R5.
- After a start alone a reversal under a new reference answers not taking business, and the repeat of an earlier reversal answers already posted.
- **Two at once.** Two reversals of one posting under two references, begun together and held until both have read that nothing reverses it: one answers posted, the other is refused `alreadyReversed`, with the id of the first.

### R20, R23 The use case of a GL posting

- A GL posting answers posted, and the posting has the kind `movement` and the name that was given. One entry of level `Information` names the posting id, the reference, the booking date and the value date.
- A GL posting with a line against deposits is refused `missingAccount`, and one entry of level `Information` names the reference and the reason.
- A GL posting under a reference that is used with other content logs one entry of level `Warning`.
- After a start alone a GL posting gives "try again later", and nothing is logged above `Information`.
- A GL posting that the test rolls back logs no entry that says posted.
- No entry holds a connection string.

### R21 Reading a posting

- The read by the id and the read by the reference give the same posting: the fields of R21, and the lines in the order of their places.
- The read of an id and of a reference that no posting has answers unknown posting.
- A reversal names the posting it reverses, and nothing that reverses it. The posting it reverses names the reversal.

### R22 The balance of a GL account

- A GL account with no line has debits, credits and a balance of 0.00 in its currency. In JPY each is 0.
- After debit cash 100.00, credit capital 100.00, and then debit capital 30.00, credit cash 30.00: cash has debits 100.00, credits 30.00 and the balance 70.00; capital has debits 30.00, credits 100.00 and the balance 70.00.
- An expense is raised by a debit, and an income account and a liability by a credit.
- **Below zero.** An asset with credits of 50.00 and no debit has the balance -50.00.
- **At a close.** On a core in fast-forward: 100.00 is posted to cash on 2027-03-01, the date is closed, and 40.00 more on 2027-03-02. As the books stand cash has 140.00. At the close of 2027-03-01 it has 100.00. After a second close, and the reversal of the first posting on 2027-03-03, the balance at the close of 2027-03-01 is still 100.00, at the close of 2027-03-02 it is 140.00, and as the books stand it is 40.00.
- For 2027-03-03, the business date, the read answers not closed, with that date. For 2027-02-28 and for 2027-03-09 it answers unknown business date.
- A number that the chart does not have answers unknown GL account, with a date and without.

### R24, R25 The operator routes

In `Core.Ledger.Tests`, with the table of `Core.Ledger` in the operator frame, on the shared test database unless the test needs a core of its own: one with no chart, with no business date, with a date that has closed, or with a line that names an account.

- `POST /operator/core/ledger-currencies` answers `kept` and then `alreadyKept`, and `400` for `XXX`, for `nzd` and for a body with a field `code`.
- `POST /operator/core/gl-accounts` answers `opened`, `alreadyOpen`, `openOtherwise` with the four fields of what is there, `notALedgerCurrency` and `noSubledgerForType`. It answers `400` for a number in small letters, for a type `Asset`, for an empty name, for `hasSubledger` as the string `"true"`, and for a body without `hasSubledger`.
- `GET /operator/core/gl-accounts` gives two empty lists on a core with no chart, and then the currencies and the GL accounts in their orders, with the fields of "Routes and wire shapes" and no balance.
- `GET /operator/core/gl-accounts/{glAccountNumber}` gives `found` with `debits`, `credits` and `balance`, a balance below zero with a minus sign, and `unknownGlAccount`. It answers `400` for `1010_NZD`.
- `GET /operator/core/gl-accounts/{glAccountNumber}/balances/{businessDate}` gives `found` with `businessDate`, `notClosed` with the business date, `unknownBusinessDate` and `unknownGlAccount`. It answers `400` for `2027-03-1`.
- `POST /operator/core/postings` answers `posted` with `postingId`, `bookingDate` and `valueDate`, then `alreadyPosted` with the same three, and `refused` with each reason of the table and its fields. A posting with an empty list is `refused`, `tooFewLines`.
- It answers `400`, and writes nothing, for: a reference `PAY-1`, and one of `OP-` and 33 characters; no `lines`; `lines` as an object; a line that is a string; a line with a field `account`; a line without `side`; a side `Debit`; an amount of `"0.00"`, of `"-1.00"` and of `"1.005"` in NZD; an amount that is a JSON number; a narrative of 141 characters; and a `valueDate` that is no date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md), test list of R14). The `detail` of a line names its place.
- `GET /operator/core/postings/{postingId}` gives `found`, with `reversedByPostingId` on a posting that was reversed, `reversesPostingId` on its reversal, and `accountId` and `lineNumber` on a line that names an account; and `unknownPosting`. It answers `400` for `abc`.
- Each `POST` leaves the operator's name in the row that it wrote.
- On a database with no first business date each `POST` answers `503`, `unavailable`, and each `GET` its result.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`. The table of `Core.Ledger` holds eleven routes, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on thirteen, and none is that of a reversal.

### R26 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. NZD is kept, and three GL accounts are opened. A GL posting of 100.00 from capital to cash is made, and read. The balance of cash is 100.00. The date is closed by a close request, with `Core__Eod__Interval` of `00:00:01`. A second posting has the booking date 2027-03-02. The first is reversed: the balance of cash at the close of 2027-03-01 is 100.00, and as the books stand it is what the second posting left.
- **The hosts stop and start.** Both hosts are stopped and started on the same database: the chart, the postings and the balances are as they were.
- `/health` of both hosts is what it was before CL3.
- At the contract's address each of these paths, and that of a reversal, answers `404` with no body, and `bank-worker` serves none of them.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Ledger` and its references keep the allow-list (SK1 R7), and its code keeps SK4 and CH2 R14 and R15.

### R27, R28 The fixture and the check

In `Testing.Tests`:

- The shared test database has the four ledger currencies, each kept by `test-fixture`. Asked for twice, it is the same database.
- A fresh database has no ledger currency. Asked for with a first business date and NZD, it has that one. Asked for with a ledger currency and no first business date, it throws.
- Two GL accounts that the fixture opens have two numbers, and two posting references that it makes differ.
- **The check passes** on a database with a posting of two lines, a posting in two currencies, a posting with a line that names an account, and a reversal on a later business date.
- **The check finds what is wrong.** On fresh databases whose rows the test wrote itself, as the owner login, each of these fails the check with a message that names the posting: a posting with one line; a posting whose debits and credits differ in one currency; a posting with the places 1 and 3; a posting with a booking date before the first business date, and one after the business date; a reversal of a reversal; a reversal with one side that is not exchanged; a reversal with another amount; a reversal with one line fewer; and a reversal with another value date than the posting it names.

### R29, R30

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running. The requests are those of "Routes and wire shapes".

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The read of the chart gives two empty lists. Keeping NZD answers `503`, `unavailable`: the new core has no business date.
2. The first business date `2026-11-01` is set, in fast-forward (CL1). Keeping NZD answers `kept`, and again `alreadyKept`. USD is kept. `XXX` answers `400`.
3. The six GL accounts of R29 are opened. One of them again answers `alreadyOpen`. `1010-NZD` as a liability answers `openOtherwise`. A GL account in JPY answers `notALedgerCurrency`, and `1020-NZD`, an asset with a subledger, `noSubledgerForType`. The read of the chart gives two currencies and six GL accounts, in order.
4. A GL posting debits `1010-NZD` and credits `3010-NZD` with `1000000.00`. It answers `posted`, with the booking date `2026-11-01`. Each of the two GL accounts has the balance `1000000.00`.
5. The same request again answers `alreadyPosted`, with the same `postingId`. With `999999.00` it answers `refused`, `referenceUsed`.
6. Each of these answers `refused` with its reason, and the balances stay as they were: one line; `100.00` against `99.99`; a debit of `1010-NZD` in NZD against a credit of `1010-USD` in USD, of `100.00` each; a line against `9999-NZD`; amounts in USD against the two GL accounts in NZD; and a credit of `2010-NZD`.
7. A posting of four lines answers `posted`: a debit of `1010-NZD` and a credit of `3010-NZD`, of `50.00` in NZD each, and a debit of `1010-USD` and a credit of `3010-USD`, of `500.00` in USD each.
8. The business date is closed (CL1), and reads `2026-11-02`. A posting that debits `3010-NZD` and credits `1010-NZD` with `250.00` has the booking date `2026-11-02`. The balance of `1010-NZD` is `999800.00` as the books stand, and `1000050.00` at the close of `2026-11-01`. For `2026-11-02` it answers `notClosed`, and for `2026-10-31` `unknownBusinessDate`.
9. The posting of step 4 is reversed. The reversal has the booking date `2026-11-02` and the value date `2026-11-01`, and its lines are those of step 4 with the sides exchanged. The posting of step 4 reads as before, with `reversedByPostingId`. A second reversal of it, under another reference, answers `alreadyReversed`. A reversal of the reversal answers `isAReversal`, and one of the id `999999` `unknownPosting`. The balance of `1010-NZD` at the close of `2026-11-01` is still `1000050.00`, and as the books stand it is `-200.00`.
10. The AppHost is stopped and started without `--reset`. The chart, the postings and the balances are as they were.
11. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **A key that is lost** (R1). Red, then green.
2. **A list in an operator's request** (R2). CH2 R58 changes here. Red, then green.
3. **The tables of the chart and of postings, and their rights** (R3 to R6). The red commit has the script without its four `DENY` lines and without `CK_PostingLine_AccountId`, the model, and the tests of the database, which fail because an update of a posting succeeds and a line with an account and no line number is taken. The green commit adds them.
4. **Ledger currencies** (R7, the part of R10 that reads them, and R23 for them). Red, then green.
5. **Opening a GL account, and reading the chart** (R8 to R10, and R23 for them). Red, then green.
6. **The fixture's currencies and GL accounts, and the check of the ledger** (R27, R28). Red, then green.
7. **Posting: what is written, and what is refused** (R11 to R14, R17, R18). Red, then green.
8. **A repeat, and two at once** (R15, R16). The engine's tests run their use cases in the way of R1. Red, then green.
9. **Reading a posting, and the balance of a GL account** (R21, R22). Red, then green.
10. **Reversing** (R19). Red, then green.
11. **The two use cases of a GL posting** (R20, and R23 for them). Red, then green. Of the two, the use case of a GL reversal went with CL7 R6.
12. **The operator routes of the chart and of postings** (R24, R25). The table, and `docs/operator-routes.md`. Red, then green.
13. **The hosts compose the chart and the posting engine** (R26). The red commit has the tests of `Hosts.Tests`, which fail because the routes of step 12 find nothing to call in `bank-api`.
14. **Wiring: how to work** (R29, R30). The guides, and the eleven steps shown by hand.

Packages used: none that the projects do not have.

CL3 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Ledger currency", "GL account number" and "Narrative". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, row 12: what this spec proposes. Section 8, and the tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Points 3 to 5: what a GL account holds beside its currency, its type and its subledger; that only a liability has a subledger; and that the database keeps the currency of a line and whether it names an account (R5, R8). Point 10: the first kind is `movement`, and the database holds the word and not the list (R12). Point 15: the form of a posting reference, and `OP-` for an operator's (R11, R25). Points 16 to 18: what the content compares, that the order of the lines counts, and that a repeat is told "already posted" (R15). Point 20: the use case of the request that lost the key is run once more (R1, R16). Points 25 and 26: until CL7 the reversal of a posting that names an account is answered "names an account" (R19). Point 50: the part of the check that CL3 builds (R28). "What is left open": a repeat is answered while the business date is not taking business (R13, R15). |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 4, and "What is left open": the currencies that the new core keeps its books in are the ledger currencies, a record that an operator adds to (R7). Point 13: the currency of a posting line is a column of its own row, and a foreign key keeps it the currency of its GL account (R5). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 18: the reasons of bookkeeping as built, with their words and their order; a repeat is answered before the state of the business date is looked at; and the ledger's type for the id of an account is `AccountId` (R13 to R15, R18). |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: the four tables of CL3, each written once (R4). Points 24 and 42: a use case in a module transaction that lost a unique key is run once more, in the way of R1. |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31, as first used by a posting: a GL posting and a GL reversal are harmless to repeat by the posting reference, with no request id and no record beside the posting, and the same reference with other content is a result and not `requestIdReused` (R25). Points 22 and 24: a field of a body may be a list (R2). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, row 12, as decided. The tracking table. "Current work". |
| Step 1 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R3: the second way to run a use case in a module transaction (R1). |
| Step 2 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R58: a field may be a list (R2). |
| Step 3 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R7: `LedgerDbContext` maps seven tables (R6). |
| Step 6 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R30 and R31: the ledger currencies of a test database, and the check of the ledger beside the check of the history (R27, R28). |
| Step 12 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The eight routes of R25, each with its `curl` request. CL1 R25: the table holds twelve routes. Since CL7 R6 moved the route of a reversal, R25 has seven. |
| Step 13 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R27: what the hosts compose of the ledger from CL3 on (R26). |
| Step 14 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R30 lists. |
| When CL3 lands | [../glossary.md](../glossary.md) | The rows "Posting", "Posting line", "GL account", "Reversal", "Posting reference", "Posting kind", "Settlement account" and "Reference data", as built. |
| When CL3 lands | [ch5-simulated-clearing.md](ch5-simulated-clearing.md) | R19, and what the spec leaves to later items: the new core's half is settled. The new core books nothing when a settlement window settles (ADR 0008 point 44), and CL3 builds no booking for it. MG1 has the other half. |
| When CL3 lands | [../overview.md](../overview.md) | Section 4.4: the two rows of the ledger name this spec beside ADR 0008. |
| When CL3 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. |
