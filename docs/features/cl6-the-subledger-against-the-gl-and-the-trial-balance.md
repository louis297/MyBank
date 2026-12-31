---
title: "CL6: The subledger against the GL, and the trial balance"
status: accepted
language: en
created: 2026-12-25
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/overview.md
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
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/lg5-control-reports.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# CL6: The subledger against the GL, and the trial balance

The seventh and last item of the [CL roadmap](../roadmaps/cl-core-ledger.md) in its order, after CL1, CL3, CL2, CL7, CL4 and CL5. It relies on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 2, 3, 35 and 38 to 40 for the balance of a GL account, the two forms of a read, and the comparison of the subledger with the GL; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 17 and 40 for a table that is written once and a read that is one picture; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) point 5 for a figure that is given once for each currency; on [ADR 0003](../adr/0003-clock-and-business-date.md) points 22, 23 and 33 for a booking date that never falls on a closed date, and a change that takes the business date; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 18 to 20 for the wall between the ledger and `Core.Accounts`, and for a read over many accounts at once; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written; on [CL1](cl1-business-date-and-clock.md) for the business date, its history and the health check beside which a new one stands; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the chart, the balance of a GL account and the check of the ledger; on [CL2](cl2-customers-and-accounts.md) for accounts and a request id; on [CL7](cl7-postings-to-an-account.md) for the kept balance, the balance row, a picture and the check of the subledger; on [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) for a back-dated posting and the two forms of a read; and on [CL5](cl5-holds-account-freezes-and-account-states.md) for the amount on hold, the account state and the account freeze in place.

The user accepted this spec on 2026-12-25. It was written on that day, when the specs of CL4 and CL5 had been accepted and neither had been built: it rests on both as their specs say they will be. CL6 is built after CL5 has landed, in the order of the roadmap. If building CL4 or CL5 changes something that this spec cites, this spec is changed in that change.

## Summary

CL6 lets the bank prove its own books. After it an operator can ask for the trial balance, as the books stand and as they stood at the close of any business date that has closed; can ask for the comparison of the subledger with the GL, which sets what `Core.Accounts` keeps of each account against what the ledger wrote; and can have both made together and recorded, as a proof run, whose last result both hosts report. Until now only the tests made these comparisons. Nothing of CL6 moves money, and nothing of it stops a posting or a close.

It adds:

- the seventh schema script of the new core, which is `Core.Accounts`': one table that is written once, for the proof runs;
- in `Core.Ledger`: the read of the trial balance, in the two forms; and the read of the lines of every account, added up, which the comparison asks for;
- in `Core.Accounts`: the read of the comparison of the subledger with the GL, with the accounts that differ; the use case that proves the books and records a proof run; and the read of the last proof run;
- operator routes under `/operator/core/`: two that read the trial balance, one that reads the comparison, and one that proves the books;
- in both hosts: the reads composed, and the health check `core:books`; and in `bank-api` the use case. No setting is added;
- in `Testing`: two things more that the check of the ledger looks for;
- in the tests of `Core.Accounts`: the random business of the closing demo's step 12.

When CL6 has landed, the repository has one new file under `database/schema/`, `0019_proof_runs.sql`, and no new folder but two in `src/Core.Accounts/`, `Proofs` and `Health`. It adds no project and no package, and no project gets a new reference.

It leaves these to later items:

- a proof run that the bank makes by itself, and a close that waits for one or stops on a difference: PE3, which decides whether EOD proves the books as a step (CL roadmap, section 7, row 25). In CL6 only an operator asks for one (R10);
- totals for a closed business date (ADR 0008 point 39): none is built until a read is measured to need one. Every answer of CL6 is added up from the posting lines (R4, R6);
- a trial balance by value date: not built (R5);
- the comparison as the books stood at a past close: not built. A kept balance is a figure of now, and the core keeps none for a past date (R7);
- what puts a difference right: no route. A difference is a defect of the core, or a row that was written past its code, and whoever finds it mends it (R15);
- a read of the earlier proof runs: the item that needs one. They are in the store, and the health check gives the last (R12, R14);
- setting the trial balances of two cores beside each other: MG5, with the control report of the legacy bank (LG5 R14);
- closing the books of a month or a year: not planned (CL roadmap, section 6);
- an operator console that shows the trial balance: a later candidate ([../overview.md](../overview.md), section 7).

### The choices the roadmap and ADR 0008 left

Rows 24 and 25 of the CL roadmap's section 7 are open, with a suggestion each. ADR 0008 point 40 leaves to CL6 what the comparison reports, and CL7 and CL5 each say that nothing in a running bank sets a balance row against its records before CL6 (CL7 and CL5, "What these rules do not see"). This spec decides them.

| Choice | Decided | Rule |
|---|---|---|
| Which date the trial balance is by (row 24) | As suggested: by booking date. With no date it is the books as they stand. With a business date that has closed it is the books as they stood at that close, and it never changes afterwards, whatever is back-dated later. | R4, R5 |
| A trial balance by value date (row 24) | Not built. | R5 |
| What a trial balance holds | For each ledger currency: every GL account of that currency, with the sum of its debit lines, the sum of its credit lines and its balance, and four totals. No figure adds two currencies. | R4 |
| What "total debits equal total credits" compares | The sum of all debit lines of a currency with the sum of all its credit lines. Beside them stand the sum of the balances on the debit side and the sum of those on the credit side, which are equal exactly when the first two are. | R4 |
| On which side a balance stands | On the side that the type of its GL account raises, also when it is below zero: as in the control report of the legacy bank (LG5 R14), so that the two trial balances can be set line by line. | R4 |
| What the trial balance of a closed business date lists | The ledger currencies that were kept and the GL accounts that were opened on or before that date, with the lines that were booked on or before it. So a GL account that is opened later does not change it. | R5 |
| What the comparison compares (ADR 0008 point 40; CL roadmap, section 7, row 19) | For each GL account that has a subledger: the sum of the kept balances of the accounts under it, from the balance rows of `Core.Accounts`, and the balance of the GL account from its posting lines, which the ledger wrote. Two projects, two tables. No tolerance. | R7 |
| What is reported beside the two figures (ADR 0008 point 40) | The accounts that differ: each account whose balance row does not say what its records say, with the word for each thing that differs. | R8 |
| Whether the four columns of CL5 are set against their records | Yes: the amount on hold against the holds in place, the account state against the changes of state, and the account freeze on the row against the account freezes in place. | R8 |
| How many accounts that differ are given | 100 at most, in the order of the account ids, with the number of all. | R8 |
| Whether a GL account that does not agree is explained | Yes. Whenever the two figures of a GL account differ, an account that differs, or lines that name no account, say where. | R8 |
| Whether the comparison has a past | No. It is of the books as they stand. | R7 |
| How each read is one picture (ADR 0002 point 40) | Each runs in a picture (CL7 R1), in which the ledger and `Core.Accounts` both read. | R4, R7 |
| How the ledger's figures reach the comparison | By two public reads of the ledger, each in the picture of its caller. The code of `Core.Accounts` still names no table of the ledger. | R6, R7 |
| What the bank reports when its books do not agree (row 25) | As suggested. A proof run is recorded with what it found. A proof run that finds a difference is an alert: one log entry of level `Error`, and a counter. The health check `core:books` is `degraded` for as long as the last proof run says that the books differ. | R9, R13, R14 |
| Who proves the books (row 25) | An operator, through a route. Nothing in CL6 does it by itself. | R10 |
| Whether a close goes on (row 25) | Yes. No close and no posting waits for a proof run, or is refused for what one found. | R15 |
| Why a proof run is recorded, when the two reads say the same | A `GET` changes nothing (ADR 0007 point 30), and a health check cannot add up every posting line each time it is asked. So the last answer is a row. | R9, R14 |
| What makes a proof run harmless to repeat (ADR 0007 point 31) | A request id, which is a column of the row that the request wrote (CL2 R7). A proof run is an event that could come again. | R10, R16 |
| Whether the books are proved while the core takes no business | Yes, as a close is asked for (CL1 R19): proving is not business. A core with no business date has no books to prove. | R10 |
| What a proof run records | That the books agree or differ, and three counts. No figure, no currency and no account: what differs is read from the books as they stand. | R9 |
| The routes | `GET /operator/core/trial-balance`, `GET /operator/core/trial-balance/closed-business-dates/{businessDate}`, `GET /operator/core/subledger-comparison` and `POST /operator/core/proof-runs`. | R16 |
| The random business (closing demo, step 12) | One test, from a seed, on a core of its own, in two currencies and over eleven business dates. It keeps figures of its own beside the core's, as a third path. | R19 |

### What was found while this spec was written

No code was changed for this spec. The script under "Tables" was run on the test server, SQL Server 2022, on 2026-12-25, in a database made for the trial and dropped after it. The rest was read in the repository.

