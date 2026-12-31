---
title: "PE2: Accrual and interest payment"
status: accepted
language: en
created: 2026-12-26
updated: 2026-12-31
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/operator-routes.md
  - docs/overview.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
---

# PE2: Accrual and interest payment

The third item of the [PE roadmap](../roadmaps/pe-products-and-eod.md). It builds points 1 to 30, 41 and 43 of [ADR 0009](../adr/0009-accrual-interest-payment-and-withholding-tax.md), which settles what an accrual, an account's accrued interest and an interest payment are. It relies on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 19 to 33 for the unrounded amount and for rounding, which it builds; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 14 and 16 to 22 for the core projects and their one direction; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 17, 23 and 38 to 43 for tables that are written once, locks, and work in pages; on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) for postings, the kept balance and the posting reference; on [PE1](pe1-products.md) for products, rate sets, tiers and the day count; on [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) for a step, taking the closing date and a posting for a close; and on [CL7](cl7-postings-to-an-account.md) and [CL5](cl5-holds-account-freezes-and-account-states.md) for the lock on an account, the balance row and the states of an account.

This spec is `accepted` since 2026-12-26. It was written on the same day, when PE3 had landed, on top of ADR 0009, which was accepted before it. Two things were put right when it was read again before it was accepted: the year of the tests is closed by two requests and not by one (R38), and the behaviour commits 17 and 20 say from which commit `bank-api` serves the table of `Core.Interest`.

## Summary

PE2 makes the new core pay interest. After it each close of a business date accrues that day's interest for every account under a product that pays interest, as an unrounded amount, and books what the bank then owes to the GL. On the first day of a month it first pays each account the interest that had accrued, rounded once. An operator reads an account's accrued interest, its accruals and its interest payments, has an account that is to be closed paid off the cycle, and reads whether the GL agrees with what the accounts have accrued. No tax is withheld, and a back-dated posting changes no interest: those are PE4 and PE6.

It adds:

- in `Primitives`: `UnroundedAmount`, and rounding, which is its operation. In `Platform`: its mapping to a column;
- the third core project of this roadmap, `Core.Interest`, between `Core.Accounts` and `Core.Eod`, with its test project, its row in the table of ADR 0001 point 5 and in the architecture test;
- two schema scripts. One is `Core.Products`', and gives a product the two GL accounts that its interest is booked to. The other is the first of `Core.Interest`, with three tables: the accruals and the interest payments, each written once, and the accrued interest of each account, which is moved;
- in `Core.Ledger`: the posting kinds `accrual` and `interest`;
- in `Core.Products`: the two GL accounts of interest of a product, in its opening and in its reads;
- in `Core.Accounts`: a bank posting, which is how the bank's own posting reaches an account, in its caller's transaction and for many accounts at once; the state and the kept balance in the read of the accounts in pages; the change of a state as an operation in its caller's transaction; and a reversal that refuses a posting that is no movement;
- in `Core.Interest`: a day's interest, as domain code; accruing a business date and paying the interest of one, each in pages; an interest payment off the cycle; the change of the state of an account, which now asks whether interest has accrued; and four reads;
- in `Core.Eod`: two steps, `payInterest` and `accrueInterest`, before the proof step;
- six operator routes under `/operator/core/`, in a table of `Core.Interest`'s own, of which one moves there from `Core.Accounts`, and five routes that change;
- in both hosts: `Core.Interest` composed. No setting and no health check is added;
- under `tests/`: the test project `Core.Interest.Tests`, and in `Testing` a product that pays interest with its GL accounts, and the check of interest.

When PE2 has landed, the repository has these new files and folders:

```
database/schema/
  0023_product_interest_gl_accounts.sql
  0024_interest.sql
src/Core.Interest/
tests/Core.Interest.Tests/
```

`Core.Interest` references `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives` and `Platform`, and uses the ASP.NET Core framework for its logging and for what a host composes of it, as `Core.Accounts` does. It declares no package. `Core.Eod`, `BankApi`, `BankWorker` and `Testing` reference `Core.Interest`.

It leaves these to later items:

- what a back-dated posting, and a reversal of an old posting, change of interest: PE6 (ADR 0009 points 31 to 35). After PE2 such a posting changes no interest. Accrued interest below zero is PE6's too, and PE2 only says what an interest payment and a closing do when they meet it (R23, R26);
- the ledger's read of the sums of many accounts up to one value date, with its index, and the read of the back-dated lines of a business date (CL4, "The reads that PE2 will need"): PE6, which is the first item that reads a past balance of many accounts. The accrual reads the kept balance (R20);
- tax, the posting kind `tax`, a customer's tax data, and what is reported to Inland Revenue: PE4. After PE2 interest is paid in full;
- an interest payment that is taken back: not built. What was paid wrongly is put right by an operator, as money (R12);
- another cycle than monthly, and a product that says when it pays: the item that gives the bank such a product (R16);
- a product of PE1 that gets its GL accounts of interest later: not planned. A local database is reset (R8);
- the accrued interest of a migrated account: [MG3](mg3-the-load-path-in-the-new-core.md) R21 to R25 takes it on. Its level of the migration reconciliation: MG5;
- interest and tax as statement entries, and the new-core adapter: [MG1](mg1-the-new-core-as-the-second-backend.md) R10 and R38;
- the year of the closing demo, as a table by hand: the guide that says how the demo is run, when PE4 has landed (PE roadmap, section 7, row 6). PE2 has the examples of its own rules.

### The choices the roadmap left

ADR 0009 settles the directions of rows 18 to 20 and 22 of section 7 of the PE roadmap. This spec fixes what the ADR left to it, and decides row 21. It proposes the rest of row 2, and measures for row 31.

| Choice | Decided | Rule |
|---|---|---|
| The project, and the direction of its references (row 2) | As the roadmap proposes: `Core.Interest`, above accounts and below EOD. No tax is in it yet. | R1 |
| What makes an unrounded amount | The result of a calculation, which is a `decimal` that the type rounds to eight decimal places as it takes it; money, exactly; and money times a factor. Nothing reads one from text. | R2 |
| How rounding names its mode | The operation is given the mode, and there is one in PE2: half away from zero. PE4 adds another if the rule that it reads needs one (ADR 0004 point 24). | R3 |
| Which record names the GL accounts of interest (ADR 0009 point 15) | The product: two columns of its row, written at its opening and never changed. The database keeps each in the product's currency and without a subledger. Code keeps that one is an expense and the other a liability. | R5, R8 |
| What a product that pays interest and was opened before PE2 gets | Nothing. It is a product of PE1: its accounts get no accrual, as the accounts of a product that pays none get none. Such products are in local databases only. | R8 |
| The formula of a day's interest (ADR 0009 point 7) | In five steps, with one division and one rounding. The products of an amount and a rate are exact in `decimal`. | R15 |
| What an accrual holds beside its amount | The balance that it was worked out from, and the number of the rate set that held. With the tiers of that rate set and the day count of the product, the amount can be worked out again by hand. | R18 |
| Where the accrual reads the balance (ADR 0009 point 3) | From the balance row, in the read of the accounts in pages, which gives the state too. The ledger's read over many accounts that CL4 named is not built here: nothing of PE2 reads a past balance. | R10, R20 |
| How a page is made safe to run again | By keys and not by a lock: one accrual for an account and a date, one interest payment for an account and a date, the posting reference, and a write of the accrued interest that names the figure it changes from. | R19, R20, R23 |
| The posting of a day's accruals (ADR 0009 point 16) | One posting for each page, of the kind `accrual`, with a debit and a credit for each pair of GL accounts that the page's products name. A page whose amounts add up to nothing makes no posting. | R20 |
| The size of a page | 500 accounts, a constant of `Core.Interest`. | R20, R23 |
| When interest is due (ADR 0009 point 22) | On the first day of a calendar month, by one piece of domain code. No product says when it pays. | R16 |
| The form of the posting references (ADR 0009 point 27) | `INT-PAY-`, the business date and the account id, for an interest payment. `INT-ACC-`, the business date and the lowest account id of the page, for the posting of a page's accruals. | R17 |
| What `Core.Accounts` decides of the bank's own posting (row 21) | As suggested: a way in of its own, a bank posting. It takes the lock, the line number and the kept balance, is refused for no hold, no account freeze and no dormant state, and is not checked against the available balance. A closed account takes none. | R11 |
| A reversal of a posting of interest (row 21) | The use case that reverses refuses a posting whose kind is not `movement`. Nothing of PE2 takes an interest payment back. | R12 |
| Who keeps an account with accrued interest from being closed (row 22) | `Core.Interest`, as suggested: the use case that changes the state of an account moves up, with its route, as the route of a reversal moved from the ledger (CL7 R6). `Core.Accounts` keeps the steps, as an operation in its caller's transaction. | R13, R26 |
| What a closing does with accrued interest that rounds to zero (ADR 0009 point 29) | Nothing: it stays on the row of the closed account, where nothing reads it. No record is written for it. | R26 |
| An interest payment off the cycle (row 22) | A use case with no request id: it names a state, "what this account has accrued is paid". A repeat on the same business date is told what was paid. | R25 |
| What an operator reads of interest | An account's accrued interest with its rounding; its accruals, in pages by date; its interest payments, in pages; and the comparison of interest, which sets each interest payable GL account against the accounts. | R27 to R30 |
| Whether EOD proves interest as a step | No. The comparison of interest is a read, and the check of the tests runs after every test that closes a date. A step and a record of its own come with the item that needs them. | R30, R37 |
| The cost of a close (row 31) | Measured when PE2 lands, with the accounts of the closing demo, and written into the roadmap, with the memory that a run of the tests needs at its peak. | R38 |

Three of these differ from what the roadmap says. Its item PE2 has the ledger's read of the sums of many accounts built here: by ADR 0009 point 3 the accrual does not need it, and it goes to PE6. Row 11 of its section 7 has `2030-<CUR>` for tax withheld and names no GL account for interest that is owed: the local bank's chart gets `2020-<CUR>` for it (R39). And row 22 has only the closing move up from `Core.Accounts`: here the whole use case that changes a state moves, because it has one route and one request id for all three states.

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-26, after the scripts `0001` to `0022`, in a database made for the trial and dropped after it. The figures of the tables "A day's interest, by hand" and "A month of one account, by hand" were worked out by hand from R15, and each was then checked with a calculator of decimal numbers that shares nothing with the bank. The rest was read in the repository.

- **The scripts do what they are there for.** As a member of `core_module`: two products that pay interest were inserted with the same two GL accounts of interest, one that pays none with neither, and one that pays interest with neither, as a product of PE1 is. These were refused with error 547: a product whose interest expense is in another currency; one whose interest payable is a GL account number that the chart does not have; one whose interest expense has a subledger; one that says its GL accounts of interest have a subledger; one with only one of the two; one with both and no answer about a subledger; one that pays no interest and has both; and one that names the same GL account twice. An `UPDATE` that gave the product of PE1 its GL accounts was refused with error 229. Accruals, rows of accrued interest and an interest payment were inserted, and a row of accrued interest was updated. A second accrual of one account and date, a second row of accrued interest of one account, a second interest payment of one account and date, and a second interest payment of one posting were refused with error 2627. These were refused with error 547: an accrual below zero, in another currency than its account, of an account that is not there, and by the rate set 0; accrued interest in another currency than its account; and an interest payment of a posting that is not there, of zero, with an empty name, and in another currency than its account. An `UPDATE` and a `DELETE` of an accrual and of an interest payment, and a `DELETE` of a row of accrued interest, were refused with error 229.
- **The database does not keep the type of a GL account of interest.** A product whose interest expense was an asset was inserted. Code keeps the types (R8), and the check of R37 looks for them.
- **An unrounded amount comes back as it was written.** `0.19407100` was read back from a `decimal(23,8)` column with its eight decimal places.
- **The kept balance is the balance that ADR 0009 point 2 asks for.** While a date is closing no posting is made but by EOD, and no posting has a value date after its booking date (`CK_Posting_ValueDate`). So the sum of all of an account's lines, which the balance row holds (CL7 R8), is its balance on the value date that is closing.
- **The read of the accounts in pages gives no state and no balance** (PE1 R18). It reads `core.Account` alone, on a connection of its own. R10 adds the balance row, and lets a page read in its own transaction.
- **The three account postings each run a module transaction of their own**, with the kind `movement` written in their code (CL7 R13). CL7 left "a posting to an account that is made in its caller's own transaction, or for many accounts at once" to the item that needs one. R11 is that.
- **The use case that changes a state runs a module transaction of its own too** (CL5 R17), and nothing below `Core.Interest` can ask whether an account has accrued interest. R13 makes its steps an operation in its caller's transaction.
- **A step answers ended, stop asked or try again later, or throws** (PE3 R10). It has no answer for a date that is not closing. An operation of `Core.Interest` that is told so answers so, and its step throws (R21, R24).
- **The fixture closes a date by a run with the steps that the hosts compose** (PE3 R29). So from PE2 on every date that a test closes has its accruals, and every test that closes a date with accounts under a product that pays interest runs through R20.
- **The opening of a product has had no field for a GL account of interest**, and the local bank's three products that pay interest were made without one (PE1 R25). After PE2 a local bank that is not reset keeps them as products of PE1.
- **`2020-<CUR>` is free in the legacy bank's chart** (LG2 R3), which has `2010`, `2030` and `2900` among its liabilities. The legacy bank has no GL account for interest that is owed: its accounting is cash based (LG2 R9).
- **The legacy bank's example gives the same payment.** The account of LG4's "The interest of one account, by hand" earns 5.294811 in November 2026 and is posted 5.29 by Fineract. R15 and R22 give 5.29481100 and 5.29.

## Rules

The words of CL1, CL3, CL2, CL7, CL5, PE1 and PE3 hold here: the business date, taking the business date, taking the closing date, taking business, a module transaction, a picture, a use case, "try again later", who asks, a posting reference, a posting for a close, the balance row, the kept balance, the lock on an account, a product that pays interest, a rate set that holds on a date, the parts of a balance, a day count, a step, a page, a run of EOD. Words added below.

- **An unrounded amount** is an amount in one currency, kept to eight decimal places (R2). **Rounding** turns one into money (R3).
- **The GL accounts of interest** of a product are its **interest expense** and its **interest payable** (R8). **A product of PE1** pays interest and names neither.
- An account **earns interest** when its product pays interest and names its GL accounts of interest, and the account is not closed.
- **A day's interest** is the unrounded amount of R15. **An accrual** is its record, for one account and one business date (R18).
- **The accrued interest** of an account is the sum of its accruals since its last interest payment, with its interest adjustments since [PE6](pe6-interest-after-a-back-dated-posting.md), and **the interest row** is where it is kept (R19).
- **An interest payment** is the record of R22, with its posting. It is **on the cycle** when EOD made it, and **off the cycle** when an operator asked for it (R25). Interest is **due** on the dates of R16.
- **A bank posting** is the bank's own posting to an account, by the way in of R11.
- **The pay step** and **the accrual step** are the steps of R24 and R21.

