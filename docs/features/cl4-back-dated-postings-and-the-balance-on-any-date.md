---
title: "CL4: Back-dated postings, and the balance on any date"
status: accepted
language: en
created: 2026-12-25
updated: 2026-12-31
related:
  - docs/README.md
  - docs/glossary.md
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
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
---

# CL4: Back-dated postings, and the balance on any date

The fifth item of the [CL roadmap](../roadmaps/cl-core-ledger.md) in its order, after CL1, CL3, CL2 and CL7. It relies on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 16, 24 and 28 to 35 for the rules of a value date, a back-dated posting, the value date of a reversal, and the balance on a value date in its two forms; on [ADR 0003](../adr/0003-clock-and-business-date.md) points 14, 22 and 23 for the booking date, which no caller gives, and for a date that comes from no clock; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 18 to 20 for the wall between the ledger and `Core.Accounts`; on [ADR 0002](../adr/0002-database-and-schema-management.md) point 40 for a read that is one statement; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written; on [CL1](cl1-business-date-and-clock.md) for the business date, its history and the first business date; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the posting engine, a repeat and the reasons of bookkeeping; on [CL2](cl2-customers-and-accounts.md) for the date on which an account was opened; and on [CL7](cl7-postings-to-an-account.md) for account postings, the kept balance and the reasons of the bank's business.

The user accepted this spec on 2026-12-25, when CL7 had landed.

## Summary

CL4 opens the past. After it a caller can give a posting a value date before the business date, and the new core can say what an account held on any value date: as the books stand now, and as they stood at the close of any business date that has closed. A back-dated posting is appended like any other. Its booking date is the business date, and no earlier posting is changed or made anew. What the books said at a close is the same whenever it is asked for.

It adds:

- in `Core.Ledger`: a value date in what a caller gives of a posting; two reasons of bookkeeping, for a value date after the business date and for one before the first business date; the value date in the content by which a repeat is told; the first business date in what taking the business date gives; a value date on a GL posting; and the read of the sums of an account's lines up to a value date, in the two forms;
- in `Core.Accounts`: a value date on a credit, a debit and a transfer; one reason of the bank's business, for a value date before the account was opened; and the read of the balance of an account on a value date, in the two forms;
- operator routes under `/operator/core/`: one field more, `valueDate`, on the four routes that post lines of their own, and two new routes that read the balance of an account on a value date;
- in both hosts: the two reads composed. No setting and no health check is added;
- in `Testing`: one thing more that each of the two checks of the books looks for.

CL4 adds no schema script, no table, no column and no index: a posting has had its two dates as columns since CL3, and the database has kept the one from being after the other since then (R1). So this spec has no section "Tables". It adds no project and no package, and no project gets a new reference.

It leaves these to later items:

- what interest does about a back-dated posting, and a limit on how far back a value date may lie by the interest that has been paid: PE2 (ADR 0008 point 31). CL4 gives the balances that PE2 will work from (R12);
- the reads over many accounts at once. They are named below for PE2, which needs neither as it is built, and are left to PE6;
- holds, account freezes and the states of an account, and what each does to a back-dated posting: CL5. In CL4 the available balance is still the kept balance (R10);
- the trial balance, and which date it is by: CL6. No balance of a GL account is read by value date (R5);
- how the new-core adapter gives a back-dated posting as activity: [MG1](mg1-the-new-core-as-the-second-backend.md) R11;
- the opening date of a migrated account, which is the business date on which it was taken on: [MG3](mg3-the-load-path-in-the-new-core.md) R15, which has built it. So no value date before the first business date reaches the ledger;
- a value date in the future, and a value date for each line: not built (ADR 0008 points 28 and 29).

### The choices the roadmap and ADR 0008 left

Rows 20 and 21 of the CL roadmap's section 7 are decided as directions, by ADR 0008 points 28 to 35. This spec fixes their words, their steps and their reads.

| Choice | Decided | Rule |
|---|---|---|
| Which use cases are given a value date | Each that gives lines of its own: a GL posting, a credit, a debit and a transfer. A reversal is given none: it has the value date of the posting that it reverses (ADR 0008 point 24). | R2, R6, R8, R11 |
| How a caller says that it gives no value date | It leaves it out. The value date is then the booking date. A posting holds no record of whether its caller gave one. | R2 |
| Whether a value date that is the business date makes another posting than no value date | No. The two requests make the same posting, and each is a repeat of the other. | R2, R4 |
| What "the same content" compares of a value date (ADR 0008 point 16; CL3 R15) | A request that gives a value date has the content of a posting with that value date. A request that gives none has the content of a posting whose value date is its booking date. | R4 |
| The ledger's two reasons, and what each carries (ADR 0008 points 29, 30 and 47) | `valueDateAfterBusinessDate`, with the business date. `valueDateBeforeFirstBusinessDate`, with the first business date. | R3 |
| Their place in the order of the reasons of bookkeeping | After `tooFewLines` and `unbalanced`, which read nothing, and before the lines are held against the chart. | R3 |
| Where the engine has the first business date from | From taking the business date, which reads the record already and now gives the date with the business date. | R3 |
| The reason of `Core.Accounts`, and what it carries (ADR 0008 points 30 and 48) | `valueDateBeforeOpening`, with the account number and the opening date of that account. | R9 |
| Its place in the order of the reasons of the bank's business | After `wrongCurrency` and before `insufficientFunds`: what never changes of an account is looked at before what it holds now. | R9 |
| Which reason a posting to an account gets for a value date before the first business date | `valueDateBeforeOpening`. No account was opened before the first business date, so `Core.Accounts` answers before the ledger is asked. Only a GL posting meets the ledger's reason. | R9 |
| How far back a value date may lie | To the first business date, and for a posting to an account to the opening date of each account that it names. CL sets no other limit (ADR 0008 point 31). | R3, R9 |
| What a back-dated debit is checked against | The available balance as it is now, like every debit (ADR 0008 point 33). Nothing looks at what the account held on the value date, and a balance on a past value date may go below zero. | R10 |
| Whether the database keeps the rules of a value date | No more than it does: a value date is not after its booking date. The other two rules compare a posting with a row of another table, and for the opening date with a table of another project. Code keeps them, and the checks of the tests look for both. | R1, R16 |
| What is kept for a past date | Nothing. No figure of a past date is written, so a back-dated posting has nothing to work out again. A balance on a value date is added up from posting lines each time. | R5, R7 |
| Who answers a balance on a value date (ADR 0008 point 35; ADR 0001 point 20) | The ledger adds up the lines that name an account id, and says which business dates it can answer for. `Core.Accounts` knows the account and its opening date, and gives the balance. | R7, R12 |
| Which value dates a balance is answered for | From the opening date of the account to the business date. As the books stood at the close of a business date `D`: to `D`. | R12 |
| What "as the books stood at the close of a business date" asks of that date | That it has closed, as the read of a GL account's balance asks (CL3 R22). | R7 |
| Whether the read is a picture | No. The row of an account never changes, and the sums are one statement. | R12 |
| Whether the lines of an account are read in the order of their value dates | No. They are read in the order of their line numbers, as before. A back-dated line is the last line of its account when it is written, and says both of its dates. | R5 |
| Whether the balance of a GL account is read by value date | No. The ledger answers it by booking date alone (ADR 0008 point 38). | R5 |
| The routes of the two reads | `GET /operator/core/accounts/{accountNumber}/balances/{valueDate}`, and the same path with `/closed-business-dates/{businessDate}` after it. No operator route names a query parameter (CH2 R58). | R14 |
| The words of the answers of the reads for a value date that is not answered | Those of the refusals: `valueDateBeforeOpening` and `valueDateAfterBusinessDate`. An operator learns one word for one thing. | R12, R14 |

### The reads that PE2 will need

ADR 0001 point 20 says that the owner of a table offers reads over many accounts at once, so that a batch such as EOD does not go account by account. CL4 builds the read of one account (R7, R12), which an operator and the closing demo need. PE2 accrues interest for every account on every business date, and will need these two of the ledger. They are named here, and PE2's spec fixes and builds them, with the index that each needs.

- **The sums of many accounts up to one value date.** Given a set of account ids, a value date and a closed business date or none: for each account, what R7 gives for one. It is what a day's accrual reads, once for all accounts and not once for each.
- **The back-dated lines of a business date.** Given a business date `B`: for each account, and for each value date before `B`, the debits and the credits of the lines whose posting has the booking date `B` and that value date. By ADR 0008 point 35 these lines are the whole difference between a balance on a past value date as the books stood at the close of the date before `B` and as they stood at the close of `B`. So PE2 can book the interest that a back-dated posting changes, as a new posting, without asking for two balances of every account on every past day.

Neither is built in CL4, and nothing of CL4 stands in their way: both read the two dates of a posting and the account of a line, which are columns today.

As built, PE2 needs neither. The accrual of a business date is made while that date is closing, when nothing else is booked, and the balance of an account by value date is then its kept balance ([PE2](pe2-accrual-and-interest-payment.md) R10, R20). So the accrual reads the kept balances, a page of accounts at a time. Both reads are left to PE6, which books what a back-dated posting changes in the interest, and builds what it needs of them.