- **The script does what it is there for.** As a member of `core_module`, a proof run that says `agree` with three counts of zero was inserted, and one that says `differ` with two counts of 1. An `UPDATE` and a `DELETE` of a proof run were each refused with error 229. A second proof run under one request id was refused with error 2627. With error 547: `agree` with a count of 1, `differ` with three counts of zero, the word `proved`, a count of -1, and an empty name. No column has a default. A `SELECT` as a member of another module's role was refused with error 229.
- **An id is used up by a refusal of the database.** The proof run that was inserted after six refusals got the id 9, after the ids 1 and 2. So the ids have gaps, and the last proof run is the one with the highest id, not one that a count finds.
- **The index of the balance of a GL account covers the trial balance.** `IX_PostingLine_GlAccountId` holds the GL account, the posting, the side and the amount of every line (CL3, "Tables"). The trial balance as the books stand reads it and no row of a line. As the books stood at a close it also reads the booking date of each line's posting, as the balance of one GL account does (CL3 R22).
- **No index holds the side and the amount of a line by its account.** `IX_PostingLine_AccountId_LineNumber` holds the account and the line number alone. So the read of R6 reads every row of `core.PostingLine`. CL6 adds no index: none is built until a read is measured to need one (ADR 0008 point 39).
- **The read of one GL account at a close answers for a GL account that was opened after that close**, with figures of zero: it looks at the history of the business date, and not at the date on which the GL account was opened (CL3 R22). A trial balance that listed such a GL account would change when one is opened. R5 leaves it out, and the read of CL3 R22 stays as it is.
- **A read of the ledger can be part of a picture of `Core.Accounts`.** The read of the lines of an account is given a module transaction and reads in it (CL7 R7), and the read of an account's lines with its balance is such a picture (CL7 R19). R4 and R6 are given one in the same way.
- **`Platform` runs a use case in three ways**: once, once more after a lost key, and as a picture that is rolled back (CL1 R3; CL3 R1; CL7 R1). A picture writes nothing that stays. So a proof run reads and writes in transactions of their own: a picture that reads the books, and a module transaction that writes the row (R10). The look for the request id before them is a small picture of its own, so a proof run is three transactions.
- **Taking the business date tells one caller to go on while the core takes no business**: asking for a close (CL1 R13 and R19). Proving the books is the second (R10).
- **The tests' check of the subledger is in `Testing`**, which no production code references, and it reads the tables of both projects itself (CL7 R24; CL5 R25). The comparison of R7 and R8 is production code, in `Core.Accounts`, and reads the ledger's tables through the ledger. It is written anew. The tests of R8 write the same wrong rows as the tests of the check, so the two are held to the same list.
- **The meter `MyBank.Core` is made by its name**, through the meter factory, by EOD (CL1 R23), and the hosts send every meter whose name begins with `MyBank.` (CH2 R46). `Core.Accounts` asks the factory for the meter of the same name.
- **`Core.Accounts` adds no health check today.** The ledger's composition adds `core:business-date` (CL1 R24). R14 is the first check of `Core.Accounts`.
- **The operator frame refuses every query parameter** (CH2 R58). So the reads have none, and the 100 of R8 is not a parameter.
- **A difference cannot be made through the use cases.** Every test of R4, R7, R8 and R10 that needs books which differ writes the wrong row itself, as the owner login, into a database of its own, as the tests of the checks do (CL3 R28; CL7 R24).
- **The read of the chart says that the list of every GL account's balance is the trial balance, which is CL6's** (CL3, "Routes and wire shapes"). The glossary's row "Subledger" says that the tests make the comparison and the bank itself does not yet. Both are met here.

## Rules

The words of CL1, CL3, CL2, CL7, CL4 and CL5 hold here: the business date, the history, taking the business date, taking business, a module transaction, a use case, "try again later", who asks, a request id, the chart, a ledger currency, a GL account that has a subledger, the posting engine, the balance row, the kept balance, the last line number, the lock on an account, a picture, as the books stand, as the books stood at the close of a business date, a hold in place, the amount on hold, the account state, an account freeze in place. Words added below.

- **The books** are the postings with their lines, and the balance rows that `Core.Accounts` keeps beside them.
- **The trial balance** is the list of every GL account's balance, for each ledger currency, with the totals of that currency (R4). A currency of it is **balanced** when its total debits equal its total credits.
- **The comparison of the subledger with the GL**, in this spec **the comparison**, sets the kept balances of the accounts under a GL account against the balance of that GL account from its posting lines (R7). A GL account **agrees** when the two figures are equal.
- An account **differs** when its balance row does not say what its records say (R8).
- **The two proofs** are the trial balance and the comparison.
- **A proof run** is one making of the two proofs over one picture of the books, recorded with what it found (R9). The books **agree** when every currency of the trial balance is balanced, every GL account of the comparison agrees, and no account differs. Otherwise they **differ**.

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The script.** `database/schema/0019_proof_runs.sql`, owned by `Core.Accounts`, creates one table in the module schema `core`: `core.ProofRun`. It inserts no row, changes no table and adds no index. If another script has taken the number `0019` on `master` first, this one takes the next free number (ADR 0002 point 14). | ADR 0002 points 14 to 17 | Script tests (SK2 R31 to R39; CH2 R12) |
| R2 | **Written once, by rights, and what the database keeps.** The script denies `UPDATE` and `DELETE` on `core.ProofRun` to `core_module`. So the module login can record a proof run, and can never change or remove one. Beside the rights the database keeps these: there is one proof run for a request id; a proof run says `agree` or `differ`; none of its three counts is below zero; and it says `agree` exactly when all three are zero. The database does not keep these: that the counts are what the books held; and that the business date on a proof run was the business date. Code keeps both (R10). | ADR 0002 point 13; CL roadmap, principle 1 | The database; tests |
| R3 | **The model.** `AccountsDbContext` maps `core.ProofRun` beside the nine tables that it has, and still no table of the ledger. What a proof run says of the books is written as the words under "Tables", matched exactly. This changes CL2 R4. | ADR 0002 point 22; CH2 R7 and R13; CL2 R4; CL5 R4 | Script tests (CH2 R13); tests |

### The ledger

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | **The trial balance.** The ledger's public interface has a read, the trial balance, that takes no lock and changes nothing. Given the module transaction of a picture (CL7 R1), it reads in it and is part of that picture. Given none, it runs in a picture of its own. So the ledger currencies, the GL accounts and every sum that it gives are of one moment. It gives each ledger currency, in the order of the codes, with three things. First, the GL accounts of that currency, in the order of the GL account numbers as the binary collation orders them. Each is given with its GL account number, its name, its type, whether it has a subledger, the sum of its debit lines, the sum of its credit lines, its balance (CL3 R22), and the **side of the balance**. Second, four totals: the **total debits**, which is the sum of the debit lines of all those GL accounts; the **total credits**; the **debit balances**, which is the sum of the balances that stand on the debit side; and the **credit balances**. Third, whether the currency is **balanced**. Every figure is a `Money` in the currency. The balance of a GL account stands on the side that raises it: `debit` for an asset and an expense, `credit` for a liability, an equity account and an income account (CL3 R8). It stands there also when it is below zero, as in the control report of the legacy bank (LG5 R14). A currency is balanced when its total debits equal its total credits. Its debit balances equal its credit balances exactly then: the difference of the one pair is the difference of the other. The trial balance is balanced when each of its currencies is. No figure adds amounts of two currencies, and nothing is totalled over the currencies. A GL account that no line names has figures of zero. A ledger currency with no GL account has four totals of zero, and is balanced. A core with no business date has no ledger currency: its trial balance has no currency, and is balanced. With no date given it is **as the books stand**: over every line that has been recorded. The totals and the word are domain code, which is given the rows of a currency and reads nothing. The ledger keeps no figure for a trial balance: each is added up from the posting lines. A trial balance that is not balanced cannot come from the engine, which refuses a posting that does not balance for each currency (CL3 R13 and R14). It shows a row that was written past the engine, or a defect of it. | ADR 0008 points 2, 7, 38 and 39; ADR 0002 point 40; ADR 0004 point 5; ADR 0001 point 20; LG5 R14, as the form; CL3 R8 and R22; CL roadmap, section 7, row 24 | Tests |
| R5 | **The trial balance of a closed business date.** Given a business date `D`, the read of R4 is **as the books stood at the close of `D`**. It answers the first of these that holds. **Unknown business date**: the core has not had `D`. **Not closed**, with the business date: `D` is the business date. Otherwise it gives the trial balance of R4 over these, and no more: the ledger currencies that were kept on or before `D`; the GL accounts that were opened on or before `D`; and the lines of the postings whose booking date is on or before `D`. It is the same whenever it is asked for afterwards, figure for figure and row for row. No later posting gets a booking date that has closed (ADR 0003 point 22). A currency that is kept later and a GL account that is opened later each have a later date, since each takes the business date (CL3 R7 and R9). And nothing of a GL account ever changes (CL3 R8). So a back-dated posting that is booked after `D` is not in it, whatever its value date, and no reversal that is booked after `D` is. The trial balance is by booking date alone: none is built by value date. The read of one GL account at a close (CL3 R22) does not change: it answers for a GL account that was opened after `D`, with figures of zero. | ADR 0008 points 35 and 38; ADR 0003 points 21 and 22; CL1 R8 and R22; CL3 R7 to R9 and R22; CL roadmap, section 7, row 24, and the closing demo, step 9 | Tests; the check of R18 |
| R6 | **The lines of every account, added up.** The ledger's public interface has a read that is given a module transaction, and reads in it: in a picture it is part of the picture, as the read of the lines of one account is (CL7 R7). It takes no lock and changes nothing. It gives one entry for each pair of an account id and a GL account that some posting line names together: the account id, the GL account number, the sum of the debit lines and the sum of the credit lines, each a `Money` in the currency of the GL account, the number of the lines, and the highest of their line numbers. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R7) it also gives the **last movement date**: the latest booking date among the lines of the entry whose posting has the kind `movement` and reverses no posting, or none when there is no such line. What the date is for is not the ledger's to know. The entries are in ascending order of the account ids, and for one account id in the order of the GL account numbers. All of it is read in one statement, over every line that has been recorded, with the posting of each since PE5: it takes no date. The read does not ask whether an account exists, or which GL account it stands under: it cannot (ADR 0001 point 18). An account that no line names has no entry. By code an account id is named against one GL account, and has one entry. Two entries for one account id are what the comparison finds, and not what the ledger refuses (R8). It is the first read of the ledger over many accounts at once (ADR 0001 point 20), and it is over all of them: it reads every posting line that names an account. | ADR 0001 points 18 and 20; ADR 0008 points 3, 12 and 40; ADR 0002 point 40; CL3 R18; CL7 R7 | Tests |