### The project

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **`Core.Interest`.** A new project, `src/Core.Interest/MyBank.Core.Interest.csproj`, in the solution, with the test project `tests/Core.Interest.Tests`. It holds the new core's interest: a day's interest, the accruals, the accrued interest of each account, and the interest payments. Its tables are in the `core` module schema. It may reference `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives` and `Platform`, and no other project. `Core.Eod` may reference it, beside what it may reference already, and no other core project may. So the core projects are, from the bottom: `Core.Ledger`, `Core.Products`, `Core.Accounts`, `Core.Interest`, `Core.Eod`. "Any project above the hosts" means twelve rows, with `Core.Interest` among them, so both hosts and `Migration` may reference it. The row of `Backends.NewCore` does not change. `Core.*` now has five projects, and ADR 0001 point 7 holds for each. The table of ADR 0001 point 5 gets the row by an amendment, in the same change as the table that the architecture test holds. Every check of the architecture test that reads the projects above the hosts reads `Core.Interest` too (SK4 R3 to R8; CH2 R14 and R15), and the model check of the script tests reads its `DbContext` (CH2 R13). Tax gets no project: PE4 puts it into `Core.Interest`, apart by namespace (PE roadmap, section 7, row 2). | PE roadmap, section 7, row 2; ADR 0001 points 5, 6, 17, 22 and 44 to 46; SK1 R1, R2 and R7 | Architecture test |

### Unrounded amounts and rounding

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **`UnroundedAmount`** is a type of `Primitives`: an amount, which is a `decimal`, and a `Currency`. The amount has exactly eight decimal places, whatever the currency, and at most 15 digits before the point; it may be below zero. One is made in three ways. **From a calculation**: it is given the `decimal` that a calculation ended with and a currency, and rounds it to eight decimal places, half away from zero. That rounding is the last step of every calculation of an amount (ADR 0004 point 21), and it is here and nowhere else. **From money**: exactly, with zeros in the places that money does not have. **Zero**, of a currency. An unrounded amount can be added to, subtracted from and compared with one of the same currency, and negated; across two currencies each of these throws. `Money` times a `decimal` factor gives an unrounded amount, made as from a calculation. Nothing multiplies or divides an unrounded amount, there is no implicit conversion between it and `decimal`, and the only way from it to `Money` is rounding (R3). An amount with more than 15 digits before the point makes none: the operation fails. It writes itself as text in one form, in the invariant culture: an optional minus sign, digits, a point and exactly eight digits, with no sign for zero, as in `0.19407100`. Nothing reads one from text: no request carries an unrounded amount. | ADR 0004 points 8 to 11 and 19 to 22; ADR 0001 point 5 | Tests |
| R3 | **Rounding** is an operation of `UnroundedAmount`. It is given a rounding mode and gives `Money`: the amount to the nearest minor unit of its currency. PE2 has one mode, **half away from zero**: 0.125 becomes 0.13, −0.125 becomes −0.13, and for a currency with no decimal places 0.5 becomes 1. The mode is named by the caller in code, and no default of the language or of a library decides it. A second operation gives **the rounding difference**: the unrounded amount less the money that it rounds to, as an unrounded amount, which is at most half a minor unit either way. No other code of `src/` rounds an amount, and no SQL does: the architecture test fails on a rounding method of the base class library, and on a conversion of a `decimal` to an integer type, in every project but `Primitives` (SK4 R7 and R8), and it reads `Core.Interest` (R1). The tests of both types use currencies with no, two and three decimal places. | ADR 0004 points 23 to 25, 39, 41 and 42; SK4 R7 and R8 | Tests; architecture test |
| R4 | **The mapping.** `Platform` maps an `UnroundedAmount` to a `decimal(23,8)` column, with its currency from a column of the same row, as it maps `Money` (CH2 R7): the amount is read back with the currency of its row. The model check of the script tests fails for a column that is mapped from an `UnroundedAmount` and is not `decimal(23,8)` (ADR 0004 point 40). The types keep an amount with more than eight decimal places from reaching the driver, which would round it without an error (CH2 R8). | ADR 0004 points 15, 19 and 40; CH2 R6 to R8 and R13 | Script tests; tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The two scripts.** `database/schema/0023_product_interest_gl_accounts.sql`, owned by `Core.Products`, adds three columns to `core.Product`: the GL account number of its interest expense, that of its interest payable, and a column that says "no subledger" for the two foreign keys. All three may be empty, and it fills none. `database/schema/0024_interest.sql`, owned by `Core.Interest`, creates three tables in the module schema `core`: `core.Accrual`, `core.AccruedInterest` and `core.InterestPayment`. It inserts no row. If another script has taken a number on `master` first, these two take the next free numbers, in this order. The script tests learn the new project. `Core.Interest` is an owner that a script may name, and a script of it names objects in `core` only and grants and denies only to `core_module`. Inside `core` a foreign key may point from a table of `Core.Interest` to a table of `Core.Interest`, of `Core.Accounts`, of `Core.Products` or of `Core.Ledger`; from a table of `Core.Eod` to a table of `Core.Interest`; and from no table of another project to a table of `Core.Interest`. This changes SK2 R32, R35 and R36. | ADR 0002 points 14 to 17; ADR 0001 point 17; SK2 R32, R35 and R36; PE3 R2 | Script tests (SK2 R31 to R39; CH2 R12) |
| R6 | **The rights, and what the database keeps.** The second script denies `UPDATE` and `DELETE` on `core.Accrual` and on `core.InterestPayment` to `core_module`, and `DELETE` on `core.AccruedInterest`. So an accrual and an interest payment are written once, and a row of accrued interest is moved and never removed. The row of a product stays closed to updates (PE1 R3), and the new columns with it. The database keeps these. A product has both GL accounts of interest or neither, and one that pays no interest has neither. Each of the two is a GL account that exists, in the product's currency, with no subledger, and the two are not one. There is one accrual for an account and a business date. An accrual is of an account that exists, in that account's currency, not below zero, and by a rate set whose number is 1 or above. There is one row of accrued interest for an account, in the account's currency. There is one interest payment for an account and a business date, and one for a posting. An interest payment is of an account that exists, in its currency, of a posting that exists, of money above zero and of accrued interest above zero. The database does not keep these: that interest expense is an expense and interest payable a liability; that a product which is opened after PE2 and pays interest names both; that an accrual is of an account that earns interest, for a date on which it was not closed; that its amount is what R15 gives; that accrued interest is the sum of the accruals; and that the money of an interest payment is its accrued interest, rounded. Code keeps them (R8, R20, R23, R25), and the check of R37 holds every test to them. The tests of R15 hold the amount of an accrual too, and so do the tests of a year (R38) and of two months ([PE6](pe6-interest-after-a-back-dated-posting.md) R32), by calculations of their own. | ADR 0002 points 13 and 17; ADR 0009 points 9, 12, 15 and 25; ADR 0004 point 13 | The database; R8 to R26; the check of R37 |
| R7 | **The models.** The `DbContext` of `Core.Interest` is `InterestDbContext`. It maps the three tables of R5 and no other. It is made through `Platform` from `ConnectionStrings:Core`: alone, for a read that needs no transaction, or in a module transaction (CL1 R3). A currency, an amount, an unrounded amount, a business date and an instant are mapped as CH2 R7 and R4 say. `ProductsDbContext` maps the three new columns of `core.Product`. This adds to PE1 R5. | ADR 0002 points 22 and 24; ADR 0001 point 20; CH2 R6, R7 and R13; PE1 R5 | Script tests (CH2 R13); tests |

### Products, with their GL accounts of interest

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **The GL accounts of interest.** A product that pays interest holds two things more (PE1 R6): the GL account number of its **interest expense** and that of its **interest payable**. Both are GL accounts of the chart, in the product's currency, with no subledger; the first is an expense and the second a liability. Several products may name the same two. Neither ever changes. A product that pays no interest has neither. The opening of a product (PE1 R7) is given both for a product that pays interest, and neither for one that pays none: a request that does otherwise is outside its form. They are content: a product of the code that names another GL account of interest answers **open otherwise**, and both are given with what that product holds. At step 3 the use case has one reason more, looked for after `wrongCurrency`: `interestGlAccount`, with the GL account number and one of four words, for the interest expense first and then for the interest payable. `unknown`: the chart has no GL account of that number. `wrongCurrency`: it is in another currency than the product. `hasSubledger`: accounts stand under it. `wrongType`: the interest expense is no expense, or the interest payable no liability. Since 2026-12-29 there is a fifth, for the interest payable: `otherRole`, when it is the tax payable of another product (PE1 R7). The use case asks the ledger for both, by the read of CL3 R10. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R4) such a product names a third GL account too, its tax payable, which is looked at after these two. **A product of PE1** is one that pays interest and names neither: it was opened before PE2. Its accounts earn no interest, as the accounts of a product that pays none earn none, and nothing gives it its GL accounts: the row of a product is never updated. Such products are in local databases only, which can be reset (ADR 0002 point 37). After PE2 no use case opens a product that pays interest without both. This changes PE1 R4, R6 and R7. | ADR 0009 point 15; ADR 0008 point 46; PE roadmap, closing demo, step 1, and section 7, rows 11 and 19; PE1 R6 and R7; CL3 R8 and R10 | The database; tests |
| R9 | **The reads of a product.** The two reads of PE1 R8 give the two GL account numbers of a product that names them. The two reads of PE1 R13, of the rates on a date, give them too, beside the day count and the rate set: so a step of EOD learns from one read, for every product, whether its accounts earn interest, by which rates, and to which GL accounts. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R4) all four give the tax payable of a product that names one. This adds to PE1 R8 and R13. | PE1 R8 and R13; PE roadmap, principle 10 | Tests |

### Accounts, for interest

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **The accounts of a page, with their balances.** The read of the accounts with their products (PE1 R18) also gives, of each account, its account state and its kept balance, from the balance row, in the same statement, so that the two are of one moment. It is given a module transaction, or none: with one it reads in that transaction, and with none on a connection of its own, as before. It still takes no lock. A page of a step reads in its own transaction, after it has taken the closing date: nothing but EOD then changes a balance row, so what the page reads is the balance that ADR 0009 point 2 asks for. This changes PE1 R18. | ADR 0009 points 2, 3 and 5; ADR 0001 point 20; ADR 0008 points 29, 34 and 36; PE1 R18 | Tests |
| R11 | **A bank posting.** The public interface of `Core.Accounts` has one operation by which the bank's own postings reach accounts. It is given the module transaction of its caller; the business date `D` that the caller's run is closing, or none; the name of who asks; and 1 to 1,000 **bank postings**, in ascending order of the account ids, those of one account together and in the order in which they are to be posted. A bank posting is a posting reference; a posting kind, which is not `movement`; an account id; a side, credit or debit; a `Money` above zero; and the GL account number of the other side. It has no value date: it counts from its booking date. The operation goes through these steps. (1) It takes the business date, or with `D` the closing date (PE3 R5). When the core is not taking business, or `D` is not closing, that is its answer, for all, and nothing is written. (2) It reads each account that is named and takes the lock on it (CL7 R9), in ascending order of the ids. (3) For each bank posting, in order, it answers the first of these that holds. When a posting holds the posting reference, the ledger's answer from that posting (CL3 R15): **already posted**, or `referenceUsed`. **Refused**, `unknownAccount`: no account has the id. **Refused**, `wrongCurrency`: the money is in another currency than the account. **Refused**, `accountClosed`. Otherwise it gives the engine a posting of two lines, as CL7 R12 has them for a credit and for a debit, with the kind that was given, the line number of CL7 R10 and no narrative: for the close of `D` when `D` was given (PE3 R6). When the engine answers **posted**, it moves the balance row (CL7 R10), and answers posted, with the posting id and the booking date. A refusal of bookkeeping is given back as it is. So a bank posting is one more posting to an account: it takes the lock, a line number and the kept balance (ADR 0008 point 37). It differs from an account posting in four things. It has a kind of its own. It is refused for no hold, no account freeze and no dormant state, and a debit is not checked against the available balance: the bank books what it owes, and what it withholds from that. It is made in its caller's transaction, which commits it or rolls it back, so the caller's own records change with it or not at all. And many are made at once. The answer of one bank posting does not stop the next: the caller decides what an answer means. Only `Core.Interest` calls the operation, and no operator route does. The architecture test cannot see that, so review keeps it. This adds to CL7 R11 and R13. | ADR 0009 point 26; PE roadmap, section 7, row 21, and principles 1 and 10; ADR 0001 points 19 to 21; ADR 0008 points 10, 17 and 37; CL7 R9 to R13; CL5 R7; PE3 R5 and R6 | Tests; review, for who calls it |
| R12 | **A reversal reverses a movement.** The use case that reverses a posting (CL7 R16) has one reason of the bank's business more, looked for at its step 5 before `accountClosed`: `notAMovement`, with the posting kind, when the posting to reverse has another kind than `movement`. So no posting of the kind `accrual` or `interest` is reversed through the operator's route: a reversal alone would leave the accrued interest and the interest payment saying something else than the books (ADR 0009 point 28). PE2 builds nothing that takes an interest payment back. Money that was paid wrongly is put right by an operator, by a debit or a credit of the kind `movement`. This changes CL7 R16 and CL5 R8. | ADR 0009 point 28; PE roadmap, section 7, row 21; CL7 R16 | Tests |
| R13 | **Changing a state, in its caller's transaction.** The steps of CL5 R17 become an operation of the public interface of `Core.Accounts` that is given the module transaction of its caller, and what CL5 R17 is given. It commits nothing and rolls nothing back. Its steps, its answers and its log entries are those of CL5 R17, unchanged by PE2. [PE6](pe6-interest-after-a-back-dated-posting.md) R8 adds a reason: no account is closed on a business date on which a back-dated posting was booked to it. `Core.Accounts` no longer runs it in a module transaction of its own: the use case that an operator's request reaches is `Core.Interest`'s (R26), and `POST /operator/core/account-state-changes` leaves the table of `Core.Accounts` (R33). Only that use case calls the operation in `src/`, and review keeps it so: a caller that went past it would close an account with interest that was never paid. This changes CL5 R17, R22 and R23. | ADR 0009 point 29; PE roadmap, section 7, row 22; ADR 0001 points 17, 20 and 21; CL7 R6, as the pattern; CL5 R17 | Tests; review |

### The ledger

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **Two posting kinds.** The list of the ledger's code (CL3 R12) gets `accrual`, the posting of a day's accrued interest between interest expense and interest payable, which names no account; and `interest`, an interest payment into an account. The list then has three. The engine still decides nothing by a kind. `tax` is PE4's. This changes CL3 R12. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R23) one posting of the kind `accrual` is no day's: a taking on books what the accounts of a page had earned before they came, by the same lines. | ADR 0008 point 10; ADR 0009 points 16 and 19; CL3 R12; CH2 R20 | Tests |