**As built, the back-dated lines of a business date** ([PE6](pe6-interest-after-a-back-dated-posting.md) R4). The read is given `B`, an `AccountId` to read after or none, and a number of accounts from 1 to 1,000. It gives the accounts in ascending order of their ids, each with the two sums of each earlier value date, in one statement. A second read says whether a back-dated line of `B` names one account. Each reads in the module transaction of its caller, or on its own. They find the postings by an index over the booking date and the value date, `IX_Posting_BookingDate_ValueDate`, which `0025_posting_dates_index.sql` creates.

**As built, the sums of many accounts** ([PE6](pe6-interest-after-a-back-dated-posting.md) R5). The read is given 1 to 1,000 accounts, in ascending order of their ids and each with its currency, and a value date. For each it gives what R7 gives for one, as the books stand, and the two sums of each later value date that a line of the account has. So one statement serves every day from the value date on. It has no form as the books stood at a close: what was booked on a business date is the other read. It needs no index of its own, and finds the lines as R7 does.

### What was found while this spec was written

No code was changed for this spec, and nothing was run for it: it adds no script. All of this was read in the repository.

- **The past is in the tables already.** `core.Posting` has `BookingDate` and `ValueDate`, and `CK_Posting_ValueDate` keeps the second from being after the first (CL3, "Tables"). A reversal on a later business date has had a value date before its booking date since CL3 (CL3 R19). What is missing is a caller that gives a value date, and a read that adds up by one.
- **The engine writes the business date as the value date of every posting that is no reversal**, and what a caller gives of a posting has no date at all (CL3 R11, R17). R2 adds the value date there, and nowhere else.
- **The content of a repeat is the kind and the lines** (CL3 R15). With a value date that a caller gives, the same lines under the same reference with another value date would be told "already posted", and their caller would believe that the posting counts from a day from which it does not. R4 adds the value date to the content, as ADR 0008 point 16 says.
- **A posting does not say whether its caller gave a value date.** ADR 0008 point 16 asks that a caller which gave none, and comes again on a later business date with none, has given the same content. That is told from the posting alone: its value date is its booking date. So no column is needed, and a request with none and a request with the booking date of the posting are one content (R4).
- **Taking the business date reads the first business date record, and gives only the business date** (CL1 R13). The engine needs the first business date for one of its two new reasons. R3 has the taking give it, so the engine reads the record once and in the transaction of the posting.
- **What an account is to a posting has no opening date.** An account posting reads the account's row, which holds the date (CL2 R11), and hands on four things of it (CL7, "Domain types"). R9 adds the fifth.
- **The operator frame refuses a field that a route did not name** (CH2 R58), and the tests of CL7 R21 hold three routes to refusing a body with a field `valueDate`. Those tests change, and the route of a reversal keeps refusing it (R14).
- **Two tests say by reflection that nothing which posts has a parameter that is a date** (CL3, test list of R13; CL7, test list of a credit). They change: what is kept from a caller is the booking date (R2, R8).
- **The read of an account's lines gives both dates of each line** (CL7 R7). So a reader sees a back-dated line as one, and that read does not change.
- **No index serves a sum by value date over many accounts.** One account's lines are found by `IX_PostingLine_AccountId_LineNumber`, and the dates of each by the primary key of its posting. That is enough for one account. The reads of PE2 are over all accounts, and PE2 adds what they need.
- **The two checks of the tests do not look at the first business date or at an opening date.** The check of the ledger holds a value date to its booking date, and a reversal to the value date of its posting (CL3 R28). R16 adds the two rules of CL4.
- **A reversal can meet none of the three new reasons.** Its value date is that of a posting that was held to all three when it was made, and neither the first business date nor an opening date ever changes, and the business date never moves back (R11).

## Rules

The words of CL1, CL3, CL2 and CL7 hold here: the business date, taking the business date, taking business, a module transaction, a use case, "try again later", who asks, the chart, the posting engine, the place of a line, a repeat, a GL posting, an account posting, the balance row, the lock on an account, the other side, a refusal of the bank's business, a refusal of bookkeeping. Words added below.

- **The value date as asked** is the value date that a caller gives with a posting, or none (R2).
- A posting is **back-dated** when its value date is before its booking date (glossary).
- **The opening date** of an account is the business date on which it was opened (CL2 R11).
- **As the books stand** is over every line that has been recorded. **As the books stood at the close of a business date `D`** is over the lines of the postings whose booking date is on or before `D` (ADR 0008 point 35; CL3 R22).
- **The sums of an account up to a value date** are the sum of the debit lines and the sum of the credit lines that name the account and whose posting has a value date on or before that date (R7). **The balance on a value date** is the credits less the debits of those sums (ADR 0008 point 34).

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **No script.** CL4 adds no schema script, and changes no table, column, key, index or right. A posting holds its booking date and its value date, each for all of its lines, and the database keeps one thing of the two: the value date is not after the booking date (`CK_Posting_ValueDate`; CL3 R5). The database does not keep these: that a booking date was the business date, by which a value date is never after the business date; that a value date is not before the first business date; and that the value date of a posting is not before the opening date of an account that one of its lines names. The first compares a posting with the history of the business date, the second with the first business date record, and the third with a table of `Core.Accounts`, to which no table of the ledger may point (ADR 0002 point 17). Code keeps them (R3, R9; CL3 R13), and the checks of R16 hold every test to them. The models of `LedgerDbContext` and of `AccountsDbContext` stay as they are. | ADR 0008 points 28 to 30; ADR 0002 points 13 and 17; CL3 R5 | The database, for a value date against its booking date; R3 and R9; the checks of R16 |

### The ledger

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **The value date as asked.** What a caller gives of a posting (CL3 R11) has one thing more: a value date, or none. It is a `BusinessDate`: a calendar date with no time of day, which is made from no clock (ADR 0003 point 14). The posting has the value date that was given, and the booking date when none was given. It is one date for the whole posting: no line has one of its own. So a request with no value date and a request whose value date is the business date make the same posting. The caller still gives no booking date: the booking date is the business date that the engine takes at step 1 of posting (CL3 R13), whatever value date came with the request. Reversing is given no value date (R11). A value date that is no date makes none: a route refuses it with `invalidRequest` (R14), and in code it is a mistake of the caller and not a refusal. This changes CL3 R11, R13 and R17. | ADR 0008 points 8, 28 and 32; ADR 0003 points 14 and 22; CL3 R11 and R13; CL roadmap, principle 4 | Tests |
| R3 | **The two reasons of a value date.** Posting has two reasons of bookkeeping more (CL3 R14). `valueDateAfterBusinessDate`, with the business date: the value date as asked is after the business date. A posting that counts from a day in the future is not built. `valueDateBeforeFirstBusinessDate`, with the first business date: the value date as asked is before it. The books have no such day. They are looked for at step 4 of posting, after `tooFewLines` and `unbalanced` and before the lines are held against the chart, and in this order, though one value date cannot meet both. With no value date as asked neither is looked for. Both are domain code: they compare three dates. The business date is the one that the engine took at step 1, in the transaction of the posting and under the business date lock, so no close comes between the look and the write, and no posting is written with a value date after its booking date. The first business date is given by taking the business date, which reads its record in that transaction already, and which now answers **taken** with the business date and the first business date. A value date that is the business date, that is the first business date, or that lies between the two is taken: the ledger sets no other limit on how far back a value date may lie. A refusal for a value date writes nothing, and uses no posting reference up. Reversing looks for neither (R11). This changes CL3 R14, and adds to CL1 R13. | ADR 0008 points 29 to 31 and 47; ADR 0003 points 22 and 23; ADR 0001 point 18; CL1 R8 and R13; CL3 R13 and R14 | Tests; the check of R16 |
| R4 | **A repeat, and the value date.** The value date is content (CL3 R15). A request to post that gives a value date has the content of a posting only when that posting has this value date. A request that gives none has the content of a posting only when the value date of that posting is its booking date. The kind and the lines are compared as before. So a posting that was asked for with a value date before the business date is told **already posted** only to a request with that value date, on whatever business date it comes: the same lines under its reference with another value date, or with none, are refused, `referenceUsed`. A posting that was asked for with no value date is told already posted to a request with none, on any later business date, though that request would be booked on another date today: the caller gave the same content (ADR 0008 point 16). It is told the same to a request whose value date is the booking date of the posting, since a posting holds no record of whether its caller gave a value date. A request under the reference of a posting is answered at step 2 of posting, before a value date is held against anything: under the reference of a posting, a value date after the business date is `referenceUsed` or already posted, and never `valueDateAfterBusinessDate`. For reversing, the content is still the posting that the request names, and no more. This changes CL3 R15. | ADR 0008 points 16 to 18; CL3 R13 and R15 | Tests |
| R5 | **A back-dated posting is appended like any other.** The engine writes one row for the posting, with the business date as its booking date and the value date of R2, and one row for each line, as CL3 R17 says. Nothing else is written, and nothing that was written before is changed: no earlier posting is marked or made anew, and no line gets a line number between two that are taken. The lines of a back-dated posting that name an account take the next line numbers of that account, and its kept balance moves by them at once (CL7 R10): the balance with no date named is the sum over all of the account's lines (ADR 0008 point 34). The read of an account's lines gives them last, each with both of its dates (CL7 R7): the lines of an account are in the order in which they were recorded, and not in the order of their value dates. The core keeps no figure of a past date, so there is none to work out again. The balance of a GL account is still read by booking date alone (CL3 R22): as the books stand it moves by a back-dated posting at once, and as the books stood at the close of an earlier business date it does not move. | ADR 0008 points 12, 32, 34, 35, 38 and 39; ADR 0002 point 13; CL3 R17 and R22; CL7 R7 and R10; LG6 R35, as what the new core does not do; CL roadmap, principle 1 | The database, for a row that is written once; tests; the checks of R16 |
| R6 | **The use case of a GL posting** (CL3 R20) is given a value date or none beside what it is given, and hands it to the engine. Its answers are what they were, with the two reasons of R3 among the refusals. A GL posting names no account, so it is the one use case of CL that can be refused with `valueDateBeforeFirstBusinessDate` (R9). This changes CL3 R20. | ADR 0008 points 28 to 30; ADR 0001 point 19; CL3 R20 | Tests |
| R7 | **The sums of an account up to a value date.** The ledger's public interface has a read that is given an `AccountId`, the currency in which that account is kept, a value date `V`, and either nothing more or a business date `D`. It takes no lock and changes nothing. With no `D` it is **as the books stand**. With `D` it is **as the books stood at the close of `D`**. It answers the first of these that holds. **Unknown business date**: `D` is given, and the core has not had it. **Not closed**, with the business date: `D` is the business date. **After the business date**, with that date: `V` is after `D`; or, with no `D`, the core has a business date and `V` is after it. Otherwise it gives two `Money` in the currency that it was given: the sum of the debit lines and the sum of the credit lines, over the lines that name the account and whose posting has a value date on or before `V` and, with `D`, a booking date on or before `D`. Both sums are read in one statement, so they are of one moment. An account that no such line names has two sums of zero, and so has every account of a core that has no business date. With `D` the sums are the same whenever they are asked for afterwards: no later posting gets a booking date that has closed (ADR 0003 point 22). With no `D` they change with each posting whose value date is on or before `V`, back-dated postings among them. The ledger keeps no figure for either form: each answer is added up from the posting lines. The read does not ask whether the account exists, when it was opened, or what a credit means to it: it cannot (ADR 0001 point 18). The lines of an account are in one currency (CL7 R12), and a line of the account in another currency than the one given is a fault, not an answer. The read finds the lines by the index of an account and its line number, and the two dates of each by its posting (CL3, "Tables"). It is the read of one account. The reads over many accounts at once are [PE6](pe6-interest-after-a-back-dated-posting.md)'s ("The reads that PE2 will need"). | ADR 0008 points 34, 35 and 39; ADR 0001 points 18 and 20; ADR 0002 point 40; ADR 0003 point 22; CL3 R22 | Tests |