### The comparison

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **The comparison of the subledger with the GL.** The public interface of `Core.Accounts` has a read, the comparison, that takes no lock and changes nothing, and is answered whatever the state of the business date. Given the module transaction of a picture, it reads in it, as the migration reconciliation asks it to ([MG5](mg5-load-and-the-migration-reconciliation.md) R33). Given none, it runs in a picture of its own. In that one picture it reads, through the ledger, the trial balance as the books stand (R4) and the lines of every account, added up (R6). And it reads from its own tables every account with its balance row, the sum of the money of each account's holds that are in place, the state to which the last change of state of each account went, and the account freezes that are in place; and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R8) the opening date of each account, and the business date of the last change of state of each account that went to `open`; and since [MG3](mg3-the-load-path-in-the-new-core.md) (R18) the day that each account brought which was taken on. It gives one entry for each GL account of the trial balance that has a subledger, in the order of the GL account numbers: the GL account number; the currency; the number of the accounts that stand under it; the **kept balances**, which is the sum of the kept balances of those accounts; the **GL balance**, which is the balance of the GL account in the trial balance; the **difference**, which is the first less the second; and whether it **agrees**, which is that the difference is zero. There is no tolerance. The first figure is added up from the balance rows, which `Core.Accounts` moved, in its table. The second is added up from the posting lines, which the ledger wrote, in its own. So the comparison has two paths (ADR 0008 point 40). A GL account with a subledger that no account stands under has kept balances of zero. With them it gives the accounts that differ (R8). The comparison as a whole **agrees** when every GL account agrees and no account differs. In a core with no business date it has no entry, and agrees. It is of the books as they stand: the core keeps no kept balance for a past date, so the comparison has no date. The code of `Core.Accounts` names no table of the ledger. This is the comparison that only the tests made until now (CL7 R24). | ADR 0008 points 3, 36 and 40; ADR 0002 point 40; ADR 0001 points 19 and 20; ADR 0004 point 5; CL7 R1, R8 and R24; CL roadmap, principle 9, and section 7, row 19 | Tests |
| R8 | **The accounts that differ.** In the same picture the comparison holds each account to its records, and each account id of R6 to an account. An account differs when one or more of the things in the table below hold. For each account that differs the comparison gives: the account id; the account number, when an account has the id; the GL account number, which is that of the GL account that the account stands under, and for an account id that no account has that of its lines, the first by number when they are against more than one; the word of each thing that holds, in the order of the table; and, when the account has a balance row, four `Money` in the account's currency: the kept balance, the **balance of its lines**, which is the credits less the debits of every line that names it in the account's currency and zero when none does, the amount on hold, and the **holds in place**, which is the sum of the money of its holds in place; and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R8) two dates beside them: the date since which the account is unused, by the balance row, and the same by the records. They are given in ascending order of the account ids, 100 at most, with the number of all that differ. The 100 is written once, in the code of `Core.Accounts`. Whenever a GL account does not agree, an entry says where: an account under it differs by `keptBalance` or has `noBalanceRow`, or lines against it are `noAccount` or `glAccount`. A line that names an account in another currency than the account's is against another GL account than its own, so it is found by `glAccount`. It is not in the balance of its lines: no figure adds amounts of two currencies. Nothing else can make its two figures differ. The words `amountOnHold`, `accountState` and `accountFreeze` set what the balance row says of an account against the records of CL5 R10, R13 and R16: they are of one project, and of two tables each. An account that differs by one of these three alone leaves its GL account agreeing, and the comparison as a whole does not agree. So does one that differs by `unusedSince` alone, which sets the date on the balance row against the opening date of the account, its last movement date in the ledger (R6) and the date of its last change to `open` ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5 and R8). For an account that was taken on, the day of its take-on record stands in the place of the opening date ([MG3](mg3-the-load-path-in-the-new-core.md) R18). Which words hold is domain code: it is given what a balance row says and what the records say, and reads nothing. | ADR 0008 points 12, 36, 40 and 42; ADR 0001 points 19 and 20; CL7 R8, R10 and R24; CL5 R3, R5 and R25; CL7 and CL5, "What these rules do not see" | Tests |

The things by which an account differs (R8), in the order in which their words are given:

| Word | The account differs when |
|---|---|
| `noAccount` | Lines name the account id, and no account has it. No other word is given with it. |
| `noBalanceRow` | The account has no balance row. None of the words below is given with it. |
| `glAccount` | A line that names the account is against another GL account than the one that the account stands under. |
| `lineNumbers` | The number of the lines that name the account, or the highest of their line numbers, is not the last line number of its balance row. For an account that no line names, both are 0. |
| `keptBalance` | The kept balance is not the balance of its lines. |
| `amountOnHold` | The amount on hold is not the holds in place. |
| `accountState` | The state on the balance row is not the state to which the account's last change of state went, or is not `open` when the account has none. |
| `accountFreeze` | The balance row names no account freeze while one of the account is in place; it names one that has a lifting; or the account has more than one in place. |
| `unusedSince` | The date since which the account is unused, on the balance row, is not the latest of its opening date, its last movement date and the business date of its last change of state to `open`. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R8. |

