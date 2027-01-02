---
title: "MG3: The load path in the new core"
status: accepted
language: en
created: 2026-12-31
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/operator-routes.md
  - docs/roadmaps/mg-migration.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/guides/using-the-bank.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/co2-the-change-of-backend.md
---

# MG3: The load path in the new core

The fifth item of the [MG roadmap](../roadmaps/mg-migration.md), and the first of MG that changes the core projects. It builds what [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) gives it in point 47: points 9 to 12, 17 to 22, 25 to 29, 33 and 35 to 38. It stands on [MG2](mg2-data-profiling-and-the-mapping-spec.md) R34 for what a mapping asks of the new core, and on [MG1](mg1-the-new-core-as-the-second-backend.md) R11 and R14 for what an opening posting is to the new-core adapter. It relies on [CL2](cl2-customers-and-accounts.md) for customers, accounts and their numbers; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the chart, the posting engine and the posting kind; on [CL7](cl7-postings-to-an-account.md) for the balance row, line numbers and the reversal; on [CL5](cl5-holds-account-freezes-and-account-states.md) for holds and account freezes; on [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) for the comparison of the subledger with the GL; on [PE1](pe1-products.md) for products; on [PE2](pe2-accrual-and-interest-payment.md) and [PE6](pe6-interest-after-a-back-dated-posting.md) for the interest row, the accrued interest and the comparison of interest; and on [PE5](pe5-dormancy-and-other-end-of-day-rules.md) for the date since which an account is unused.

This spec was written on 2026-12-31, when MG2 had landed, and was accepted on that day.

## Summary

Until now every customer and every account of the new core was opened in it, with a number that it issued, no money and no past. MG3 gives the new core a second way to get one: it **takes on** a customer or an account that was kept elsewhere, with the number that it had and with what it brings. The new core does not know where that was. It is built and tested in the core projects, with no package, no migration tool and no Fineract.

It adds:

- two schema scripts. One is `Core.Accounts`', with the take-on record of a customer and that of an account. The other is `Core.Interest`', with the opening accrued interest of an account;
- in `Core.Ledger`: the posting kind `opening`, the fifth; a batch number; the posting references of a taking on; and the use case that makes the opening posting of a GL account that no account stands under, against a migration transit account;
- in `Core.Accounts`: which numbers the core does not issue; taking on customers, a page at a time; the operation that takes on the accounts of a page in its caller's transaction, each with its row, its balance row, its take-on record, its opening posting, the holds and the account freeze that it brings, and the date since which it is unused; and the comparison of the subledger with the GL, which counts that date from the take-on record;
- in `Core.Interest`: the use case that a load calls for a page of accounts, which adds the opening accrued interest of each account, its interest row, and one posting of the kind `accrual` for the page; the accrued interest of an account, which starts from that record; and the comparison of interest, which counts it;
- in `Backends.NewCore`: an opening posting to an account as a movement of the kind `ordinary`;
- three operator routes that say more, and four that refuse a request id of a taking on. No route takes anything on;
- in `Testing`: a customer, an account and a small bank that a test has taken on, and what the four checks of the books hold of a taking on.

It adds no project, no setting, no health check, no metric and no step of EOD, and nothing under `docs/contracts/`. When MG3 has landed, the repository has these new files:

```
database/schema/
  0031_taken_on.sql
  0032_opening_accrued_interest.sql
```

It leaves these to later items:

- the load: reading a package, the order of its pages, what it does with a refusal, the name under which it asks, and how it knows the migration transit account of each currency (MG5). R7 and R24 say what the core is given;
- that a batch was begun, that a batch number loads once, and the same batch number with another package ([MG5](mg5-load-and-the-migration-reconciliation.md) R9 to R12, which has built it in `Core.Ledger`; ADR 0010 points 42 to 45). The core is given a batch number and keeps it on what it takes on (R5). It does not know whether a batch is whole;
- on which business date a batch is loaded, and the first business date of a core that is loaded (MG5, MG7; ADR 0010 points 13 to 16). R6 gives the core's own part: it takes nothing on as at another day than the day before its business date;
- the reads of a loaded core that the migration reconciliation needs, such as what a batch took on ([MG5](mg5-load-and-the-migration-reconciliation.md) R22 to R24, which has built them; the reconciliation counts and adds up what they give). The take-on records hold the batch number so that they can be made;
- the tax data of a customer that was taken on: the load sets it by the use case of PE4 R13, which needs nothing new (MG5; MG2 R23 and R34);
- the files of a package and the names of their members, which [MG9](mg9-transform-and-package.md) has built (its R9 to R14). R13, R14 and R21 are the words that a package has to be able to say, and it says each of them: a customer and an account are each one record whole;
- what a load costs, and what the first close of a loaded core costs (MG5; MG roadmap, section 7, row 31);
- a feed that is carried over a change of backend, and the intake position that stands after an opening posting (CO2). R28 says what MG3 leaves for it;
- holding a close back while a batch is loaded in part (CO3; ADR 0010, "What is left open");
- a second batch, a migration transit account for each batch, and a customer whom two batches bring (CX2 to CX4). R13 answers a customer that is there as taken on already, and nothing else is built for it;
- taking an opening posting back: not planned (ADR 0010, "What is left open"). R10 says what is done about a wrong one.

### The choices the roadmap left

This spec decides what rows 15, 18, 19 and 21 of section 7 of the MG roadmap left to it, with the core's part of row 23, and the rest of the bullets of its item MG3.

| Choice | Decided | Rule |
|---|---|---|
| Where the load path is (item MG3; ADR 0010 point 11) | An account is taken on in one module transaction that three core projects write in. `Core.Interest` has the use case that a load calls, because the opening accrued interest is its record and it is the highest of the three (PE2 R1). `Core.Accounts` has the operation that writes the account and makes its opening posting, in the transaction of its caller, as a bank posting is made (PE2 R11). `Core.Ledger` has the use case for a GL account, which names no account (ADR 0001 point 19). | R9, R19, R24 |
| The posting kind (row 15; ADR 0010 point 19) | `opening`. Only the two ways in of this spec give it. | R4 |
| The migration transit account (item MG3; MG2 R32) | The caller names it, for each currency, as the caller of a credit names its other side (CL7 R15). Nothing in the chart says which GL account is one, and the ledger asks only that it is in the currency and has no accounts under it. In the chart of a core that is loaded it is `1090-<CUR>`, `Migration transit (<CUR>)`, an asset. | R7, R36 |
| What the core knows of a batch (row 23, in part) | A batch number, from 1 to 999,999, which it writes on every take-on record and into every posting reference of a taking on. It keeps no record of a batch itself: that is MG5's. | R5, R8 |
| How the core keeps to "as at the close of the day before" (ADR 0010 point 12) | Every taking on of an account and every opening posting of a GL account names the day as at which it holds, and is refused unless that is the day before the business date. So the rule is held in each transaction, under the business date lock, and not once by the load before it begins. | R6 |
| What a customer keeps (row 17, as far as the core goes) | Its number, its kind and its name, in the row of a customer like any other, with a take-on record beside it that names the batch. | R12, R13 |
| What is kept beside an account (row 18) | One take-on record, written once: the batch number, the day as at, the day on which the account was first opened, and the day since which it was unused there. The first of the two days is a fact that no rule reads, and the second is the starting point of ADR 0010 point 35. | R15, R18 |
| The holds and the account freeze that an account came with (row 18) | They are holds and an account freeze of CL5, as rows like any other, written in the transaction that takes the account on, with the business date of the taking on as the date on which they were placed. The holds add up to no more than the balance. The account freeze does not stand in the way of the holds: both were in place the day before. | R17 |
| The opening accrued interest (row 19) | A record of `Core.Interest`, written once, which counts as an accrual of the day as at wherever the accrued interest is added up. The interest row is written with it. Whether an account gets one is decided by its product, and a figure above zero under a product that pays no interest is refused and not dropped. | R21 to R23 |
| The date since which a migrated account is unused (row 21) | The balance row is written with the day that the account brings. The comparison and the check of the subledger read the take-on record in the place of the opening date. | R18, R34 |
| A request that comes again (ADR 0010 points 10 and 44) | A customer is found by its customer number and an account by its account number. One that is there with what the request brings is answered as taken on already, and nothing is written. One that is there with anything else is refused. | R13, R25 |
| What the adapter gives for an opening posting (row 6) | A movement of the kind `ordinary`, a credit, with no booking reference, as MG1 R11 said it would. | R28 |
| Routes (section 9) | None that takes on: a load is no operator, and calls the core in its own process (ADR 0001 points 27 and 36). The reads of a customer, of an account and of its interest say what was taken on. | R29, R30 |

Three of these go further than the roadmap or the ADR asked. The user accepted them with this spec, on 2026-12-31. The core holds the day as at to its business date itself (R6), which ADR 0010 point 13 gave to the load. A customer gets a take-on record (R12), where the ADR speaks of starting points of accounts only. And the request ids of a taking on have a form of their own, which four operator routes refuse (R20).

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-31, after the scripts `0001` to `0030`, in a database made for the trial and dropped after it. The rest was read in the repository.