### Postings to an account

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **An account posting with a value date.** Each of the three account postings (CL7 R11) is given a value date or none beside what it is given. `Core.Accounts` hands it to the engine with the lines of the posting, at step 6 of CL7 R13 and so also for a request under the reference of a posting at step 3, where the ledger tells by it whether the request is a repeat (R4). A transfer has one value date, for both of its accounts: the debit of the one and the credit of the other count from the same day. The caller still gives no booking date, no posting kind, no account id and no line number. The answer of a posting holds the booking date and the value date, as before. This changes CL7 R11 and R13. | ADR 0008 points 28 and 32; CL7 R11 and R13 | Tests |
| R9 | **Before the opening date.** The reasons of the bank's business have one more (CL7 R14). `valueDateBeforeOpening`, with the account number and the opening date of that account: the value date as asked is before the date on which an account that the request names was opened. The account had no day before that one. It is looked for after `wrongCurrency` and before what an account is now, so the order is `unknownAccount`, `sameAccount`, `wrongCurrency`, `valueDateBeforeOpening`, `accountClosed`, `accountFrozen`, `accountDormant` ([CL5](cl5-holds-account-freezes-and-account-states.md) R7), `insufficientFunds`. For a transfer the account that the money leaves is looked at first, and the reason names the first of the two for which it holds. A value date that is the opening date is taken. With no value date as asked the reason is not looked for: an account is opened on a business date, and the business date never moves back. The opening date of an account that was taken on is the business date on which it was taken on, and not the day on which it was first opened elsewhere ([MG3](mg3-the-load-path-in-the-new-core.md) R15): so a mistake of the days before is put right as money, with a value date from the opening date on. The opening date is read from the row of the account, which never changes (CL2 R11), so it needs no lock. `Core.Accounts` looks at nothing else of a value date: whether it is after the business date is a rule of bookkeeping, and the ledger's refusal `valueDateAfterBusinessDate` is given to the caller unchanged (CL7 R15). An account posting never gets `valueDateBeforeFirstBusinessDate`: no account was opened before the first business date, so `valueDateBeforeOpening` holds first. Like every reason of the bank's business, this one is looked for only when no posting holds the posting reference (CL7 R13). A refusal writes nothing, and uses up no posting reference and no line number. This changes CL7 R14. | ADR 0008 points 30, 48 and 49; ADR 0001 point 19; CL2 R11; CL7 R13 to R15 | Tests; the check of R16 |
| R10 | **A back-dated debit, and the available balance.** A debit with a value date, and a transfer with one for the account that the money leaves, is checked against the available balance of that account as it is now, under the lock: the check of CL7 R14, unchanged. The available balance is the kept balance less the amount on hold ([CL5](cl5-holds-account-freezes-and-account-states.md) R5). Nothing looks at what the account held on the value date. So a back-dated debit that the account covers today is taken, though the account held less on its value date, and the balance on that value date and on the days after it may go below zero by it (ADR 0008 point 33). A back-dated debit that the account does not cover today is refused, `insufficientFunds`, though the account held the money on its value date. A back-dated credit raises the kept balance at once, and a debit that comes after it is checked against the balance that it left. What a balance below zero on a past date means for interest is PE2's. | ADR 0008 points 33, 34 and 42; ADR 0001 point 19; CL7 R14 | Tests |
| R11 | **A reversal, and value dates.** The use case that reverses a posting (CL7 R16) is given no value date, and the engine's reversing takes none: the reversal has the value date of the posting that it reverses, and the business date as its booking date (CL3 R19). So a posting that is reversed on a later business date is reversed by a back-dated posting, and a back-dated posting is reversed by one that counts from the same past day. After a reversal, the balance on every value date, as the books stand, is what it would be if neither posting had been made (ADR 0008 point 24). As the books stood at the close of a business date on or after the booking date of the first posting and before that of its reversal, the first posting counts and its reversal does not, and that answer never changes. A reversal meets none of the three reasons of R3 and R9, and is held against none of them: its value date is that of a posting that was held to all three when it was made, the first business date and an opening date never change, and the business date never moves back. The lines of a reversal take the next line numbers of their accounts, and it is still not checked against the available balance (CL7 R16). To give a posting another value date is to reverse it and post again: three postings, all of which stay in the books. CL4 changes nothing of reversing. | ADR 0008 points 21 to 25 and 35; CL3 R19; CL7 R5 and R16 | Tests; the check of the ledger (CL3 R28) |