### Proof runs

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **A proof run** is one row, written once: a proof run id; the request id of the request that asked for it; the business date on which it was made; what it found of the books, `agree` or `differ`; three counts; the name of who asked; and the system time. The counts are the number of the currencies of the trial balance that are not balanced, the number of the GL accounts of the comparison that do not agree, and the number of the accounts that differ, which is of all of them and not of the 100 that the comparison gives. The books agree exactly when the three counts are zero. The **proof run id** is a whole number from 1, which the database gives; it may have gaps. A proof run holds no figure, no currency and no account: what differs, and by how much, is read from the books as they stand, by R4 and R7. Nothing of a proof run ever changes. A later proof run does not take an earlier one back: each says what the books were when it was made. | ADR 0002 point 13; ADR 0007 point 38; CL roadmap, section 7, row 25 | The database; tests |
| R10 | **Proving the books.** `Core.Accounts` has a use case that is given a request id (CL2 R7) and the name of who asks. It goes through these steps, and answers at the first that gives an answer. (1) It reads the proof run that holds the request id, in a picture of its own. When there is one, the answer is **already recorded**, with that proof run as it was recorded, and nothing is read of the books. (2) In one picture (CL7 R1) it reads the trial balance as the books stand (R4), and makes the comparison (R7, R8) in that same picture, from that same trial balance. (3) In a module transaction, run in the way of CL3 R1, it takes the business date (CL1 R13). When the core has no business date, the answer is **no business date**, and nothing is written: such a core has no books. When the core has one and is not taking business, because the date is closing or due, the use case goes on, as asking for a close does (CL1 R19): proving the books is not business. It then reads the proof run that holds the request id once more. When there is one by now, the answer is already recorded, and what this run found is dropped. Otherwise it writes the proof run (R9), with the business date that it took and the system time, read once from the `TimeProvider`: **recorded**, with the proof run. The use case has no content beside its request id, so a request id is never reused with other content. Who asks is not content: a repeat under another operator's name is a repeat. A repeat is answered from the row, whatever the books have become since, and proves nothing again. The use case has no parameter that is a date. Nothing but an operator asks for a proof run in CL6: no host at its start, no tick of `bank-worker` and no close. Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) EOD asks for one too, as the last step of the close of each business date, under a request id of its own that names the date (its R19). This adds to CL1 R13. | ADR 0007 points 29, 31, 32 and 38; ADR 0003 points 23 and 33; ADR 0002 points 38, 40 and 42; CL1 R13 and R19; CL2 R7; CL3 R1; CL7 R1; CL roadmap, section 7, row 25 | The database; tests |
| R11 | **Two at once, and what waits.** A proof run takes one lock: the business date lock, in shared mode, at its step 3. It takes no lock on an account, and its picture waits for no row (CL7 R1). So no posting, hold, account freeze or change of state waits for a proof run, and a proof run waits for none of them. Only the three writes that change the state of the business date wait for its step 3, and it for them, for as long as that one write lasts (CL1 R9). A use case that lost the lock is run again, and gives "try again later" after the third run (CL1 R3 and R4). Of two requests at once under one request id, each reads the books. The key lets one be written, and the use case of the other is run once more at its step 3, finds the row, and is told already recorded. Two at once under two request ids make two proof runs, which may say two things when a row was changed between their pictures. A posting that commits while a picture is read is not in that picture, whole, and is in the next. | ADR 0002 points 39 to 42; ADR 0003 point 22; CL1 R3, R4 and R9; CL3 R1; CL7 R1 | The database; tests |
| R12 | **The last proof run.** The public interface of `Core.Accounts` has a read that gives the proof run with the highest proof run id, or none when the core has none. It is one statement, takes no lock, and is answered whatever the state of the business date. Earlier proof runs are in the store, and in no read of CL6. [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R21 adds the read of the proof runs in pages, with their request ids. | ADR 0007 point 30; ADR 0001 point 20 | Tests |
| R13 | **What is logged and counted.** By the use case, after its transaction has committed, one entry for each proof run that was recorded. When the books agree it is of level `Information`, with the proof run id, the business date, the request id and who asked. When they differ it is of level `Error`, with these and the three counts, the currencies that are not balanced, and the GL account numbers that do not agree. That entry is the alert (CH2 R46, as the pattern). No message is sent to anyone. A repeat that is told already recorded logs nothing, and a use case that is run once more logs once. No entry holds an amount or a balance, and none names an account or a customer. The meter `MyBank.Core` (CL1 R23) gets one counter, `mybank.core.proof_runs`, which goes up by 1 with each proof run that is recorded, with what it found as the attribute `books`, `agree` or `differ`. The reads of R4, R5, R7 and R12 log nothing and count nothing. | CH2 R46 and CL1 R23, as the pattern; CL roadmap, section 7, row 25 | Tests |

### What the hosts report

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **The health check `core:books`.** A host that composes `Core.Accounts` has one more check in `/health`, after `core:business-date` and before `channels:feeds`. It reads the last proof run (R12) each time it is asked, and nothing else: it adds up no line. It is `healthy` when the core has no proof run, and when the last one says that the books agree. It is `degraded` when the last one says that they differ. It is `unhealthy` when the store did not answer within 5 seconds. It carries fields of its own. `books` is `notProved`, `agree` or `differ`. With a proof run it also has `proofRunId`, `runDate`, which is the business date of the proof run as `yyyy-MM-dd`, and the three counts, `unbalancedCurrencies`, `differingGlAccounts` and `differingAccounts`. A check that is `degraded` leaves `/health` at `200` (CH2 R47). The check says what the last proof run found, however long ago that was: it stays `degraded` until a later proof run says that the books agree. This adds to SK3 R7 and to its wire shape. | CL roadmap, section 7, row 25; CH2 R47 and CL1 R24, as the pattern; ADR 0003 point 41 | Tests |
| R15 | **Nothing is held up.** A proof run that says that the books differ stops nothing. The core takes business as CL1 R12 says, EOD closes a business date as CL1 R20 says, and no posting, hold, account freeze or change of state is refused for it. Nothing reads a proof run but the health check and the use case's own look for a repeat. A difference is a defect of the core, or a row that was written past its code, and CL6 has no route that puts one right: whoever finds it mends it, and the next proof run says what the books are then. [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) has decided what EOD does: it proves the books as its last step, and a difference does not stop the close (its R19). | CL roadmap, section 7, row 25, and principle 11; CL1 R12 and R20 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The four routes.** The table of `Core.Ledger` gets two routes, and then holds thirteen. `GET /operator/core/trial-balance` gives the read of R4, and `GET /operator/core/trial-balance/closed-business-dates/{businessDate}` that of R5. The table of `Core.Accounts` gets two routes, and then holds nineteen; [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R26 adds the twentieth, `GET /operator/core/proof-runs/{afterProofRunId}`. `GET /operator/core/subledger-comparison` gives the read of R7 and R8. `POST /operator/core/proof-runs` calls the use case of R10, and is given the operator's name by the frame, as who asks, which it leaves on the row that it writes, with the system time (ADR 0007 point 38). It is harmless to repeat by its request id: the same request id is told the proof run that the first recorded, and the books are not proved again. Its body has the request id and nothing else, so the error `requestIdReused` is never its answer. A value outside its form is refused with `invalidRequest` before anything is read: a request id, and in a path a business date that is no date. So is a request id that begins with `EOD-`, which is one of EOD's ([PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) R20). Each route does nothing but call the ledger or `Core.Accounts` and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no, and also when it says that the books differ. "Try again later" is `503`, `unavailable`. `docs/operator-routes.md` gets a row and a `curl` request for each of the four, in the commit that adds the routes (CH2 R63). This changes CL1 R25, CL3 R24, CL2 R16 and CL5 R22. | ADR 0007 points 3, 7 to 9, 22 to 26, 28 to 32, 38, 41, 43 to 46 and 48; CL roadmap, section 7, row 5, and principle 10 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **Composing.** Both hosts compose, with the ledger, the reads of R4 to R6, and, with `Core.Accounts`, the reads of R7 and R12 and the health check of R14. `bank-api` also composes the use case of R10, which its route calls. `bank-worker` runs nothing new: nothing of CL6 is scheduled work, and EOD does nothing about a proof run. Since [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) `bank-worker` composes the use case too, for the last step of EOD (its R19 and R27). No setting is added. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches the books of the new core. This adds to CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; CL roadmap, principle 13; CL1 R27; CL5 R23 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **The check of the ledger, and the fixture.** The check of the ledger (CL3 R28) looks for two things more, and fails with a message that names the GL account when it finds one: a GL account that was opened before its currency was kept; and a posting line whose posting has a booking date before the date on which the line's GL account was opened. With them every test that posts is held to what R5 relies on: that nothing which is dated on or before a business date comes into the books after its close. The check of the subledger (CL7 R24; CL5 R25) does not change, and does not read `core.ProofRun`. `Testing` gives a test nothing new. A test that needs books which differ writes the wrong row itself, as the owner login, into a fresh test database, as the tests of the checks do. No test writes such a row on the shared test database, and no test proves the books there: a proof run is of a whole database, and so is the health check. This adds to CL3 R28. | ADR 0008 point 50; ADR 0002 points 27 to 29; CL roadmap, principle 8; CL3 R27 and R28; CL7 R24 | Tests |
| R19 | **Random business.** One test of `Core.Accounts.Tests` books some thousands of requests on a core of its own, from a seed, and then proves the books (CL roadmap, closing demo, step 12). The core is a fresh test database in fast-forward with the ledger currencies NZD and USD, and in each a cash account, a capital account and deposits; in NZD it has a second liability with a subledger. It starts with 6 customers and 40 accounts under the three liabilities. The test takes 3,000 steps, and closes the business date after every 300, so it ends on the eleventh business date. Each step is one request, drawn from the seed: a credit, a debit, a transfer, a GL posting, the reversal of an earlier posting, the repeat of an earlier request, a hold or its release, an account freeze or its lifting, a change of state to `dormant` or back, the opening of an account, or the closing of an account, before which the test empties it. From the second business date on, one in four of the requests that post lines of their own carries a value date before the business date. Every request goes through a use case of `Core.Accounts` or of the ledger, as the module login. Many are refused, and every answer is a result: none is a fault, and none is "try again later". The test keeps figures of its own beside the core's: for each account what the answers said was posted to it, its holds in place and its state, and for each GL account its debits and its credits. It moves them only by what an answer said was done. After each close it asks for the trial balance of the date that closed, which is balanced in NZD and in USD and has the test's own figures of that moment for each GL account, and keeps the answer. At its end: each account and each GL account reads as the test's own figures say; the check of the ledger, the check of the subledger and the check of the history pass; the trial balance as the books stand is balanced in NZD and in USD; each trial balance that was kept is given again the same; the comparison agrees for the three liabilities, and no account differs; and a proof run says `agree`. The test also fails when its business held fewer than 1,000 postings, 50 reversals, 100 back-dated postings, 20 holds, 3 closed accounts or 100 refusals: a seed that makes too little of a kind proves too little. The draws come from a generator of the test project's own, a few lines of whole-number arithmetic, and not from a generator whose sequence a version of .NET may change. The test takes no time from a clock but the test's own, and does one thing at a time, so the same seed gives the same requests in the same order on every machine. The seed is written in the test, and a failure names the seed and the step. | CL roadmap, closing demo, step 12, section 8, and principles 8 and 9; ADR 0008 point 50; ADR 0003 points 39 and 40 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The local run.** The AppHost changes nothing. A local bank whose database was made before CL6 gets the empty table when the script is applied, and needs no reset. Its check `core:books` says `notProved` until an operator proves the books. | CL roadmap, closing demo, step 9; CL1 R34 | By hand |
| R21 | **Documents.** [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: the trial balance as the books stand, the trial balance of a closed business date, the comparison, and a proof run. [../guides/local-run.md](../guides/local-run.md) says what `core:books` says in `/health`, and how an operator of a local bank proves the books. `docs/operator-routes.md` gets what R16 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **The proofs prove that figures agree, not that any is right.** A posting of a wrong amount, or to a wrong GL account, is in every figure, and the trial balance balances with it (glossary, "Trial balance"; ADR 0008, "What is left open").
- **Nobody proves the books unless an operator asks.** A bank whose operators never ask reports `notProved`, or what was found long ago, and both are `healthy` unless that last finding was a difference. PE3 decides whether EOD asks.
- **The health check is as old as the last proof run.** A row that goes wrong after it is not seen until the next one. `runDate` says how old the finding is.
- **A proof run holds no figure.** When a difference has been mended before anyone read the two proofs, the record says that the books differed, and not where.
- **Every line is read each time.** The trial balance adds up every posting line, and the comparison every line that names an account and every balance row, in memory, for each request. Each grows slower as the history grows. The totals of ADR 0008 point 39 are the way out, and are not built.
- **A long picture.** While a picture is read, SQL Server keeps the versions of the rows that change. A proof run over a large history, during heavy business, holds them for as long as it reads.
- **An operator may prove the books as often as they like.** Each proof run reads all of the books, and nothing limits how many run at once.
- **A sum past fifteen digits.** A total that a `Money` cannot hold fails as a fault, and the proof run with it (ADR 0004 point 9).
- **Two proof runs at once.** The last proof run is the one with the highest id (R12), whose row was written last, and not the one whose picture was later. Of two at once the health check may show what the earlier picture found, until the next proof run.
- **A close between the picture and the row.** A proof run reads the books and then takes the business date. When a date closes between the two, the proof run has the later date, and its picture was of a moment before that close.
- **The comparison has no past.** What an account's kept balance was at a close is not kept. The balance of an account on a past date is read from its lines (CL4 R12), which is one path.
- **The 100.** The comparison gives the first 100 accounts that differ. The number of all is given, and the others are found when the first are mended.
- **A difference is not explained beyond its word.** `lineNumbers` does not say which line is missing, and `accountFreeze` not which account freeze is in place. The store says.
- **What a difference means for the customer.** An account whose kept balance is wrong takes debits by that wrong figure until someone mends it (CL7 R14). Nothing freezes it.
- **The module login may write a balance row** (CL7 R3). The comparison finds what such a write left, when someone asks.
- **A proof run that says `agree` under a wrong count** cannot be written: the database keeps the word to the counts (R2). A count that is itself wrong is a defect of the comparison, which the tests of R8 hold to the list of the tests' own check.
- **The trial balance while a date closes.** It is answered whatever the state of the business date. In CL a close writes no posting, so it sees nothing half done. PE3 says what a read may rely on once EOD has steps (CL3, "What these rules do not see").
- **Income and expense are never moved to equity.** The bank does not close a year, so the balance of an income account only grows (ADR 0008, "What is left open").
- **A posting in two currencies** that glued two postings into one balances in each, and passes both proofs (ADR 0008, "What is left open").
- **The random business is one seed.** It proves what that seed made. Another seed is another test, and nobody runs one.

## Domain types

They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

### In `Core.Ledger`

In the namespace `MyBank.Core.Ledger.Domain`, beside the types of CL3 and CL4.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The side of a balance | The type of a GL account | R4: `debit` for an asset and an expense, `credit` for the other three. It is the side that raises the balance (CL3 R8). |
| A row of the trial balance | A GL account number, a name, a type, whether it has a subledger, the sum of the debit lines and the sum of the credit lines | R4: the balance (CL3 R22) and its side. |
| The trial balance of a currency | A currency, and its rows | R4: the total debits, the total credits, the debit balances and the credit balances, and whether it is balanced. A row in another currency is a mistake of the caller, and throws. |
| The trial balance | The trial balances of its currencies | R4: whether it is balanced, and the currencies that are not. |

### In `Core.Accounts`

In the namespace `MyBank.Core.Accounts.Domain`, beside the types of CL2, CL7, CL4 and CL5.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The proof run id | A whole number | It is 1 or above. Written as digits, with no sign and no leading zero. |
| The comparison of a GL account | A GL account number, a currency, the number of its accounts, the kept balances and the GL balance | R7: the difference, and whether it agrees. |
| What the records say of an account | The GL account that it stands under; of its lines, for each GL account against which they are, the debits, the credits, their number and their highest line number; the holds in place; the state to which its last change of state went, or none; and the account freezes in place | R8: what a balance row is held against. |
| The things by which an account differs | What a balance row says, or that there is none, and what the records say | R8: the words that hold, in the order of the table of R8, and the balance of its lines. |
| The word of a difference | One of the eight of R8 | Written as these words. |
| What a proof run found | The number of the currencies that are not balanced, of the GL accounts that do not agree, and of the accounts that differ | R9: `agree` when all three are zero, and `differ` otherwise. Written as these words. A count below zero throws. |

The answers of the reads of R4 to R7 and R12, and of the use case of R10, are public types of the project that gives them, and so are the types of these tables that a caller is given. The reads and the use case reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

## Tables

All text is matched exactly, in the binary collation. No column has a default. A business date is a `date`, and a system time a `datetimeoffset`.

### `core.ProofRun`

One row for each proof run, written once (R9).

| Column | Type | Null | Holds |
|---|---|---|---|
| `ProofRunId` | `bigint`, `IDENTITY` | No | The proof run id. The primary key, `PK_ProofRun`. |
| `RequestId` | `nvarchar(35)` | No | The request id of the request that asked for it. Unique: `UQ_ProofRun_RequestId`. |
| `RunOn` | `date` | No | The business date on which it was made. |
| `Books` | `nvarchar(6)` | No | What it found: `agree` or `differ`, by `CK_ProofRun_Books`. |
| `UnbalancedCurrencies` | `int` | No | The number of the currencies of the trial balance that were not balanced. |
| `DifferingGlAccounts` | `int` | No | The number of the GL accounts of the comparison that did not agree. |
| `DifferingAccounts` | `int` | No | The number of the accounts that differed. |
| `RunBy` | `nvarchar(35)` | No | The name of who asked. |
| `RunAt` | `datetimeoffset` | No | The system time. |

`CK_ProofRun_Counts` keeps each count at zero or above. `CK_ProofRun_BooksAndCounts` keeps the word to the counts: `agree` with three counts of zero, and `differ` with one or more above zero. `CK_ProofRun_Texts` keeps the two texts from being empty. The table has no foreign key: a proof run is of the whole of the books, and of no account. The last proof run is found by the primary key.

### The script

`0019_proof_runs.sql`:

```sql
-- owner: Core.Accounts
-- Proof runs (CL6): each making of the two proofs of the books, the trial balance and the comparison of the subledger
-- with the GL, written once with what it found.

CREATE TABLE core.ProofRun
(
    ProofRunId bigint IDENTITY(1,1) NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RunOn date NOT NULL,
    Books nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    UnbalancedCurrencies int NOT NULL,
    DifferingGlAccounts int NOT NULL,
    DifferingAccounts int NOT NULL,
    RunBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RunAt datetimeoffset NOT NULL,
    CONSTRAINT PK_ProofRun PRIMARY KEY (ProofRunId),
    CONSTRAINT UQ_ProofRun_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_ProofRun_Books CHECK (Books IN (N'agree', N'differ')),
    CONSTRAINT CK_ProofRun_Counts CHECK (UnbalancedCurrencies >= 0 AND DifferingGlAccounts >= 0 AND DifferingAccounts >= 0),
    CONSTRAINT CK_ProofRun_BooksAndCounts CHECK (
        (Books = N'agree' AND UnbalancedCurrencies = 0 AND DifferingGlAccounts = 0 AND DifferingAccounts = 0)
        OR (Books = N'differ' AND (UnbalancedCurrencies > 0 OR DifferingGlAccounts > 0 OR DifferingAccounts > 0))),
    CONSTRAINT CK_ProofRun_Texts CHECK (DATALENGTH(RequestId) > 0 AND DATALENGTH(RunBy) > 0)
);

DENY UPDATE, DELETE ON core.ProofRun TO core_module;
```

No table of the ledger changes, and none is named. The trial balance reads `IX_PostingLine_GlAccountId`, and the read of R6 reads the rows of `core.PostingLine` ("What was found while this spec was written"). The comparison reads the balance rows by their primary key, the holds in place by `IX_Hold_AccountId`, the changes of state by `IX_AccountStateChange_AccountId` and the account freezes by `IX_AccountFreeze_AccountId` (CL5, "Tables").

## Routes and wire shapes

CL6 adds no route to the outward contract, and changes nothing under `docs/contracts/`.

### The health check

A host that composes `Core.Accounts` has the check `core:books`, after `core:business-date` (R14). Its fields are strings, as those of every check are.

```json
{ "name": "core:books", "status": "healthy", "books": "agree", "proofRunId": "2", "runDate": "2026-11-03", "unbalancedCurrencies": "0", "differingGlAccounts": "0", "differingAccounts": "0" }
```

| The new core | The check |
|---|---|
| Has no proof run | `healthy`, `"books": "notProved"`, and no other field |
| Its last proof run says that the books agree | `healthy`, `"books": "agree"`, with `proofRunId`, `runDate` and the three counts, each `"0"` |
| Its last proof run says that the books differ | `degraded`, `"books": "differ"`, with `proofRunId`, `runDate` and the three counts |
| The store did not answer in 5 seconds | `unhealthy`, and no field |

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46), beside those of CL1, CL3, CL2, CL7, CL4 and CL5. The errors that every operator route shares are in CH2, "Routes and wire shapes". None of the three `GET` routes has a query parameter. Each is answered whatever the state of the business date, and also in a core that has none.

An amount is the object of ADR 0006 point 55, and a balance and a difference carry their own sign (ADR 0006 point 56). A proof run id and an account id are strings of digits. A count is a JSON number. A date is `yyyy-MM-dd`, and an instant is written as ADR 0006 point 54 writes one.

**The trial balance, as the books stand.**

```
GET /operator/core/trial-balance
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "balanced": true,
  "currencies": [
    {
      "currency": "NZD",
      "balanced": true,
      "debits": { "amount": "1550.00", "currency": "NZD" },
      "credits": { "amount": "1550.00", "currency": "NZD" },
      "debitBalances": { "amount": "1550.00", "currency": "NZD" },
      "creditBalances": { "amount": "1550.00", "currency": "NZD" },
      "glAccounts": [
        {
          "glAccountNumber": "1010-NZD",
          "name": "Settlement (NZD)",
          "glAccountType": "asset",
          "hasSubledger": false,
          "debits": { "amount": "1550.00", "currency": "NZD" },
          "credits": { "amount": "0.00", "currency": "NZD" },
          "balance": { "amount": "1550.00", "currency": "NZD" },
          "balanceSide": "debit"
        },
        {
          "glAccountNumber": "2010-NZD",
          "name": "Customer deposits (NZD)",
          "glAccountType": "liability",
          "hasSubledger": true,
          "debits": { "amount": "0.00", "currency": "NZD" },
          "credits": { "amount": "550.00", "currency": "NZD" },
          "balance": { "amount": "550.00", "currency": "NZD" },
          "balanceSide": "credit"
        },
        {
          "glAccountNumber": "3010-NZD",
          "name": "Capital (NZD)",
          "glAccountType": "equity",
          "hasSubledger": false,
          "debits": { "amount": "0.00", "currency": "NZD" },
          "credits": { "amount": "1000.00", "currency": "NZD" },
          "balance": { "amount": "1000.00", "currency": "NZD" },
          "balanceSide": "credit"
        }
      ]
    }
  ]
}
```

The example leaves out the entry of USD, which has the same form.

| Field | Holds |
|---|---|
| `balanced`, of the whole | `true` when every currency is balanced. It is a word, and no figure stands beside it: nothing is totalled over the currencies. |
| `currencies` | Always there, and empty in a core with no ledger currency. One entry for each ledger currency, in the order of the codes. |
| `balanced`, of a currency | `true` when `debits` equals `credits`. `debitBalances` equals `creditBalances` exactly then. |
| `debits`, `credits`, of a currency | The total debits and the total credits: the sum of the debit lines, and of the credit lines, of every GL account of the currency. |
| `debitBalances`, `creditBalances` | The sum of the balances that stand on the debit side, and of those that stand on the credit side. Each carries its own sign. |
| `glAccounts` | Always there, and empty for a ledger currency with no GL account. In the order of the GL account numbers. |
| `debits`, `credits`, `balance`, of a GL account | What the read of one GL account gives (CL3 R22). |
| `balanceSide` | `debit` or `credit`: the side on which the balance stands, by the type of the GL account. |

| The read answers | The route answers |
|---|---|
| The trial balance | `200`, as above, also when it is not balanced |

**The trial balance of a closed business date.**

```
GET /operator/core/trial-balance/closed-business-dates/2026-11-01
  Authorization: Bearer <the secret of an operator credential>
```

The result is the one above, with one field more: `"businessDate": "2026-11-01"`, the date at whose close the books stood so. It has the ledger currencies and the GL accounts that the core had at that close.

| The read answers | The route answers |
|---|---|
| The trial balance | `200`, as above, with `businessDate` |
| Unknown business date | `200`, `{ "outcome": "unknownBusinessDate" }` |
| Not closed | `200`, `{ "outcome": "notClosed", "businessDate": "2026-11-05" }`, with the business date |
| A value in the path that is no date | `400`, `invalidRequest`, with a `detail` that names it |

**The comparison of the subledger with the GL.**

```
GET /operator/core/subledger-comparison
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "agrees": false,
  "glAccounts": [
    {
      "glAccountNumber": "2010-NZD",
      "currency": "NZD",
      "accounts": 2,
      "keptBalances": { "amount": "550.01", "currency": "NZD" },
      "glBalance": { "amount": "550.00", "currency": "NZD" },
      "difference": { "amount": "0.01", "currency": "NZD" },
      "agrees": false
    },
    {
      "glAccountNumber": "2010-USD",
      "currency": "USD",
      "accounts": 1,
      "keptBalances": { "amount": "300.00", "currency": "USD" },
      "glBalance": { "amount": "300.00", "currency": "USD" },
      "difference": { "amount": "0.00", "currency": "USD" },
      "agrees": true
    }
  ],
  "differingAccounts": 1,
  "accounts": [
    {
      "accountId": "1",
      "accountNumber": "99-0001-0500007-000",
      "glAccountNumber": "2010-NZD",
      "differences": [ "keptBalance" ],
      "keptBalance": { "amount": "500.01", "currency": "NZD" },
      "linesBalance": { "amount": "500.00", "currency": "NZD" },
      "amountOnHold": { "amount": "0.00", "currency": "NZD" },
      "holdsInPlace": { "amount": "0.00", "currency": "NZD" },
      "unusedSinceDate": "2026-11-01",
      "recordsUnusedSinceDate": "2026-11-01"
    }
  ]
}
```

The example is of books that differ, which no request by hand makes: in a bank whose code is right the answer has `agrees` `true`, `differingAccounts` `0` and an empty `accounts`.

| Field | Holds |
|---|---|
| `agrees`, of the whole | `true` when every GL account agrees and `differingAccounts` is `0`. |
| `glAccounts` | Always there. One entry for each GL account that has a subledger, in the order of the GL account numbers. |
| `accounts`, of a GL account | The number of the accounts that stand under it. |
| `keptBalances` | The sum of the kept balances of those accounts. |
| `glBalance` | The balance of the GL account from its posting lines: `balance` in the trial balance. |
| `difference` | `keptBalances` less `glBalance`, with its own sign. `0.00` when the GL account agrees. |
| `differingAccounts` | The number of all the accounts that differ. |
| `accounts`, of the whole | Always there. The accounts that differ, in the order of `accountId`, 100 at most. |
| `accountNumber` | Left out when `differences` is `noAccount`: no account has the id. |
| `glAccountNumber`, of an account | The GL account that the account stands under. With `noAccount`, the GL account of the lines. |
| `differences` | The words of R8 that hold, in the order of its table. Never empty. |
| `keptBalance`, `linesBalance`, `amountOnHold`, `holdsInPlace` | What the balance row says, and what the records say. All four are left out with `noAccount` and with `noBalanceRow`. |
| `unusedSinceDate`, `recordsUnusedSinceDate` | The date since which the account is unused, by the balance row and by the records. Left out when the four above are ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R17). |