- **The use case of a GL posting posts a movement and nothing else** (CL3 R20): it gives the engine the kind `movement` itself. So an opening posting of a GL account needs a use case of its own (R9).
- **An opening posting is no use without a change in the ledger.** The last movement date of an account counts the lines whose posting has the kind `movement` and reverses none (PE5 R7). A line of the kind `opening` is not among them, and the way in of R16 writes no date on the balance row.
- **The operator's reversal refuses an opening posting as it stands**, `notAMovement`, with the kind (CL7 R16, step 5; PE2 R12).
- **The adapter gives an unreadable item for a kind that it does not know** (MG1 R14), and intake stops the feed there. So the kind and the adapter's row land in one step (R28).
- **The comparison of interest adds up the accruals of an account whose date is not before the date on which the accrued interest last started again** (PE6 R12 and R24). A record that counts as an accrual of the day as at is then counted until the first interest payment or the first interest write-off, and no longer, which is what ADR 0010 point 28 says, with no rule of its own.
- **The interest row is written by the first accrual, and holds the date of the last** (PE2 R19). An account that is taken on with interest has a row before its first accrual. Its date is then the day as at (R22).
- **The check of interest holds a posting of the kind `accrual` to GL accounts of interest alone**, and each interest payable to the rounded accrued interest of its accounts (PE2 R37). The posting of R23 fits the first, and the second holds only when the check knows the record (R34).
- **A request id is in the key of a customer, of an account, of a hold and of an account freeze**, and none of the four columns may be empty (CL2 R3; CL5 R3). So what is taken on needs request ids, in a form that no operator's request has (R20).
- **An account number is up to 34 characters wide in the database, and a request id 35.** `TKO-A-` and an account number of New Zealand's rule are 25 characters. A rule whose numbers are longer than 29 characters, or hold another character than a letter, a digit or a hyphen, makes no such request id (R20).
- **The scripts do what they are there for.** As a member of `core_module`: a customer and an account were written with their take-on records, the account's as at 2026-12-05 beside an opening date of 2026-12-06, with a first opening on 2025-03-22 and unused since 2025-09-09; and an opening accrued interest of 13.16 as at that day, and one of zero. A second take-on record of one account was refused with error 2627. An `UPDATE` and a `DELETE` of each of the three tables were refused with error 229. Each of these was refused with error 547: a take-on record as at 2026-12-04, and one as at 2026-12-06, beside that opening date; a first opening day and a day since which the account is unused after the day as at; the batch numbers 0 and 1,000,000; a take-on record of a customer that is not there; an opening accrued interest of an account with no take-on record, one below zero, one as at another day than its take-on record, and one in another currency than its account. A balance row whose date since which the account is unused lies before its opening date was written.
- **The database keeps the day as at to the opening date** by a computed column of the take-on record, which is the day after the day as at, in a foreign key to the account and its opening date. It does not keep what the date on a balance row is (PE5, "What was found while this spec was written"): code keeps it, and the comparison finds one that is wrong (R18).
- **CL3 R12 and CL4 name MG5 for what MG3 builds**, and so do the lists of what CL7, CL2, PE1, PE2 and PE6 leave to later items. They were written before the roadmap cut MG3 from MG5 (MG roadmap, section 7, row 2). The table at the end has them changed.

## Rules

The words of CL1, CL2, CL3, CL7, CL5, CL6, PE1, PE2, PE5 and PE6 hold here: the business date, taking the business date, taking business, a module transaction, a picture, a use case, "try again later", who asks, a request id, a stated reason, a posting kind, a posting reference, an account posting, a bank posting, a reversal, the balance row, the kept balance, a line number, the lock on an account, a hold in place, an account freeze, the account state, the comparison, a proof run, a product, an accrual, the interest row, the accrued interest, the comparison of interest, unused since, due. Words added below.

- The new core **takes on** a customer or an account that was kept elsewhere: it opens it with the number that it had, and records what it brings (glossary, "Taking on"). **A taking on** is one call that asks for it.
- **A batch number** is the number that a load gives everything that one package brings: a whole number from 1 to 999,999 (R5).
- **The day as at** of a taking on is the day at whose close what is brought was true. It is the day before the business date on which the core takes it on (R6).
- **A take-on record** is the row, written once, that says that a customer or an account was taken on, and for an account what it started with that no posting says (R12, R15).
- **The first opening day** of an account that was taken on is the day on which it was opened where it was kept before.
- **The day that an account brings** is the day since which it was unused where it was kept before, by the new core's rule of a use (ADR 0010 point 35).
- **A migration transit account** is the GL account that the caller of a taking on names for a currency (R7).
- **An opening posting** is a posting of the kind `opening` (R4, R9, R16).
- **A page** is what one taking on is given: 1 to 500 customers, or 1 to 500 accounts.

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The two scripts.** `0031_taken_on.sql` is `Core.Accounts`'. It adds a unique constraint on the id and the opening date of `core.Account`, and creates `core.CustomerTakenOn` and `core.AccountTakenOn`. `0032_opening_accrued_interest.sql` is `Core.Interest`'s, and creates `core.OpeningAccruedInterest`, with a foreign key to `core.AccountTakenOn`. They are under "Tables", as they were run. Neither changes a column that is there, and neither fills a row: no database has anything that was taken on. `Core.Ledger` gets no script: the database holds the word of a posting kind and not the list (CL3 R12). | ADR 0002 points 13 to 17; ADR 0001 point 17; SK2 R32 to R36 | Script tests |
| R2 | **Written once, by rights, and what the database keeps.** The module login can neither update nor delete a row of the three tables (ADR 0002 point 13). The database keeps: one take-on record for a customer and one for an account; that the customer and the account are there; a batch number from 1 to 999,999; that the day as at of an account's take-on record is the day before the opening date of the account; that the first opening day and the day that the account brings are not after the day as at; one opening accrued interest for an account, at or above zero, in the currency of the account, of an account that has a take-on record, as at the day of that record. It does not keep: that a number is one that the core does not issue; that an account under a product that pays interest has an opening accrued interest; that an opening posting is what R9 and R16 say; or that the date on a balance row is what R18 says. Code keeps these, and the checks of R34 hold every test to them. | ADR 0002 points 13 and 17; CL2 R2 and R3; ADR 0010 points 27 and 35 | The database; script tests |
| R3 | **The models.** `Core.Accounts` maps the two take-on records, and `Core.Interest` the opening accrued interest, each in its own `DbContext`, and the check of each model against the database passes (CH2 R13). No project maps another's table: `Core.Interest` asks `Core.Accounts` for what it took on, in the transaction (ADR 0001 point 20). | ADR 0002 points 22 and 24; ADR 0001 point 20; CH2 R6, R7 and R13 | Tests |

### What the ledger knows of a taking on

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | **The posting kind `opening`** is the fifth of the list (CL3 R12). It is the posting by which a balance comes into the books that was kept elsewhere before: one line against a migration transit account, and one against an account or a GL account. The database holds the word `opening`. Two pieces of code give the engine that kind, and no other does: the use case of R9, and the operation of R19. No rule of bookkeeping reads it. This changes CL3 R12, which named MG5. | ADR 0008 point 10; ADR 0010 point 19; CL3 R12 | Tests; the check of R34 |
| R5 | **A batch number** is a whole number from 1 to 999,999, in a type of `Core.Ledger`'s domain code. The caller of a taking on gives it. The core writes it on each take-on record (R12, R15) and, as six digits, into each posting reference of a taking on (R8). It decides nothing by it but what a repeat is told (R25). MG3 kept no record of a batch. Since [MG5](mg5-load-and-the-migration-reconciliation.md) (R9 to R12) `Core.Ledger` keeps one: that a batch was begun, with which package and as at which day, and that it ended. The takings on do not read it, and no foreign key ties a take-on record to it, so a page is taken on under a batch number that was never begun. The core still does not know how much a batch should bring, or whether one is whole: a load says that it ended. | ADR 0010 points 19, 42 and 45; MG roadmap, section 7, row 23 | The database; tests |
| R6 | **The day as at.** A taking on of accounts (R24) and an opening posting of a GL account (R9) are each given the day as at which what they bring holds. Each takes the business date, and answers **refused**, `notTheDayBefore`, with the business date, unless the day as at is the day before it by the calendar. Nothing is written then. So the core takes a balance on only on the business date from which it counts (R27), whatever the caller believed when it began: of two pages of one batch, the second is refused when the business date has moved on between them. The day as at may lie before the first business date, and on the first business date of a core it does. A taking on of customers is given no day: a customer brings no figure. | ADR 0010 points 12 and 13; ADR 0003 points 22 and 23 | Tests |
| R7 | **A migration transit account** is named by the caller: one GL account number for each currency that its page needs, and one for an opening posting of a GL account. The core holds it to two things, by the chart: it is in that currency, and no accounts stand under it. It does not ask for a type, and no setting and no column says which GL account is one (CL7 R15, as the pattern). Its balance is read as that of any GL account (CL3 R22), and in the trial balance (CL6 R4). That it holds zero when a batch is whole the load reads and says when it has ended the batch, one line for each currency, and it exits with `3` when one does not (ADR 0010 point 23; [MG5](mg5-load-and-the-migration-reconciliation.md) R20): the core makes no posting to bring it there, and holds nothing up when it is not. The chart of a core that is loaded has `1090-<CUR>` for each currency (R36). This is what ADR 0008 point 46 left for the migration transit account. | ADR 0010 points 17 and 23; ADR 0008 point 46; CL7 R15; MG2 R32 | Tests |
| R8 | **The posting references of a taking on** have three forms, each made by one piece of domain code of `Core.Ledger`. All begin with `OPN-`, the batch number as six digits and a hyphen. The opening posting of an account: `A-` and the account id. The opening posting of a GL account: `G-` and the GL account number. The posting of a page's opening accrued interest (R23): `I-` and the lowest account id among the records that the transaction writes. So `OPN-000001-A-57`, `OPN-000001-G-1010-NZD` and `OPN-000001-I-57`. An account is taken on once, and a GL account has one opening posting in a batch, so no two postings get one reference. A reference is 35 characters at most, which leaves room for the 20 characters of a GL account number. An account id has 16 digits at most, as in a reference of interest (PE2 R17): an id with more makes no reference and is a fault, also where 35 characters would hold it. An operator's reference begins with `OP-` and a hyphen follows (CL3 R25), a booking reference with `MB-` (CH4 R16), and one of interest with `INT-` (PE2 R17), so none meets one of these. | ADR 0010 point 19; ADR 0008 points 14 to 16; CL3 R11 and R25; PE2 R17 | Tests |
| R9 | **The opening posting of a GL account.** `Core.Ledger` has a use case that is given a batch number, the day as at, a GL account number, the balance that the GL account brings, which is a `Money` other than zero, the GL account number of the migration transit account, and the name of who asks. It is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date. (2) It reads the posting that holds the reference of R8. When there is one, the engine says what the repeat is told (CL3 R15): **already posted**, or `referenceUsed`, whatever the business date. (3) When the core is not taking business, the answer is "try again later". (4) `notTheDayBefore` (R6). (5) It reads the two GL accounts from the chart, and answers **refused**, with the first of these that holds. `unknownGlAccount`, with the number: the chart has no such GL account, looked for the GL account first and the migration transit account second. `sameGlAccount`: the two are one. `hasSubledger`, with the number: accounts stand under one of them. The balance of a GL account that accounts stand under comes by the opening postings of its accounts (ADR 0010 point 22). `wrongCurrency`, with the number and its currency: one of them is not in the currency of the money. (6) It gives the engine a posting of the kind `opening`, with no value date as asked and no narrative, of two lines of the money without its sign, a debit and then a credit. A balance above zero is booked on the side that raises the GL account: for an asset and an expense, a debit of the GL account and a credit of the migration transit account, and for a liability, equity and income, a debit of the migration transit account and a credit of the GL account. A balance below zero has the sides exchanged (ADR 0010 point 21). The answer is **posted**, with the posting id and the booking date. It names no account, moves no kept balance, and is logged as a GL posting is (CL3 R23). Money that a cleansing rule left out is brought by this use case too, as the balance of the GL account that the rule names (ADR 0010 point 24; MG2 `CR3`). | ADR 0010 points 18 to 22 and 24; ADR 0001 point 19; CL3 R13, R15 and R20; MG2 R30 | Tests; the check of R34 |
| R10 | **An opening posting is not reversed.** The use case of CL7 R16 refuses one, `notAMovement`, with the kind `opening`, and MG3 changes nothing of it. No posting is ever made with the lines of an opening posting exchanged. A balance that was brought wrongly is found by the migration reconciliation before the business date of the load is closed, and the way back is a reset or a restore (ADR 0010, "What is left open"). Once the bank has gone on, it is put right as money: for an account by a credit or a debit, and for a GL account by a GL posting, each asked for by an operator, with a value date that is the opening date or later (R27). | ADR 0010 points 20 and 40; CL7 R16; PE2 R12 | Tests |