### Reading

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R12 | **The balance of an account on a value date.** The public interface of `Core.Accounts` has a read that is given an account number, which the rule has read, a value date `V`, and either nothing more or a business date `D`. It takes no lock and changes nothing, and is answered whatever the state of the business date. It answers the first of these that holds. **Unknown account.** **Before the opening**, with the opening date: `V` is before the date on which the account was opened. Then what the ledger's read of R7 answers for the account's id and currency: **unknown business date**; **not closed**, with the business date; or **after the business date**, with the date. Otherwise it gives the account number, the value date, the business date `D` when one was given, the sum of the credit lines, the sum of the debit lines, and the **balance on the value date**, which is the credits less the debits, each a `Money` in the currency of the account. The balance may be below zero. So a balance is answered for every value date from the opening date of the account to the business date, and as the books stood at the close of `D` to `D`. With no `D` it is the balance as the books stand, and for the business date it is the sum over all of the account's lines, which is what the kept balance holds. With `D` it is what the account held on `V` by what the books said when `D` closed: no posting that was booked later is in it, whatever its value date. It is the same whenever it is asked for. The difference between the two forms is what back-dated postings have changed since that close (ADR 0008 point 35). The read is no picture: the row of the account never changes, and the sums are one statement. It reads no balance row, and adds up the lines each time. The credits less the debits are domain code of `Core.Accounts`: that a credit raises the balance of an account is not the ledger's to know (ADR 0008 point 4). After CL4 the read of an account (CL7 R18) still gives the balance with no date named, from the balance row. This adds to CL7 R8 and R18. | ADR 0008 points 4, 30, 34 to 36 and 39; ADR 0001 point 20; ADR 0002 point 40; ADR 0007 point 30; CL2 R11; CL roadmap, section 7, row 21 | Tests |
| R13 | **What is logged.** The entry that says that an account posting was posted (CL7 R20), and the one that says so of a GL posting (CL3 R23), each name the value date beside the booking date. So does the entry of a reversal that was posted. A refusal for one of the three reasons of R3 and R9 is logged as every refusal is: one entry of level `Information`, with the reference and the reason. No entry holds an amount, a balance, a narrative or the name of a customer. The two reads log nothing. CL4 adds no metric. This changes CL3 R23 and CL7 R20. | CL3 R23 and CL7 R20, as the pattern | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **The routes.** Four routes that post get one field more, which may be left out: `valueDate`, a date. They are `POST /operator/core/postings`, in the table of `Core.Ledger`, and `POST /operator/core/credits`, `POST /operator/core/debits` and `POST /operator/core/transfers`, in the table of `Core.Accounts`. Each hands the value date to its use case, or none when the field is left out. `POST /operator/core/reversals` gets no such field, and still refuses a body that has it. The table of `Core.Accounts` gets two routes, and then holds eleven; from [CL5](cl5-holds-account-freezes-and-account-states.md) R22 on it holds seventeen, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R16 on nineteen. `GET /operator/core/accounts/{accountNumber}/balances/{valueDate}` gives the read of R12 as the books stand. `GET /operator/core/accounts/{accountNumber}/balances/{valueDate}/closed-business-dates/{businessDate}` gives it as the books stood at the close of the business date. The table of `Core.Ledger` holds eleven routes, as it did, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R16 on thirteen. Each of the four `POST` routes is harmless to repeat by its posting reference, as before, and the value date is part of the content by which a repeat is told (R4): the same reference with another value date is the result `refused`, with `referenceUsed`. A refusal for a reason of R3 or R9 is the result `refused`, with the fields of its reason, as "Routes and wire shapes" says; on the three routes of `Core.Accounts` it says its kind in `reasonKind`, which is `bookkeeping` for the two of R3 and `business` for that of R9. A value outside its form is refused with `invalidRequest` before anything is read: a `valueDate` that is no date, and in a path an account number that the rule does not read, a value date or a business date that is no date. A date is written `yyyy-MM-dd`, and a text of that form that names no day of the calendar, such as `2026-11-31`, is no date. Each route does nothing but call its use case or its read and write what it answers. An answer about the bank's business is a result, also when it is a no. `docs/operator-routes.md` gets a row and a `curl` request for each of the two new routes, and the rows of the four `POST` routes say that a value date may be given, in the commit that changes the routes (CH2 R63). This changes CL3 R25, CL7 R21, CL2 R16 and CL1 R25. | ADR 0007 points 3, 7 to 9, 22 to 25, 28 to 31, 38, 41, 43 to 46 and 48; ADR 0008 points 16 and 28 to 30; CL roadmap, section 7, row 5, and principle 10; CL3 R25; CL7 R21 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **Composing.** Both hosts compose, with the ledger, the read of R7, and, with `Core.Accounts`, the read of R12. The use cases that `bank-api` composes are those that it has: each is given one thing more. `bank-worker` runs nothing new: nothing of CL4 is scheduled work, and a close does nothing about a back-dated posting. No setting is added, and no health check. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches an account of the new core. This adds to CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; CL roadmap, principle 13; CL1 R27; CL7 R22 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The checks, and the fixture.** Each of the two checks of the books looks for one thing more. The check of the ledger (CL3 R28) fails, with a message that names the posting, when the value date of a posting is before the first business date. The check of the subledger (CL7 R24) fails, with a message that names the account, when a line names an account whose opening date is after the value date of the line's posting. Both still read the tables themselves, and not through the code that they check. With what they looked for before, every test that posts is held to the three rules of a value date: not after the booking date, which is a date of the history and not after the business date; not before the first business date; and not before the opening date of an account that the posting names. `Testing` gives a test nothing new for a date in the past. A test that needs one asks for a fresh test database with a first business date, and moves its business date on by closes (CL1 R30); what it opens and posts before a move has the dates of that day. No test posts a back-dated posting on the shared test database by any other way than a use case, and no test moves that database's business date. This adds to CL3 R28 and CL7 R24. | ADR 0008 points 28 to 30 and 50; CL roadmap, principle 8; CL1 R30; CL3 R28; CL7 R24 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **The local run.** The AppHost changes nothing, and a local bank whose database was made before CL4 needs no reset: no script is added. A local bank is in fast-forward, so its past is made by closing business dates (CL1), and a posting is back-dated by the field `valueDate`. | CL roadmap, closing demo, step 7; CL1 R34 | By hand |
| R18 | **Documents.** [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: a credit with a value date, the balance of an account on a value date as the books stand, and the same as the books stood at the close of a business date. [../guides/local-run.md](../guides/local-run.md) says how a local bank gets a past to back-date into. `docs/operator-routes.md` gets what R14 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **What a back-dated posting means for interest.** CL pays no interest. Once PE2 does, a back-dated posting changes the balance that interest was worked out from, and PE2 says what is booked for the difference, and how far back a value date may then lie (ADR 0008 point 31).
- **A balance below zero in the past.** A back-dated debit may leave the balance of a past value date below zero, though the account never showed less than zero on any day when it was looked at (R10). Nothing reports it.
- **What an operator may back-date.** An operator can give any posting any value date from the opening date of its accounts on, alone and with no second person (ADR 0007 point 19). A wrong value date is put right by a reversal and a new posting.
- **A posting does not say whether its caller gave a value date.** A request with none and a request with the booking date of the posting are one content (R4). A caller that sends today's business date as the value date, and comes again with it after a close, is told already posted; one that sends tomorrow's date by mistake is refused.
- **A close between the request and the booking.** A value date is held against the business date that the engine takes, not against the date that the caller saw. A caller that gives the business date of the moment as the value date, and is booked after a close, has made a back-dated posting of one day. A caller that gives none is booked and valued on the new date. Neither is refused.
- **The reason that is given is the first that holds.** A debit with a value date after the business date, from an account that does not hold the money, is refused `insufficientFunds`: `Core.Accounts` answers before the ledger is asked (CL7 R13).
- **One value date for a posting.** A transfer counts from the same day in both accounts, and it cannot be dated before the younger of the two was opened.
- **A reversal cannot choose its value date.** It counts from the day of the posting that it reverses, whenever it is booked (R11).
- **A balance is added up each time.** The balance on a value date is a sum over all the lines of the account, with the dates of each line's posting, and grows slower as the account's history grows. The core keeps no balance for a day (ADR 0008, "Alternatives considered"). PE2 may keep what it worked interest out from.
- **Two reads are two moments.** The read of R12 and the read of an account (CL7 R18) may give two figures for the business date, when a posting committed between them.
- **The read trusts the history.** As the books stood at a close, a sum leaves out the postings that were booked after it. That no posting gets a booking date that has closed is kept by the engine and the business date lock (ADR 0003 point 22), and looked for by the check of the ledger.
- **A business date before the account was opened.** As the books stood at the close of such a date, no value date is answered: one before the opening date is "before the opening", and one from it on is after that business date.
- **What a migrated account did before it was taken on.** An account that the legacy bank opened before the new core's first business date is older than the books. Its opening date is the business date on which it was taken on ([MG3](mg3-the-load-path-in-the-new-core.md) R15), and the core has no balance of it on an earlier day. The day on which it was first opened is on its take-on record, and decides nothing.
- **The statement of a day that has closed.** The new core was behind no port when CL4 was built. The new-core adapter gives a back-dated posting as an item at the end of the activity, with its booking date and its earlier value date ([MG1](mg1-the-new-core-as-the-second-backend.md) R11). So it is in the statement of the date on which it was booked, and no statement of a closed date changes.
- **No balance of a GL account by value date.** The ledger answers a GL account by booking date alone. A trial balance by value date is not built (CL roadmap, section 7, row 24).
- **A sum past fifteen digits.** A sum that a `Money` cannot hold fails as a fault (ADR 0004 point 9).

## Domain types

### In `Core.Ledger`

In `MyBank.Core.Ledger.Domain`, beside the types of CL3 and CL7. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| What a caller gives of a posting | What CL3 R11 lists, and a value date or none | R2. This changes the type of CL3. |
| The value date of a posting | A value date as asked, and the booking date | R2: the one given, and the booking date when none was given. |
| The reason about a value date | A value date as asked, the business date and the first business date | R3: `valueDateAfterBusinessDate` with the business date, `valueDateBeforeFirstBusinessDate` with the first business date, or none. None when no value date was asked. |
| The first reason to refuse a posting | The lines, the value date as asked, the two dates, and the GL accounts of the chart that the lines name | R3: the reasons of CL3 R14 in their order, with the reason about a value date after `unbalanced`. This changes the calculation of CL3. |
| The same content | What a caller gives of a posting, and a posting with its lines | R4: the kind and the lines as CL3 R15 says, and the value date: the one asked against the posting's, or with none asked the posting's value date against its booking date. This changes the calculation of CL3. |
| The reason of a refusal | The reasons of CL3, and the two of R3 | Written as the words of R3. |
| The sums of an account | The sum of the debit lines and the sum of the credit lines, in one currency | R7: neither is below zero. |

What taking the business date answers (CL1 R13), what the read of R7 answers, and the types of this table that a caller gives or is given are public types of `Core.Ledger`. The read itself reaches the database and is not domain code: it is tested against a database (ADR 0001 point 15).

### In `Core.Accounts`

In `MyBank.Core.Accounts.Domain`, beside the types of CL2 and CL7.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| What an account is to a posting | What CL7 lists, and the opening date | What R9 needs of an account. This changes the type of CL7. |
| The reason of a refusal | The reasons of CL7 R14, those of [CL5](cl5-holds-account-freezes-and-account-states.md) R7 among them, and `valueDateBeforeOpening` with an account number and an opening date | Written as these words (R9). |
| The reason to refuse an account posting | What was asked, with its value date or none, and each account that was found, with its balance | R9: the first reason that holds, in the order of R9, or none. This changes the calculation of CL7. |
| The balance on a value date | The sums of an account | R12: the credits less the debits, which may be below zero. |

The answers of the read of R12 are public types of `Core.Accounts`. The read reaches the database and is not domain code.

## Routes and wire shapes

CL4 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46), beside those of CL3 and CL7, which it adds to. The errors that every operator route shares are in CH2, "Routes and wire shapes".