| The read answers | The route answers |
|---|---|
| The comparison | `200`, as above, also when it does not agree |

**Proving the books.**

```
POST /operator/core/proof-runs
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-25-proof-1" }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: 1 to 35 letters, digits and hyphens. The operator makes it up, new for each proof run. It does not begin with `EOD-`. |

```json
{
  "outcome": "recorded",
  "proofRunId": "1",
  "books": "agree",
  "runDate": "2026-11-02",
  "runBy": "local",
  "runDateTime": "2026-12-25T03:10:00Z",
  "unbalancedCurrencies": 0,
  "differingGlAccounts": 0,
  "differingAccounts": 0
}
```

| Field | Holds |
|---|---|
| `books` | `agree` or `differ`. |
| `runDate` | The business date on which the proof run was made. |
| `unbalancedCurrencies`, `differingGlAccounts`, `differingAccounts` | The three counts of R9. All `0` exactly when `books` is `agree`. |

| The use case answers | The route answers |
|---|---|
| Recorded | `200`, as above, with `books` `agree` or `differ` |
| Already recorded | `200`, the same with `"outcome": "alreadyRecorded"`: the proof run that the first request recorded, whatever the books are now, and under whose name it was recorded. |
| No business date | `200`, `{ "outcome": "noBusinessDate" }` |
| A lock that was lost three times | `503`, `unavailable` |
| A value outside its form, a request id that begins with `EOD-`, or a field that the route does not have | `400`, `invalidRequest`, with a `detail` that names the field |

The route answers `409`, `requestIdReused`, for no request: its body has nothing that could differ.

## Test list

Tests are in these projects.

- `Core.Ledger.Tests`: the domain code, with no database; the trial balance and the read of R6, each against a database; and the two routes of the ledger, with the table of `Core.Ledger` in the operator frame.
- `Core.Accounts.Tests`: the domain code, with no database; what the database refuses; the comparison, the use case and the read of R12, each against a database; the health check; the two routes, with the table of `Core.Accounts` in the operator frame; and the random business.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script and the model; the references.
- `Testing.Tests`: the check of the ledger.
- `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