### Customers

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **Numbers that the core does not issue.** A customer or an account is taken on only with a number that the core will never issue, so that no opening can meet it. The type of a customer number says whether a number is in the core's range, which is `C100001` and above (CL2 R6). The account number rule gets a third question beside its two (CL2 R9): whether an account number is one of its serials', which for New Zealand's rule as the core is composed is a base whose first six digits are from `050000` to `098999` (CL2 R10). Both are domain code. A taking on moves no count of `core.NumberSeries`, and takes no lock on it. This is the other half of what CL2 R6 and R10 say of a number that a migration brings. | CL2 R6, R9 and R10; MG2 R33 and R34 | Tests |
| R12 | **A customer that was taken on** is a customer like any other (CL2 R5): a row of `core.Customer`, with the customer number that it had, its kind, its name, the business date on which it was taken on as the date on which it was opened, the name of who asked, the system time, and the request id of R20. Beside it is its take-on record, which holds the batch number and nothing else. Nothing of either ever changes. No rule of the core reads the record: it says that the core did not open this customer, and which batch brought it. | ADR 0010 points 9 and 26; CL2 R5; MG2 R22 | The database; tests |
| R13 | **Taking on customers.** The public interface of `Core.Accounts` has a use case that is given a batch number, the name of who asks, and 1 to 500 customers, each a customer number, a kind and a name (CL2 R5). It is one module transaction, run in the way of CL3 R1. (1) It takes the business date. When the core is not taking business, the answer is "try again later", for all, and nothing is written. (2) For each customer, in the order given, it answers the first of these that holds. **Refused**, `customerNumberOfTheCore`: the number is in the core's range (R11). **Already taken on**: a customer has the number, with the same kind and the same name, whichever batch brought it. **Refused**, `customerNumberUsed`: a customer has the number, with another kind or another name. Otherwise it writes the customer and its take-on record, and answers **taken on**. The answer of one customer does not stop the next, and what was taken on stays when the transaction commits. Of two takings on at once with one customer number, one writes; the other is refused by the key, is run once more, and finds the customer. A list of none, or of more than 500, is the caller's mistake, and throws. Who asks is not content. | ADR 0010 points 9 and 10; ADR 0002 point 43; CL2 R7, as the pattern; MG2 R22 and R34 | The database; tests |

### Accounts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **What an account brings.** The caller gives, for each account: its account number, which the rule has read; the customer number of its customer; a product code; its first opening day; its balance, a `Money` at or above zero; its holds, none or more, each a `Money` above zero and a stated reason; an account freeze or none, which is what it blocks, `debits` or `allActivity`, and a stated reason; the day that it brings; and its opening accrued interest, an unrounded amount at or above zero. It gives no currency, no GL account, no opening date and no state: the product gives the first two (PE1 R16), the opening date is the business date, and an account is taken on `open`. A balance below zero, a hold that is not above zero and an opening accrued interest below zero are not things that the type can say. | MG2 R24 to R29 and R34; ADR 0010 points 21, 26, 27 and 35 | Tests |
| R15 | **An account that was taken on** is an account like any other (CL2 R11): a row of `core.Account`, with the account number that it had, its customer, its product, the currency and the GL account that the product gives, the business date on which it was taken on as its opening date, the name of who asked, the system time, and the request id of R20; and a balance row. Beside them is its take-on record: the batch number, the day as at, the first opening day, and the day that the account brings. The opening date decides what it decides for every account: no posting to the account has a value date before it, and the account has no balance on an earlier day (CL4 R9 and R12). The first opening day decides nothing. The account, its balance row, its take-on record, its opening posting, its holds, its account freeze and its opening accrued interest are written in one module transaction: no reader finds an account that was taken on without what it brought (ADR 0010 point 11). This adds to CL2 R11 and R12, and is what ADR 0008 left for the opening date of a migrated account. | ADR 0010 points 11, 25 and 26; CL2 R11; CL4 R9 and R12; PE1 R24 | The database; tests; the check of R34 |
| R16 | **The opening posting of an account.** An account that brings a balance above zero gets one posting of the kind `opening`, under the reference of R8, with no value date as asked and no narrative: a debit of the migration transit account of the account's currency, and then a credit that names the account, against the GL account that it stands under, each of the balance. It is made in the operation of R19 and nowhere else, so an account has one at most, and it is the account's first line, with the line number 1. The balance row is then written with the kept balance that the line gives and the last line number 1. The posting is not checked against an available balance, and no hold, no account freeze and no state stands in its way: the account is being made. It is no use of the account (PE5 R5): its kind is not `movement`, and the date since which the account is unused is that of R18. An account that brings a balance of zero has no opening posting, and a balance row with a kept balance of zero and the last line number 0. This adds to CL7 R8 and R10. | ADR 0010 points 18 to 21; ADR 0008 points 12, 36 and 37; CL7 R8, R10 and R12; PE5 R5 | The database, for one line number of an account; tests; the check of R34 |
| R17 | **The holds and the account freeze that an account brings.** Each hold becomes one hold of CL5 R10, in the order given: its money, its stated reason, the business date as the date on which it was placed, who asked, and the request id of R20. The account freeze becomes one account freeze of CL5 R13, in the same way. The balance row is written with the sum of the holds as the amount on hold, and names the account freeze. Two rules of a placing do not hold here, because what is brought was in place at the close of the day before: an account freeze does not stand in the way of the holds (CL5 R11), and no hold is checked one by one against what the others left. One rule holds for the whole: the holds add up to no more than the balance, or the account is refused, `holdsAboveBalance`. So the available balance of an account is, after it is taken on, what the caller's figures say, and is not below zero. From then on each is a hold and an account freeze like any other: an operator releases the one and lifts the other, by the use cases of CL5, and neither says more of where it came from than its stated reason and its request id. A hold that was released before, and a freeze that was lifted, are not brought (ADR 0010 point 3). | MG2 R27 and R34; ADR 0010 point 3 and "What is left open"; CL5 R5, R10, R11, R13 and R14 | The database; tests; the check of R34 |
| R18 | **The date since which an account that was taken on is unused.** The balance row is written with the day that the account brings, which is not after the day as at and may lie before the first business date. For such an account that day stands where the opening date stands for an account that the core opened (PE5 R5): the account is unused since the latest of the day that it brought, the booking date of its last use, and the business date of its last change of state to `open`. Its opening date is not among them, and its opening posting is no use (R16). The comparison of the subledger with the GL reads the take-on records in its picture, and holds the date on the balance row of such an account to those three, by the word `unusedSince` (CL6 R8; PE5 R8). The first figure is on the balance row, and the second is read from the take-on record, from the ledger's lines and from the changes of state. The rule of dormancy is as it was (PE5 R6): an account whose day lies a dormancy period back is due on the business date on which it is taken on, and the close of that date makes it dormant, by a change of state of EOD's, with the stated reason of PE5 R9, which names the day that the account brought. No account is taken on as dormant. This changes PE5 R5 and R8, CL7 R8 and CL6 R7 and R8. | ADR 0010 points 35 to 38; MG2 R29; PE5 R5, R6, R8 and R9; CL6 R7 and R8 | Tests; the check of R34 |
| R19 | **Taking on accounts, in `Core.Accounts`.** The public interface of `Core.Accounts` has one operation that takes accounts on. It works in the module transaction of its caller, commits nothing, rolls nothing back and logs nothing, and only the use case of R24 calls it: a caller that went past that use case would take an account on without its opening accrued interest. It is given the batch number, the day as at, the migration transit accounts by currency, who asks, and the accounts of the page with what R14 lists but the opening accrued interest. It takes the business date itself. For each account, in the order given, it answers the first thing of the table "The answers for an account" that is its to look for, and otherwise writes the account as R15 to R18 say and answers **taken on**, with the account id, the product and the currency. It reads the customers and the products of the page, and the migration transit accounts from the chart through the ledger's read (CL3 R10), before it writes anything of an account. The engine takes the business date again for each opening posting (CL3 R13). On the real calendar that date may come to its end between two accounts, and the engine then answers that the core is not taking business. The operation gives its caller that answer for the whole page, and the caller lets nothing of the transaction stay. Anything else but **posted** is a fault, and nothing of the transaction stays either. | ADR 0010 points 9 to 11 and 20; ADR 0001 points 19 and 20; PE2 R11, as the pattern | Tests |
| R20 | **The request ids of a taking on** begin with `TKO-`, and are made by one piece of domain code of `Core.Accounts`. A customer: `TKO-C-` and the customer number. An account: `TKO-A-` and the account number. A hold: `TKO-H-`, the account id, a hyphen, and the place of the hold among those that the account brought, from 1. An account freeze: `TKO-F-` and the account id. Since [MG5](mg5-load-and-the-migration-reconciliation.md) (R16) there is a fifth form, `TKO-T-` and the customer number, for the tax data that a load sets. `Core.Interest` makes it, and its route that sets tax data refuses such an id as the four routes below do. An account number that makes no request id, because it is longer than 29 characters or holds a character that a request id does not take, is a fault: New Zealand's are 19 characters (CL2 R10), and a core with another rule gets another form. No operator's request takes such an id: the four routes that open a customer, open an account, place a hold and place an account freeze answer `400` for a `requestId` that begins with `TKO-`, as two routes do for `EOD-` (PE5 R12). So no opening and no placing of an operator's holds a request id that a taking on will need. | CL2 R7; CL5 R11 and R14; PE5 R12, as the pattern | Tests |