A date is `yyyy-MM-dd`. An amount is the object of ADR 0006 point 55, and a balance carries its own sign (ADR 0006 point 56).

**The field `valueDate`.** Each of the four requests below is the one that CL3 or CL7 describes, with one field more.

| Field | Holds |
|---|---|
| `valueDate` | A string that may be left out: a date. The posting counts from this day. Left out, it counts from the business date on which it is booked. |

```
POST /operator/core/credits
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "postingReference": "OP-2026-12-25-credit-7",
    "accountNumber": "99-0001-0500007-000",
    "amount": { "amount": "50.00", "currency": "NZD" },
    "glAccountNumber": "1010-NZD",
    "valueDate": "2026-11-02",
    "narrative": "Paid in on the second, booked late"
  }
```

`POST /operator/core/debits` takes the field in the same way, and so do `POST /operator/core/transfers` and `POST /operator/core/postings`, each beside the fields that it has. `POST /operator/core/reversals` does not take it.

The results of the four routes are those of CL3 and CL7. A posting that was booked on `2026-11-04` with this value date answers:

```json
{ "outcome": "posted", "postingId": "31", "bookingDate": "2026-11-04", "valueDate": "2026-11-02" }
```

The same request again answers `alreadyPosted`, with the same three fields. The same request with another `valueDate`, or with none, answers `refused`, with `referenceUsed`.

The reasons of a refusal have three more.

| `reason` | Kind | Fields beside it | On |
|---|---|---|---|
| `valueDateAfterBusinessDate` | Bookkeeping | `businessDate`: the business date, which the value date is after. | A GL posting, a credit, a debit, a transfer |
| `valueDateBeforeFirstBusinessDate` | Bookkeeping | `firstBusinessDate`: the first business date of the core. | A GL posting |
| `valueDateBeforeOpening` | Business | `accountNumber`, and `openedDate`, the date on which that account was opened. | A credit, a debit, a transfer |

On the route of a GL posting a refusal has no `reasonKind`, as before:

```json
{ "outcome": "refused", "reason": "valueDateBeforeFirstBusinessDate", "firstBusinessDate": "2026-11-01" }
```

On the three routes of `Core.Accounts` it has:

```json
{ "outcome": "refused", "reasonKind": "bookkeeping", "reason": "valueDateAfterBusinessDate", "businessDate": "2026-11-04" }
```

```json
{ "outcome": "refused", "reasonKind": "business", "reason": "valueDateBeforeOpening", "accountNumber": "99-0001-0500007-000", "openedDate": "2026-11-01" }
```

A `valueDate` that is no date answers `400`, `invalidRequest`, with a `detail` that names the field.

**The balance of an account on a value date, as the books stand.**

```
GET /operator/core/accounts/99-0001-0500007-000/balances/2026-11-02
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0500007-000",
  "valueDate": "2026-11-02",
  "credits": { "amount": "550.00", "currency": "NZD" },
  "debits": { "amount": "0.00", "currency": "NZD" },
  "balance": { "amount": "550.00", "currency": "NZD" }
}
```

| Field | Holds |
|---|---|
| `valueDate` | The value date that was asked about. |
| `credits`, `debits` | The sum of the credit lines and of the debit lines of the account whose posting has a value date on or before `valueDate`. Neither is below zero. The lines of a reversal are among them, on the side that they are on. |
| `balance` | The credits less the debits: what the account held on that day, as the books stand now. It carries its own sign. |

| The read answers | The route answers |
|---|---|
| The sums and the balance | `200`, as above |
| Unknown account | `200`, `{ "outcome": "unknownAccount" }` |
| Before the opening | `200`, `{ "outcome": "valueDateBeforeOpening", "openedDate": "2026-11-01" }` |
| After the business date | `200`, `{ "outcome": "valueDateAfterBusinessDate", "businessDate": "2026-11-04" }`, with the business date |
| A value in the path that the rule does not read, or that is no date | `400`, `invalidRequest`, with a `detail` that names it |

**The balance of an account on a value date, as the books stood at the close of a business date.**

```
GET /operator/core/accounts/99-0001-0500007-000/balances/2026-11-02/closed-business-dates/2026-11-03
  Authorization: Bearer <the secret of an operator credential>
```

The result is the one above, with one field more: `"businessDate": "2026-11-03"`, the date at whose close the books stood so. In the example it has `credits` and `balance` of `500.00`: the credit of `50.00` was booked on `2026-11-04`, after that close.

| The read answers | The route answers |
|---|---|
| The sums and the balance | `200`, as above, with `businessDate` |
| Unknown account | `200`, `{ "outcome": "unknownAccount" }` |
| Before the opening | `200`, `{ "outcome": "valueDateBeforeOpening", "openedDate": "2026-11-01" }` |
| Unknown business date | `200`, `{ "outcome": "unknownBusinessDate" }` |
| Not closed | `200`, `{ "outcome": "notClosed", "businessDate": "2026-11-04" }`, with the business date |
| After the business date | `200`, `{ "outcome": "valueDateAfterBusinessDate", "businessDate": "2026-11-03" }`, with the date of the path |
| A value in the path that the rule does not read, or that is no date | `400`, `invalidRequest`, with a `detail` that names it |

## Test list

Tests are in these projects.

- `Core.Ledger.Tests`: the domain code, with no database; the engine, the use case of a GL posting and the read of R7, each against a database; and the route of a GL posting, with the table of `Core.Ledger` in the operator frame.
- `Core.Accounts.Tests`: the domain code, with no database; the account postings, the reversal and the read of R12, each against a database; and the operator routes, with the table of `Core.Accounts` in the operator frame.
- `Testing.Tests`: the two checks.
- `Hosts.Tests`, `Contract.Tests`, `Architecture.Tests`: what the hosts compose, that the contract tests pass as they did, and the references.

`SchemaApplicator.Tests` gets no test: CL4 adds no script and changes no model.

Unless a test says otherwise, it runs on the shared test database, whose business date is 2030-01-01, in fast-forward, and whose ledger currencies are NZD, USD, JPY and KWD (CL3 R27). That date is also its first business date, and no test moves it: there, every value date before 2030-01-01 is before the first business date, and every one after it is after the business date. A test opens GL accounts, customers and accounts of its own and makes posting references of its own, so it meets no other test. When it posted, it runs the check of the ledger, the check of the subledger and the check of the history after its own assertions (CL7 R24). **Cash**, **capital**, **deposits**, **an account** and **an account that holds 100.00** are what they are in the test lists of CL3 and CL7.

**A core in fast-forward** is a fresh test database whose first business date is 2027-03-01, with the ledger currency NZD, deposits and cash. Its **day 1** is 2027-03-01, its day 2 is 2027-03-02, and so on. **On day `n`** says that the test has moved the business date on to that day, by closes (CL1 R30). What a test does "on day 2" it does after the first close and before the second, so it has the business date 2027-03-02. "A start alone" is what it is in the test list of CL1. A test of the engine that gives a line an account of its own making does so on a core in fast-forward, and runs the check of the ledger alone (CL7 R24).

### R2, R3 The value date of a posting, and its two reasons

Domain code, with no database:

- **The value date of a posting.** Asked 2027-03-02 and booked on 2027-03-04, it is 2027-03-02. Asked none, it is 2027-03-04.
- **The reason about a value date**, with the business date 2027-03-04 and the first business date 2027-03-01: none for 2027-03-01, for 2027-03-02 and for 2027-03-04, and none when no value date is asked. 2027-03-05 gives `valueDateAfterBusinessDate`, with 2027-03-04. 2027-02-28 gives `valueDateBeforeFirstBusinessDate`, with 2027-03-01.
- **The order.** One line and a value date after the business date give `tooFewLines`. Two lines that do not balance and such a value date give `unbalanced`. Two lines that balance, one of them against a GL account that the chart does not have, and such a value date give `valueDateAfterBusinessDate`.
- The words of the two reasons are read back to their values.

Through the engine, in `Core.Ledger.Tests`:

- **The business date as the value date.** A posting of debit cash 100.00 and credit capital 100.00 with the value date 2030-01-01 answers posted, with the dates 2030-01-01 and 2030-01-01. Its row is what the row of a posting with no value date is.
- **Refused**, each leaving no row: the value date 2030-01-02, `valueDateAfterBusinessDate`, with 2030-01-01; the value date 2029-12-31, `valueDateBeforeFirstBusinessDate`, with 2030-01-01.
- **A refusal uses no reference up.** After a refusal for the value date 2030-01-02, the same reference with the value date 2030-01-01 is posted.
- **Back-dated.** On a core in fast-forward, on day 4, a posting with the value date 2027-03-02 answers posted, with the booking date 2027-03-04 and the value date 2027-03-02, and its row holds both. One with the value date 2027-03-01, the first business date, is posted. One with 2027-02-28 is refused, with 2027-03-01, and one with 2027-03-05 is refused, with 2027-03-04.
- **The booking date is the engine's.** On a core in fast-forward, on day 2, a posting with the value date 2027-03-01 has the booking date 2027-03-02.
- **Not taking business.** On a core in fast-forward, after a start alone, a posting with the value date 2027-03-02 answers not taking business, `closing`, and not `valueDateAfterBusinessDate`.
- **Taking the business date.** On a core in fast-forward, on day 3, taking the business date answers taken, with 2027-03-03 and the first business date 2027-03-01.
- What a caller gives of a posting has one date, the value date, and none that is a booking date; reversing is given no date: read by reflection. This takes the place of the test of CL3 that posting and reversing have no parameter that is a date.