### A day's interest

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **A day's interest** is domain code of `Core.Interest`. It is given a balance, which is a `Money`; the tiers of a rate set, in the currency of the balance; and the part of a year that the date counts as, which is two whole numbers, the days and the days of the year (PE1 R14). It gives an unrounded amount in the currency of the balance, worked out in this order. (1) The parts of the balance that lie in the tiers, by the calculation of PE1 R10: one `Money` for each tier, all zero for a balance of zero or below. (2) For each tier, its part times its annual rate, in `decimal`. The product is exact: an amount has at most four decimal places and a rate at most four. (3) The sum of the products of step 2, which is exact. (4) That sum times the days, and then divided by one hundred times the days of the year: one division, the last operation before the rounding. (5) The result, made an unrounded amount as from a calculation (R2): rounded to eight decimal places, half away from zero. Nothing is rounded before step 5, and no rate of a day is ever worked out. So a balance of zero or below earns zero, a date that counts as no day earns zero, and no day's interest is below zero. The calculation reads nothing and knows no day count and no number of days in a year: it is given both numbers. The table "A day's interest, by hand" has examples, and the tests hold the code to them. | ADR 0009 points 6 and 7; ADR 0004 points 20 and 21; PE roadmap, principle 6; PE1 R9, R10 and R14; ADR 0001 point 14 | Tests |
| R16 | **When interest is due.** Interest is due on a business date that is the first day of a calendar month, and on no other. This is one piece of domain code of `Core.Interest`, which is given a calendar date. No product says when it pays, and no setting does. | ADR 0009 point 22; LG4 R10 | Tests |
| R17 | **The posting references of interest.** `Core.Interest` makes its references in two forms, each by one piece of domain code. An interest payment: `INT-PAY-`, the business date on which it is booked as `yyyy-MM-dd`, a hyphen, and the account id. The posting of a page's accruals: `INT-ACC-`, the business date, a hyphen, and the lowest account id among the accruals that the page writes. An account has one interest payment for a business date at most (R22) and one accrual (R18), so no two postings of interest get one reference, on the cycle or off it. A reference is 35 characters at most (CL3 R11), which leaves 16 digits for the account id; an id with more makes no reference, and is a fault. An operator's references begin with `OP-` (CL3 R25), so none meets one of these. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R13 there is a third form, for the posting of a page's interest adjustments: `INT-ADJ-`, the business date, a hyphen, and the lowest account id among the interest adjustments that the page writes; and a fourth, for the posting of an interest write-off: `INT-WOF-`, the business date on which it is booked, a hyphen, and the account id. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R15 there is a fifth, for the posting of the tax of an interest payment: `INT-TAX-`, the business date of the interest payment, a hyphen, and the account id. A reference of a taking on begins with `OPN-` ([MG3](mg3-the-load-path-in-the-new-core.md) R8), so none meets one of these; that of a page's opening accrued interest is one of those, and not one of interest. | ADR 0009 point 27; ADR 0008 points 14 to 16; CL3 R11 and R25 | Tests |

A day's interest, by hand (R15). `SNZD` pays 3.65, `SUSD` 1.825, and `TNZD` 1.825 from 0.00, 3.65 from 10,000.00 and 5.475 from 50,000.00 (PE1 R25). The day count is actual/365, which gives 1 day of 365, so step 4 divides by 36,500.

| Balance | Rates | The sum of step 3 | The quotient of step 4 | A day's interest |
|---|---|---|---|---|
| NZD 1,000.00 | 3.65 | 3,650 | 0.1 | 0.10000000 |
| NZD 1,940.71 | 3.65 | 7,083.5915 | 0.194071 | 0.19407100 |
| NZD 0.01 | 3.65 | 0.0365 | 0.000001 | 0.00000100 |
| NZD 0.00 | 3.65 | 0 | 0 | 0.00000000 |
| NZD -5.00 | 3.65 | 0 | 0 | 0.00000000 |
| USD 100.00 | 1.825 | 182.5 | 0.005 | 0.00500000 |
| NZD 60,000.00 | The tiers of `TNZD` | 18,250 + 146,000 + 54,750 = 219,000 | 6 | 6.00000000 |
| NZD 10,000.01 | The tiers of `TNZD` | 18,250 + 0.0365 = 18,250.0365 | 0.500001 | 0.50000100 |
| NZD 100.00 | 5 | 500 | 0.0136986301… | 0.01369863 |
| NZD 50.00 | 5 | 250 | 0.0068493150… | 0.00684932 |
| JPY 1,000,000 | 0.1 | 100,000 | 2.7397260273… | 2.73972603 |
| KWD 1,234.567 | 2.5 | 3,086.4175 | 0.0845593835… | 0.08455938 |

The ninth decimal place decides the eighth: for NZD 50.00 it is 5, and the eighth goes up from 1 to 2. With a day count that gives 2 days of 360 for a date, NZD 1,000.00 at 3.65 earns 3,650 × 2 ÷ 36,000 = 0.2027777777…, which is 0.20277778; and with one that gives no day, nothing.

### Accrual

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **An accrual** is one row, written once: the account, the business date, the day's interest as an unrounded amount in the account's currency, the balance that it was worked out from, and the number of the rate set that held. There is one for an account and a business date. Every account that earns interest has one for every business date that closed by a run from PE2 on, from its opening date to the day before it was closed; a day that earned nothing has one of zero. An account that does not earn interest has none: an account of CL, one under a product that pays none, and one under a product of PE1. An accrual says nothing of the tiers and of the day count: the product of the account and the number of the rate set give both, and neither ever changes (PE1 R6, R10). Only R20 writes an accrual. | ADR 0009 points 9 to 11 and 13; ADR 0002 points 13 and 43; PE1 R6 and R10 | The database; tests; the check of R37 |
| R19 | **The interest row.** `Core.Interest` keeps one interest row for each account that has had an accrual. It holds the **accrued interest**, an unrounded amount in the account's currency, and the business date of the account's last accrual. The first accrual of an account writes the row. After that an accrual raises the accrued interest by the day's interest and writes its date, and an interest payment sets the accrued interest to zero. An account with no interest row has accrued nothing. The accrued interest is the sum of the account's accruals whose business date is on or after the business date of its last interest payment, and of all its accruals when it has had none: an interest payment that is booked on `D` pays what had accrued up to the day before `D` (R22). Every write of the row names the accrued interest that it changes from, and a write that finds another figure changes nothing and is a fault: so two pieces of work that read one row at once cannot both write it. The row is never removed. It is not part of the ledger, and holds nothing that the accruals and the interest payments do not say. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R12 an interest adjustment moves the accrued interest too, by its amount, up or down, and leaves the date of the last accrual as it is. An interest write-off sets it to zero, as an interest payment does. The accrued interest is then the sum of the accruals and of the interest adjustments whose business date is on or after the one on which it last started again, at an interest payment or at a write-off, and it may be below zero. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R22) an account that was taken on under a product that pays interest has its interest row from the taking on: with its opening accrued interest, and with the day as at as its date until the first accrual. In the sum the opening accrued interest is an accrual of that day. | ADR 0009 point 12; PE roadmap, principle 7; ADR 0008 point 36, as the pattern | The database, for one row of an account; tests; the check of R37 |
| R20 | **Accruing a business date.** The public interface of `Core.Interest` has an operation that is given a business date `D` and the signal of a stop, and makes the accruals of `D`. It first reads the rates of `D` for every product, by the read of PE1 R13 with R9. Then it goes through the accounts in pages of 500, in ascending order of the account ids, from the first. Each page is one module transaction, run in the way of CL3 R1, which goes through these steps. (1) It takes the closing date `D` (PE3 R5). When `D` is not closing, the operation answers **not closing**, with the reason, and makes no further page. (2) It reads the page, in its transaction (R10). (3) It leaves out every account that does not earn interest: one with no product, one whose product pays none or is a product of PE1, and one that is closed. (4) It reads, for the accounts that are left, which have an accrual of `D`, and their interest rows, and leaves out those that have the accrual. (5) For each account that is left it works out the day's interest (R15) from the kept balance, the tiers of the rate set that holds on `D`, and the part of a year that `D` counts as by the day count of the product. It writes the accrual (R18) and the interest row (R19). And it works out the account's **GL amount**: the accrued interest after the accrual, rounded, less the accrued interest before it, rounded (R3). It is money, and may be zero. (6) It adds the GL amounts up for each pair of an interest expense and an interest payable that the products of the page name, and makes one posting for the close of `D` (PE3 R6), of the kind `accrual`, under the reference of R17, with `eod` as who asks and no narrative. For each pair whose total is above zero it has a debit of the interest expense and a credit of the interest payable, of the total; for a total below zero the sides are exchanged, and the money is the total without its sign; a pair whose total is zero has no line. The pairs are in the order of the GL account numbers of their interest expense, and then of their interest payable. When no pair has a line, no posting is made. An answer of the engine other than posted is a fault, and the page is rolled back. A page with fewer than 500 accounts is the last. After it the operation answers **accrued**, with the number of the accruals of `D`, read in one statement. When the stop is signalled it begins no further page, and answers **stopped**. When a page is given "try again later", so is the operation. So the operation can be run again for `D` any number of times: a page that committed is found done by its accruals, and a page that did not wrote nothing. The accruals, the interest rows and the posting of a page are one transaction, so at every moment each interest payable GL account holds the sum of the rounded accrued interest of its accounts. No total is rounded: each is a sum of money. The operation reads no system time, and works out nothing for another date than `D`. Only the accrual step calls it. | ADR 0009 points 2, 3, 9 to 12 and 14 to 18; ADR 0004 points 26 to 29; ADR 0002 points 23, 38 and 43; PE3 R5, R6 and R10; PE roadmap, principles 1 to 5 and 10 | The database; tests; the check of R37 |
| R21 | **The accrual step** is a step of `Core.Eod` (PE3 R10) with the name `accrueInterest`. For a business date `D` it calls the operation of R20. Accrued is ended, with that number as the count: the accruals of `D`, whichever attempt wrote them. Stopped is not ended, and so is "try again later". Not closing, because the date is closed, is date closed (PE3 R10); for any other reason it is thrown. Its place in the step list is after the pay step and before the proof step, and after every step of a later item that books to an account: the balance that it reads has to be the balance of `D` at its close (ADR 0009 point 2). Review keeps that place. | ADR 0009 points 2 and 11; PE3 R10 and R11 | Tests; review, for the place of a later step |

A month of one account, by hand (R15, R19, R20, R23). The account runs under `SNZD` and was opened on 2026-11-01. It has the four movements of LG4's example: a credit of 1,940.71 on the 1st, a debit of 808.55 on the 10th, a credit of 1,504.60 on the 22nd and a debit of 305.84 on the 25th, each with its booking date as its value date.

| Business dates | Balance | A day's interest | Days | Accrued interest after the last of them |
|---|---|---|---|---|
| 2026-11-01 to 2026-11-09 | 1,940.71 | 0.19407100 | 9 | 1.74663900 |
| 2026-11-10 to 2026-11-21 | 1,132.16 | 0.11321600 | 12 | 3.10523100 |
| 2026-11-22 to 2026-11-24 | 2,636.76 | 0.26367600 | 3 | 3.89625900 |
| 2026-11-25 to 2026-11-30 | 2,330.92 | 0.23309200 | 6 | 5.29481100 |

The GL amounts of the first four days are 0.19, 0.20, 0.19 and 0.20: the accrued interest is 0.19407100, 0.38814200, 0.58221300 and 0.77628400, which round to 0.19, 0.39, 0.58 and 0.78. The GL amounts of the thirty days add up to 5.29. In the close of 2026-12-01 the pay step pays 5.29, booked and valued on that date, and the accrued interest starts again from zero: the rounding difference of 0.00481100 is dropped. The accrual step of the same close then finds a balance of 2,336.21, and the accrual of 2026-12-01 is 0.23362100.

Small balances. An account that holds 5.00 under `SNZD` from 2026-11-01 earns 0.00050000 a day. Its GL amount is zero for nine days and 0.01 on the tenth, when its accrued interest is 0.00500000. On 2026-12-01 it is paid 0.02, for 0.01500000. An account that holds 0.50 earns 0.00005000 a day. On 2026-12-01 its accrued interest is 0.00150000, which rounds to zero: it is paid nothing, and the accrued interest stays. Its GL amount is 0.01 on 2027-02-08, the hundredth day, and it is paid 0.01 on 2027-03-01, for 0.00600000.