### Interest

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **The opening accrued interest.** An account that is taken on under a product that pays interest and names its GL accounts of interest (PE2 R8) gets one record of `Core.Interest`: the unrounded amount that the caller gave, in the account's currency, and the day as at. An account that has earned nothing gets a record of zero, so that a missing record means that the account was not taken on whole (ADR 0010 point 27). An account under any other product gets none. When the caller gives such an account an amount above zero, the account is refused, `interestUnderAProductThatPaysNone`: the core does not drop a figure that it was given. The amount is taken as it is given (ADR 0004 point 16), and the core works out nothing for a day before the opening date. Nothing of the record ever changes. | ADR 0010 points 27 and 31; ADR 0004 point 16; MG2 R28; PE2 R8 and R18 | The database; tests; the check of R34 |
| R22 | **The interest row, and the accrued interest of an account that was taken on.** The transaction that writes the record writes the interest row of the account, with the amount of the record as its accrued interest and the day as at as its date. The first accrual of the account then finds a row, raises it, and writes its own date (PE2 R19 and R20). Wherever the accrued interest of an account is the sum of its accruals and its interest adjustments since it last started again (PE6 R12), the record counts as an accrual of the day as at. That day is before every date on which the account can be paid or written off, so the record counts until the account's first interest payment or its first interest write-off, and not after it (ADR 0010 point 28). The first interest payment pays it with what has accrued since, as one amount, rounded once, and its tax is worked out by the tax rule from the whole (ADR 0010 point 31; PE2 R22; PE4 R15). An account cannot be closed while the record rounds to money that would be paid (PE2 R26). No accrual is made for the day as at or for a day before it, and none is made up. This adds to PE2 R19 and PE6 R12, and is what ADR 0009 left for the accrued interest of a migrated account. | ADR 0010 points 28 and 31; ADR 0009 points 12, 19 and 22; PE2 R19, R22 and R26; PE6 R12 | Tests; the check of R34 |
| R23 | **The posting of opening accrued interest.** In the transaction of a page, `Core.Interest` rounds the opening accrued interest of each account that it writes a record for, half away from zero (PE2 R3), adds the money up for each pair of an interest expense and an interest payable that the products name, and makes one posting of the kind `accrual` with the lines of PE2 R20: for each pair, in the order of their GL account numbers, a debit of the interest expense and a credit of the interest payable. A pair whose total is zero has no line, and with no line there is no posting. Its reference is that of R8, it has no value date as asked, and it says who asked for the taking on. It is booked on the business date, by the engine's ordinary way in and not for a close: no date is closing. It is not against a migration transit account (ADR 0010 point 29). So from the moment the page commits each interest payable holds the sum of the rounded accrued interest of its accounts, and the comparison of interest agrees (R29). | ADR 0010 points 29 and 30; ADR 0009 points 14 to 17; PE2 R14, R17 and R20 | Tests; the check of R34 |
| R24 | **Taking on accounts.** The public interface of `Core.Interest` has the use case that a load calls. It is given a batch number, the day as at, the migration transit account of each currency that the page needs, the name of who asks, and 1 to 500 accounts, each with what R14 lists. The accounts of a page bring 5,000 holds at most. It is one module transaction, run in the way of CL3 R1. (1) It takes the business date. When the core is not taking business, the answer is "try again later", for all, and nothing is written. That holds for the whole of the transaction: when the date comes to its end while the page is written, which the operation of R19 or the engine at step 5 says, the transaction is rolled back, and the answer is the same. (2) When the day as at is not the day before the business date, the answer is **refused**, `notTheDayBefore`, for all (R6). (3) It reads the products of the page, by the read of PE1 R8, and sets aside each account that the table below gives it to refuse. (4) It gives the rest to the operation of R19. (5) For each account that the operation answered **taken on**, it writes the record and the interest row of R21 and R22 when the product says so, and then the one posting of R23. (6) It answers for each account, in the order given: **taken on**, with the account number; **already taken on** (R25); or **refused**, with the reason. The answer of one account does not stop the next, and what was taken on stays when the transaction commits. A list of none, of more than 500 accounts or of more than 5,000 holds is the caller's mistake, and throws, and so does a currency with two migration transit accounts. Who asks is not content. Its answers are public types of `Core.Interest`. The load cuts the accounts of a package into the longest pages that this allows, in the order of the file, names the migration transit accounts from its settings, and stops at the first page with an account that is refused ([MG5](mg5-load-and-the-migration-reconciliation.md) R3, R15 and R18). | ADR 0010 points 9 to 12 and 27 to 29; ADR 0002 point 43; ADR 0001 points 20 and 36; PE2 R26, as the pattern; MG2 R34 | Tests |
| R25 | **A repeat.** A page is asked for again under the rules of R24, so it is answered account by account only while the day as at is still the one before the business date: once a date has closed since, the whole page is refused with `notTheDayBefore`, and no account of it is looked at. Within such a page, an account number that an account has is answered from that account, whatever has become of it since. When the account was taken on with what the request brings, by the table "The same account" below, the answer is **already taken on**, and nothing is written: a page that is asked for again after it was written changes nothing, and a page that was written in part cannot be, because a page is one transaction. When the account was opened by the core, or was taken on with anything else, the answer is **refused**, `accountNumberUsed`, and one entry of level `Warning` is logged. The core cannot tell a second package under one batch number from a mistake: both are refused here, account by account, and the load refuses the package as a whole before it asks (MG5; ADR 0010 point 44). | ADR 0010 points 10 and 44; ADR 0002 point 43; CL3 R15, as the pattern | Tests |
| R26 | **The locks, and two at once.** Each use case of MG3 takes the business date lock in shared mode, by taking the business date, and holds it to its end: so no close starts while a page is written, and a page finds one business date. A taking on of accounts locks no account that is there: every row that it writes of an account is new, and nobody can read or lock the account before the transaction commits. It takes no row of `core.NumberSeries` (R11). Of two takings on at once that bring one account number, one writes; the other is refused by the key of the account number, is rolled back whole and run once more, and answers by R25. The same holds for one customer number (R13) and for one reference of an opening posting (CL3 R16). So the order of ADR 0002 point 41 holds, and two loads at once write nothing twice. | ADR 0002 points 39, 41 and 42; ADR 0003 point 22; CL2 R14; CL7 R9; CL3 R1 and R16 | Tests |
| R27 | **What goes on afterwards.** From its opening date on an account that was taken on is held to every rule of CL and PE, and MG3 changes none of them for it. Its balance counts from the value date of its opening posting, which is its opening date. The close of that date makes its first accrual, from the kept balance at the close (PE2 R15 and R20), makes it dormant when it is due (R18), and proves the books with it in them (CL6 R10). A credit, a debit and a transfer with a value date before its opening date are refused, `valueDateBeforeOpening` (CL4 R9), and so a mistake of the days before is put right as money (ADR 0010 points 39 and 40). An interest adjustment reaches back to its first accrual and no further (PE6 R11 and R17). The read of its balance on a value date before its opening date answers as CL4 R12 says of every account. An account under a product that sets no dormancy period is never due, whatever day it brought. Nothing in the core holds a close back while a batch is taken on in part (ADR 0010 point 16). | ADR 0010 points 12, 16, 25, 38 to 40 and 46; CL4 R9 and R12; PE2 R20; PE6 R11 | Tests |

The answers for an account (R19, R24), in the order in which they are looked for. "By" names the project that looks.

| Answer | It holds when | By |
|---|---|---|
| **Refused**, `accountNumberOfTheCore` | The account number is one of the rule's own serials (R11). | `Core.Accounts` |
| **Already taken on**, or **refused**, `accountNumberUsed` | An account has the account number (R25). | Both: `Core.Accounts` for what it wrote, and `Core.Interest` for the opening accrued interest. |
| **Refused**, `unknownCustomer` | No customer has the customer number. | `Core.Accounts` |
| **Refused**, `unknownProduct` | No product has the product code. | `Core.Accounts` |
| **Refused**, `wrongCurrency`, with the currency of the product | The balance, a hold or the opening accrued interest is in another currency than the product's. | `Core.Interest` for the interest, `Core.Accounts` for the rest. |
| **Refused**, `dayAfterTheDayAsAt` | The first opening day, or the day that the account brings, is after the day as at. | `Core.Accounts` |
| **Refused**, `holdsAboveBalance`, with the sum of the holds | The holds add up to more than the balance (R17). | `Core.Accounts` |
| **Refused**, `interestUnderAProductThatPaysNone` | The opening accrued interest is above zero, and the product pays no interest or names no GL accounts of interest (R21). | `Core.Interest` |
| **Refused**, `noMigrationTransitAccount`, with the currency | The balance is above zero, and for the currency of the product the caller named no migration transit account, or one that the chart does not have, that is in another currency, or that accounts stand under (R7). | `Core.Accounts` |
| **Taken on** | None of these. | |

`Core.Interest` looks for its two refusals before it hands a page on (R24, step 3), for an account whose product it found. So a request that breaks one of them and also a rule that stands above them in the table is told of the interest, and of the other once that is put right. A request that was taken on once is never refused by them afterwards: whether a product pays interest never changes (PE1 R6).

The same account (R25). An account that is there was taken on with what a request brings when all of these agree. Each is read from a row that is written once, and none from the balance row, which has moved since.

| What the request brings | Read from |
|---|---|
| The batch number, the first opening day, and the day that the account brings | The take-on record. |
| The customer number and the product code | The row of the account. |
| The balance | The opening posting under the reference of R8: its money, or no such posting for a balance of zero. |
| The holds, each with its money and its stated reason, in their order | The holds under the request ids of R20, whether or not they were released since. |
| The account freeze, with what it blocks and its stated reason, or none | The account freeze under the request id of R20, whether or not it was lifted since. |
| The opening accrued interest | The record of R21: its amount, or no record beside an amount of zero. |

### The adapter

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R28 | **An opening posting as activity.** The line of an opening posting that names an account becomes a movement of the kind `ordinary`: a credit of the line's money, with the booking date and the value date of the posting, the source reference of MG1 R11, and no booking reference, because its posting reference has not the form of one. The table of MG1 R10 gets the row in the step that adds the kind, so no line of an account is ever an unreadable item for being of this kind (MG1 R14). It is the first item of the activity of its account. A read of the activity of an account that was taken on gives that movement, and at the end the kept balance, which is the movement's amount until something else is booked (MG1 R17). So a feed that is started on such an account begins with one entry of its whole balance, and agrees with its backend (CH2 R27). The position after it is `1:1`. A carry-over gives a feed the position after everything that the account has, which is this one when nothing else was booked, so an opening posting is never an entry of a feed that was carried over ([CO2](co2-the-change-of-backend.md) R10). The opening posting of a GL account, and the posting of R23, name no account and are no activity (MG1 R13). The holds and the account freeze that an account brings are not activity either. This adds to MG1 R10, R11 and R14. | MG1 R10 to R15 and R17; MG roadmap, section 7, row 6; CH2 R27 | Tests |