### R4 A repeat, and the value date

Domain code, with no database:

- **The same content.** The same kind and lines, asked with 2027-03-02, against a posting with the value date 2027-03-02 and the booking date 2027-03-04, are the same. Asked with 2027-03-03, or with none, they are not. Asked with none against a posting whose two dates are 2027-03-01, they are the same, and so they are asked with 2027-03-01. Asked with 2027-03-02 against that posting, they are not.

Through the engine, on a core in fast-forward:

- **A back-dated posting, again.** On day 4 a posting is made with the value date 2027-03-02. The same again, with that value date, answers already posted, with its id and its two dates. With the value date 2027-03-03, and with none, it is refused `referenceUsed`, with the id of the posting, and nothing is written.
- **On a later day, with none.** A posting is made on day 1 with no value date. On day 2 the same with none answers already posted, with the dates 2027-03-01 and 2027-03-01. So does the same with the value date 2027-03-01. With the value date 2027-03-02 it is refused `referenceUsed`.
- **The business date, and none.** On day 2 a posting is made with the value date 2027-03-02. The same with none answers already posted.
- **Before the value date is looked at.** Under the reference of a posting, the same lines with the value date 2027-03-09 are refused `referenceUsed`, and not `valueDateAfterBusinessDate`.
- **While the date is closing.** After a posting with a value date and a start alone: the same again answers already posted, and with another value date `referenceUsed`.
- **Two at once, two value dates.** On day 3, two GL postings under one reference with the same lines and the value dates 2027-03-01 and 2027-03-02, begun together and held by the test until both have read that no posting holds the reference: one answers posted, the other is refused `referenceUsed`, and the posting has the value date of the one that was posted.
- The repeat of a reversal is answered as before: its content is the posting that it names.

### R5, R6 A back-dated posting, and the use case of a GL posting

On a core in fast-forward:

- **Nothing earlier changes.** On day 1 a posting moves 100.00 from capital to cash. On day 3 a posting moves 40.00 more, with the value date 2027-03-01. The first posting is read as it was before. The second has a higher id, the booking date 2027-03-03 and the value date 2027-03-01.
- **A GL account is read by booking date.** After the two postings, cash has 140.00 as the books stand, and 100.00 at the close of 2027-03-01 and at the close of 2027-03-02. On day 4 it has 140.00 at the close of 2027-03-03, and still 100.00 at the close of 2027-03-01.
- **A line of an account.** With accounts of the test's own making: the account 7001 is given a line on day 1, and on day 3 a line of a posting with the value date 2027-03-01. The read of its lines gives the two in the order of the line numbers 1 and 2, the second with the booking date 2027-03-03 and the value date 2027-03-01.
- **The use case.** A GL posting with a value date answers posted, and one entry of level `Information` names the posting id, the booking date and the value date. With the value date 2027-02-28 it is refused `valueDateBeforeFirstBusinessDate`, and one entry of level `Information` names the reference and the reason. With no value date it does what it did.

### R7 The sums of an account up to a value date

In `Core.Ledger.Tests`, on a core in fast-forward, with lines that the test gives the engine for the accounts 7001 and 7002. The story: on day 1 a credit of 100.00 for 7001; on day 3 a debit of 30.00 for 7001 and a credit of 5.00 for 7002; on day 4 a credit of 50.00 for 7001 with the value date 2027-03-02.

- **As the books stand**, on day 4, for 7001 in NZD: up to 2027-03-01 the credits are 100.00 and the debits 0.00; up to 2027-03-02 they are 150.00 and 0.00; up to 2027-03-03 and up to 2027-03-04 they are 150.00 and 30.00. No line of 7002 is in any of them.
- **At a close.** At the close of 2027-03-03: up to 2027-03-01 and up to 2027-03-02 the credits are 100.00 and the debits 0.00; up to 2027-03-03 they are 100.00 and 30.00. At the close of 2027-03-01, up to 2027-03-01: 100.00 and 0.00.
- **The answers about a date.** Up to 2027-03-05 as the books stand: after the business date, with 2027-03-04. Up to 2027-03-04 at the close of 2027-03-03: after the business date, with 2027-03-03. At the close of 2027-03-04, the business date: not closed, with that date. At the close of 2027-02-28 and of 2027-03-09: unknown business date.
- **It never changes.** The test keeps what the read gives at the close of each of the first three days, up to each day to that close. On day 5 it reverses the posting of day 4, and gives 7001 a debit of 10.00 with the value date 2027-03-01. Each of the answers that it kept is given again, the same. At the close of 2027-03-04, up to 2027-03-02, the credits are 150.00 and the debits 0.00. As the books stand, up to 2027-03-02, they are 150.00 and 60.00.
- **No line.** An account id that no line names has two sums of 0.00 in NZD, and in JPY of 0.
- A fresh database with no first business date gives two sums of zero for any account and any value date, as the books stand.
- **A fault.** Asked for 7001 in USD, the read throws.
- **The read does not wait.** While a posting that names 7001 is held open by the test after it was written, the read answers at once, without that posting.

### R8, R9 An account posting with a value date

Domain code, with no database:

- **The first reason.** For a transfer with a value date before the opening date of both accounts: an account that is not there, whatever else is wrong; then the same account twice; then the currency of the first account, and of the second; then `valueDateBeforeOpening` with the first account and its opening date; with a value date before the opening date of the second alone, the second and its opening date; and only then the money that the first does not hold. A value date that is the opening date gives no reason, and neither does none.
- The word of the reason is read back to its value.

Against a database:

- **The business date as the value date.** A credit of 500.00 with the value date 2030-01-01 answers posted, with the dates 2030-01-01 and 2030-01-01, and is what a credit with no value date is.
- **Refused on the shared database**, each leaving no posting and the balance row as it was: a credit with the value date 2029-12-31, for a reason of the bank's business, `valueDateBeforeOpening`, with the account number and 2030-01-01, and not for the ledger's reason; a credit with the value date 2030-01-02, for a reason of bookkeeping, `valueDateAfterBusinessDate`, with 2030-01-01.
- **A back-dated credit.** On a core in fast-forward an account is opened and credited with 100.00 on day 1. On day 4 a credit of 50.00 with the value date 2027-03-02 answers posted, with the booking date 2027-03-04 and the value date 2027-03-02. Its line that names the account has the line number 2, and the balance row holds 150.00 and 2. The credit of day 1 is read as it was.
- **The opening date.** An account is opened on day 2. On day 4 a credit with the value date 2027-03-02 is posted. One with the value date 2027-03-01 is refused `valueDateBeforeOpening`, with the account number and 2027-03-02, though the core had that day.
- **A debit.** From an account that was opened on day 2 and holds 100.00, on day 4, a debit of 30.00 with the value date 2027-03-01 is refused `valueDateBeforeOpening`, and one with the value date 2027-03-03 is posted.
- **A transfer.** The first account is opened on day 1 and holds 100.00, and the second is opened on day 3. On day 4 a transfer of 40.00 with the value date 2027-03-02 is refused `valueDateBeforeOpening`, with the number of the second account and 2027-03-03. With the value date 2027-03-03 it is posted: one posting, whose two lines have the booking date 2027-03-04 and the value date 2027-03-03. Between two accounts that were both opened on day 3, a transfer with the value date 2027-03-02 names the first.
- **The order.** USD to an account in NZD with a value date before its opening date is `wrongCurrency`. A debit of more than the account holds with a value date before its opening date is `valueDateBeforeOpening`, and so is one from an account that is closed, frozen or dormant ([CL5](cl5-holds-account-freezes-and-account-states.md) R7). A credit to an account that is not there with such a value date is `unknownAccount`. A debit of more than the account holds with a value date after the business date is `insufficientFunds`, and one that the account covers is refused for the reason of bookkeeping, `valueDateAfterBusinessDate`.
- **A refusal uses nothing up.** After a refusal for a value date before the opening date, the same reference with the opening date is posted, and its line has the next line number.
- **A repeat.** On a core in fast-forward, on day 4, a credit with the value date 2027-03-02 that is asked for again answers already posted, and the balance row is as the first left it. The same with no value date, and with the value date 2027-03-03, is refused for a reason of bookkeeping, `referenceUsed`, and moves nothing. A credit of day 1 with no value date, asked for again on day 4 with none, answers already posted.
- **Under the reference of a posting.** A credit with a value date before the opening date, under the reference of a posting, is `referenceUsed` and not `valueDateBeforeOpening`.
- After a start alone a credit with a value date gives "try again later".
- A credit, a debit and a transfer each have one parameter that is a date, the value date, and still none that is a posting kind, an account id or a line number; a reversal has none that is a date: read by reflection. This changes the test of CL7 that a credit has no parameter that is a date.

### R10 A back-dated debit

On a core in fast-forward:

- **Checked against now, and taken.** An account is opened on day 1 and credited with 100.00 on day 3. On day 4 a debit of 80.00 with the value date 2027-03-02 is posted, and the balance row holds 20.00. The balance on 2027-03-02 is -80.00, and on 2027-03-03 it is 20.00 (R12).
- **Checked against now, and refused.** An account is credited with 100.00 on day 1 and debited with 100.00 on day 2. On day 3 a debit of 50.00 with the value date 2027-03-01 is refused `insufficientFunds`, with the available balance 0.00, though the balance on 2027-03-01 is 100.00.
- **A back-dated credit counts at once.** An account that holds nothing is credited on day 3 with 100.00, with the value date 2027-03-01. A debit of 100.00 is then posted.
- **A transfer.** Two accounts are opened on day 1, and the first is credited with 100.00 on day 3. On day 4 a transfer of 120.00 from the first to the second, with the value date 2027-03-02, is refused `insufficientFunds`, with 100.00. One of 80.00 with that value date is posted: the balance of the first on 2027-03-02 is -80.00, and that of the second is 80.00 (R12).

### R11 A reversal, and value dates

On a core in fast-forward:

- **A back-dated credit, reversed.** An account is credited with 100.00 on day 1, and on day 4 with 50.00, with the value date 2027-03-02. On day 5 the second credit is reversed. The reversal has the booking date 2027-03-05 and the value date 2027-03-02, and its line that names the account has the line number 3. The balance row holds 100.00 and 3. As the books stand, the balance on each of 2027-03-01 to 2027-03-05 is 100.00. As the books stood at the close of 2027-03-04, the balance on 2027-03-02 is 150.00. As they stood at the close of 2027-03-03 it is 100.00.
- **Reversed on the day it was booked.** A credit of day 4 with the value date 2027-03-02 is reversed on day 4: both postings have the value date 2027-03-02, and the balance on every value date is what it was before the credit.
- **An ordinary posting, reversed later.** A credit of 100.00 of day 1 is reversed on day 3. As the books stand the balance on 2027-03-01 is 0.00. As the books stood at the close of 2027-03-02 it is 100.00.
- **Below zero in the past.** An account is credited with 100.00 on day 1 and debited with 80.00 on day 2. The credit is reversed on day 3. As the books stand the balance on 2027-03-01 is 0.00, and on 2027-03-02 and on 2027-03-03 it is -80.00.
- **A GL posting.** A GL posting of day 3 with the value date 2027-03-01 is reversed on day 4 by the same use case: the reversal has the value date 2027-03-01, and no balance row is touched.

### R12 The balance of an account on a value date

Domain code, with no database: credits of 150.00 and debits of 30.00 give 120.00; credits of 0.00 and debits of 80.00 give -80.00; two sums of 0.00 give 0.00.

Against a database, on a core in fast-forward. The story: an account is opened on day 1 and credited with 100.00; on day 3 it is debited with 30.00; on day 4 it is credited with 50.00, with the value date 2027-03-02.

- **As the books stand**, on day 4: on 2027-03-01 the credits are 100.00, the debits 0.00 and the balance 100.00; on 2027-03-02 the balance is 150.00; on 2027-03-03 the credits are 150.00, the debits 30.00 and the balance 120.00; on 2027-03-04 the balance is 120.00, which is the balance that the read of the account gives.
- **At a close.** As the books stood at the close of 2027-03-03: 100.00 on 2027-03-01 and on 2027-03-02, and 70.00 on 2027-03-03. At the close of 2027-03-02: 100.00 on 2027-03-02. On day 5, at the close of 2027-03-04: 150.00 on 2027-03-02, and 120.00 on 2027-03-03 and on 2027-03-04. Each answer with a business date names it.
- **It never changes.** The test keeps the answers at the close of 2027-03-03. On day 5 it reverses the credit of day 4 and debits the account with 10.00, with the value date 2027-03-01. The answers at the close of 2027-03-03 are given again, the same. As the books stand the balance on 2027-03-01 is 90.00.
- **Before the opening.** An account is opened on day 2. On day 4, the balance on 2027-03-01 answers before the opening, with 2027-03-02. On 2027-03-02, on 2027-03-03 and on 2027-03-04 the credits, the debits and the balance are 0.00.
- **After the business date.** On day 4 the balance on 2027-03-05 answers after the business date, with 2027-03-04. At the close of 2027-03-02, the balance on 2027-03-03 answers after the business date, with 2027-03-02.
- **The business date that is named.** On day 4: at the close of 2027-03-04, not closed, with that date; at the close of 2027-03-09 and of 2027-02-28, unknown business date. For the account that was opened on day 2, at the close of 2027-03-01: the balance on 2027-03-01 answers before the opening, and the balance on 2027-03-02 answers after the business date, with 2027-03-01.
- **The order.** An account number that the rule reads and no account has answers unknown account, whatever the dates. A value date before the opening date answers before the opening, also with a business date that the core has not had.
- **Other currencies.** An account in USD that holds 250.00 has that balance on the business date, in USD. One in JPY that holds 100 has 100.
- **The read does not wait.** While a credit to the account is held open by the test after its posting was written, the read answers at once, with the balance as it was before the credit.
- After a start alone the read answers as before.

### R13 What is logged

- A credit with a value date logs one entry of level `Information`, with `credit`, the posting id, the reference, the account number, the booking date, the value date and who asked, and without the amount and the narrative. So does a credit with none, whose two dates are one.
- A reversal of a back-dated credit logs one entry with the booking date and the value date of the reversal.
- A refusal with `valueDateBeforeOpening`, and one with `valueDateAfterBusinessDate`, each log one entry of level `Information`, with the reference and the reason.
- The two reads log nothing.

### R14 The operator routes

In `Core.Ledger.Tests`, with the table of `Core.Ledger` in the operator frame:

- `POST /operator/core/postings` with `valueDate` `2030-01-01` answers `posted`, with `bookingDate` and `valueDate` of that day, and then `alreadyPosted`, also with no `valueDate`. With `2030-01-02` it answers `refused`, `valueDateAfterBusinessDate`, with `businessDate`. With `2029-12-31` it answers `refused`, `valueDateBeforeFirstBusinessDate`, with `firstBusinessDate`. Neither has `reasonKind`.
- On a core in fast-forward, on day 3, it answers `posted` with `valueDate` `2027-03-01`, and for the same reference with `2027-03-02` it answers `refused`, `referenceUsed`.
- It answers `400`, and writes nothing, for a `valueDate` of `2030-1-1`, of `2030-02-30`, of `01/01/2030`, of the empty text, and of a JSON number.
- The table of `Core.Ledger` holds eleven routes, and from CL6 on thirteen.

In `Core.Accounts.Tests`, with the table of `Core.Accounts` in the operator frame, on the shared test database unless the test needs a core in fast-forward:

- `POST /operator/core/credits`, `POST /operator/core/debits` and `POST /operator/core/transfers` each answer `posted` with `valueDate` `2030-01-01`; `refused`, with `reasonKind` `bookkeeping`, `valueDateAfterBusinessDate` and `businessDate`, for `2030-01-02`; and `refused`, with `reasonKind` `business`, `valueDateBeforeOpening`, `accountNumber` and `openedDate`, for `2029-12-31`.
- On a core in fast-forward, on day 4, a credit with `valueDate` `2027-03-02` answers `posted`, with `bookingDate` `2027-03-04` and `valueDate` `2027-03-02`; the same again answers `alreadyPosted`; and the same with no `valueDate` answers `refused`, `bookkeeping`, `referenceUsed`.
- Each of the three answers `400`, and writes nothing, for a `valueDate` of `2030-1-1` and of `2030-02-30`. The test of CL7 that each answers `400` for a body with a field `valueDate` goes.
- `POST /operator/core/reversals` answers `400` for a body with a field `valueDate`. The reversal of a back-dated credit answers `posted`, with the business date as `bookingDate` and the `valueDate` of the credit.
- `GET /operator/core/accounts/{accountNumber}/balances/{valueDate}` gives `found` with `accountNumber`, `valueDate`, `credits`, `debits` and `balance`, and no `businessDate`; a balance below zero with a minus sign; `unknownAccount` for the number of the test's account with the suffix `001`; `valueDateBeforeOpening` with `openedDate`; and `valueDateAfterBusinessDate` with `businessDate`. It answers `400` for `balances/2030-1-1`, for `balances/2030-02-30`, for an account number with a digit of its base changed, and for `balances/2030-01-01?asAt=2030-01-01`.
- `GET /operator/core/accounts/{accountNumber}/balances/{valueDate}/closed-business-dates/{businessDate}`, on a core in fast-forward on day 4, gives `found` with `businessDate` beside the five fields; `notClosed` with `businessDate` for `2027-03-04`; `unknownBusinessDate` for `2027-03-09`; `valueDateAfterBusinessDate` with `businessDate` `2027-03-02` for the value date `2027-03-03` at the close of `2027-03-02`; and `valueDateBeforeOpening`. It answers `400` for `closed-business-dates/2027-3-1`.
- On a database with no first business date each of the two `GET` routes answers `unknownAccount`.
- With no good credential each answers `401`.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`. The table of `Core.Accounts` holds eleven routes, and from [CL5](cl5-holds-account-freezes-and-account-states.md) on seventeen, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on nineteen.

### R15 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. NZD is kept, and a settlement account and customer deposits are opened. A customer and an account are opened, and the account is credited with 500.00. The date is closed three times by close requests, with `Core__Eod__Interval` of `00:00:01`. A credit of 50.00 with `valueDate` `2027-03-02` answers `posted`, with `bookingDate` `2027-03-04` and `valueDate` `2027-03-02`. The balance of the account is 550.00. Its balance on 2027-03-01 is 500.00, and on each of 2027-03-02, 2027-03-03 and 2027-03-04 it is 550.00. As the books stood at the close of 2027-03-03, it is 500.00 on each of the first three days. The lines of the account are two credits, the second with the two dates of the credit. A credit with `valueDate` `2027-03-05` and one with `2027-02-28` are each `refused`, with their reasons, and move nothing. The balance of customer deposits at the close of 2027-03-03 is 500.00, and as the books stand it is 550.00.
- **The hosts stop and start.** Both hosts are stopped and started on the same database: each of those balances is as it was.
- `/health` of both hosts is what it was before CL4.
- At the contract's address each of the two new paths answers `404` with no body, and `bank-worker` serves neither.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Accounts`, `Core.Ledger` and their references keep the allow-list (SK1 R7), their domain code keeps SK4, and the code of `Core.Accounts` names no table of the ledger (CH2 R14 and R15).