### Interest payment

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **An interest payment** is one row, written once: an id, which the database gives; the account; the business date on which it was booked; the accrued interest that it paid, an unrounded amount above zero; the money, which is that accrued interest rounded half away from zero, and is above zero; its posting; whether it was off the cycle; the name of who asked; and the system time. There is one for an account and a business date at most. Its posting is a bank posting (R11) of the kind `interest`: a debit of the interest payable of the account's product, and a credit of the account, of the money, with the business date as its booking date and as its value date. An interest payment pays what had accrued up to the close of the business date before the one on which it is booked: the accruals from the date of the interest payment before it, or from the first, to that day. The posting, the row and the interest row, whose accrued interest goes to zero (R19), are written in one transaction. The rounding difference is dropped, and is not recorded: it is the accrued interest of the row less its money. Accrued interest that rounds to zero, or to an amount below zero, makes no interest payment and no posting, and stays as it is. So the posting of an interest payment lowers the interest payable by what the accruals of R20 raised it by for the account, exactly. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R12 an interest payment pays the interest adjustments of the same dates with the accruals, and lowers the interest payable by what both moved it by. The dates begin at an interest write-off, when one came after the interest payment before it. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R15 an interest payment under a product that names a tax payable has a withholding, which is written in the same transaction, with a second posting when the tax is above zero. The money of the interest payment is before tax. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R22) the first interest payment of an account that was taken on pays its opening accrued interest with the accruals, as one amount, rounded once. | ADR 0009 points 19 to 21 and 25; ADR 0004 points 23, 26 and 27; ADR 0002 point 13 | The database; tests; the check of R37 |
| R23 | **Paying the interest of a business date.** The public interface of `Core.Interest` has an operation that is given a business date `D` and the signal of a stop, and makes the interest payments on the cycle that are booked on `D`. When interest is not due on `D` (R16) it answers **paid**, with the count zero, and reads nothing. Otherwise it reads the products as R20 does, and goes through the accounts in pages of 500, as R20 does. Each page is one module transaction, run in the way of CL3 R1. (1) It takes the closing date `D`. When `D` is not closing, the operation answers **not closing**. (2) It reads the page, in its transaction (R10). (3) It leaves out every account that does not earn interest. (4) It reads, for the accounts that are left, their interest rows, which have an interest payment of `D`, and which have an accrual of `D`. It leaves out an account with no interest row; one that has an interest payment of `D`, which an earlier attempt or an operator made; one that has an accrual of `D`, because its payment step is over; and one whose accrued interest does not round to an amount above zero. (5) It gives `Core.Accounts` one bank posting for each account that is left (R11), for the close of `D`, with `eod` as who asks: the reference of R17, the kind `interest`, a credit of the accrued interest rounded, with the interest payable of the account's product as the other side. (6) For each that is answered posted it writes the interest payment (R22), on the cycle, and the interest row. One that is answered already posted was paid by another run since step 4, and nothing is written for it. Any other answer is a fault, and the page is rolled back. After the last page the operation answers **paid**, with the number of the interest payments on the cycle that are booked on `D`. A stop and "try again later" are as in R20. So the operation can be run again for `D`: an account that was paid is found paid, and one that had nothing to pay is looked at again and still has nothing, because no accrual of `D` is made before the pay step has ended. It pays whatever stands in the interest row, also accruals of months before the last one that had rounded to nothing. No operator and no setting gives an amount. Only the pay step calls it. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R16 a page also reads the tax data of its customers, gives `Core.Accounts` the tax of an account as a second bank posting right after its interest, and writes the withholding with the interest payment. An account whose interest and tax are not answered alike is a fault. Since 2026-12-29 step 4 also leaves out an account whose balance on a past value date is lower by the back-dated lines of `D` ([PE6](pe6-interest-after-a-back-dated-posting.md) R4). It is lower when, on any of their value dates, the debits up to that date add up to more than the credits up to it. The books then say already that the account did not earn all that it has accrued, and the adjustment step of the same close puts that right (PE6 R14). What is left is paid with the next interest payment: a month later, or off the cycle from the next business date on (R25). A credit that comes late lowers no balance, and neither does one that is reversed on the day it was booked: such an account is paid. Nothing is booked back while `D` is closing, so every attempt leaves out the same accounts. | ADR 0009 points 19 to 23, 25 and 27; ADR 0002 point 43; PE3 R5, R6 and R10; PE roadmap, principles 1 to 5 and 13 | The database; tests; the check of R37 |
| R24 | **The pay step** is a step of `Core.Eod` with the name `payInterest`. For a business date `D` it calls the operation of R23, and its answers are turned as R21 turns those of R20. Its count is the number of interest payments on the cycle that are booked on `D`, and zero on a date on which interest is not due. It is before the accrual step, so that the interest that is paid on `D` is in the balance that the accrual of `D` reads (ADR 0009 point 23). With PE2 the step list is `payInterest`, `accrueInterest`, `proveBooks`. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R15 `adjustInterest` comes after `accrueInterest`, and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R11 `makeDormant` after that, before `proveBooks`: an interest payment that is booked on `D` holds no interest adjustment of `D`. This changes PE3 R11. | ADR 0009 points 22 and 23; PE3 R10 and R11 | Tests |
| R25 | **An interest payment off the cycle.** `Core.Interest` has a use case that is given an account number, which the rule has read, and the name of who asks. It is one module transaction, run in the way of CL3 R1, and answers at the first of these steps that gives an answer. (1) It takes the business date. (2) It reads the account, by the read of `Core.Accounts`: **refused**, `unknownAccount`, when there is none. (3) It reads the interest payment of the account that is booked on the business date. When there is one, the answer is **already paid**, with that interest payment, whatever the state of the business date. (4) When the core is not taking business, the answer is "try again later". (5) **Refused**, `accountClosed`. (6) It reads the interest row. With none, or with accrued interest that does not round to an amount above zero, the answer is **nothing to pay**. (7) It gives `Core.Accounts` one bank posting, with no date of a close and the operator's name as who asks: the reference of R17, the kind `interest`, a credit of the accrued interest rounded, with the interest payable of the account's product as the other side. Answered posted, it writes the interest payment, off the cycle, and the interest row, and answers **paid**, with the interest payment. Answered `accountClosed`, it gives that refusal. Answered already posted, another request paid at the same moment: the use case is run once more, and is answered at step 3. So it pays what had accrued up to the last close, by the rules of every interest payment (R22). It is given no amount and no date. It has no request id: it names a state, "what this account has accrued is paid", and a repeat is harmless on the same business date and on any later one, where it pays what has accrued since, or finds nothing to pay. An account that is frozen or dormant is paid like any other (R11). When the close of that business date then finds interest due, the pay step passes the account over (R23). Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R17 the tax of it is withheld too, by the tax data of the customer that holds at that moment, and both answers give the interest payment with its withholding. Since 2026-12-29 there is one step more between steps 6 and 7: **refused**, `backDatedToday`, with the business date, when a back-dated line of the business date names the account ([PE6](pe6-interest-after-a-back-dated-posting.md) R4), whether it is a debit or a credit. What such a posting changes of the account's interest is worked out when the date closes (PE6 R14), and until then nobody knows what the account has earned. An operator who is told it asks again on the next business date. The look takes no lock on the account. A back-dated posting that comes right after it is like one that comes after the interest payment: the interest payment stays, and the next one carries the difference (ADR 0009 points 31 and 33). | ADR 0009 points 24 and 25; ADR 0007 points 3, 29 and 31; PE roadmap, section 7, row 22, and principle 13; CL5 R7; PE6 R4 and R8, as the pattern | The database; tests |
| R26 | **Changing the state of an account, and an account that closes.** `Core.Interest` has the use case that changes the state of an account. It is given what CL5 R17 is given: a request id, an account number, the state to go to, a stated reason and the name of who asks. It is one module transaction, run in the way of CL3 R1. (1) It takes the business date. (2) When the state to go to is `closed` and the core is taking business, it reads the account and, when there is one, its interest row. When the accrued interest does not round to zero, the answer is **refused**, `accruedInterest`, with the accrued interest and what it rounds to. (3) Otherwise it gives the request to the operation of `Core.Accounts` (R13), in its own transaction, and gives back what that answers: changed, already changed, request id reused, a refusal of CL5 R17, or "try again later". So an account is closed only when its accrued interest rounds to zero, whether it is above zero or below. An operator who is told `accruedInterest` asks for an interest payment off the cycle (R25), empties the account, and closes it, all on one business date. Only an account to which a back-dated posting was booked on that date waits for the next one: the refusal `backDatedToday` of [PE6](pe6-interest-after-a-back-dated-posting.md) R8, which this use case gives back as it is. The check needs no lock on the account. The use case holds the business date lock in shared mode from step 1 to its end, so no close starts and no accrual is made while it runs, and the one thing that can change the interest row meanwhile is an interest payment off the cycle, which takes it to zero. What is left on the interest row of a closed account is less than half a minor unit, and is a rounding difference: it is never paid, no record is written for it, and it stays on the row. The read of R27 still gives it, and the comparison of R30 counts it as what it rounds to, which is zero. A closed account gets no accrual and no interest payment (R20, R23, R25). The reason `accruedInterest` is looked for before the reasons of CL5 R17, and for a closed account it never holds. A change to `open` or to `dormant` asks nothing of interest. This changes CL5 R16 and R17. | ADR 0009 points 29 and 30; PE roadmap, section 7, row 22; ADR 0003 point 22; ADR 0001 points 17, 20 and 21; CL5 R16 and R17; CL7 R6 and R16, as the pattern | Tests; review, for who calls the operation of R13 |

### Reads

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **The interest of an account.** The public interface of `Core.Interest` has a read that is given an account number, which the rule has read. It answers **unknown account**; or the account number, the product code or none, the currency, the accrued interest as an unrounded amount, what it rounds to as `Money`, and the business date of the account's last accrual, or none. An account with no interest row has accrued zero, and no date. The read is one statement of `Core.Interest`'s own after the read of the account, takes no lock, and is answered whatever the state of the business date. What it rounds to is what an interest payment would pay now, when it is above zero. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R29) it also gives the opening accrued interest of an account that was taken on, and the day as at, or none. For such an account with no accrual yet, the date beside the accrued interest is the day as at. | PE roadmap, items, PE2, and closing demo, step 3; ADR 0007 point 30; ADR 0001 point 20 | Tests |
| R28 | **The accruals of an account.** A read that is given an account number and a business date, and gives the accruals of the account whose business date is on or after that date, in the order of their dates, 100 at most, each with its date, its amount, the balance that it was worked out from and the number of its rate set, and whether there are more. It answers **unknown account** for a number that no account has. It is one statement, by the primary key, and takes no lock. | PE roadmap, items, PE2, and closing demo, step 3; ADR 0007 point 30 | Tests |
| R29 | **The interest payments of an account.** A read that is given an account number and an interest payment id, and gives the interest payments of the account with a higher id, in the order of their ids, 100 at most, each with what R22 lists, the id of its posting among it, and whether there are more. Given zero it reads from the first. It answers **unknown account** for a number that no account has. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R20 it also gives the tax that was withheld from each, and what the customer kept. | PE roadmap, items, PE2, and closing demo, step 4; ADR 0007 point 30; PE3 R21, as the pattern | Tests |
| R30 | **The comparison of interest.** A read of `Core.Interest` that changes nothing and is made in one picture (CL7 R1). For each GL account that a product names as its interest payable, in the order of the GL account numbers, it gives two figures: the balance of the GL account as the books stand, from the ledger's read (CL3 R22), which is given the picture; and the sum, over the accounts whose products name it, of the accrued interest of each, rounded. It gives their difference, and whether they **agree**, which is that the difference is zero. Beside them it gives the number of accounts, not closed, whose accrued interest is not the sum of their accruals since their last interest payment (R19), and the account numbers of the first 100 of them, in the order of their ids. The whole **agrees** when every GL account does and that number is zero. The two figures of a GL account are written by different code in different tables: the first by the ledger, from the postings of R20 and R22, and the second by `Core.Interest`, on the interest rows. It rounds each account by itself, in code, and adds up money. It records nothing, logs nothing and changes no health check: a difference is a result. This adds to CL3 R22, whose read is given a module transaction or none. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R24 the sum for an account counts the interest adjustments with the accruals, and begins at its last interest payment or its last interest write-off, whichever is later; and the second figure of a GL account may be below zero, as its balance then is. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R29) the sum for an account also counts its opening accrued interest, as an accrual of the day as at. | ADR 0009 points 12, 17 and 43; PE roadmap, principle 7, and closing demo, step 12; ADR 0002 point 40; ADR 0004 point 29; CL6 R7, as the pattern | Tests |