### Reads, routes, logs and hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **Reads.** **The read of a customer** (CL2 R8) also gives the batch number of its take-on record, or none. **The read of an account** (CL2 R13; PE5 R14) also gives its take-on record, or none: the batch number, the day as at, the first opening day and the day that the account brought. Each is read by a statement of `Core.Accounts`' own beside the one that is there. **The read of the interest of an account** (PE2 R27) also gives its opening accrued interest and the day as at, or none; the date that it gives beside the accrued interest is, for an account with no accrual yet, the day as at (R22). **The comparison of interest** (PE2 R30; PE6 R24) counts the record with the accruals, as R22 says, so an account that was taken on does not differ, and neither does its interest payable. The reads of a posting and of the lines of an account give the kind `opening` as they give every kind (CL3 R21; CL7 R19). MG3 built no read that lists what a batch took on. [MG5](mg5-load-and-the-migration-reconciliation.md) (R22 to R24) added three, for the migration reconciliation: the customers of a batch, the accounts of a batch, and the opening accrued interest of many accounts. No operator route gives them. Every read takes no lock, changes nothing, and is answered whatever the state of the business date. This adds to CL2 R8 and R13, PE2 R27 and R30, and PE6 R24. | MG roadmap, closing demo, step 9; ADR 0010 point 46; ADR 0007 point 30 | Tests |
| R30 | **The operator routes.** MG3 adds none. No operator route takes a customer or an account on, and none makes an opening posting: a load calls the use cases in its own process (ADR 0001 points 27 and 36), and an operator who brings money into the books by hand asks for a credit, or for a GL posting, which are movements. Three routes say more, as "Routes and wire shapes" has it: `GET /operator/core/customers/{customerNumber}`, `GET /operator/core/accounts/{accountNumber}` and `GET /operator/core/accounts/{accountNumber}/interest`. Four refuse a request id of a taking on (R20): `POST /operator/core/customers`, `POST /operator/core/accounts`, and the routes that place a hold and an account freeze (CL5 R22). The routes that write a posting kind may now write `opening`. The table of routes of each project is as long as it was. | ADR 0007 points 29, 30 and 46; ADR 0001 points 27 and 36 | Tests |
| R31 | **What is logged.** One entry of level `Information` for each taking on, by the use case, after its transaction has committed: the batch number, the day as at when there is one, who asked, and how many were taken on, were taken on already and were refused. One entry of level `Information` for each customer or account that was refused, with its number and the reason, and one of level `Warning` for `customerNumberUsed` and for `accountNumberUsed`. The opening posting of a GL account is logged as CL3 R23 logs a posting. No entry holds the name of a customer, a stated reason, a balance or an amount of interest. MG3 adds no metric: a load is a command that ends, and says itself what it did (MG5). | CL2 R15; CL5 R21; CL3 R23 | Tests |
| R32 | **Composing.** The compositions of `Core.Ledger`, `Core.Accounts` and `Core.Interest` add the use cases, the operation and the reads of MG3, so whoever composes the core has them: both hosts, `Testing`, and the migration tool when MG5 has it compose the core. No host calls a taking on. `bank-api` serves the three routes that say more. MG3 adds no setting, and no project references another that it did not reference. | ADR 0001 points 5, 7, 8, 23, 24 and 27; CL1 R27 | Architecture test; tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **The fixture.** `Testing` gives a test a customer that was taken on, and an account that was taken on with what the test names of R14, each through the use cases of R13 and R24, as the module login, under the name `test-fixture`. It opens the migration transit account of a currency when the test's database has none, an asset with no subledger. A customer that the fixture takes on gets tax data that says it is exempt, as one that it opens does (PE2 R36). It also gives a test **the small bank**: two ledger currencies with the chart of R36, a product that pays interest and sets a dormancy period and one that does neither, six customers, and ten accounts, among them one that brings nothing, one with two holds, one with each kind of account freeze, one with a hold and a freeze, one whose day lies a dormancy period back, one that brings an opening accrued interest of zero and one that brings a figure which rounds down; and for each currency the balances of the GL accounts that bring the two migration transit accounts to zero. A test that takes anything on asks for a fresh test database, with a first business date: the numbers that are taken on are the test's own, and the day as at is held to the business date. No fixture writes a row of the three tables past the use cases. Two kinds of test do, each into a fresh database: the tests of what the database refuses (R2), and the tests of the checks of R34. This adds to CL2 R18 and PE2 R36. | ADR 0002 points 27 to 29; ADR 0001 point 46; CL2 R18; PE2 R36 | Tests |
| R34 | **The checks.** The four checks of the books learn what was taken on, and none is weakened (ADR 0010 point 46). **The check of the ledger** (CL3 R28) fails, with a message that names the posting, when a posting of the kind `opening` has not two lines, has a value date that is not its booking date, reverses a posting or is reversed, names more than one account, or has a reference that is not of a form of R8; and when a posting of another kind has a reference that begins with `OPN-`, unless it is of the kind `accrual` and its reference is of the third form. **The check of the subledger** (CL7 R24; CL5 R25; PE5 R21) fails, with a message that names the account or the customer, for these. A line of an opening posting that names an account which has no take-on record, or that is not a credit, or has another line number than 1, or whose posting was not booked on the opening date of the account, or whose reference does not name the batch of the record and the id of the account. A customer with a take-on record and a number in the core's range, or an account with one and a number of the rule's own serials, which the check asks the rule of the test for. A hold or an account freeze under a request id of R20 that is not of an account with a take-on record, placed on its opening date. Holds under such ids that add up to more than the opening posting of their account. And, in the place of the rule of PE5 R21: a date on a balance row that is not the latest of the day of the take-on record, or the opening date for an account that has none, the latest booking date of the lines that are a use, and the date of the last change to `open`; and a change of state of EOD's that was not due by that date. **The check of interest** (PE2 R37; PE6 R31) fails, with a message that names the account, for these. An opening accrued interest of an account whose product does not name GL accounts of interest. An account with a take-on record under a product that does, and no opening accrued interest. An interest row of an account with no accrual that has not the date and the amount of its opening accrued interest, and an account with an opening accrued interest and no interest row. And its two sums count the record as an accrual of the day as at: the accrued interest of an account that is not closed, and the accrued interest of an interest payment or a write-off. **The check of the products** (PE1 R24) is as it was: an account that was taken on is not older than its product, because its opening date is the business date. Each check still reads the tables itself, in one `SNAPSHOT` transaction. Every test that takes anything on runs the four, and the checks of the history and of the runs, after its own assertions. This adds to CL3 R28, CL7 R24, CL5 R25, PE5 R21, PE2 R37 and PE6 R31, and to ADR 0008 point 50 and ADR 0009 point 43. | ADR 0010 point 46; ADR 0008 point 50; ADR 0009 point 43; MG roadmap, principle 9 | Tests |
| R35 | **A bank that is taken on, and goes on.** One test of `Core.Eod.Tests` takes the small bank on, on a first business date of 2026-12-06, as at 2026-12-05, and holds it to what the caller's figures say: each migration transit account holds zero; the trial balance balances, and is the figures that were brought, with the opening accrued interest on the interest expense and the interest payable of each currency and nowhere else; the comparison of the subledger with the GL, a proof run and the comparison of interest agree; and each account has the balance, the available balance, the holds, the account freeze, the accrued interest and the date since which it is unused that it brought. It then closes business dates by runs, with the step list of the hosts, to 2027-01-02. After the first close each account that is not closed has an accrual of 2026-12-06, worked out from the balance that it brought, and the account whose day lay a dormancy period back is dormant, and no other. After the close of 2027-01-01 each account whose accrued interest rounds above zero has one interest payment, of its opening accrued interest and its accruals from 2026-12-06 to 2026-12-31 together, rounded once, with its withholding, and its accrued interest counts from zero. Between the closes it books business from a seed: credits, debits, a back-dated credit whose value date is the opening date, a release of a hold that was brought, and a lifting of a freeze that was brought. The checks of R34 run after the taking on and after every close. A second test takes the bank on in pages of three accounts, by two callers at once, and gets the same books. They add no behaviour, and are held to the rules before them. | MG roadmap, item MG3: "a test can take a bank on, and every check of the new core holds on it", and closing demo, step 9; ADR 0010 points 23, 28, 30, 38 and 46; PE3 R29 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R36 | **The local run, and the chart of a core that is loaded.** The AppHost changes nothing, and a local bank from before MG3 needs no reset: the two scripts add tables, and no row of them is filled. Nothing is taken on in a local bank by hand, because no route asks for it. The first taking on of a local bank is that of the mock run (MG7). The chart that an operator makes before a load (MG2 R32) has, for each currency `<CUR>`, the migration transit account `1090-<CUR>`, `Migration transit (<CUR>)`, an asset with no subledger. It is an asset by choice and not by a rule of the core: while a batch is loaded, its balance is what was credited to the accounts and the liabilities and is not yet matched by the assets and the expenses that the batch brings, which reads as something that the books are still owed. The guide lists it with the other requests of that chart. The chart of a local bank that is not loaded has none. | MG2 R32; CL3 R29; MG roadmap, section 9 | By hand |
| R37 | **Documents.** [../operator-routes.md](../operator-routes.md) gets the three routes that say more and the four that refuse a request id, with what each answers. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the migration transit account among the requests of the chart of a core that is loaded, and what the reads say of an account that was taken on. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

What these rules do not see:

- **Whether a batch is whole.** The core takes on what it is given, page by page, and keeps the batch number. It does not know how many customers, accounts or GL balances a batch has, and a batch of which half was asked for leaves books that balance, with a migration transit account away from zero. The load sees that at its end ([MG5](mg5-load-and-the-migration-reconciliation.md) R20), and the migration reconciliation says by how much each side differs (MG5 R31).
- **Which GL account is a migration transit account.** A caller that names the settlement account takes its accounts on against it, and the core does not object. The load names it, from its settings (MG5 R3), and is refused when it is not in the chart, is in another currency, has accounts under it, or is brought a balance by the package (MG5 R14). The checks hold only that an opening posting has two lines.
- **Two accounts whose balances were exchanged**, and a balance that is wrong and above zero. The core takes the figure that it is given. The layer of the migration reconciliation that sets each account of a package against the core finds it (MG5; ADR 0010, "What is left open").
- **A close between two pages.** R6 refuses every page after it, and the pages before it stay: an account that was taken on has then been accrued for a date that the rest of the batch was not there for. Nothing in the core holds the close back. On a local machine the mock run keeps the order, and the way back is a reset (ADR 0010 point 16).
- **Whether the day that an account brings is true.** It is a day that the caller read from another core's records. An account whose day is wrong becomes dormant too early or too late, and an operator makes it open again (PE5 R12).
- **Why a hold was placed and why an account was frozen.** The stated reason is the caller's text. The core holds only that it has one.
- **A hold that is larger than what the other holds leave**, as long as all of them fit the balance. The core has no order among holds that it could hold them to.
- **A customer whom two batches bring.** The second is answered as taken on already when the kind and the name are the same, and its take-on record names the first batch (CX4).
- **An account number of another rule.** The request id of R20 has room for 29 characters of it.
- **An account with more than 5,000 holds.** A page cannot carry it.
- **The opening accrued interest of an account whose product names no GL accounts of interest.** Such a product was opened before PE2 and earns nothing (PE2 R8): an account under it is taken on with a figure of zero, and is refused with any other.
- **Tax data.** An account can be taken on, and be paid interest, before its customer has tax data: the tax rule then says what a customer who gave nothing is taxed at (PE4 R10). The load sets the tax data on the business date of the load, after each page of customers and before any account (MG5 R16), and so before any close.
- **An opening posting to an interest payable of a product.** The ledger knows no product, so it takes an opening posting of any GL account that no account stands under (R9). One that a product names as its interest payable would hold that amount and the accrued interest of its accounts, and the comparison of interest would differ by it from then on. The mapping brings no balance for one (MG2 R30). Another mapping has to keep to that itself.
- **What a page costs.** A page of 500 accounts is 500 postings in one transaction. Nothing was measured for this spec. [MG5](mg5-load-and-the-migration-reconciliation.md) (R39) measured it: the figures are in the MG roadmap, section 7, row 31.

## Domain types

Each is given values and gives values back, and reaches no database and no clock (ADR 0001 point 14). A type that a caller of the core's public interface has to make is public.

### In `Core.Ledger`

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The posting kind | The list of CL3 R12 | It has `opening`, the fifth (R4). |
| A batch number | A whole number | R5: from 1 to 999,999. It writes itself as six digits. |
| The day before | A day as at and a business date | R6: whether the first is the day before the second, by the calendar. |
| The references of a taking on | A batch number, and an account id or a GL account number | R8: the three forms. It throws for an account id of more than 16 digits. |
| The lines of an opening posting of a GL account | The type of the GL account, its number, the number of the migration transit account, and a `Money` other than zero | R9: a debit and then a credit of the money without its sign, on the sides that the type and the sign give. |
| The reasons of an opening posting | | R9: `notTheDayBefore`, `unknownGlAccount`, `sameGlAccount`, `hasSubledger`, `wrongCurrency`, each with what the rule names beside it. |

### In `Core.Accounts`

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A customer number | A text | R11: also whether it is in the core's range. |
| The account number rule | An account number | R11: also whether the number is one of the rule's own serials. |
| A customer to take on | A customer number, a kind and a name | R13. |
| An account to take on | What R14 lists but the opening accrued interest | R14: a balance at or above zero, holds above zero, one account freeze at most. It gives the sum of its holds. |
| The request ids of a taking on | A customer number, an account number, or an account id with a place | R20: the four forms, and whether a request id is one of a taking on. It throws for what makes none. |
| The reasons of a taking on | | R13, and the table "The answers for an account": the words that are `Core.Accounts`' to give. |
| The balance of an account | The type of CL7 and PE5 | R16 to R18: for an account that is taken on, the balance, the last line number 1 or 0, the sum of the holds, the state `open`, the account freeze, and the day that the account brings. |
| The date by the records | The type of PE5 R8 | R18: given the day of a take-on record, it counts that day in the place of the opening date. |
| Whether an account is the same | What a request brings, and what the rows of the table "The same account" say | R25: yes when all agree. |

### In `Core.Interest`

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| An account to take on, with its interest | An account to take on, and an unrounded amount | R14, R21: the amount is at or above zero. |
| Whether an account gets a record | The interest GL accounts of a product, or none, and the amount | R21: a record; none; or the refusal. |
| The lines of the posting of a page | The pairs of GL accounts and the rounded amounts | R23: the lines of PE2 R20. |

The use cases of R9, R13 and R24, the operation of R19 and the reads of R29 reach the database and are not domain code: each is tested against a database (ADR 0001 point 15). So is the sum of PE6 R12 with the opening accrued interest in it (R22): the comparison of interest adds it up in the database, for every account at once (PE6 R24).

## Tables

All text is matched exactly, in the binary collation. No column has a default. A day and a business date are a `date`.

### `core.CustomerTakenOn`, new

Owned by `Core.Accounts`. One row for each customer that was taken on (R12).

| Column | Type | Null | Holds |
|---|---|---|---|
| `CustomerNumber` | `nvarchar(7)` | No | The customer. The key, and a foreign key to `core.Customer`. |
| `BatchNumber` | `int` | No | The batch number of the taking on, from 1 to 999,999. |

### `core.AccountTakenOn`, new

Owned by `Core.Accounts`. One row for each account that was taken on (R15).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. The key. |
| `BatchNumber` | `int` | No | The batch number of the taking on, from 1 to 999,999. |
| `AsAt` | `date` | No | The day as at. |
| `OpenedOn` | Computed, kept | No | The day after `AsAt`. With `AccountId` it is a foreign key to `core.Account`, so the day as at is the day before the opening date. No code writes it. |
| `FirstOpenedOn` | `date` | No | The first opening day. Not after `AsAt`. |
| `UnusedSince` | `date` | No | The day that the account brought. Not after `AsAt`. |

### `core.OpeningAccruedInterest`, new

Owned by `Core.Interest`. One row for each account that was taken on under a product that names its GL accounts of interest (R21).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. The key. With `Currency` a foreign key to `core.Account`, and with `AsAt` one to `core.AccountTakenOn`. |
| `Currency` | `char(3)` | No | The currency of the account. |
| `Amount` | `decimal(23,8)` | No | The opening accrued interest, at or above zero. |
| `AsAt` | `date` | No | The day as at, which is that of the take-on record. |

### The tables that are there

`core.Customer`, `core.Account`, `core.AccountBalance`, `core.Hold`, `core.AccountFreeze`, `core.Posting`, `core.PostingLine` and `core.AccruedInterest` get rows from a taking on, and no column. `core.Account` gets one unique constraint, which the foreign key of `core.AccountTakenOn` points to. `core.Posting.PostingKind` may hold `opening`. `core.AccountBalance.UnusedSince` may hold a day before the opening date of its account, which it could hold before.

### The scripts

`0031_taken_on.sql`:

```sql
-- owner: Core.Accounts
-- What the new core took on (MG3): for each customer the batch that brought it, and for each account the batch, the day as at which
-- it was taken on, the day on which it was first opened where it was kept before, and the day since which it was unused there.
-- Each row is written once, and none is ever updated or deleted.

ALTER TABLE core.Account ADD CONSTRAINT UQ_Account_AccountId_OpenedOn UNIQUE (AccountId, OpenedOn);

CREATE TABLE core.CustomerTakenOn
(
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BatchNumber int NOT NULL,
    CONSTRAINT PK_CustomerTakenOn PRIMARY KEY (CustomerNumber),
    CONSTRAINT FK_CustomerTakenOn_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT CK_CustomerTakenOn_BatchNumber CHECK (BatchNumber >= 1 AND BatchNumber <= 999999)
);

CREATE TABLE core.AccountTakenOn
(
    AccountId bigint NOT NULL,
    BatchNumber int NOT NULL,
    AsAt date NOT NULL,
    OpenedOn AS DATEADD(day, 1, AsAt) PERSISTED NOT NULL,
    FirstOpenedOn date NOT NULL,
    UnusedSince date NOT NULL,
    CONSTRAINT PK_AccountTakenOn PRIMARY KEY (AccountId),
    CONSTRAINT UQ_AccountTakenOn_AccountId_AsAt UNIQUE (AccountId, AsAt),
    CONSTRAINT FK_AccountTakenOn_Account FOREIGN KEY (AccountId, OpenedOn) REFERENCES core.Account (AccountId, OpenedOn),
    CONSTRAINT CK_AccountTakenOn_BatchNumber CHECK (BatchNumber >= 1 AND BatchNumber <= 999999),
    CONSTRAINT CK_AccountTakenOn_Days CHECK (FirstOpenedOn <= AsAt AND UnusedSince <= AsAt)
);

CREATE INDEX IX_CustomerTakenOn_BatchNumber ON core.CustomerTakenOn (BatchNumber, CustomerNumber);
CREATE INDEX IX_AccountTakenOn_BatchNumber ON core.AccountTakenOn (BatchNumber, AccountId);

DENY UPDATE, DELETE ON core.CustomerTakenOn TO core_module;
DENY UPDATE, DELETE ON core.AccountTakenOn TO core_module;
```

`0032_opening_accrued_interest.sql`:

```sql
-- owner: Core.Interest
-- The opening accrued interest of an account that was taken on (MG3, ADR 0010 point 27): what it had earned and had not been paid, as at
-- the day as at which it was taken on. A row is written once, and is never updated or deleted.

CREATE TABLE core.OpeningAccruedInterest
(
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    AsAt date NOT NULL,
    CONSTRAINT PK_OpeningAccruedInterest PRIMARY KEY (AccountId),
    CONSTRAINT FK_OpeningAccruedInterest_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_OpeningAccruedInterest_AccountTakenOn FOREIGN KEY (AccountId, AsAt) REFERENCES core.AccountTakenOn (AccountId, AsAt),
    CONSTRAINT CK_OpeningAccruedInterest_Amount CHECK (Amount >= 0)
);

DENY UPDATE, DELETE ON core.OpeningAccruedInterest TO core_module;
```

The two indexes by batch number are for the reads of a batch, which [MG5](mg5-load-and-the-migration-reconciliation.md) (R22 and R23) has added. No statement of MG3 reads by them.

## Routes and wire shapes

MG3 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds no health check and no field of one.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date is `yyyy-MM-dd`, and **a batch number** is a JSON number, whole, from 1 to 999999. A field that says nothing is left out.

**The read of a customer**, `GET /operator/core/customers/{customerNumber}`, gives one field more for a customer that was taken on, beside what CL2 R16 lists: `"takenOnBatchNumber": 1`.