The two proofs and a proof run are of a whole database. So every test of CL6 that reads one runs on a fresh test database of its own, and none on the shared one (R18). **A core in fast-forward**, its **day `n`** and **a start alone** are what they are in the test lists of CL4 and CL1: a fresh test database whose first business date is 2027-03-01, with the ledger currency NZD, deposits and cash. **Capital** is an equity account in NZD that the test opens. **An account** and **an account that holds 100.00** are what they are in the test list of CL7. **Paid in** says that the test made a GL posting that debits cash and credits capital. A test that says "the test writes" writes that row itself, as the owner login, past the code; such a test does not run the checks of the tests' own, which its row would fail. Every other test that changed something runs the check of the ledger, the check of the subledger and the check of the history after its own assertions.

### R1 to R3 The script, the rights and the model

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `AccountsDbContext` agrees with the database, and its project owns the ten tables (CH2 R13).

In `Core.Accounts.Tests`, as `mybank_core`, on a fresh test database, with rows that the test writes itself:

- A proof run that says `agree` with three counts of zero is inserted, and one that says `differ` with the counts 0, 1 and 1.
- An `UPDATE` and a `DELETE` of a proof run are refused with SQL Server's error 229.
- These are refused: a second proof run under one request id; `agree` with a count of 1; `differ` with three counts of zero; the word `proved`; a count of -1; and an empty name of who asked.
- As `mybank_channels`: a `SELECT` from `core.ProofRun` is refused.

### R4 The trial balance

Domain code, with no database:

- **The side of a balance** is `debit` for an asset and an expense, and `credit` for a liability, an equity account and an income account.
- **The totals.** Of an asset with debits 1,300.00 and credits 50.00, a liability with debits 50.00 and credits 300.00, and an equity account with credits 1,000.00: the total debits are 1,350.00, the total credits 1,350.00, the debit balances 1,250.00 and the credit balances 1,250.00, and the currency is balanced.
- **Not balanced.** Of an asset with debits 25.00 and nothing else: the total debits are 25.00, the total credits 0.00, the debit balances 25.00 and the credit balances 0.00, and the currency is not balanced.
- **Below zero.** Of an asset with credits 40.00 and an equity account with debits 40.00: both balances are -40.00, each on its own side, the debit balances and the credit balances are each -40.00, and the currency is balanced.
- No rows give four totals of zero, and balanced. In JPY the totals have no decimals. A row in USD among rows in NZD throws.
- A trial balance of a balanced NZD and a USD that is not balanced is not balanced, and names USD.

Against a database:

- **An empty chart.** On a core in fast-forward with capital, the trial balance has the one currency NZD, with cash, deposits and capital in the order of their numbers, each with figures of 0.00, four totals of 0.00, and balanced.
- **Three postings.** After 1,000.00 is paid in, an account is credited with 300.00 from cash, and it is debited with 50.00 against cash: cash has debits 1,300.00, credits 50.00 and the balance 1,250.00 on the debit side; deposits has debits 50.00, credits 300.00 and the balance 250.00 on the credit side; capital has credits 1,000.00 and the balance 1,000.00 on the credit side. The total debits and the total credits are 1,350.00, and the debit balances and the credit balances 1,250.00. Each row has what the read of that one GL account gives (CL3 R22).
- **Every type.** With an expense and an income account that the test opens, after a GL posting that debits the expense with 10.00 against cash and one that credits the income account with 5.00 against cash, on top of the three postings: the expense has the balance 10.00 on the debit side and the income account 5.00 on the credit side; the total debits and the total credits are 1,365.00, and the debit balances and the credit balances 1,255.00.
- **Below zero.** On a core in fast-forward with capital, after a GL posting that debits capital with 40.00 and credits cash: cash has the balance -40.00 on the debit side, capital -40.00 on the credit side, and the currency is balanced.
- **Two currencies.** On a fresh database with NZD and USD, after 1,000.00 is paid in in NZD and 200.00 in USD: NZD is before USD; each has its own totals, 1,000.00 and 200.00; and no figure of the answer is 1,200.00. After one posting with four lines, which pays in 10.00 in NZD and 7.00 in USD, the totals are 1,010.00 and 207.00.
- **A currency with no GL account.** With JPY kept and no GL account in it, the trial balance has JPY with no GL account, four totals of 0, and balanced.
- **No business date.** On a fresh database with no first business date, the trial balance has no currency, and is balanced.
- **Not balanced.** On a core in fast-forward with capital, the test writes a posting with one line, a debit of cash with 25.00: NZD has the total debits 25.00 and the total credits 0.00 and is not balanced, and neither is the trial balance. On a fresh database with NZD and USD, the test writes a posting that debits cash in NZD with 10.00 and credits capital in USD with 10.00: neither currency is balanced.
- **One picture.** While one task pays in 1.00 two hundred times, one after the other, another reads the trial balance again and again. Every answer is balanced.
- **The read does not wait.** While the test holds a GL posting open, after its rows were written, the trial balance answers at once, without that posting.
- **In a picture of its caller.** Given the module transaction of a picture in which another read has already been made, the trial balance does not have a posting that committed after that first read.
- After a start alone, the trial balance answers as before.

### R5 The trial balance of a closed business date

On a core in fast-forward with capital:

- **At a close.** On day 1, 1,000.00 is paid in and an account is credited with 300.00 from cash. On day 2 the trial balance of 2027-03-01 has cash with debits 1,300.00, deposits with credits 300.00 and capital with credits 1,000.00, and the totals 1,300.00.
- **It never changes.** Then, on day 2: the account is credited with 50.00 from cash, with the value date 2027-03-01; it is debited with 20.00 against cash; the test opens a second equity account; and USD is kept, with a cash account in it. The trial balance of 2027-03-01 is the same as before, figure for figure: it has the three GL accounts and the one currency. As the books stand, cash has debits 1,350.00 and credits 20.00, deposits debits 20.00 and credits 350.00, the totals are 1,370.00, NZD has four GL accounts, and USD is there.
- **The next close.** On day 3 the first credit of 300.00 is reversed. The trial balance of 2027-03-01 is still the same. That of 2027-03-02 has NZD with four GL accounts and USD with one, cash with the balance 1,330.00 and deposits with 330.00, the totals 1,370.00, and the debit balances and the credit balances 1,330.00. As the books stand, cash has the balance 1,030.00 and deposits 30.00, and the totals are 1,670.00.
- For 2027-03-03, the business date, the read answers not closed, with that date. For 2027-02-28 and for 2027-03-09 it answers unknown business date.
- On a fresh database with no first business date, it answers unknown business date for any date.
- **In a picture of its caller.** In a picture in which another read was made while day 1 was the business date, the read of 2027-03-01 answers not closed, though the date has closed since. A read outside the picture gives the trial balance of that date.
- **Not balanced at a close.** The test writes a posting with one line and the booking date 2027-03-01, and the date is closed: the trial balance of 2027-03-01 is not balanced.

### R6 The lines of every account, added up

In `Core.Ledger.Tests`, on a core in fast-forward, with lines that the engine is given for accounts of the test's own making (CL3 R18). These tests run the check of the ledger alone.

- **Added up.** The account id 7 is credited with 100.00 and with 30.00 and debited with 20.00, with the line numbers 1 to 3, and the account id 9 is credited with 5.00. The read gives two entries, 7 before 9: for 7 deposits, debits 20.00, credits 130.00, 3 lines and the highest line number 3; for 9 deposits, debits 0.00, credits 5.00, 1 line and 1.
- **A reversal** of the credit of 100.00 gives the account id 7 debits 120.00, credits 130.00, 4 lines and the highest line number 4.
- **Two GL accounts.** With a second liability that has a subledger, a line that names the account id 7 against it gives two entries for 7, in the order of the GL account numbers.
- An account id that no line names has no entry. On a core with no posting the read gives no entry.
- **In a picture.** In a picture in which another read has already been made, the read does not have a line that committed after that first read.