### Locks, and what is logged

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R31 | **The locks, and their order.** A page of R20 takes the business date lock in shared mode, by taking the closing date, and no other lock: it posts to no account. A page of R23, and the use case of R25, take the business date lock first, and then the lock on each account that is paid, in ascending order of the ids, inside the operation of R11. The use case of R26 takes the business date lock, and then the lock on its account, inside the operation of R13. `Core.Interest` takes no lock of its own on a row of its tables: what keeps two pieces of work from writing one thing twice is the key of an accrual, the key of an interest payment, the posting reference, and the write of an interest row that names the figure it changes from (R19). A transaction that loses to one of them is rolled back whole, and its use case or its page is run again and finds the work done. So the order of ADR 0002 point 41 holds, and a page that the EOD lock no longer guards (PE3 R16) writes nothing twice. | ADR 0002 points 39, 41 and 42; ADR 0003 point 22; PE3 R5 and R16; CL7 R9 | Tests |
| R32 | **What is logged and counted.** By `Core.Interest`, one entry of level `Information` each, after the transaction has committed: when the accruals of a business date are done, with the date and their number; when the interest payments of a business date are done, with the date and their number; when an interest payment off the cycle is paid, with the account number, the id of the interest payment and who asked; and when a change of state is refused for accrued interest, with the account number. A page logs one entry of level `Debug`. No entry holds an amount, and none of a step holds an account or a customer (PE3 R24). The meter `MyBank.Core` gets two counters: `mybank.core.interest.accruals`, which goes up by the number of accruals that a page wrote, and `mybank.core.interest.payments`, which goes up by 1 with each interest payment, with the attribute `occasion`, `cycle` or `offCycle`. The entries and the counters of the two steps are those of PE3 R24. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R26 there is an entry of level `Information` when the interest adjustments of a business date are done, with the date and their number, and a third counter, `mybank.core.interest.adjustments`, which goes up by the number of interest adjustments that a page wrote. There is also one when accrued interest is written off, with the account number, the id of the write-off and who asked, and with no amount and no reason. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R24 there is a fourth counter, `mybank.core.interest.withholdings`, which goes up by 1 with each withholding, with the attribute `treatment`. | PE3 R24; CL7 R20, as the pattern; PE roadmap, principle 11 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **The table of `Core.Interest`, and its six routes.** `Core.Interest` gives its operator routes in one public table of its own (CH2 R61; CL1 R25), each under `/operator/core/`, and `bank-api` hands it to the operator frame beside the tables of the other core projects. `GET /operator/core/accounts/{accountNumber}/interest` gives the read of R27, and since [MG3](mg3-the-load-path-in-the-new-core.md) (R29) `openingAccruedInterest` and `openingAsAtDate` for an account that was taken on with interest. `GET /operator/core/accounts/{accountNumber}/accruals/{fromBusinessDate}` gives the read of R28. `GET /operator/core/accounts/{accountNumber}/interest-payments/{afterInterestPaymentId}` gives the read of R29. `POST /operator/core/interest-payments` calls the use case of R25. `GET /operator/core/interest-comparison` gives the read of R30. `POST /operator/core/account-state-changes` calls the use case of R26: it leaves the table of `Core.Accounts`, which then holds nineteen routes (twenty since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R17), with its request and its answers as CL5 has them and one reason more. **Five routes change.** `POST /operator/core/products` takes `interestExpenseGlAccountNumber` and `interestPayableGlAccountNumber`, and has the reason `interestGlAccount` (R8). `GET /operator/core/products`, `GET /operator/core/products/{productCode}` and `GET /operator/core/products/{productCode}/rates/{businessDate}` write the two GL account numbers (R9). `POST /operator/core/reversals` has the reason `notAMovement` (R12): its request does not change. A value outside its form is refused with `invalidRequest` before anything is read: an account number, a date, an id that is not a whole number from 0 with at most 18 digits, a GL account number, and a product that pays interest with only one of the two GL accounts of interest, or one that pays none with either. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R12) `POST /operator/core/account-state-changes` also refuses a request id that begins with `EOD-`, which is EOD's. Each route does nothing but call its project and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. No route makes an accrual, starts a step, or names the amount or the date of an interest payment (PE roadmap, principle 13). `docs/operator-routes.md` gets a row and a `curl` request for each of the five new routes, the moved route under its new project, and the changed text of the others, in the commit that adds or changes the route (CH2 R63). This changes CL1 R25, CL5 R22, CL7 R21 and PE1 R21. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R27 the table holds ten routes: also `POST /operator/core/interest-write-offs`, which calls the use case that writes accrued interest off, and the reads of the interest adjustments of an account, of the days of one, and of its interest write-offs. No route makes an interest adjustment. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R25 the table holds fourteen routes, two for the tax data of a customer and two for the tax report among them, and the two of interest payments write the tax that was withheld. Since [PE7](pe7-the-dcs-single-customer-view.md) R10 it holds sixteen, the two reads of the single customer views among them. | ADR 0007 points 3, 7 to 9, 28 to 31, 41, 43 to 46 and 48; PE roadmap, section 7, row 6, and principle 13; CL1 R25 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R34 | **Composing.** Both hosts compose `Core.Interest`, after `Core.Accounts` and before `Core.Eod`: its store over `ConnectionStrings:Core`, the operations of R20 and R23, and the reads of R27 to R30. Both compose, with `Core.Accounts`, the operation of R11 and the read of R10, and both compose the step list with the three steps of R24. `bank-api` also composes the use cases of R25 and R26, with the operation of R13, and hands the operator frame the table of R33; it no longer composes a use case of `Core.Accounts` that changes a state. `bank-worker` runs the two new steps, as EOD runs every step, and serves no route of them. `Core.Interest` uses the runner of module transactions, taking the business date and taking the closing date that the ledger gives. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches interest. This adds to CL1 R27 and PE3 R27, and changes CL5 R23. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R28 both hosts also compose the operation that adjusts the interest of past days, and the step list has four steps; and the three reads of interest adjustments and write-offs; and `bank-api` the use case that writes accrued interest off, and a table of ten routes. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R26 both hosts also compose the tax rule `nzRwt`, and the operation that pays the interest of a business date with it. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principle 16; CL1 R27; PE3 R27 | Architecture test (SK1 R7); tests |
| R35 | **Configuration.** No setting is added, and none changes. The size of a page and the day on which interest is due are code. No health check is added: a step of interest that fails is seen in `core:eod` (PE3 R25). | PE roadmap, principle 14; PE3 R25 and R28 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R36 | **The fixture.** `Testing` references `Core.Interest`. A product of a test's own that pays interest (PE1 R23) names two GL accounts of interest, which `Testing` opens in the currency of the product, an expense and a liability with no subledger, unless the test gives them, and since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R28) a tax payable. So an account of a test under such a product earns interest, and a date that a fixture closes (PE3 R29) has its accruals and, on the first of a month, its interest payments. `Testing` gives a test nothing else of interest: no fixture writes an accrual, an interest row or an interest payment past `Core.Interest`. Three kinds of test write a row past the use cases, each into a fresh database: the tests of what the database refuses (R6); the tests of a product of PE1 (R8), which no use case can open any more; and the test of the check of R37. A test that closes a date still asks for a fresh test database. This adds to PE1 R23 and PE3 R29. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R28 the fixture gives a customer of a test tax data that says it is exempt, so its accounts are paid in full, and `Testing` composes the tax rule of the hosts. Since [PE7](pe7-the-dcs-single-customer-view.md) R13 it composes their protection rule too. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R33) an account that a test takes on brings what the test says it had earned, by the use case that a load calls. | ADR 0002 points 27 to 29; ADR 0001 point 46; PE1 R23; PE3 R29 | Tests |
| R37 | **The check of interest.** `Testing` holds one more check, written once, that a test runs on a database after its own assertions, beside the checks of CL, of PE1 and of PE3. It reads the tables itself, as the module login, in one `SNAPSHOT` transaction, and not through `Core.Interest`, whose code it checks; it rounds by `Primitives`. It fails, with a message that names the account, the date or the GL account, when: an accrual is of an account that has no product, or whose product pays no interest or names no GL accounts of interest; an accrual has a date before the opening date of its account, on or after the business date on which its account was closed, or after the business date; the balance of an accrual is not the credits less the debits of the lines that name its account and whose posting has a value date and a booking date on or before the date of the accrual; the rate set of an accrual is not the one that held on its date (PE1 R11); the amount of an accrual is not what R15 gives for its balance, by the tiers of the rate set that it names and the part of a year that its date counts as, which the check works out by an arithmetic of its own and with the day counts of the test; a business date whose accrual step ended has an account that earned interest on it and has no accrual of it; an account with accruals has no interest row, or an interest row whose date is not that of its last accrual; the accrued interest of an account that is not closed is not the sum of its accruals since its last interest payment; the money of an interest payment is not its accrued interest rounded half away from zero, or its accrued interest is not the sum of the accruals from the interest payment before it to the day before its own date; the posting of an interest payment has not the kind `interest`, the booking date and the value date of the interest payment, who asked, and two lines of its money, a debit of the interest payable of the account's product and a credit that names the account; a posting of the kind `interest` belongs to no interest payment; a posting of the kind `accrual` names an account, or has a line against a GL account that no product names for its interest; an interest payable GL account does not hold, by its lines, the sum of the rounded accrued interest of the accounts whose products name it; or a product that pays interest names an interest expense that is no expense or an interest payable that is no liability. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R31 it also knows the interest adjustments and the interest write-offs. The accrued interest of an account, and that of an interest payment, is then the sum of the accruals and of the interest adjustments since the accrued interest last started again, at an interest payment or at a write-off; and the check fails for what PE6 R31 lists of an interest adjustment, of its days and of a write-off. Every test that closes a business date runs it, and so does every test that asks for an interest payment or closes an account. With it run the checks of the ledger, of the subledger, of the products and of the runs. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R29 it is also given the tax rule of the test, and knows the tax data of the customers and the withholdings: it fails for what PE4 R29 lists of them. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R34) it knows what an account was taken on with. An opening accrued interest counts in the two sums as an accrual of the day as at, and is what the interest row of an account with no accrual says, with its date. The check fails for one of an account whose product names no GL accounts of interest, for an account that was taken on under a product that names them and has none, and for one with no interest row beside it. | ADR 0009 point 43; PE roadmap, principles 7 and 12; ADR 0002 point 40; PE3 R30, as the pattern | Tests |
| R38 | **What a close costs.** When PE2 has landed, these are measured once, on a developer's machine, and written into row 31 of section 7 of the PE roadmap: how long one run takes on a local bank with the accounts of the closing demo, and how long each of its three steps takes, from the record; how long 366 runs by one close request take there; how long one run takes with 10,000 accounts that earn interest, which a test of `Core.Interest.Tests` opens; how long `dotnet test` at the root takes, against what it took before PE2; and the memory that the test server holds at the peak of that run (ADR 0002, Consequences). One test of `Core.Interest.Tests` closes a year with three accounts, and holds every interest payment of the year to a figure that the test works out by a calculation of its own. It closes the year by two requests, with a credit between them: one request closes its dates in one tick, and no account posting is taken while a date is closing (PE3 R17). | PE roadmap, section 7, row 31, and principles 6 and 11; ADR 0002, Consequences; PE3 R31 | By hand; tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R39 | **The local run.** The AppHost changes nothing. The local bank's chart gets four GL accounts more, by four requests of an operator: for each of NZD and USD, `5010-<CUR>`, `Interest expense (<CUR>)`, an expense, and `2020-<CUR>`, `Interest payable (<CUR>)`, a liability with no subledger. The first has the number and the name of the legacy bank's (LG2 R3). The second has no GL account of the legacy bank to map to: that bank's accounting is cash based (LG2 R9). The products of PE1 R25 that pay interest are opened with the two GL accounts of their currency: `SNZD`, `SUSD` and `TNZD`, and since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R31) `CNZD` and `CUSD` too. A local bank whose database was made before PE2 gets the columns and the empty tables when the scripts are applied. Its products that pay interest are products of PE1, and its accounts earn nothing: a reset, and the requests of the guide, give a bank that pays interest. Its business dates that closed before have no accrual, and stay so. | PE roadmap, section 7, row 11, and closing demo, step 1; LG2 R3 and R9; CL3 R29; PE1 R25 | By hand |
| R40 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says which GL accounts and products a local bank needs before it pays interest, and that a database from before PE2 is reset. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: the chart and the products as they now are, the interest of an account, its accruals and its interest payments, an interest payment off the cycle, the closing of an account that has earned interest, and the comparison of interest; and "The interest of one account, by hand", with the month of this spec. `docs/operator-routes.md` gets what R33 says. The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 7, row 6, and section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A back-dated posting.** A posting with a value date before its booking date, and a reversal of a posting of an earlier date, change no accrual, and with PE2 alone no accrued interest either (ADR 0009 point 34): a back-dated credit then earned nothing for the days before it was booked. Since [PE6](pe6-interest-after-a-back-dated-posting.md) the close of the business date on which it is booked changes the accrued interest by an interest adjustment, once. The balance of an accrual is still held to the lines that were booked on or before its date (R37).
- **Tax.** With PE2 alone interest is paid in full. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) tax is withheld from an interest payment under a product that names a tax payable. A local bank that paid interest before PE4 has paid it without tax, for good.
- **A step that is put after the accrual step and books to an account.** The accrual of `D` would then not be by the balance of `D` at its close. Review keeps the order (R21), and the check of R37 finds it at the first test that closes a date.
- **A posting to an interest payable GL account by hand.** An operator's GL posting may name it (CL3 R20), and the comparison of interest then differs for good. Nothing refuses it. Interest expense is the same, though no comparison reads it.
- **A kept balance that is wrong.** The accrual trusts the balance row. The proof step of the same close finds a kept balance that is not what the lines say, after the accrual was made by it, and no accrual is made anew.
- **A wrong rate.** An accrual by a rate that should not have held stays (PE1 R11). What it paid is put right by an operator, as money.
- **An interest payment that should not have been made.** Nothing takes one back (R12). The records of interest go on saying what was done, and an operator's debit takes the money.
- **Accrued interest that never grows to a minor unit.** An account with a very small balance is never paid, and the sum of R19 is over every accrual that it ever had. An account that holds nothing gets an accrual of zero at every close for as long as it is not closed.
- **The interest row of a closed account** holds what was left, which rounds to zero. It is counted with the interest payable of its product as zero, and the read of R27 still gives it.
- **Accrued interest below zero.** Nothing of PE2 makes it. R23, R25 and R26 say what they do when they find it, and since [PE6](pe6-interest-after-a-back-dated-posting.md) an interest adjustment can make it (PE6 R18).
- **An account that the pay step passes over** because a back-dated posting of the date lowered a past balance (R23). Nothing tells an operator that it was passed over: no entry names it, and no read lists such accounts. Its accrued interest stands, and is paid a month later unless an operator asks for it.
- **A back-dated posting that comes after an interest payment**, later on the same business date or on a later one. The interest payment stays as it is, and what it paid too much is carried (PE6 R18). R23 and R25 look only at what the books hold when they pay.
- **A request that asks for an interest payment twice.** The second finds the first on the same business date, and on a later one pays what has accrued since. An operator cannot pay an account its interest every day without being seen: each payment is a row with a name. But nothing refuses it, and it pays more than one payment a month would. Each interest payment is rounded once, so each may give the account up to half a minor unit more than it had accrued, and the tax of a very small one rounds to zero (PE4). An account that holds 50.00 at 3.65 percent accrues 0.005 a day: paid every day it gets 3.65 in a year and no tax is withheld, and paid once a month it gets about 1.83, with the tax of it. The books balance either way. The number of such payments is not limited, on purpose: an account that was paid and then not closed on that business date accrues again, and has to be paid once more before it can be closed (R26).
- **Who calls the operations of R11 and R13.** Nothing but review finds a caller of a bank posting that is not `Core.Interest`, or a change of state that goes past R26.
- **A product of PE1.** Nothing tells a product that names no GL accounts of interest because it is old from one that a defect opened without them. After PE2 only the use case of R8 opens a product.
- **An account id of more than 16 digits** makes no posting reference of interest (R17). A core that has given 10,000,000,000,000,000 account ids is not this one.
- **How long a close takes with many accounts.** A page is 500 accounts and one transaction. Nothing limits the number of pages, and the core takes no business while they run. R38 measures it.
- **A read while a step is at work.** The interest of an account that is read between two pages of the pay step may be paid for one account and not yet for the next (PE3 R23). The comparison of interest agrees at every moment, because each page is one transaction.
- **A leap year.** Every day is one of 365 by actual/365, so a year of 366 days pays a day more (PE1 R14).

## Domain types

### In `Primitives`

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| `UnroundedAmount` | A `decimal` and a `Currency` | R2: exactly eight decimal places, at most 15 digits before the point. Made from a calculation, with the rounding to eight places; from `Money`, exactly; or as zero. Added to, subtracted from and compared with one of its currency, and negated. Its text has eight decimal places. |
| `Money` times a factor | A `Money` and a `decimal` | R2: an `UnroundedAmount`, made as from a calculation. `Money` still has no multiplication that gives `Money`. |
| The rounding mode | One value, half away from zero | R3: named by every caller of rounding. |
| Rounding | An `UnroundedAmount` and a rounding mode | R3: the `Money` of the nearest minor unit of its currency. |
| The rounding difference | An `UnroundedAmount` and a rounding mode | R3: the amount less what it rounds to, as an `UnroundedAmount`. |

### In `Core.Interest`