**The read of an account**, `GET /operator/core/accounts/{accountNumber}`, gives one object more for an account that was taken on, beside what PE5 R17 lists:

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000037-000",
  "openedDate": "2026-12-06",
  "unusedSinceDate": "2025-09-09",
  "dormancyDate": "2026-09-09",
  "takenOn": {
    "batchNumber": 1,
    "asAtDate": "2026-12-05",
    "firstOpenedDate": "2025-03-22",
    "unusedSinceDate": "2025-09-09"
  }
}
```

The other fields are left out above, and are as they were. The `unusedSinceDate` of the account is the date on its balance row, which a use moves on. That of `takenOn` is the day that the account brought, and never changes. The `dormancyDate` of an account that is due lies in the past until the close that makes it dormant.

**The read of the interest of an account**, `GET /operator/core/accounts/{accountNumber}/interest`, gives two fields more for an account that has an opening accrued interest, beside what PE2 R33 lists: `openingAccruedInterest`, an amount written as `accruedInterest` is, and `openingAsAtDate`. For such an account with no accrual yet, `accruedThroughDate` is the day as at.

**A request id of a taking on.** `POST /operator/core/customers`, `POST /operator/core/accounts`, and the two routes of CL5 R22 that place a hold and an account freeze answer `400`, with the message of an invalid field, for a `requestId` that begins with `TKO-`. Nothing is written.

**The comparison of interest**, the reads of a posting and of the lines of an account, and the trial balance have the fields that they had. A `postingKind` may be `opening`.

## Test list

The tests are in the test project of the project that they test. Every test that takes anything on asks for a fresh test database (R33) and runs the checks of R34 after its own assertions. The R of each heading is the rule that the tests hold.

### R1 to R3 The scripts, the rights and the models

In `SchemaApplicator.Tests`, as the module login unless it says otherwise.

- The two scripts are applied after `0030`, and the journal has them. The check of who names which table passes (SK2 R35).
- A customer and an account with their take-on records, and an opening accrued interest, are written. A second take-on record of the customer, of the account, and a second opening accrued interest of the account are each refused.
- An `UPDATE` and a `DELETE` of each of the three tables are refused.
- Each of these is refused: a take-on record of a customer that is not there; a batch number of 0 and one of 1,000,000, in each of the two tables; a take-on record of an account as at its opening date, and one as at two days before it; a first opening day after the day as at; a day that the account brings after the day as at.
- Each of these is refused: an opening accrued interest of an account with no take-on record; one below zero; one as at another day than the take-on record; one in another currency than the account.
- A first opening day and a day that the account brings on the day as at are taken, and so are days before the first business date.
- The models of `Core.Accounts` and of `Core.Interest` agree with the database.

### R4, R5, R8 The kind, the batch number and the references

Domain tests of `Core.Ledger.Tests`.

- The word of the kind is `opening`, and the word is read back as the kind.
- A batch number: 1 and 999,999 are taken, and 0, -1 and 1,000,000 are not. 7 writes itself as `000007`.
- The references: `OPN-000001-A-57`, `OPN-000001-G-1010-NZD` and `OPN-000001-I-57`. An account id of 16 digits makes one, and one of 17 throws. A GL account number of 20 characters makes one.
- No reference of a taking on begins with `OP-`, `MB-` or `INT-`.

### R6, R7, R9, R10 The opening posting of a GL account

In `Core.Ledger.Tests`, on a database whose business date is 2026-12-06, with `1090-NZD` as the migration transit account unless it says otherwise.

- An asset that brings NZD 500.00: posted, as a debit of the asset and a credit of `1090-NZD`, of the kind `opening`, booked on 2026-12-06 with that value date, under `OPN-000001-G-1010-NZD`, and it says who asked.
- An expense that brings money is booked as the asset is. A liability, an equity account and an income account each: a debit of `1090-NZD` and a credit of the GL account.
- A liability that brings NZD -20.00: a debit of the liability and a credit of `1090-NZD`, of 20.00.
- The same request again: already posted, and nothing is written. With another amount: `referenceUsed`. Both also on 2026-12-07, after a close.
- As at 2026-12-04, as at 2026-12-06, and as at 2026-12-05 once the business date is 2026-12-07: `notTheDayBefore`, with the business date, and nothing is written.
- While the date is closing, and in a core with no business date: "try again later".
- A GL account that the chart lacks, and a migration transit account that it lacks: `unknownGlAccount`, each with its number. The same number for both: `sameGlAccount`. The customer deposits as the GL account, and as the migration transit account: `hasSubledger`. A migration transit account of USD beside money of NZD: `wrongCurrency`.
- Money of zero throws.
- Two requests at once for one GL account and one batch: one posting.
- An asset of 500.00 and a liability of 500.00 leave `1090-NZD` at zero, and the trial balance balances.
- The operator's reversal of the posting is refused, `notAMovement`, with `opening` (in `Core.Accounts.Tests`).

### R11 Numbers that the core does not issue

Domain tests of `Core.Accounts.Tests`.

- `C000001` and `C100000` are not in the core's range. `C100001` and `C999999` are.
- With New Zealand's rule as the core is composed: `99-0001-0000037-000`, and a number whose serial is the last below `050000` that gives one, are not of its own serials. `99-0001-0500007-000`, and the number of the last serial that the rule issues, are. What the rule issues, it calls its own.
- A rule that is composed with other serials answers by its own.

### R12, R13 Taking on customers

- A person and an organisation are taken on, with their numbers, kinds and names. The read of each gives the business date as its opening date, who asked, and the batch number. The count of the series `customer` has not moved.
- The same page again: each is already taken on, and nothing is written. Again under another batch number and another name of who asks: the same.
- A customer that is there with another name, and one with another kind: `customerNumberUsed`, and a warning is logged. The others of the page are taken on.
- `C100001`: `customerNumberOfTheCore`, whether or not the core has opened a customer of that number.
- One number twice in a page: the second is already taken on, or `customerNumberUsed` when it differs.
- While the date is closing: "try again later", and nothing is written.
- No customer, and 501 customers, throw. 500 are taken on.
- Two takings on at once of one customer: one row, and both are told taken on or already taken on.
- No log entry holds a name.
- A customer that was taken on is opened an account by the use case of CL2 R12, with a number that the core issues.

### R14 to R17, R19 Taking on accounts, in `Core.Accounts`

In `Core.Accounts.Tests`, by the operation, in a module transaction of the test, as the tests of a bank posting are. The business date is 2026-12-06.

- An account that brings NZD 1,250.00, a first opening day of 2025-03-22 and the day 2026-11-20: taken on. Its row has its number, its customer, its product, the product's currency and GL account, and the opening date 2026-12-06. Its balance row has 1,250.00, the last line number 1, nothing on hold, `open`, no freeze, and 2026-11-20. Its take-on record has the batch, 2026-12-05 and the two days.
- Its opening posting: the kind `opening`, under `OPN-000001-A-` and its id, a debit of `1090-NZD` and a credit that names the account with the line number 1, booked on 2026-12-06 with that value date.
- An account that brings zero: taken on, with no posting, the last line number 0, and no migration transit account asked for.
- An account with two holds, of 120.00 and 30.00: two holds, in that order, placed on 2026-12-06, an amount on hold of 150.00 and an available balance of 1,100.00. Holds of exactly the balance are taken. Holds of 0.01 more: `holdsAboveBalance`.
- An account with a freeze on debits, and one with a freeze on all activity: the freeze is in place, with its stated reason. One with a freeze on all activity and a hold: both are in place.
- A hold that was brought is released, and a freeze that was brought is lifted, by the use cases of CL5.
- Each refusal of the table that is `Core.Accounts`' to give, with nothing written of that account, and the others of the page taken on: `accountNumberOfTheCore`, `unknownCustomer`, `unknownProduct`, `wrongCurrency` for a balance and for a hold, `dayAfterTheDayAsAt` for each of the two days, and `noMigrationTransitAccount` for none named, for one that the chart lacks, for one of another currency and for one with a subledger.
- A page with accounts of NZD and of USD books each against the migration transit account of its currency.
- A credit and a debit of an account that was taken on are taken, and move the date since which it is unused to the business date. A debit of more than its available balance is refused, `insufficientFunds`. A debit of an account that was taken on with a freeze on debits is refused, `accountFrozen`.
- A credit with a value date of 2026-12-05: `valueDateBeforeOpening`.
- The count of the series `account` has not moved, and an account that is opened afterwards gets `99-0001-0500007-000`.
- On the real calendar, with a date that comes to its end before the second opening posting of a page, or before the first: the core is not taking business, for the page.

### R18 The date since which an account is unused

- An account that brought 2025-09-09: the read gives that date, and under a period of 365 a dormancy date of 2026-09-09. The comparison agrees.
- After a credit on 2026-12-07 the date is 2026-12-07. After a change to `dormant` and back to `open` on 2026-12-08 it is 2026-12-08. The comparison agrees each time.
- A reversal of that credit, an interest payment and a hold leave the date as it is.
- With the date on the balance row set by hand to the opening date: the comparison names the account, `unusedSince`, with both dates, and a proof run differs.
- Domain: the date by the records with a day of 2025-09-09, no use and no change is that day; with a use on 2026-12-07 it is 2026-12-07; without a take-on record it is as PE5 R8 has it.

### R20 The request ids of a taking on

- Domain: `TKO-C-C000005`, `TKO-A-99-0001-0000037-000`, `TKO-H-57-2`, `TKO-F-57`. An account number of 30 characters throws. A request id that begins with `TKO-` is one of a taking on, and `TK0-1` and `tko-1` are not.
- Each of the four routes answers `400` for `TKO-1`, and writes nothing. Each takes `TKO` and `XTKO-1`.

### R21 to R25 Interest, and the use case

In `Core.Interest.Tests`. The business date is 2026-12-06.

- An account under a product that pays interest, with 13.16: taken on. Its record has 13.16000000 as at 2026-12-05, and its interest row the same amount and date. The read of its interest gives both.
- With 0: a record of zero and an interest row of zero. Under a product that pays no interest, with 0: no record and no row. With 0.01: `interestUnderAProductThatPaysNone`, and nothing of the account is written.
- An opening accrued interest in another currency than the product's: `wrongCurrency`.
- A page of four accounts under two products of NZD that name the same two GL accounts, with 13.16, 0.004, 0.005 and 0: one posting of the kind `accrual` under `OPN-000001-I-` and the lowest id, a debit of the interest expense and a credit of the interest payable of 13.17, booked on 2026-12-06, which says who asked. The comparison of interest agrees.
- A page whose amounts all round to zero has no such posting. A page with products of two currencies has four lines.
- As at 2026-12-04: `notTheDayBefore` for the page, and nothing is written. While the date is closing: "try again later".
- On the real calendar, with a page of two accounts and a date that comes to its end at each of the five moments at which the use case or the engine takes it: "try again later", no account, no posting and no entry in the log. The same page is then taken on whole.
- The same page again: every account is already taken on, nothing is written, and no second posting is made.
- An account that is there with another balance, another first opening day, another day that it brings, another customer, another product, a hold more, a hold of another amount, another stated reason of a hold, another freeze, another opening accrued interest, and under another batch number: each `accountNumberUsed`, with a warning. An account that the core opened: the same.
- An account that was taken on, and whose hold was released and whose balance has moved since: the same request is already taken on.
- A page of 3 accounts of which the second is refused: the first and the third are taken on, and the posting of interest is of those two.
- No account, 501 accounts, and 5,001 holds throw. Two migration transit accounts for one currency throw.
- Two takings on at once of one page: each account once, one posting of interest, and every answer is taken on or already taken on.
- The first close, of 2026-12-06: the account with 13.16 has an accrual of that date, from its kept balance, and an accrued interest of 13.16 and the accrual. The comparison of interest agrees, and the interest row has the date 2026-12-06.
- An interest payment off the cycle on 2026-12-06, before the close: it pays 13.16, with its withholding, and the accrued interest counts from zero. After it the record counts no more: the comparison agrees after the next close.
- An account that was taken on with 13.16 is not closed, `accruedInterest`. One with 0.004 and no money is.
- The comparison of interest agrees on an account with a record, after its first accrual, after an interest payment on the next date, and after the close of that date, whose accrual the payment leaves alone. It names an account whose interest row is not what it brought.

### R26, R27

R26 is held by the tests of two at once above. R27 is held by the tests of R18, of R21 to R25, and of R35.

### R28 The adapter

In `Backends.NewCore.Tests`.

- Domain: a line of a posting of the kind `opening`, a credit of NZD 1,250.00, is a movement of the kind `ordinary`, a credit, with its dates and no booking reference.
- The activity of an account that was taken on with 1,250.00: one item, that movement, with the balance 1,250.00 at the end and the position `1:1`. After a credit of 10.00 a read after `1:1` gives that credit alone, and the balance 1,260.00.
- The activity of an account that was taken on with nothing and a freeze: no item, and a balance of zero. The account of the item before brings a hold and a freeze too, and neither is an item.

### R29 to R32 Reads, routes, logs and hosts

- The three routes give the fields of "Routes and wire shapes" for a customer and an account that were taken on, and none of them for one that the core opened.
- The comparison of interest, by its route, agrees on the small bank.
- A taking on logs one entry with its counts, and no name, no stated reason and no amount.
- In `Hosts.Tests`: `bank-api` on a database in which a test has taken on the small bank serves the three reads; both hosts start, and `core:books` is healthy after a proof run.
- The architecture test passes: no project has a new reference.

### R33 to R35 The fixture, the checks, and a bank that goes on

- In `Testing.Tests`, each on a fresh database into which the test writes rows by hand: every failure that R34 lists is found by its check, with a message that names the posting, the account or the customer; and the small bank, taken on by the fixture, passes all four.
- The checks pass on a database with nothing taken on, as before.
- The two tests of R35.

### R36, R37

No automated test. They are shown by hand, in the last step of the build:

1. A local bank from before MG3 is started without a reset, and the schema applicator applies the two scripts.
2. On a local bank on the new core, the chart of a core that is loaded is made by the requests of the guide, with `1090-NZD` and `1090-USD`.
3. The three reads are asked for a customer and an account that the core opened: none has a field of a taking on.
4. `POST /operator/core/customers` with the request id `TKO-C-C000001` is answered `400`.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`, under `docs/contracts/`, or in `Migration` and `Migration.Extract`.