### R16 The checks

In `Testing.Tests`:

- **The checks pass** on a core in fast-forward with a back-dated credit, a back-dated debit that left a past balance below zero, a back-dated transfer, a back-dated GL posting whose value date is the first business date, and the reversal of a back-dated posting on a later day.
- **The check of the ledger finds what is wrong.** On a fresh database whose rows the test wrote itself, as the owner login: a posting with a value date before the first business date fails it, with a message that names the posting.
- **The check of the subledger finds what is wrong.** On a fresh database whose rows the test wrote itself: a line that names an account, of a posting whose value date is the day before the opening date of that account, fails it, with a message that names the account. The same line with the opening date as the value date passes.

### R17, R18

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running. The requests are those of "Routes and wire shapes", and of CL1, CL3, CL2 and CL7.

1. `dotnet run --project src/AppHost -- --reset` starts the bank on an empty database. The first business date `2026-11-01` is set, in fast-forward, the chart of CL3 R29 is made, and the two customers and the three accounts of CL2 R19 are opened. `99-0001-0500007-000` is credited with `500.00` from `1010-NZD`.
2. The business date is closed three times (CL1), and reads `2026-11-04`.
3. `99-0001-0500007-000` is credited with `50.00` from `1010-NZD`, with `valueDate` `2026-11-02`. It answers `posted`, with `bookingDate` `2026-11-04` and `valueDate` `2026-11-02`. The read of the account gives the balance `550.00`. The read of its lines gives two, the second with both dates.
4. The balance of the account on `2026-11-01` is `500.00`, and on each of `2026-11-02`, `2026-11-03` and `2026-11-04` it is `550.00`. As the books stood at the close of `2026-11-03`, it is `500.00` on each of the first three days. At the close of `2026-11-04` the read answers `notClosed`, and at the close of `2026-10-31` `unknownBusinessDate`. The balance on `2026-11-05` answers `valueDateAfterBusinessDate`, and on `2026-10-31` `valueDateBeforeOpening`.
5. The credit of step 3, sent again, answers `alreadyPosted`. Sent with no `valueDate`, and with `2026-11-03`, it answers `refused`, `bookkeeping`, `referenceUsed`.
6. Each of these answers `refused` with its reason, and every balance stays as it was: a credit with `valueDate` `2026-11-05`, `bookkeeping`, `valueDateAfterBusinessDate`; a credit with `2026-10-31`, `business`, `valueDateBeforeOpening`, with `openedDate` `2026-11-01`; and a GL posting from `3010-NZD` to `1010-NZD` with `2026-10-31`, `valueDateBeforeFirstBusinessDate`. A credit with `valueDate` `2026-11-31` answers `400`.
7. A fourth account is opened, for the second customer. A credit to it with `valueDate` `2026-11-03` answers `refused`, `business`, `valueDateBeforeOpening`, with `openedDate` `2026-11-04`.
8. A debit of `600.00` from `99-0001-0500007-000` against `1010-NZD`, with `valueDate` `2026-11-01`, answers `refused`, `business`, `insufficientFunds`, with `550.00`. A debit of `120.00` with that value date answers `posted`. The balance of the account is `430.00`, on `2026-11-01` it is `380.00`, and on `2026-11-02` it is `430.00`.
9. `99-0001-0500023-000` is credited with `100.00`, with no `valueDate`, and then debited with `80.00`, with `valueDate` `2026-11-02`. Both answer `posted`. Its balance is `20.00`, and on `2026-11-02` it is `-80.00`.
10. The balance of `2010-NZD` at the close of `2026-11-03` is `500.00`, as it was before step 3, and as the books stand it is `450.00`.
11. The business date is closed, and reads `2026-11-05`. The credit of step 3 is reversed. The reversal has `bookingDate` `2026-11-05` and `valueDate` `2026-11-02`. The balance of `99-0001-0500007-000` is `380.00` on each day from `2026-11-01` to `2026-11-05`. As the books stood at the close of `2026-11-04`, it is `430.00` on `2026-11-02`, and at the close of `2026-11-03` it is still `500.00`.
12. The AppHost is stopped and started without `--reset`. Each of those balances is as it was.
13. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds after every commit, and the tests of the parts that a commit changes pass after every commit but a red one. No step changes anything under `database/schema/`, under `legacy/` or under `docs/contracts/`.

1. **A value date on a posting, and what is refused for it** (R2, R3, R5 for the engine). What a caller gives of a posting gets the value date, and taking the business date gives the first business date. The red commit has the value date in what a caller gives, and an engine that does not look at it: its tests fail because a back-dated posting has the business date as its value date, and a value date after the business date is posted. Red, then green.
2. **A repeat, and the value date** (R4). Red, then green.
3. **The checks of the tests, with the two rules of a value date** (R16). Their tests write their own rows. Red, then green.
4. **A GL posting with a value date** (R6, and R13 for it). Red, then green.
5. **A credit, a debit and a transfer with a value date** (R8 to R10, and R13 for them), with the tests of a reversal among back-dated postings (R11), which need no code of their own: they fail in the red commit because no account posting is back-dated yet. Red, then green.
6. **The sums of an account up to a value date, in the ledger** (R7). Red, then green.
7. **The balance of an account on a value date** (R12). The tests of R10 and R11 that read a balance on a value date are completed here. Red, then green.
8. **The operator routes: the field `valueDate`, and the two reads** (R14). The tables, and `docs/operator-routes.md`. Red, then green.
9. **The hosts compose the two reads** (R15). The red commit has the tests of `Hosts.Tests`, which fail because the routes of step 8 find nothing to call in `bank-api`.
10. **Wiring: how to work** (R17, R18). The guides, and the thirteen steps shown by hand.

Packages used: none that the projects do not have.

CL4 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | A new row: "Opening date". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, rows 20 and 21: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec changes. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Point 16: what the content compares of a value date, and that a request with none and a request with the booking date of the posting are one content (R4). Points 28 to 30 and 47: the words of the ledger's two reasons, what each carries, and their place in the order; the engine has the first business date from taking the business date (R2, R3). Points 30 and 48: `valueDateBeforeOpening`, its place in the order, and that a posting to an account never gets the ledger's reason about the first business date (R9). Point 33, as built: no second check against the balance of the value date (R10). Points 34 and 35: the ledger gives the sums of an account up to a value date in the two forms, `Core.Accounts` gives the balance, and which value dates and which business dates are answered (R7, R12). Point 50: what the two checks look for of a value date (R16). Point 52: CL4 has built the past. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 22: the rules of a value date are in ADR 0008 and are built by this spec; a value date is held against the business date that the engine took, in the posting's transaction (R3). Point 23: taking the business date gives the first business date with the business date (R3). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 18: the two reasons of bookkeeping that CL4 adds (R3). Point 19: the opening date is `Core.Accounts`' to hold a value date against (R9). Point 20: the ledger's read of the sums of one account, and the two reads over many accounts that are named for PE2 (R7). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31: the value date is part of the content by which a posting route tells a repeat (R14). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, rows 20 and 21, as decided. The tracking table. "Current work". |
| Step 1 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL3 R11, R13, R14 and R17, "Domain types" and the test list: the value date as asked, its two reasons, and what is written. CL1 R13: taking the business date gives the first business date (R2, R3). |
| Step 2 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | R15: the value date is content (R4). |
| Step 3 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | CL3 R28 and CL7 R24: what each check looks for of a value date (R16). |
| Step 4 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | R20 and R23: a GL posting is given a value date, and its entry names it (R6, R13). |
| Step 5 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | R11, R13, R14 and R20, "Domain types" and the test list: the value date of an account posting, `valueDateBeforeOpening` and its place, and the entries (R8, R9, R13). |
| Step 7 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md) | CL7 R8 and R18: the kept balance is no longer the only balance of an account that the core answers. CL2 R11: what decides by the opening date (R9, R12). |
| Step 8 | [../operator-routes.md](../operator-routes.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The two new routes of R14, each with its `curl` request, and the rows of the four routes that take a value date. CL3 R25 and CL7 R21, with "Routes and wire shapes" and the test lists: the field `valueDate`, and the three reasons. CL2 R16 and CL1 R25: the table of `Core.Accounts` holds eleven routes. |
| Step 9 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R27: what the hosts compose from CL4 on (R15). |
| Step 10 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R18 lists. |
| When CL4 lands | [../glossary.md](../glossary.md) | The rows "Value date", "Back-dated posting", "Balance", "Kept balance", "Booking date" and "Posting reference", as built. |
| When CL4 lands | [../overview.md](../overview.md) | Section 4.4: the row of the ledger that leaves the value date in the past to CL4 names this spec. |
| When CL4 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. |