In the namespace `MyBank.Core.Interest.Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). They use the public types of the domain code of `Core.Products`, of `Core.Accounts` and of the ledger where there is one: the tiers and the parts of a balance, the part of a year, the account number, the `AccountId`, the posting reference.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A day's interest | A `Money`, tiers in its currency, and the part of a year | R15: an `UnroundedAmount`, zero or above, by the five steps. |
| Whether interest is due | A calendar date | R16: yes on the first day of a calendar month. |
| The reference of an interest payment | A business date and an `AccountId` | R17: `INT-PAY-`, the date, a hyphen and the id. It throws for an id of more than 16 digits. |
| The reference of a page's accruals | A business date and an `AccountId` | R17: `INT-ACC-`, the date, a hyphen and the id. |
| What an interest payment pays | An `UnroundedAmount` | R22: its rounding half away from zero when that is above zero, and otherwise nothing. |
| A GL amount | The accrued interest before an accrual and after it | R20: the second rounded less the first rounded, as `Money`. |
| The lines of a page's accruals | For each account of a page, its GL amount and the two GL account numbers of its product | R20: for each pair in order, the total, as a debit and a credit, with the sides exchanged for a total below zero; no line for a total of zero. |
| Whether an account earns interest | Whether it has a product, what the product says, and the account state | R18, R20: yes when the product pays interest and names its GL accounts of interest, and the account is not closed. |
| Whether a closing may go on | An `UnroundedAmount`, or none | R26: yes when there is none, or it rounds to zero. |
| The comparison of one GL account | The balance of the GL account, and the accrued interest of each of its accounts | R30: the sum of the rounded amounts, the difference, and whether they agree. |

The answers of the operations of R20 and R23, of the use cases of R25 and R26 and of the four reads are public types of `Core.Interest`. The operations, the use cases and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

### In `Core.Products`, `Core.Accounts` and `Core.Ledger`

| Type or calculation | Changes |
|---|---|
| The content of a product | It has the two GL account numbers of interest, for a product that pays interest (R8). One that pays interest has both, and one that pays none has neither. |
| The reason of a refusal, of `Core.Products` | `interestGlAccount` is added, with a GL account number and one of `unknown`, `wrongCurrency`, `hasSubledger`, `wrongType` and `otherRole` (R8). |
| A bank posting, of `Core.Accounts` | New (R11): a posting reference, a posting kind that is not `movement`, an `AccountId`, a side, a `Money` above zero, and a GL account number. A value outside this makes none. |
| The answer of a bank posting | New (R11): posted, with the posting id and the booking date; already posted; refused, with `unknownAccount`, `wrongCurrency` or `accountClosed`; or the ledger's refusal. |
| The reason of a refusal, of a reversal | `notAMovement` is added, with the posting kind (R12). |
| The posting kind, of `Core.Ledger` | `accrual` and `interest` are added (R14). |

## Tables

All text is matched exactly, in the binary collation. No column has a default. A business date is a `date`, and a system time a `datetimeoffset`.

### `core.Product`, changed

The table of PE1 gets three columns, two foreign keys and one check. No other column changes.

| Column | Type | Null | Holds |
|---|---|---|---|
| `InterestExpenseGlAccountNumber` | `nvarchar(20)` | Yes | The GL account of the product's interest expense (R8). |
| `InterestPayableGlAccountNumber` | `nvarchar(20)` | Yes | The GL account of the product's interest payable. |
| `InterestHasSubledger` | `bit` | Yes | Always 0 when it is there. It is there for the two foreign keys. |

`CK_Product_InterestGlAccounts` keeps the three together: all are empty, or the product pays interest and all are there, with two different GL account numbers and `InterestHasSubledger` at 0. `FK_Product_InterestExpenseGlAccount` and `FK_Product_InterestPayableGlAccount` each point from a GL account number, `Currency` and `InterestHasSubledger` to the key of `core.GlAccount` that CL2 R1 added. So a GL account of interest exists, is in the product's currency, and has no subledger. SQL Server does not hold a row to a foreign key while one of its columns is empty, so a product that names none passes.

### `core.Accrual`

One row for each accrual, written once by R20, and never changed or removed (R6).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. |
| `BusinessDate` | `date` | No | The business date whose interest it is. With `AccountId` the primary key, `PK_Accrual`. |
| `Currency` | `char(3)` | No | The currency of `Amount` and of `Balance`, which is the currency of the account: `FK_Accrual_Account`, over the account and the currency. |
| `Amount` | `decimal(23,8)` | No | The day's interest (R15). Zero or above, by `CK_Accrual_Amount`. |
| `Balance` | `decimal(19,4)` | No | The balance that the day's interest was worked out from. It may be below zero. |
| `RateSetNumber` | `int` | No | The number of the rate set of the account's product that held on the date. 1 or above. |

`IX_Accrual_BusinessDate`, over the business date, is what R20 counts the accruals of a date by.

### `core.AccruedInterest`

One row for each account that has had an accrual: the interest row (R19). It is moved by each accrual and each interest payment of its account, and is never removed (R6).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. The primary key, `PK_AccruedInterest`. |
| `Currency` | `char(3)` | No | The currency of `Amount`, which is the currency of the account: `FK_AccruedInterest_Account`. |
| `Amount` | `decimal(23,8)` | No | The accrued interest. No check keeps it at zero or above: PE6 may take it below. |
| `AccruedThrough` | `date` | No | The business date of the account's last accrual. |

### `core.InterestPayment`

One row for each interest payment, written once by R23 or R25, and never changed or removed (R6).

| Column | Type | Null | Holds |
|---|---|---|---|
| `InterestPaymentId` | `bigint`, `IDENTITY` | No | The id. The primary key, `PK_InterestPayment`. It may have gaps. |
| `AccountId` | `bigint` | No | The account. |
| `BusinessDate` | `date` | No | The business date on which it was booked. With `AccountId` unique: `UQ_InterestPayment_AccountId_BusinessDate`. |
| `Currency` | `char(3)` | No | The currency of the two amounts, which is the currency of the account: `FK_InterestPayment_Account`. |
| `AccruedInterest` | `decimal(23,8)` | No | The accrued interest that it paid. Above zero. |
| `Amount` | `decimal(19,4)` | No | The money that was paid. Above zero. |
| `PostingId` | `bigint` | No | Its posting: `FK_InterestPayment_Posting`, and unique, `UQ_InterestPayment_PostingId`. |
| `OffCycle` | `bit` | No | 1 when an operator asked for it, 0 when EOD made it. |
| `PaidBy` | `nvarchar(35)` | No | The name of who asked: `eod`, or an operator's name. |
| `PaidAt` | `datetimeoffset` | No | The system time at which the row was written. It decides no order. |

`IX_InterestPayment_BusinessDate`, over the business date, is what R23 counts the interest payments of a date by. The interest payments of an account are read by `UQ_InterestPayment_AccountId_BusinessDate`.

### The scripts

`0023_product_interest_gl_accounts.sql`:

```sql
-- owner: Core.Products
-- The two GL accounts that the interest of a product is booked to (PE2): interest expense and interest payable.
-- A product that pays no interest has neither, and neither has one that was opened before there was interest.

ALTER TABLE core.Product ADD
    InterestExpenseGlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    InterestPayableGlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    InterestHasSubledger bit NULL,
    CONSTRAINT FK_Product_InterestExpenseGlAccount FOREIGN KEY (InterestExpenseGlAccountNumber, Currency, InterestHasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT FK_Product_InterestPayableGlAccount FOREIGN KEY (InterestPayableGlAccountNumber, Currency, InterestHasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Product_InterestGlAccounts CHECK (
        (InterestExpenseGlAccountNumber IS NULL AND InterestPayableGlAccountNumber IS NULL AND InterestHasSubledger IS NULL)
        OR (PaysInterest = 1 AND InterestExpenseGlAccountNumber IS NOT NULL AND InterestPayableGlAccountNumber IS NOT NULL
            AND InterestHasSubledger IS NOT NULL AND InterestHasSubledger = 0
            AND InterestExpenseGlAccountNumber <> InterestPayableGlAccountNumber));
```

`0024_interest.sql`:

```sql
-- owner: Core.Interest
-- The interest of the new core's accounts (PE2): the accrual of each account for each business date, the accrued interest
-- that is kept for each account, and the interest payments.
-- An accrual and an interest payment are never updated or deleted. A row of accrued interest is moved, and is never deleted.

CREATE TABLE core.Accrual
(
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    Balance decimal(19,4) NOT NULL,
    RateSetNumber int NOT NULL,
    CONSTRAINT PK_Accrual PRIMARY KEY (AccountId, BusinessDate),
    CONSTRAINT FK_Accrual_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_Accrual_Amount CHECK (Amount >= 0),
    CONSTRAINT CK_Accrual_RateSetNumber CHECK (RateSetNumber >= 1)
);

CREATE INDEX IX_Accrual_BusinessDate ON core.Accrual (BusinessDate);

CREATE TABLE core.AccruedInterest
(
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    AccruedThrough date NOT NULL,
    CONSTRAINT PK_AccruedInterest PRIMARY KEY (AccountId),
    CONSTRAINT FK_AccruedInterest_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency)
);

CREATE TABLE core.InterestPayment
(
    InterestPaymentId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccruedInterest decimal(23,8) NOT NULL,
    Amount decimal(19,4) NOT NULL,
    PostingId bigint NOT NULL,
    OffCycle bit NOT NULL,
    PaidBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PaidAt datetimeoffset NOT NULL,
    CONSTRAINT PK_InterestPayment PRIMARY KEY (InterestPaymentId),
    CONSTRAINT UQ_InterestPayment_AccountId_BusinessDate UNIQUE (AccountId, BusinessDate),
    CONSTRAINT UQ_InterestPayment_PostingId UNIQUE (PostingId),
    CONSTRAINT FK_InterestPayment_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_InterestPayment_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_InterestPayment_Amounts CHECK (Amount > 0 AND AccruedInterest > 0),
    CONSTRAINT CK_InterestPayment_PaidBy CHECK (DATALENGTH(PaidBy) > 0)
);

CREATE INDEX IX_InterestPayment_BusinessDate ON core.InterestPayment (BusinessDate);

DENY UPDATE, DELETE ON core.Accrual TO core_module;
DENY DELETE ON core.AccruedInterest TO core_module;
DENY UPDATE, DELETE ON core.InterestPayment TO core_module;
```

No table of the ledger and none of `Core.Accounts` changes: a posting kind is a word in a column that is wide enough (CL3 R12), and the read of R10 goes by the primary keys of `core.Account` and `core.AccountBalance`. The foreign keys of `0024` are the first from a table of `Core.Interest` to a table of `Core.Accounts` and to one of `Core.Ledger`.

## Routes and wire shapes

PE2 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date is `yyyy-MM-dd`, an instant is written as ADR 0006 point 54 writes one, an id is a string of digits, and a count is a JSON number. An amount is the object of ADR 0006 point 55. **An unrounded amount** is an object of the same two fields, whose `amount` has exactly eight decimal places:

```json
{ "amount": "1.74663900", "currency": "NZD" }
```

No route of the outward contract writes one (ADR 0004 point 22).

**The interest of an account.**

```
GET /operator/core/accounts/99-0001-0000045-000/interest
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000045-000",
  "productCode": "SNZD",
  "accruedInterest": { "amount": "1.74663900", "currency": "NZD" },
  "roundedAccruedInterest": { "amount": "1.75", "currency": "NZD" },
  "accruedThroughDate": "2026-11-09"
}
```

| Field | Holds |
|---|---|
| `productCode` | The product of the account. Left out for an account of CL. |
| `accruedInterest` | An unrounded amount, in the currency of the account. Zero for an account that has had no accrual. |
| `roundedAccruedInterest` | An amount: what `accruedInterest` rounds to. |
| `accruedThroughDate` | The business date of the account's last accrual. Left out when it has had none. |

An account that no account number names is answered `200`, `{ "outcome": "unknownAccount" }`. An account number outside its form is answered `400`, `invalidRequest`.

**The accruals of an account.**

```
GET /operator/core/accounts/99-0001-0000045-000/accruals/2026-11-09
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000045-000",
  "accruals": [
    {
      "businessDate": "2026-11-09",
      "amount": { "amount": "0.19407100", "currency": "NZD" },
      "balance": { "amount": "1940.71", "currency": "NZD" },
      "rateSetNumber": 1
    },
    {
      "businessDate": "2026-11-10",
      "amount": { "amount": "0.11321600", "currency": "NZD" },
      "balance": { "amount": "1132.16", "currency": "NZD" },
      "rateSetNumber": 1
    }
  ],
  "more": false
}
```

The list is always there, and has the accruals from the date of the path on, 100 at most, in the order of their dates. `amount` is an unrounded amount and `balance` an amount. `more` is `true` when the account has an accrual of a later date than the last of the page: the next request names the day after that date. The other answers are those of the read above.

**The interest payments of an account.**

```
GET /operator/core/accounts/99-0001-0000045-000/interest-payments/0
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000045-000",
  "interestPayments": [
    {
      "interestPaymentId": "12",
      "businessDate": "2026-12-01",
      "accruedInterest": { "amount": "5.29481100", "currency": "NZD" },
      "amount": { "amount": "5.29", "currency": "NZD" },
      "postingId": "431",
      "occasion": "cycle",
      "paidBy": "eod",
      "paidDateTime": "2026-12-26T02:10:12Z"
    }
  ],
  "more": false
}
```

`occasion` is `cycle` or `offCycle`. `more` is `true` when the account has an interest payment with a higher id than the last of the page: the next request names that id. A path whose last part is not a whole number from 0, of at most 18 digits, is answered `400`, `invalidRequest`.

**An interest payment off the cycle.**

```
POST /operator/core/interest-payments
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "accountNumber": "99-0001-0000045-000" }
```

| The use case answers | The route answers |
|---|---|
| Paid | `200`, `{ "outcome": "paid", "interestPayment": { … } }`, with the interest payment as the read above writes one |
| Already paid | `200`, `{ "outcome": "alreadyPaid", "interestPayment": { … } }`, with the interest payment of the account that is booked on the business date. A repeat on the same business date gets this. |
| Nothing to pay | `200`, `{ "outcome": "nothingToPay" }` |
| Refused | `200`, `{ "outcome": "refused", "reason": "accountClosed" }`. The reasons are `unknownAccount` and `accountClosed`, with no field beside them, and `backDatedToday`, with `businessDate`: `{ "outcome": "refused", "reason": "backDatedToday", "businessDate": "2026-12-03" }`. |
| "Try again later" | `503`, `unavailable` |
| A value outside its form, or a field that the route does not have | `400`, `invalidRequest`, with a `detail` that names the field |

The route has no field for an amount, for a date or for a request id.

**The comparison of interest.**

```
GET /operator/core/interest-comparison
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "interest": "agree",
  "glAccounts": [
    {
      "glAccountNumber": "2020-NZD",
      "glBalance": { "amount": "12.40", "currency": "NZD" },
      "accruedInterest": { "amount": "12.40", "currency": "NZD" },
      "difference": { "amount": "0.00", "currency": "NZD" },
      "agrees": true
    }
  ],
  "differingAccounts": 0,
  "differingAccountNumbers": []
}
```

| Field | Holds |
|---|---|
| `interest` | `agree` or `differ` (R30). |
| `glAccounts` | A list, which is empty in a core with no product that names an interest payable. `glBalance` is the balance of the GL account as the books stand. `accruedInterest` is an amount, and not an unrounded one: the sum of the rounded accrued interest of the accounts. `difference` is the first less the second, with its sign. |
| `differingAccounts` | The number of accounts whose accrued interest is not the sum of their accruals since their last interest payment. |
| `differingAccountNumbers` | The first 100 of them. |

**Changing the state of an account**, moved. The request and its answers are CL5's. `refused` has one reason more:

| `reason` | Fields beside it | For |
|---|---|---|
| `accruedInterest` | `accruedInterest`: an unrounded amount. `roundedAccruedInterest`: an amount, which is not zero. | `closed` |

**Opening a product**, changed. The request has two fields more:

| Field | Holds |
|---|---|
| `interestExpenseGlAccountNumber` | A string: a GL account number. It must be there when `paysInterest` is `true`, and must not be when it is `false`. |
| `interestPayableGlAccountNumber` | The same, for the interest payable. |

`refused` has one reason more: `{ "outcome": "refused", "reason": "interestGlAccount", "glAccountNumber": "5010-USD", "found": "wrongCurrency" }`, where `found` is `unknown`, `wrongCurrency`, `hasSubledger`, `wrongType` or `otherRole`. `openOtherwise`, the two reads of a product and the read of the rates on a date write the two fields for a product that names them, and leave them out for one that names none.

**Reversing a posting**, changed. The request is CL7's. `refused` has one reason more: `{ "outcome": "refused", "reasonKind": "business", "reason": "notAMovement", "postingKind": "interest" }`.

## Test list

Tests are in these projects.

- `Primitives.Tests`, `Platform.Tests`: the unrounded amount, rounding, and the mapping.
- `Core.Interest.Tests`, new: the domain code, with no database; accruing and paying a business date, the interest payment off the cycle, the change of a state and the reads, each against a fresh test database; and the operator routes, with the table of `Core.Interest` in the operator frame.
- `Core.Products.Tests`: the GL accounts of interest of a product. `Core.Accounts.Tests`: the read of R10, a bank posting, the reversal that is refused, and the operation of R13. `Core.Ledger.Tests`: the posting kinds, and the read of a GL account's balance in a picture.
- `Core.Eod.Tests`: the step list and the two steps in a run.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the scripts and the models; the references.
- `Testing.Tests`: the fixture and the check of interest. `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise: "a core" is a fresh test database in fast-forward whose first business date is `2026-11-01`, with the ledger currency NZD, the GL accounts `1010-NZD`, `2010-NZD`, `5010-NZD` and `2020-NZD` as R39 and CL3 R29 have them, and the product `SNZD` of PE1 R25 with the two GL accounts of interest; "an account that holds" an amount is an account under `SNZD`, opened on the first business date and credited that amount from `1010-NZD` on that date; a date is closed by the fixture (PE3 R29); and every test that closes a date ends with the checks of R37.

The tests of `Core.Interest.Tests` have a second day count, of the tests' own (PE1 R14): it gives 2 days of 360 for the first day of a month, no day for the second, and 1 day of 360 for every other date.