### R7 The comparison

- **No account.** On a core in fast-forward, the comparison has one entry, deposits: 0 accounts, kept balances 0.00, the GL balance 0.00, the difference 0.00, and it agrees. Cash is not in it. The comparison agrees, and no account differs.
- **Three accounts.** One account is credited with 300.00, a second with 120.00, and a third with nothing; 50.00 is moved from the first to the second; and the second is debited with 20.00. Deposits has 3 accounts, kept balances 400.00, the GL balance 400.00 and the difference 0.00.
- **Below zero.** An account is credited with 100.00 and debited with 100.00, and the credit is reversed. Deposits has kept balances -100.00 and the GL balance -100.00, and agrees.
- **Two liabilities.** On a fresh database with NZD and USD, with deposits in each and an account under each, the comparison has two entries, in the order of the GL account numbers, each in its currency.
- **What CL5 adds.** With an account that has two holds in place and one that was released, one that is frozen, one that was made dormant and open again, and one that was closed, the comparison agrees and no account differs.
- **A kept balance that is wrong.** The test writes 100.01 into the balance row of an account that holds 100.00. Deposits has the difference 0.01 and does not agree; the account differs, with `keptBalance`, the kept balance 100.01 and the balance of its lines 100.00; and the comparison does not agree. With the row put right, it agrees.
- **One picture.** While one task makes two hundred credits and transfers, one after the other, another makes the comparison again and again. Every answer agrees.
- **The read does not wait.** While the test holds a credit open, after its rows were written, the comparison answers at once, and agrees.
- On a fresh database with no first business date, the comparison has no entry and agrees. After a start alone it answers as before.

### R8 The accounts that differ

Domain code, with no database:

- A balance row that says what the records say gives no word.
- Each of the eight words is given for the one thing that it names, and for no other: lines of an id with no account; no balance row; lines against two GL accounts, one of them the account's own; a line in another currency, which gives `glAccount` and is not in the balance of its lines; 2 lines with the last line number 3, and 3 lines with the highest line number 4; a kept balance of 100.01 with lines of 100.00; 30.00 on hold with holds in place of 20.00; `dormant` on the row with no change of state, and `open` with a last change to `dormant`; no account freeze on the row with one in place, one on the row with none in place, and two in place.
- **The order.** A row that is wrong in its kept balance, its amount on hold and its state gives `keptBalance`, `amountOnHold` and `accountState`, in that order. `noAccount` and `noBalanceRow` are each given alone.
- An account that no line names, with the last line number 0 and a kept balance of 0.00, gives no word. With the last line number 1 it gives `lineNumbers`.

Against a database, each on a core in fast-forward of its own, with a row that the test writes:

- **`noAccount`.** A posting that credits the account id 999 under deposits, which no account has: the entry has the account id 999, no account number, the number of deposits and `noAccount`, and no figure. Deposits does not agree, by the money of that line.
- **`noBalanceRow`.** The balance row of an account is removed: the entry has `noBalanceRow` alone, and no figure.
- **`glAccount`.** For an account under deposits, a line against a second liability, with the next line number, and a balance row that was moved with it: the entry has `glAccount` alone. Neither liability agrees: the difference of deposits is the money of that line, and that of the second is the same below zero.
- **`lineNumbers`.** A last line number of 3 for an account with two lines; and lines with the line numbers 1 and 3.
- **`amountOnHold`.** 30.00 on hold with holds in place of 20.00: the entry has `amountOnHold`, with both figures. And an amount on hold that still counts a hold which has a release. Deposits agrees, and the comparison does not.
- **`accountState`.** A row that says `dormant` for an account with no change of state; and one that says `open` for an account whose last change went to `dormant`.
- **`accountFreeze`.** A row that names no account freeze while one of its account has no lifting; one that names an account freeze which has a lifting; and two account freezes of one account with no lifting.
- **The 100.** With the kept balances of 101 accounts each written 0.01 too high, the comparison gives 100 accounts, in the order of their ids, and the number 101. Deposits has the difference 1.01.
- Each of the rows, put right, gives a comparison that agrees.

### R9 to R12 Proof runs

On a core in fast-forward with capital, after 1,000.00 is paid in and an account is credited with 300.00:

- **Recorded.** A proof run answers recorded: `agree`, with three counts of zero, the business date 2027-03-01, the name, the system time of the test's clock and a proof run id. The row holds the same, with the request id.
- **A repeat.** The same request id again answers already recorded, with the same proof run, and there is one row. So it is under another name. So it is after the test has written a wrong kept balance: the answer is still `agree`.
- **A second**, under another request id, has a higher id.
- **Differ.** The test writes a posting with one line, and a kept balance that is 0.01 too high. A proof run answers recorded: `differ`, with the counts 1, 1 and 1. The test puts both rows right, and a proof run under a new request id says `agree`. The earlier row is as it was.
- **All of them.** With the kept balances of 101 accounts written wrong, a proof run has `differingAccounts` 101.
- **One count alone.** With a wrong amount on hold and nothing else, a proof run says `differ`, with the counts 0, 0 and 1.
- **Not taking business.** After a start alone, a proof run is recorded, with the business date that is closing. On a fresh database with no first business date it answers no business date, and nothing is written.
- **The business date.** On day 3 a proof run has the business date 2027-03-03.
- **Two at once.** Two proof runs under one request id, begun together and held by the test until both have read that no proof run has the request id: one answers recorded, the other already recorded, and there is one row. Two under two request ids make two rows.
- **It holds up nothing.** While the test holds a proof run open in its picture, a credit is posted without a wait. While the test holds the balance row of an account with an update lock, a proof run is recorded without a wait.
- **A lock that is not granted.** With a lock time-out of 200 milliseconds, while the test holds the business date lock in exclusive mode, a proof run gives "try again later" after three runs, and nothing is written.
- **During business.** While one task makes 100 credits and 100 transfers, one after the other, proof runs are made again and again. Each says `agree`, with three counts of zero: its two proofs are of one moment.
- Proving the books has no parameter that is a date: read by reflection.
- A proof run id is a whole number from 1, written as digits. 0 and a number below it are no proof run id.
- **The last proof run.** A core with none gives none. After two, the read gives the second. After a proof run that says `differ` and a later one that says `agree`, it gives the later one.

### R13 What is logged and counted

- A proof run that says `agree` logs one entry of level `Information`, with the proof run id, the business date, the request id and who asked, and adds 1 to `mybank.core.proof_runs` with `books` `agree`.
- A proof run that says `differ` logs one entry of level `Error`, with the three counts, the currency that is not balanced and the GL account number that does not agree, and adds 1 with `books` `differ`.
- A repeat logs nothing and counts nothing.
- **Run once more.** The test holds the table of the proof runs so that it is read and not written, and lets it go when the second run is about to write. With a lock time-out of 200 milliseconds the first run loses the lock, and the second records the proof run: there is one row, one entry is logged, and the counter goes up by 1.
- No entry holds an amount, an account number or a connection string. The reads log nothing.

### R14, R15 The health check, and what goes on

In `Core.Accounts.Tests`, the check against a database:

- With no proof run it is `healthy`, with `books` `notProved` and no other field.
- After a proof run that says `agree` it is `healthy`, with `books` `agree`, `proofRunId`, `runDate` and three counts of `"0"`.
- After one that says `differ` it is `degraded`, with the counts. After a later one that says `agree` it is `healthy` again.
- With a store that does not answer it is `unhealthy`.
- **Nothing is held up.** On a core in fast-forward whose last proof run says `differ`: the core takes business; a credit and a hold on another account are taken; and a close of the business date answers closed.

### R16 The operator routes

In `Core.Ledger.Tests`, with the table of `Core.Ledger` in the operator frame, each on a core in fast-forward of its own:

- `GET /operator/core/trial-balance` gives `found` with `balanced`, `currencies`, and for each currency `balanced`, the four totals and `glAccounts` with the eight fields of "Routes and wire shapes". On a database with no first business date it gives `found` with `currencies` empty. For books that the test made unbalanced it gives `200`, with `balanced` `false`.
- `GET /operator/core/trial-balance/closed-business-dates/{businessDate}` gives `found` with `businessDate`; `notClosed` with the business date; and `unknownBusinessDate`. It answers `400` for `2027-02-31` and for `yesterday`.
- Each answers `400` for a query parameter, and `401` with no good credential.
- The test of the tables (CH2 R61) passes. The table of `Core.Ledger` holds thirteen routes.

In `Core.Accounts.Tests`, with the table of `Core.Accounts` in the operator frame:

- `GET /operator/core/subledger-comparison` gives `found` with `agrees` `true`, `glAccounts` with the seven fields, `differingAccounts` `0` and `accounts` empty. For a kept balance that the test wrote wrong it gives `agrees` `false`, and the account with `accountId`, `accountNumber`, `glAccountNumber`, `differences` and the four figures. For lines of an account id that no account has, the entry has no `accountNumber` and no figure.
- `POST /operator/core/proof-runs` answers `recorded` with the nine fields, then `alreadyRecorded` with the same. For books that the test made differ it answers `recorded` with `books` `differ` and the counts. On a database with no first business date it answers `noBusinessDate`.
- It answers `400`, and writes nothing, for: no `requestId`, one of 36 characters and the empty one; a body with a field `businessDate`; and a JSON `null`.
- The `POST` leaves the operator's name on the row that it wrote.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`. The table of `Core.Accounts` holds nineteen routes.