1. **The posting kind `opening`, the batch number and the references, and what the adapter gives** (R4, R5, R8, and the domain code of R28). Red, then green. MG1 R10, R11 and R14 change in the green commit.
2. **The opening posting of a GL account** (R6, R7, R9, R10). Red, then green.
3. **Numbers that the core does not issue** (R11). Red, then green.
4. **Taking on customers** (R1 for `0031`, R2 and R3 for it, R12, R13, the form of R20 for a customer, and R29 and R30 for the read of a customer). The red commit has the script and the model. Red, then green.
5. **The checks of the ledger and of the subledger know a taking on** (R34, for the two). The red commit has the tests of `Testing.Tests`, which write rows by hand, and of which those with rows that are wrong fail. From here on no step lands code that the checks do not follow.
6. **Taking on accounts, in `Core.Accounts`** (R14 to R16, R19, the form of R20 for an account, and R26). Red, then green. Nothing calls the operation yet but its tests.
7. **The holds and the account freeze that an account brings** (R17, and the forms of R20 for them). Red, then green.
8. **The date since which an account that was taken on is unused** (R18, and R29 and R30 for the read of an account). Red, then green.
9. **A request id of a taking on is refused from an operator** (R20, R30). Red, then green.
10. **The check of interest knows a taking on** (R1 for `0032`, R2 and R3 for it, and R34 for the check). The red commit has the script, the model and the tests of `Testing.Tests`.
11. **The opening accrued interest, and taking on accounts** (R21 to R25, with R31 for it). Red, then green. From here on the fixture can take an account on (R33).
12. **The accrued interest counts from the record** (R22, for the comparison of interest and the read, with R29 and R30 for them). Red, then green.
13. **The adapter, on an account that was taken on** (R28). The tests, which pass when they are written, if step 1 gave the adapter its row: they add no behaviour.
14. **The small bank, and a bank that goes on** (R33, R35). The tests, which pass when they are written: they add no behaviour, and are held to the rules before them.
15. **The hosts** (R32). The tests of `Hosts.Tests`, which pass when they are written, if the steps before composed what they say.
16. **Wiring: how to work** (R36, R37). The guides, and the four steps shown by hand.

Packages used: none that the projects do not have.

MG3 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Batch number" and "Take-on record". |
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 15, 18, 19, 21 and 23: what this spec decides. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), [../adr/0009-accrual-interest-payment-and-withholding-tax.md](../adr/0009-accrual-interest-payment-and-withholding-tax.md), [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments, and [../adr/README.md](../adr/README.md) | ADR 0010 points 3, 11 to 13, 17, 19, 20, 26, 27, 35, 37 and 47, and "What is left open": that the core holds the day as at to its business date; who names the migration transit account; the kind, the references and the batch number; where the way in is; the take-on records; and the holds and the account freeze. ADR 0008 points 10, 30, 36, 40, 46 and 50: the fifth kind, the opening date, the date since which an account is unused, the comparison, the migration transit account and the checks. ADR 0009 points 12, 41 and 43: the opening accrued interest, the interest row, and the check. ADR 0001 points 20 and 36: the public interface that a load calls, in three projects. ADR 0002 point 13: the three tables that are written once. |
| When this spec is accepted | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md) | Section 7, rows 15, 18, 19, 21 and 23, as decided. The tracking table. "Current work". |
| Step 1 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [mg1-the-new-core-as-the-second-backend.md](mg1-the-new-core-as-the-second-backend.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md) | CL3 R11 and R12: the fifth kind, which MG3 adds and not MG5, and the references of a taking on. MG1 R10, R11 and R14: the row of the kind `opening`. PE2 R17: that a reference of a taking on meets none of interest. |
| Step 2 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | CL3 R20, and "CL3 leaves these to later items": the second use case of the ledger that posts. CL7 R15 and R16: the migration transit account as another GL account that a caller names, and the reversal that refuses the fifth kind. |
| Step 3, step 4 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [../operator-routes.md](../operator-routes.md) | CL2 R5 to R10 and R16, and what CL2 leaves to later items: a customer that was taken on, the range and the serials as a question, and the read of a customer. |
| Step 5 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [pe5-dormancy-and-other-end-of-day-rules.md](pe5-dormancy-and-other-end-of-day-rules.md) | CL3 R28, CL7 R24, CL5 R25 and PE5 R21: what the two checks hold since MG3. |
| Step 6 to step 8 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [cl6-the-subledger-against-the-gl-and-the-trial-balance.md](cl6-the-subledger-against-the-gl-and-the-trial-balance.md), [cl4-back-dated-postings-and-the-balance-on-any-date.md](cl4-back-dated-postings-and-the-balance-on-any-date.md), [pe5-dormancy-and-other-end-of-day-rules.md](pe5-dormancy-and-other-end-of-day-rules.md), [pe1-products.md](pe1-products.md), [../operator-routes.md](../operator-routes.md) | CL2 R11 to R14: an account that was taken on, and its locks. CL7 R8, R10 and R14: the balance row of such an account, and a way in that is no use. CL5 R10, R11, R13 and R14: a hold and an account freeze that were brought. CL6 R7 and R8, and PE5 R5, R8 and R9: the day of the take-on record in the place of the opening date. CL4 R9 and "What these rules do not see": the opening date of an account that was taken on. PE1 R17 and R24: an account that is taken on under a product. The changed text of the read of an account. |
| Step 9 | [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [../operator-routes.md](../operator-routes.md) | CL2 R16 and CL5 R22: a request id that the four routes refuse. |
| Step 10 to step 12 | [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md), [pe4-rwt-and-what-is-reported-to-inland-revenue.md](pe4-rwt-and-what-is-reported-to-inland-revenue.md), [../operator-routes.md](../operator-routes.md) | PE2 R14, R19, R22, R27, R30, R33, R36 and R37, and what PE2 leaves to later items: the opening accrued interest, the interest row that a taking on writes, the posting of the kind `accrual` that is no close's, and the check. PE6 R12, R24 and R31: the record in the sum. PE4 R15: that the first interest payment is taxed from the whole. The changed text of the read of the interest of an account. [PE7](pe7-the-dcs-single-customer-view.md) R6: the date beside the accrued interest of an account that has had no accrual. |
| Step 16 | [../guides/using-the-bank.md](../guides/using-the-bank.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | What R37 lists. MG2 R32 and R34, and "MG2 leaves these to later items": the number and the type of the migration transit account, and what the new core now offers. CL3 R29: the same number. |
| When MG3 lands | [../glossary.md](../glossary.md) | The rows "Taking on", "Opening date", "Opening posting", "Migration transit account", "Opening accrued interest", "Posting kind", "Posting reference", "Request id", "Customer", "Account", "Balance row", "Use of an account", "Interest row", "Accrued interest", "Accrual", "Dormant account", "Movement", "Load", "Batch number" and "Take-on record", as built. |
| When MG3 lands | [../README.md](../README.md), [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../overview.md](../overview.md) | "Current work", the tracking table, and rows 15, 18, 19 and 21, with what was built. Section 4.6 of the overview: that the new core takes a bank on. |