### R1 The project

- `Core.Interest` may reference `Core.Accounts`, `Core.Products`, `Core.Ledger`, `Primitives` and `Platform`, and nothing else: read from the table.
- `Core.Eod` may reference `Core.Interest`. `Core.Ledger`, `Core.Products` and `Core.Accounts` may not, and neither may `Channels`, `Payments`, `Backends.Port` and `Backends.Fineract`.
- The hosts may reference `Core.Interest`.
- The checks of code read `Core.Interest`: a type in `MyBank.Core.Interest.Domain` that names `InterestDbContext` fails, a read of `DateTime.UtcNow` anywhere in the project fails, and so does a call of `Math.Round` with a `decimal`.

### R2 to R4 The unrounded amount, rounding and the mapping

In `Primitives.Tests`:

- From a calculation: `0.194071` in NZD is `0.19407100`; `0.006849315` is `0.00684932`; `0.006849314999` is `0.00684931`; `-0.006849315` is `-0.00684932`; `2.739726027` in JPY is `2.73972603`.
- From money: NZD 10.50 is `10.50000000`, JPY 1,050 is `1050.00000000`, and KWD 1.234 is `1.23400000`.
- Sums: `0.19407100` nine times is `1.74663900`. An amount less itself is zero, and equals the zero of its currency. NZD plus USD throws, and so does a comparison of the two.
- Money times a factor: NZD 1,940.71 times `0.0001` is `0.19407100`.
- A `decimal` with 16 digits before the point makes none, and a sum that passes 15 digits fails.
- Text: `0.19407100`, `-0.00500000`, `0.00000000` for zero and for a value that rounded to zero from below, and `1050.00000000`. The text is the same under a culture whose decimal separator is a comma.
- **Rounding, half away from zero.** In NZD: `0.12500000` is 0.13, `-0.12500000` is −0.13, `0.12499999` is 0.12, `5.29481100` is 5.29, `0.00500000` is 0.01, `0.00499999` is 0.00 and `0.01500000` is 0.02. In JPY: `0.50000000` is 1, `2.50000000` is 3 and `0.49999999` is 0. In KWD: `0.00050000` is 0.001.
- The rounding difference of `5.29481100` is `0.00481100`, and of `0.01500000` it is `-0.00500000`.
- The type has no public member that gives `Money` but rounding, and none that takes or gives a `double`: read by reflection.

In `Platform.Tests` and `SchemaApplicator.Tests`:

- An unrounded amount is written to a `decimal(23,8)` column and read back with the currency of its row: `0.19407100` in NZD, a value below zero, and one with 15 digits before the point.
- The model check fails for a model that maps an unrounded amount to a `decimal(19,4)` column.

### R5 to R7 The scripts, the rights and the models

In `SchemaApplicator.Tests`: a script with the owner `Core.Interest` passes. A script of `Core.Interest` that names an object in `channels` fails. A foreign key from a table of `Core.Interest` to a table of `Core.Accounts`, of `Core.Products` and of `Core.Ledger` passes; one from a table of `Core.Accounts` to a table of `Core.Interest` fails; one from a table of `Core.Eod` to a table of `Core.Interest` passes. The carried set builds a database and changes nothing when it is applied again. The models of `InterestDbContext` and of `ProductsDbContext` agree with the database, and each project owns its tables.

In `Core.Products.Tests` and `Core.Interest.Tests`, as `mybank_core`, on a fresh database: the inserts and the refusals that "What was found while this spec was written" lists, each with its error number; and as `mybank_channels` a `SELECT` from `core.Accrual` is refused.

### R8, R9 The GL accounts of interest

- A product that pays interest is opened with `5010-NZD` and `2020-NZD`, and the reads of it, of every product and of its rates on a date give both.
- The same request again answers already open. With `5010-NZD` and another liability it answers open otherwise, with the two that the product holds.
- **Refused**, `interestGlAccount`, each with its GL account number: `unknown` for a number that the chart does not have; `wrongCurrency` for `5010-USD`; `hasSubledger` for `2010-NZD` as the interest payable; `wrongType` for an asset as the interest expense, and for an expense as the interest payable. With both wrong, the interest expense is named. Nothing is written.
- A request that pays interest with one of the two, and one that pays none with either, is no content of a product: the type throws, and the route answers `400`.
- A product that pays no interest is opened as before, and its reads give neither.
- **A product of PE1.** A row that the test writes, which pays interest and names neither, is read with neither. A request under its code with the two GL accounts answers open otherwise.
- `POST /operator/core/products` with the two fields answers `opened`; with a refusal it writes the reason, the GL account number and `found`.

### R10 to R13 Accounts, for interest

In `Core.Accounts.Tests`:

- **The read.** The page of three accounts gives each with its state and its kept balance: one that holds 140.00, one that is dormant and holds nothing, and one that is closed. Given a module transaction in which a credit was made and not committed, it gives the balance with that credit; given none it gives the balance without it.
- **A bank posting, posted.** A credit of NZD 5.29 of the kind `interest` against `2020-NZD`, in a transaction of the test: the answer is posted, the account's kept balance has risen by 5.29, its last line number by 1, and the posting has two lines, a debit of `2020-NZD` and a credit of `2010-NZD` that names the account, the kind `interest`, the booking date as its value date and no narrative. When the test rolls its transaction back, nothing of it stays.
- **For a close.** With a date and while that date is closing, it is booked on that date. With no date while the date is closing, the answer is not taking business. With a date that is open, it is not closing, `open`. None writes a row.
- **What does not refuse it.** An account that is dormant, one with an account freeze that blocks all activity, and one whose money is all on hold each take a credit and a debit of the kind `interest`. A debit of more than the kept balance is posted, and the kept balance is below zero.
- **What does.** `accountClosed`, `unknownAccount` for an id that no account has, and `wrongCurrency` for money in USD. The ledger's `unknownGlAccount` is given back as it is. Each writes nothing, and the bank postings after it in the list are still made.
- **A repeat.** The same bank posting again, in a later transaction, is answered already posted, and the kept balance has moved once. Under the same reference with another amount it is `referenceUsed`.
- **Many at once.** Three bank postings for three accounts, and two for one account, are made in one transaction, with line numbers that follow each other. A list that is not in ascending order of the account ids, one with the kind `movement`, an empty one and one of 1,001 throw.
- **The lock.** A transaction that has made a bank posting for an account is held open by the test: a debit of that account waits, and one of another account does not.
- **A reversal.** The use case that reverses answers refused, `notAMovement`, with the kind, for a posting of the kind `interest` and for one of the kind `accrual`, and writes nothing. `POST /operator/core/reversals` writes the reason and `postingKind`.
- **Changing a state, as an operation.** The tests of CL5 R17 pass with the operation run in a transaction of the test. A change that the test rolls back leaves the account as it was.

In `Core.Ledger.Tests`: `accrual` and `interest` are posting kinds, written as these words, and `tax` is none; the read of a GL account's balance, given a picture, gives what it gives with none.

### R15 to R17 A day's interest, when it is due, and the references

Domain code, with no database:

- Each row of the table "A day's interest, by hand" gives its figure.
- By the day count of the tests: NZD 1,000.00 at 3.65 earns `0.20277778` for 2 days of 360, `0.10138889` for 1, and zero for none.
- Ten tiers at ten rates, with a balance in the last: the sum of the parts is the balance, and the figure is the one that the test adds up by hand.
- A balance of 15 digits before the point at the rate 100 gives a figure and does not overflow.
- Tiers in another currency than the balance throw.
- Interest is due on 2026-12-01, 2027-01-01 and 2028-03-01, and not on 2026-11-30, 2026-12-02, 2028-02-29 and 2026-12-31.
- The reference of an interest payment on 2026-12-01 for the account id 45 is `INT-PAY-2026-12-01-45`, and of a page's accruals `INT-ACC-2026-12-01-45`. Each is a posting reference (CL3 R11). An account id of 16 digits gives one of 35 characters, and one of 17 digits throws.
- A GL amount: from `0.77628400` to `0.97035500` it is 0.19; from `0.00450000` to `0.00500000` it is 0.01; from `0.00100000` to `0.00150000` it is 0.00; from `0.00400000` to `-0.00600000` it is −0.01.
- The lines of a page: GL amounts of 0.19, 0.00 and 0.01 for one pair give a debit of `5010-NZD` and a credit of `2020-NZD` of 0.20. Two pairs give four lines, in the order of R20. A total of −0.03 gives a debit of the interest payable and a credit of the interest expense of 0.03. Totals of zero give no line.

### R18 to R21 Accrual

- **One day.** A core with an account that holds 1,940.71. The date is closed. The account has one accrual, of 2026-11-01, of `0.19407100`, by the balance 1,940.71 and the rate set 1. Its interest row holds `0.19407100` and that date. One posting of the kind `accrual` is booked on 2026-11-01 by `eod`, under `INT-ACC-2026-11-01-` and the account id, with a debit of `5010-NZD` and a credit of `2020-NZD` of 0.19. The account's balance has not moved.
- **The month of the table.** The four movements are made on their dates and thirty dates are closed. The accrued interest after 2026-11-09, 2026-11-21, 2026-11-24 and 2026-11-30 is that of the table, and `2020-NZD` holds 5.29.
- **Who gets an accrual.** After one close: an account that holds nothing has an accrual of zero, and an interest row of zero; so has one whose kept balance is below zero, which the test brings there by a reversal. An account that is dormant, one that is frozen and one whose money is on hold each have the accrual of their balance. An account under a product that pays no interest, one under a product of PE1, one of CL and one that is closed have none.
- **Tiers.** An account under `TNZD` that holds 60,000.00 accrues `6.00000000`, and with 10,000.01 `0.50000100`.
- **A rate that changes.** The rates of `SNZD` are changed to 7.3 from 2026-11-03. The accruals of the first two dates are by the rate set 1, and that of the third by the rate set 2, at twice the amount.
- **An account that is opened and one that is credited.** An account that is opened and credited on 2026-11-02 has no accrual of 2026-11-01 and one of 2026-11-02. A credit that is booked on 2026-11-03 with the value date 2026-11-02 changes no accrual of 2026-11-02, and is in the balance of the accrual of 2026-11-03.
- **Pages.** With a page of 2 accounts and five accounts that earn interest, a date has five accruals and three postings of the kind `accrual`, each under the lowest account id of its page. The operation answers accrued, with 5.
- **A page whose amounts add up to nothing** writes its accruals and no posting.
- **Two pairs.** Accounts under two products with different GL accounts of interest are in one page: its posting has four lines.
- **A stop at every place.** With a page of 2 and five accounts, the operation is stopped before each page, and cut off inside each: after the accruals of a page were written, and after its posting, by a fault that the test brings about. After each stop the date is closing, the accounts of the pages that committed have their accrual and the others none, and the check of R37 passes but for the accounts that are not yet accrued. The operation is run again: it answers accrued, with 5, each account has one accrual, and `2020-NZD` holds the sum of the rounded accrued interest.
- **The signal of a stop.** Signalled between two pages, the operation answers stopped and has begun no further page.
- **Not closing.** For a date that is open, and for one that has closed, the operation answers not closing, with the reason, and writes nothing.
- **Two at once.** Two runs of the operation for one date, begun together: every account has one accrual, the interest rows are right, and one of the two may have had a page run once more.
- **Run again when it has ended.** A second run of the operation for a date that is still closing writes nothing, and answers the same count.
- **It reads no clock.** The operation is given no clock, and gives the same accruals with the test's clock a year on.
- **The step.** `accrueInterest` answers ended with the count of the accruals; not ended when the operation is stopped or told "try again later"; and throws for a date that is not closing.

### R22 to R24 Interest payment on the cycle

- **The first payment.** After the month of the table, the close of 2026-12-01 makes one interest payment for the account: booked on 2026-12-01, of `5.29481100` and 5.29, on the cycle, by `eod`. Its posting has the kind `interest`, the reference `INT-PAY-2026-12-01-` and the account id, the booking date and the value date 2026-12-01, a debit of `2020-NZD` and a credit that names the account. The balance is 2,336.21. The interest row holds the accrual of 2026-12-01 alone, `0.23362100`. `2020-NZD` holds 0.23, and `5010-NZD` 5.52.
- **No day but the first.** The closes of 2026-11-02 to 2026-11-30 make no interest payment, and the pay step of each ended with the count 0.
- **Half away from zero.** An account that holds 5.00 is paid 0.02 on 2026-12-01, for `0.01500000`.
- **Nothing to pay.** An account that holds 0.50 is paid nothing on 2026-12-01, on 2027-01-01 and on 2027-02-01, and its accrued interest goes on. On 2027-03-01 it is paid 0.01, for `0.00600000`.
- **Who is paid.** An account that is dormant, and one that is frozen for all activity, are paid. An account under a product that pays no interest and one that was closed in November are not.
- **Accrued interest below zero.** An interest row that the test sets to `-0.02000000`, with `2020-NZD` moved to match by a GL posting: the pay step makes no interest payment and no posting for it.
- **An account that was paid off the cycle on that date** is passed over, and has one interest payment of the date.
- **An account that a back-dated posting of the date took from.** 1,000.00 of 2026-11-01 is reversed on 2026-12-01. The close of 2026-12-01 pays the account nothing and withholds nothing, and its accrued interest is zero after the adjustment step. An account that keeps a part of what it held is passed over too, and what is left of its accrued interest is paid off the cycle on 2026-12-02. One that is debited on an earlier value date than it is credited, for the same amount, is passed over: its balance was lower between the two.
- **An account that a back-dated posting took nothing from** is paid what it had accrued: after a credit that came late; after a credit with an earlier value date that is reversed on the same business date; and after a credit on an earlier value date than a debit of the same amount.
- **Stopped and run again** with such accounts on its pages, the step passes over the same ones, and pays each of the others once.
- **Pages, and a stop at every place.** As for R20, with a page of 2 and five accounts that have accrued: stopped before each page and cut off inside each, after the bank postings and after the rows. After each stop the accounts of the pages that committed are paid and the others not. Run again, each account has one interest payment and one posting of the kind `interest`.
- **An account that had nothing to pay is looked at again.** After a stop, the second run still pays it nothing.
- **An overtaken run pays nothing late.** The test runs the pay step for a date after the accrual step has made the accruals of that date: it makes no interest payment, also for an account whose accrued interest now rounds to an amount above zero.
- **Two at once.** Two runs of the operation for one date, begun together: each account has one interest payment, and its balance rose once.
- **The step list** of the hosts is `payInterest`, `accrueInterest`, `proveBooks`, and the record of a run has the three in that order by their step ids. Since [PE6](pe6-interest-after-a-back-dated-posting.md) `adjustInterest` stands before the last, and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) `makeDormant` stands between the two.
- **Interest earns interest.** The accrual of 2026-12-01 is by the balance with the interest of that date in it.

### R25, R26 Off the cycle, and an account that closes