### R17 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. `/health` of both hosts has `core:books` `healthy`, with `books` `notProved`, after `core:business-date`. NZD is kept, and a settlement account, customer deposits and capital are opened. 1,000.00 is paid in, a customer and two accounts are opened, and the first account is credited with 500.00. The trial balance is `balanced`, with the totals `1500.00`. The comparison `agrees`, with `keptBalances` and `glBalance` `500.00`. The date is closed by a close request, with `Core__Eod__Interval` of `00:00:01`. The first account is credited with 50.00, with the value date 2027-03-01. The trial balance of `2027-03-01` has the totals `1500.00`, and as the books stand `1550.00`. A proof run answers `recorded`, with `books` `agree` and `runDate` `2027-03-02`. `/health` of both hosts has `core:books` `healthy`, with `books` `agree`.
- **Degraded.** The test writes a kept balance that is 0.01 too high. A proof run answers `recorded`, with `books` `differ`, `differingGlAccounts` `1` and `differingAccounts` `1`. `/health` of both hosts answers `200`, `degraded`, with `core:books` `degraded`. A credit is still `posted`, and a close request is still carried out. The test puts the row right, and a proof run says `agree`: `core:books` is `healthy`.
- **The hosts stop and start.** Both hosts are stopped and started on the same database: `core:books` says what it said, and the trial balance of `2027-03-01` is the same.
- At the contract's address each of the four new paths answers `404` with no body, and `bank-worker` serves none of them.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Accounts`, `Core.Ledger` and their references keep the allow-list (SK1 R7), their domain code keeps SK4, and the code of `Core.Accounts` names no table of the ledger (CH2 R14 and R15).

### R18 The check of the ledger

In `Testing.Tests`:

- **The check passes** on a database with a GL account that was opened on a later business date than its currency was kept, and with postings to it from that date on.
- **The check finds what is wrong.** On fresh databases whose rows the test wrote itself, as the owner login, each of these fails the check with a message that names the GL account: a GL account that was opened on 2027-03-01 in a currency that was kept on 2027-03-02; and a posting with the booking date 2027-03-01 and a line against a GL account that was opened on 2027-03-02.
- Each of the rows, put right, passes.

### R19 Random business

In `Core.Accounts.Tests`:

- **The generator.** Two generators with one seed give the same thousand draws. Two seeds give draws that differ. A draw between two whole numbers is never outside them, and over ten thousand draws between 1 and 4 each of the four comes.
- **The test's own figures.** A credit that was posted raises the figure of its account and the credits of its liability; a request that was refused moves nothing; and a repeat that was told already posted moves nothing.
- **The business.** The test of R19, with the seed that is written in it. At each close it holds the trial balance of the date that closed to its own figures. It ends with every assertion of R19, and names the seed and the step in the message of each.
- **The same again.** The first 200 steps, taken twice on two fresh databases, send the same requests and get the same answers, but for the ids that the database gave.

### R20, R21

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running. The requests are those of "Routes and wire shapes", and of CL1, CL3, CL2, CL7, CL4 and CL5.

1. On a local bank that was started before CL6 and not reset, the bank is started again. `/health` of both hosts has `core:books` `healthy`, with `books` `notProved`.
2. `dotnet run --project src/AppHost -- --reset` starts the bank on an empty database. The trial balance has `currencies` empty, and the comparison has `glAccounts` empty. A proof run answers `noBusinessDate`. The first business date `2026-11-01` is set, in fast-forward, the chart of CL3 R29 is made, and the two customers and the three accounts of CL2 R19 are opened. The trial balance has NZD and USD, each with three GL accounts and figures of `0.00`.
3. `1000.00` is paid in, from `3010-NZD` to `1010-NZD`. `99-0001-0500007-000` is credited with `500.00` from `1010-NZD`, `99-0001-0500015-000` with `300.00` in USD from `1010-USD`, and `99-0001-0500023-000` with `50.00` from `1010-NZD`.
4. The trial balance is `balanced`. In NZD, `1010-NZD` has the balance `1550.00` on the debit side, `2010-NZD` `550.00` and `3010-NZD` `1000.00` on the credit side, and the four totals are `1550.00`. In USD the four totals are `300.00`. No figure adds the two.
5. The comparison `agrees`: `2010-NZD` has 2 accounts, `keptBalances` `550.00` and `glBalance` `550.00`, and `2010-USD` 1 account and `300.00` twice. `accounts` is empty.
6. The business date is closed (CL1), and reads `2026-11-02`. The trial balance of `2026-11-01` is that of step 4, with `businessDate`. That of `2026-11-02` answers `notClosed`, and that of `2026-10-31` `unknownBusinessDate`.
7. `99-0001-0500007-000` is credited with `50.00` from `1010-NZD`, with `valueDate` `2026-11-01`. `99-0001-0500023-000` is debited with `20.00` against `1010-NZD`. A GL account `3020-NZD`, `Reserves (NZD)`, an equity account, is opened.
8. As the books stand, `1010-NZD` has debits `1600.00`, credits `20.00` and the balance `1580.00`, `2010-NZD` the balance `580.00`, and NZD has four GL accounts, the totals `1620.00`, and `debitBalances` and `creditBalances` `1580.00`. The trial balance of `2026-11-01`, asked for again, is the same as in step 6: three GL accounts in NZD, and the totals `1550.00`, although the credit of step 7 has a value date on that day.
9. A proof run answers `recorded`, with `proofRunId` `1`, `books` `agree`, `runDate` `2026-11-02` and three counts of `0`. The same request again answers `alreadyRecorded`, with the same. `/health` of both hosts has `core:books` `healthy`, with `books` `agree`.
10. A hold of `100.00` is placed on `99-0001-0500007-000`, and the debit of step 7 is reversed. The trial balance is `balanced`, with the totals `1640.00` in NZD and the balance `1600.00` of `1010-NZD`. The comparison `agrees`, with `keptBalances` `600.00` for `2010-NZD`.
11. The business date is closed, and reads `2026-11-03`. A proof run under a new `requestId` answers `recorded`, with `proofRunId` `2` and `runDate` `2026-11-03`.
12. The AppHost is stopped and started without `--reset`. The trial balance of each closed date, the comparison and `core:books` are as they were.
13. Books that differ are not shown by hand: no request makes them. The tests show them (R8, R10, R17).
14. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds after every commit, and the tests of the parts that a commit changes pass after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`. The tests of R11 are written with the use case that they hold, in its step.

1. **The table of proof runs, and its rights** (R1 to R3, and R9 for the row). The red commit has the script without its `DENY` line, the model, and the tests of the database, which fail because a proof run is updated and deleted. The green commit adds the line.
2. **The check of the ledger, with the dates of the chart** (R18). Its tests write their own rows. Red, then green.
3. **The trial balance, as the books stand** (R4). Red, then green.
4. **The trial balance of a closed business date** (R5). Red, then green.
5. **The lines of every account, added up** (R6). Red, then green.
6. **The comparison of the subledger with the GL** (R7, and R8 for `noAccount`, `noBalanceRow`, `glAccount`, `lineNumbers` and `keptBalance`). Red, then green.
7. **The accounts that differ by the records of CL5** (R8, for `amountOnHold`, `accountState` and `accountFreeze`). Red, then green.
8. **Proving the books** (R10 to R13). CL1 R13 changes here. Red, then green.
9. **The health check `core:books`** (R14, R15). Red, then green.
10. **The operator routes of the two proofs and of a proof run** (R16). The tables, and `docs/operator-routes.md`. Red, then green.
11. **The hosts compose the proofs** (R17). The red commit has the tests of `Hosts.Tests`, which fail because the routes of step 10 find nothing to call in `bank-api`, and `/health` has no `core:books`.
12. **Random business** (R19). The generator and the test's own figures are test code with logic: red, then green, for each. The business itself is a test alone and adds no production code, so it has no red commit. If it finds a defect, the defect gets a test that reproduces it and its fix, as a step of its own before this one, and the user is told.
13. **Wiring: how to work** (R20, R21). The guides, and the fourteen steps shown by hand.

Packages used: none that the projects do not have.

CL6 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | A new row: "Proof run". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, rows 19, 24 and 25: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec changes. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft, before CL4 and CL5 are built. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Points 38 and 39: the trial balance is by booking date, in the two forms, added up from the posting lines each time, and no total is kept (R4, R5). Point 40, as built: the two figures, the difference with no tolerance, the accounts that differ and the eight things by which one does, and that a GL account which does not agree is always explained (R7, R8). Point 40, what is reported: a proof run, the alert and the health check, and that nothing is held up (R9, R13 to R15). Point 50: the two things more that the check of the ledger looks for (R18). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 20: the ledger's first read over every account at once, and that the comparison is `Core.Accounts`', which reads the ledger's figures through the ledger, in one picture (R6, R7). Point 18, as kept: the trial balance is the ledger's, and the ledger learns nothing of a kept balance or of a proof run (R4). |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: one more table that is written once (R2). Point 40, as first used by the bank itself: the trial balance and the comparison each run in a picture (R4, R7). Point 38: a proof run is two transactions, a picture and the write of its row (R10). |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Points 23 and 33: proving the books takes the business date and goes on while the core takes no business, as asking for a close does (R10). Point 41: the hosts report the books in a health check of its own, `core:books` (R14). |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 5, as built: the trial balance has its totals once for each ledger currency, and whether it is balanced as a whole is a word and no figure (R4). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31: a proof run is harmless to repeat by a request id, which is a column of its row, and its request has no other content (R16). Point 30: the two proofs are read by `GET`, and what a health check reports of them is recorded by a `POST` (R9, R14). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, rows 19, 24 and 25, as decided. The tracking table. "Current work". |
| Step 1 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md) | CL2 R4 and CL5 R4: `AccountsDbContext` maps ten tables (R3). |
| Step 2 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | R28: the two things more that the check looks for (R18). |
| Steps 3 and 4 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | "It leaves these to later items", R22 and "Routes and wire shapes": the trial balance is built, and what the read of one GL account at a close answers beside it (R4, R5). |
| Steps 6 and 7 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md) | CL7 R24 and "What these rules do not see", and CL5, "What these rules do not see": the bank itself now sets a balance row against its records, when an operator asks (R7, R8). |
| Step 8 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R13: the second caller that goes on while the core takes no business (R10). R23: the counter that `Core.Accounts` adds to the meter (R13). |
| Step 9 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | SK3 R7, and CL1 R24 with "Routes and wire shapes": the check `core:books`, and its place (R14). |
| Step 10 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md) | The four routes of R16, each with its `curl` request. CL1 R25 and CL3 R24: the table of `Core.Ledger` holds thirteen routes. CL2 R16 and CL5 R22: the table of `Core.Accounts` holds nineteen. |
| Step 11 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R27: what the hosts compose from CL6 on (R17). |
| Step 13 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R21 lists. |
| When CL6 lands | [../glossary.md](../glossary.md) | The rows "Trial balance", "Subledger", "Kept balance", "Balance row" and "Proof run", as built. |
| When CL6 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. CL6 is the last item: what is left of CL is its closing demo. |