- **Paid.** An account that holds 1,940.71, after nine closes: the use case answers paid, with an interest payment of `1.74663900` and 1.75, booked on 2026-11-10, off the cycle, by the operator's name. The balance is 1,942.46, the accrued interest zero, and `2020-NZD` zero.
- **Already paid.** The same request again on that business date answers already paid, with the same interest payment, and nothing is written. It answers so while the date is closing too.
- **A later date.** After one more close the same request pays again: a second interest payment, of 0.19, for `0.19424600`.
- **Nothing to pay** for an account that holds 5.00 after one close, whose `0.00050000` rounds to zero; for an account that has had no accrual; for one under a product that pays no interest; and for one of CL.
- **Refused**: `unknownAccount`; `accountClosed`.
- **Refused on the day of a back-dated posting**: `backDatedToday`, with the business date, after a credit with an earlier value date and after a reversal of a posting of an earlier date, and nothing is written. On the next business date the account is paid. An account that was paid before the back-dated posting is answered already paid, and one with nothing to pay is answered so.
- "Try again later" while the date is closing and no interest payment of the date is there.
- A frozen account and a dormant one are paid.
- **Two at once** for one account: one answers paid and the other already paid, and the balance rose once.
- **A closing that is refused.** An account with accrued interest of `1.74663900` and a balance of zero is asked to close: refused, `accruedInterest`, with both figures, and the account is open.
- **Paid, emptied and closed.** The interest is paid off the cycle, the balance is debited to `1010-NZD`, and the account is closed: changed. The next close gives it no accrual, and the first of the next month no interest payment. Its accruals and its interest payments are read as before.
- **What rounds to zero is left.** An account with accrued interest of `0.00400000` and no balance is closed. Its interest row still holds that figure, and the comparison of interest agrees.
- **Below zero.** With an interest row that the test sets to `-0.02000000`, a closing is refused, `accruedInterest`.
- **The answers of CL5 R17 come through.** `balanceNotZero`, `holdsInPlace`, `accountFrozen`, `sameState`, already changed and request id reused are answered as before, for an account whose accrued interest rounds to zero. A change to `dormant` and back is made for an account that has accrued interest.
- **No close in between.** While the use case is held open by the test after its step 1, a start of a close waits.

### R27 to R30 Reads

- The interest of an account: the figures of the month of the table after nine closes; zero and no date for an account with no accrual; unknown account.
- The accruals of an account from 2026-11-09: the accruals of that date and after, in order; 100 of 130, with more; none from a date after the last.
- The interest payments of an account after 0, and after the first; none for an account that was never paid.
- **The comparison agrees** after the month of the table and its payment, with `2020-NZD` on both sides, and at each moment of a pay step and of an accrual step that the test holds between two pages.
- **It finds a difference.** After a GL posting of the test to `2020-NZD`, that GL account does not agree, by the amount of the posting. After the test changes an interest row as the owner login, the account is among those that differ, and the whole differs.
- In a core with no product that names an interest payable the comparison has no GL account, and agrees.

### R31, R32 Locks, logs and counters

- A page of the accrual step takes no lock on an account: a debit of an account of the page that the test holds open does not hold the page up. A page of the pay step waits for it.
- The entries of R32 are logged once each, also when a page was run once more, and the two counters move by the accruals and the interest payments that were written. No entry of a step holds an account number or an amount.

### R33 The operator routes

In `Core.Interest.Tests`, with the table of `Core.Interest` in the operator frame:

- Each of the five new routes answers as "Routes and wire shapes" says: `found` and `unknownAccount`; `paid`, `alreadyPaid`, `nothingToPay`, `refused` and `503`; `agree` and `differ`.
- `POST /operator/core/account-state-changes` answers what it answered from `Core.Accounts`, and `refused` with `accruedInterest` and both figures.
- `400`: an account number outside its form; `2026-11-9` as a date; `x`, `-1` and a number of 19 digits as an interest payment id; and a body of `POST /operator/core/interest-payments` with a field `amount`.
- With no good credential each answers `401`.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/` and has its row in `docs/operator-routes.md`. The table of `Core.Interest` has six routes (sixteen since [PE7](pe7-the-dcs-single-customer-view.md) R10), and that of `Core.Accounts` nineteen (twenty since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R17).
- No route of any table of the new core has a path that names an accrual to make: read from the tables.

### R34, R35 The hosts

In `Hosts.Tests`:

- **End to end, in fast-forward.** With `Core__Eod__Interval` of `00:00:01`: the first business date 2026-11-01 is set, the chart and `SNZD` are made, a customer and an account are opened, and the account is credited 1,940.71. A close of 2026-12-01 is asked for. Within a few ticks the business date reads 2026-12-02. The run of 2026-12-01 has the three steps, each `ended`, with the counts 1, 1 and 0 (since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) five, with the counts 1, 1, 0, 0 and 0). The account's interest payments read one, of 5.82, for `5.82213000`; its accruals of 2026-11-01 and of 2026-12-01 are `0.19407100` and `0.19465300` (since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) the second is `0.19439100`: the customer has no tax data, and 2.62 is withheld from the 5.82); and the comparison of interest reads `agree`.
- `bank-api` serves the six routes of `Core.Interest` and the five changed ones, and at the contract's address each of the new paths answers `404` with no body.
- `/health` of each host has the checks that it had, in their order.

In `Contract.Tests`: every contract test passes as it did. In `Architecture.Tests`, by the tests that are there: `Core.Interest`, `Core.Eod`, `BankApi`, `BankWorker` and their references keep the allow-list, and the code of `Core.Interest` keeps SK4 and CH2 R14 and R15.

### R36 to R38 The fixture, the check, and a year

In `Testing.Tests`:

- A product of the fixture that pays interest names two GL accounts of interest, an expense and a liability in its currency. An account under it that holds money has an accrual after the fixture closes a date, and an interest payment after it closes the first of a month.
- **The check finds what is wrong.** On databases whose rows the test wrote itself, as the owner login: for each thing that R37 lists, one database that has it. Each fails the check, with a message that names the account, the date or the GL account.
- The check passes on a database with no accrual.

In `Core.Interest.Tests`:

- **A year.** Three accounts: one under `SNZD` that holds 1,940.71, one under `TNZD` whose balance crosses 10,000.00 in March by a credit, and one under `SNZD` that holds 0.50. The dates from 2027-03-01 to 2028-02-29, which hold a 29 February, are closed by two requests: one closes them up to 2027-03-14, the credit is booked on 2027-03-15, and the other closes the rest. Every interest payment of the year is the figure that the test works out by a calculation of its own, which adds up the days by the rules of R15 and R22 with arithmetic of its own; each account has 366 accruals; and the checks pass.
- **Many accounts.** 10,000 accounts that earn interest, opened and credited by the test: one close makes 10,000 accruals in 20 pages, and the time that it took is written to the output of the test.

### R39, R40

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running, when PE2 landed: `CNZD` and `CUSD` paid no interest then.

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The first business date `2026-11-01` is set in fast-forward. The chart of CL3 R29 and the four GL accounts of R39 are made, and the five products of PE1 R25, of which three name their GL accounts of interest. `SNZD` with `5010-USD` as its interest expense is refused, `interestGlAccount`, `wrongCurrency`.
2. A customer is opened, with an account under `SNZD` that is credited 1,940.71, one under `TNZD` that is credited 60,000.00, and one under `CNZD` that is credited 500.00.
3. A close of `2026-11-01` is asked for. The run reads three steps, `payInterest` with the count 0, `accrueInterest` with 2 and `proveBooks` with 0. The accruals of the two accounts read `0.19407100` and `6.00000000`. No balance has moved. `2020-NZD` reads 6.19.
4. The three other movements of the table are made on their dates, with the closes between them, and a close of `2026-12-01` is asked for. The first account's interest payments read one, of 5.29, and its balance 2,336.21. The account under `CNZD` has none.
5. On `2026-12-02` the first account is asked to close, and is refused: `accruedInterest`, with `0.23362100` and 0.23. An interest payment off the cycle pays 0.23. It is asked to close again, and is refused: `balanceNotZero`, with 2,336.44. It is debited 2,336.44 and closed. A second request for an interest payment answers `alreadyPaid`, with the 0.23, on that business date (R25, step 3), and `refused`, `accountClosed`, on a later one.
6. A reversal of the posting of the interest payment of step 4 is refused: `notAMovement`.
7. A close of `2027-01-01` is asked for. The closed account has no accrual after `2026-12-01`. The comparison of interest reads `agree`, and so does the last proof run.
8. The log of `bank-worker` has no entry of level `Error`.
9. What R38 asks for is measured, and the figures are written into the roadmap.
10. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **`UnroundedAmount`, and rounding** (R2, R3). Red, then green.
2. **The mapping of an unrounded amount** (R4). Red, then green.
3. **The project `Core.Interest`, and what may reference it** (R1). The red commit has the project, with its five references, and its test project, both in the solution; the tests of `Architecture.Tests` fail because the table has no such project. The green commit adds the row and the amendment of ADR 0001.
4. **The script checks know `Core.Interest`** (R5, for SK2 R32, R35 and R36). Red, then green.
5. **The GL accounts of interest of a product** (R5 for `0023`, R8, R9, and R33 for the four changed routes of products). The fixture's product that pays interest gets its two GL accounts (R36). Red, then green.
6. **The posting kinds `accrual` and `interest`** (R14). Red, then green.
7. **The accounts of a page, with their balances** (R10). Red, then green.
8. **A bank posting** (R11). Red, then green.
9. **A reversal reverses a movement** (R12, and R33 for the route). Red, then green.
10. **The tables of interest, and their rights** (R5 for `0024`, R6, R7). The red commit has the script without its three `DENY` lines, `InterestDbContext`, and the tests of the database, which fail because an update of an accrual succeeds. The green commit adds the three lines.
11. **A day's interest, when it is due, and the references** (R15 to R17, and the domain code of R20 and R22). Red, then green.
12. **Accruing a business date** (R18 to R20, with R31 and R32 for it). Red, then green.
13. **Paying the interest of a business date** (R22, R23). Red, then green.
14. **The two steps** (R21, R24). `Core.Eod` references `Core.Interest`, the step list gets `payInterest` and `accrueInterest`, and both hosts compose the list with what the two steps call. From here on a date that the fixture closes has its accruals. Red, then green.
15. **The check of interest** (R37). Every test of steps 12 to 14 that closes a date gets it. Red, then green.
16. **An interest payment off the cycle** (R25, and R33 for its route). The table of `Core.Interest`. Red, then green.
17. **Changing a state through `Core.Interest`** (R13, R26, and R33 for the route that moves). First a refactor: the steps of CL5 R17 become an operation in the caller's transaction, which the use case of `Core.Accounts` runs, and the tests pass before and after. Then red and green: the use case of `Core.Interest`, the route in its table, and no use case of `Core.Accounts` that runs the operation. The green commit also has `bank-api` compose the use cases of R25 and R26 and hand the operator frame the table of `Core.Interest`, so that no commit leaves the bank without the route that moves.
18. **The reads of interest, and their routes** (R27 to R29, R33). Red, then green.
19. **The comparison of interest** (R30, R33). Red, then green.
20. **The hosts compose `Core.Interest`** (R34, R35): the four reads, which is what is left of R34 after the steps 14 and 17. The red commit has the tests of `Hosts.Tests`, which fail because nothing in `bank-api` answers the routes of the reads.
21. **A year, and many accounts** (R38). The two tests, which pass when they are written: they add no behaviour, and are held to the rules before them.
22. **Wiring: how to work** (R38 to R40). The guides, the ten steps shown by hand, and the figures of R38.

Packages used: none that the projects do not have.

PE2 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Bank posting" and "Interest row". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 5, PE2 and PE6: where the ledger's read of many accounts is built. Section 7, rows 11, 21, 22 and 31: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0009-accrual-interest-payment-and-withholding-tax.md](../adr/0009-accrual-interest-payment-and-withholding-tax.md), Amendments | Points 15, 16, 22, 26, 27 and 29, as this spec fixes them: the product names the two GL accounts; one posting for a page; the first of a month; a bank posting; the two forms of a reference; and that the change of a state is `Core.Interest`'s. |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | ADR 0004 points 19 to 25 and 42: what makes an unrounded amount, its text, and that rounding names its mode (R2, R3). ADR 0008 points 10, 15, 37 and 46: the two posting kinds, the references of interest, a bank posting, and the GL accounts of interest (R8, R11, R14, R17). |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../README.md](../README.md) | Section 7, rows 11, 21 and 22, as decided. The tracking table. "Current work". |
| Step 1, step 2 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Points 15, 40 and 42, as built. |
| Step 3 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments; [../adr/README.md](../adr/README.md); [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md), [sk4-code-checks-of-the-architecture-test.md](sk4-code-checks-of-the-architecture-test.md), [../glossary.md](../glossary.md) | ADR 0001 points 5, 17 and 22: the row of `Core.Interest`, what it may reference, and that `Core.Eod` references it. The change that `adr/README.md` expects. SK1 R7 and SK4: twelve rows. "Business code": the same. |
| Step 4, step 10 | [sk2-schema-applicator-and-test-database.md](sk2-schema-applicator-and-test-database.md); [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | SK2 R32, R35 and R36: the owner `Core.Interest`, and the directions of a foreign key inside `core`. ADR 0002 points 13, 16, 17 and 43: the accruals and the interest payments are written once; the key of a page. |
| Step 5 | [pe1-products.md](pe1-products.md), [../operator-routes.md](../operator-routes.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | PE1 R4 to R8, R13, R21, R23 and R25, "Tables" and "Routes and wire shapes": the GL accounts of interest, and a product of PE1. The changed text of the four routes. CL3 R27 and R29: what `Testing` opens, and the local bank's chart. |
| Step 6 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | CL3 R12: three posting kinds. |
| Step 7 to step 9 | [pe1-products.md](pe1-products.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [../operator-routes.md](../operator-routes.md); [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | PE1 R18: the state and the kept balance. CL7 R11, R13, R16 and R21, and CL5 R7 and R8: a bank posting, and `notAMovement`. The changed text of the route of a reversal. ADR 0001 points 19 and 20: the way in for the bank's own postings, and the read of a page with its balances. |
| Step 12 to step 15 | [pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), [cl4-back-dated-postings-and-the-balance-on-any-date.md](cl4-back-dated-postings-and-the-balance-on-any-date.md) | PE3 R11, R27, R29 and R30: the three steps, what the hosts compose, and the check of interest beside that of the runs. CL4, "The reads that PE2 will need": that the accrual reads the kept balance, and that both reads are PE6's. |
| Step 16 to step 19 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | The six routes of R33, with their `curl` requests. CL1 R25: `Core.Interest` gives a table of its own. CL5 R16, R17, R22 and R23: who changes a state, and that an account with accrued interest is not closed. CL3 R22: the read in a picture. |
| Step 20 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL1 R27: what both hosts compose of `Core.Interest`. |
| Step 22 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md), [../overview.md](../overview.md) | What R40 lists. Section 4.4 of the overview: the row that is fixed by "PE roadmap". |
| When PE2 lands | [../glossary.md](../glossary.md) | The rows "Accrual", "Accrued interest", "Interest payment", "Interest payable", "Unrounded amount", "Rounding", "Rounding difference", "Posting kind", "Product", "Closed account", "Reference data" and "EOD step", as built. |
| When PE2 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. Section 7, row 31: the figures of R38. |
