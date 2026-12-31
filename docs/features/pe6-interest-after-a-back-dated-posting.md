---
title: "PE6: Interest after a back-dated posting"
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
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
---

# PE6: Interest after a back-dated posting

The fourth item of the [PE roadmap](../roadmaps/pe-products-and-eod.md). It builds points 31 to 35 of [ADR 0009](../adr/0009-accrual-interest-payment-and-withholding-tax.md), which say that nothing of interest is made anew and what a back-dated posting does to interest. It relies on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 28 to 35 for value dates and for the two forms of a balance on a past date; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 16 to 22 for the core projects and for reads over many accounts; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 23 and 38 to 43 for tables that are written once, locks, and work in pages; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 19 to 33 for unrounded amounts and rounding; on [PE2](pe2-accrual-and-interest-payment.md) for a day's interest, the accruals, the interest row, the interest payment and the posting of a page; on [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) for a step, taking the closing date and a posting for a close; on [PE1](pe1-products.md) for rate sets, tiers and the day count; and on [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) for back-dated postings and the two reads that it named.

This spec is `accepted` since 2026-12-26. It was written on the same day, when PE2 had landed.

## Summary

PE6 makes interest follow a back-dated posting. A posting that is booked on a business date with an earlier value date, and a reversal of a posting of an earlier date, change what an account held on days whose interest has been accrued, and perhaps paid. After PE6 the close of the business date on which such a posting was booked works out, for each account and each such day, what the day's interest is by the balance as it is now, less what it was by the balance as it was. The difference is recorded once, moves the account's accrued interest, and reaches the GL in the same transaction. No accrual, no interest payment and no posting of the past is changed. What the difference is worth is paid, or taken, with the next interest payment. Accrued interest may then be below zero: it is carried, and an operator can have the bank give it up.

It adds:

- two schema scripts. One is `Core.Ledger`'s, with an index on the postings by booking date and value date. The other is `Core.Interest`'s, with three tables, each written once: the interest adjustments, their days, and the interest write-offs;
- in `Core.Ledger`: the two reads over many accounts that CL4 named: the back-dated lines of a business date, and the sums of many accounts by value date;
- in `Core.Products`: the rates of a run of dates. In `Core.Accounts`: the accounts of a list, and one reason more that refuses a closing;
- in `Core.Interest`: what a back-dated posting changes of a day's interest, as domain code; adjusting a business date, in pages; writing off accrued interest that is below zero; three reads; and the comparison of interest and the accrued interest, which now count the adjustments and the write-offs;
- in `Core.Eod`: one step, `adjustInterest`, after the accrual step and before the proof step;
- four operator routes in the table of `Core.Interest`, and one route that changes;
- in both hosts: what the step calls, and the reads. No setting and no health check is added;
- in `Testing`: the check of interest, which now knows the adjustments and the write-offs.

It adds no project and no posting kind. When PE6 has landed, the repository has these new files:

```
database/schema/
  0025_posting_dates_index.sql
  0026_interest_adjustments.sql
```

It leaves these to later items:

- tax: PE4. An interest adjustment is before tax, as an accrual is (ADR 0009 point 37). What it adds is taxed with the interest payment that pays it;
- taking interest back from an account: not built. An interest payment that was made stays (PE2 R12). Accrued interest below zero is carried, or the bank gives it up (R20), and money leaves an account only by a posting that a caller asks for;
- the sums of many accounts as the books stood at the close of a business date: not built. Nothing of PE6 needs that form (R5);
- a limit on how far back a value date may lie: none (R17);
- the accrued interest of a migrated account: [MG3](mg3-the-load-path-in-the-new-core.md) R22. A posting with a value date before the opening date of such an account is refused, as of every account ([MG3](mg3-the-load-path-in-the-new-core.md) R27);
- the comparison with Fineract, which makes an interest posting anew (LG6 R35): MG8. PE6 says what the new core does;
- the year of the closing demo, as a table by hand: the guide that says how the demo is run, when PE4 has landed (PE roadmap, section 7, row 6). PE6 has the examples of its own rules.

### The choices the roadmap and ADR 0009 left

ADR 0009 settles the direction of row 23 of section 7 of the PE roadmap. This spec fixes what the ADR left to it, and decides row 24.

| Choice | Decided | Rule |
|---|---|---|
| What records the difference (ADR 0009 point 32) | An interest adjustment: one row for an account and the business date on which the back-dated lines were booked, with one row for each day that it looked at. An account that was looked at has one also when nothing changed. | R11 |
| Which days are looked at | Every day from the earliest value date among the back-dated lines of the date to the day before the date, that has an accrual of the account. | R11, R14 |
| The two balances of a day | As it is: the ledger's sums up to that value date, as the books stand. As it was: that, less the back-dated lines of the date up to that value date. Neither is taken from an earlier record of interest. | R9 |
| The rate of a past day | The rate set that held on the day, read from `Core.Products` for the whole run of days. It is the one that the accrual of the day names. | R6, R14 |
| How the difference is worked out | Two day's interests, each rounded to eight decimal places as an accrual is, and one subtraction. Not the interest of the difference of two balances. | R10 |
| The reads of the ledger, and their indexes (CL4) | The back-dated lines of a business date, a page of accounts at a time, with an index on the postings by booking date and value date. The sums of many accounts up to a value date and for each later value date, as the books stand, with no new index. | R4, R5 |
| The step, and its place | `adjustInterest`, after the accrual step and before the proof step. | R15 |
| The size of a page | 100 accounts, a constant of `Core.Interest`. | R14 |
| The posting of a page (ADR 0009 point 16) | One posting, of the kind `accrual`, under a reference that begins with `INT-ADJ-`. No posting kind is added. | R13, R14 |
| An account that is asked to close on the day of a back-dated posting | It is not closed on that business date: `Core.Accounts` refuses, `backDatedToday`, under the lock on the account. | R8 |
| What an interest payment does while accrued interest is below zero (row 23) | Nothing: none is made, as ADR 0009 point 33 and PE2 R23 and R25 say. No rule of PE2 changes for it. | R18 |
| What an operator does about accrued interest below zero (ADR 0009 point 33) | An interest write-off: the bank gives up what it paid too much. It is one posting between interest expense and interest payable, and no posting to the account. | R19, R20 |
| How far back a value date may lie (row 24) | No limit. What a posting that is dated a year back costs is measured when PE6 lands. | R17, R32 |
| What is proved (PE roadmap, items, PE6) | For every past day of every account: its accrual and its adjusted days add up to the day's interest by the balance of that day as the books stand. Against the history in which the posting had been made on its value date, the account differs by rounding and by the interest on interest that came late. | R16 |
| What an operator reads | An account's interest adjustments, the days of one, and its interest write-offs. | R21 to R23 |

Three of these differ from what the roadmap, CL4 or ADR 0009 says. CL4 named the read of the sums with a closed business date or none, and for one value date: here it is as the books stand only, and gives the sums of each later value date too, so that one statement serves every day of a page (R5). The roadmap's item says that an account is paid what it would have been "to within what the rounding of each interest payment allows": when an interest payment lies between the value date and the posting, the interest on that payment's difference is missing too (R16). And the roadmap names neither the refusal of R8 nor the write-off of R20: ADR 0009 point 33 left "what an operator does" to this spec.

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-26, after the scripts `0001` to `0024`, in a database made for the trial and dropped after it. The figures of the tables "A back-dated posting, by hand" were worked out by hand from PE2 R15 and from R9 and R10, and each was then checked with a calculator of decimal numbers that shares nothing with the bank. The rest was read in the repository.

- **The scripts do what they are there for.** As a member of `core_module`: an interest adjustment above zero, one below zero and one of zero were inserted, with adjusted days above and below zero, and an interest write-off. A second interest adjustment of one account and date, a second adjusted day of one adjustment and accrual date, a second write-off of one account and date, and a second write-off of one posting were refused with error 2627. These were refused with error 547: an interest adjustment in another currency than its account, of an account that is not there, and with a first value date that is its business date; an adjusted day of an adjustment that is not there, of a date that has no accrual of the account, in another currency than its account, by the rate set 0, and of the business date of its adjustment; and a write-off of a posting that is not there, of accrued interest above zero, of money of zero, with an empty reason, and in another currency than its account. An `UPDATE` and a `DELETE` of each of the three tables were refused with error 229, and so was a `SELECT` by a member of `channels_module`.
- **One read needs an index, and the other does not.** In the trial database: 405,002 postings and 810,000 lines, of 1,000 accounts with 405 lines each. One business date had 5,000 postings, of which 50 were back-dated, for 50 accounts. With the index of R1, finding the accounts of a page and adding up their back-dated lines took under 5 milliseconds. Without it they took 125: each of the two statements read every posting of the bank. The sums by value date of those 50 accounts, over their 20,250 lines, took 170 milliseconds, and those of one account 8. An index on the lines by account that held the side and the amount too brought these to 93 and 4. It would be written to by every posting to an account, for a read that runs only for the accounts that a back-dated posting names. It is not added.
- **The database does not keep the sums.** An interest adjustment whose amount is not the sum of its days was inserted. No key holds the rate set of an adjusted day to the one that its accrual names either. Code keeps both (R14), and the check of R31 looks for them.
- **A back-dated line can be told from its posting alone.** `core.Posting` has both dates, and `CK_Posting_ValueDate` keeps the value date on or before the booking date (CL3, "Tables"). A reversal of a posting of an earlier date has that posting's value date (CL4 R11), so its lines are back-dated lines like any other, and nothing has to look at what a posting reverses.
- **No index names the booking date.** `core.Posting` has its primary key, the key of the posting reference and the index of what a posting reverses. CL4 said that the reads over many accounts bring their own (CL4, "What was found while this spec was written").
- **The engine posts in its caller's transaction, for a close and on the business date** (PE3 R6; CL3 R13). The accrual uses the first. The write-off of R20 uses the second, and needs nothing new of the ledger.
- **The rules for accrued interest below zero are built.** What an interest payment pays is nothing unless the accrued interest rounds to an amount above zero (PE2 R22), a closing is refused unless it rounds to zero (PE2 R26), the lines of a page exchange their sides for a total below zero (PE2 R20), and `core.AccruedInterest` has no check on its amount (PE2, "Tables"). PE2's tests bring an interest row below zero by hand. PE6 is the first code that does.
- **The pay step passes over an account that has an accrual of the date** (PE2 R23, step 4). So a page of the pay step that another run has overtaken pays nothing for an account whose accrual step is over. That is why the adjustment step comes after the accrual step, and not between the two (R15).
- **The read of the rates is for one date** (PE1 R13), and the read of the accounts with their products goes by position, a page at a time (PE1 R18; PE2 R10). R6 and R7 add a read of a run of dates, and a read of the accounts of a list.
- **The use case that changes a state commits when it ends**, and the runner of module transactions has no way to give an answer and write nothing of what was done. So a reason that can only be looked for under the lock on the account has to be a reason of the operation of `Core.Accounts`, which takes that lock (PE2 R13). R8 is one.
- **The check of interest holds the accrued interest to the accruals alone** (PE2 R37), and so does the comparison of interest (PE2 R30). Both change (R24, R31).
- **A stated reason is 1 to 140 characters** (CL5, Rules), and its columns are `nvarchar(280)`. The write-off's is the same.

## Rules

The words of CL1, CL3, CL4, CL7, CL5, PE1, PE3 and PE2 hold here: the business date, taking the business date, taking the closing date, a module transaction, a use case, "try again later", who asks, a posting reference, a posting for a close, a back-dated posting, the balance on a value date, as the books stand, the lock on an account, a rate set that holds on a date, a day count, a step, a page, an unrounded amount, rounding, an account that earns interest, a day's interest, an accrual, the accrued interest, the interest row, an interest payment, the GL amount, the GL accounts of interest, a stated reason. Words added below.

- **A back-dated line** of a business date `B` is a posting line that names an account and whose posting has the booking date `B` and a value date before `B` (R4).
- **The first value date** of an account for `B` is the earliest value date among the back-dated lines of `B` that name it.
- **The balance as it is** and **the balance as it was** of a day are the two balances of R9.
- **An interest adjustment** is the record of what the back-dated lines of one business date changed of one account's interest, and **an adjusted day** is its record for one day (R11).
- An account's accrued interest **starts again** at an interest payment and at an interest write-off (R12).
- **An interest write-off** is the record of R19: accrued interest below zero that the bank gave up.
- **The adjustment step** is the step of R15.

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The two scripts.** `database/schema/0025_posting_dates_index.sql`, owned by `Core.Ledger`, creates one index on `core.Posting`, over the booking date and the value date. It changes no column and no right. `database/schema/0026_interest_adjustments.sql`, owned by `Core.Interest`, creates three tables in the module schema `core`: `core.InterestAdjustment`, `core.InterestAdjustmentDay` and `core.InterestWriteOff`. Neither inserts a row. If another script has taken a number on `master` first, these two take the next free numbers, in this order. The foreign keys of the second point to tables of `Core.Interest`, of `Core.Accounts` and of `Core.Ledger`, which SK2 R36 allows since PE2 R5. No rule of the script tests changes. | ADR 0002 points 14 to 17; ADR 0001 point 17; SK2 R32, R35 and R36; PE2 R5 | Script tests (SK2 R31 to R39; CH2 R12) |
| R2 | **The rights, and what the database keeps.** The second script denies `UPDATE` and `DELETE` on its three tables to `core_module`. So an interest adjustment, an adjusted day and an interest write-off are written once. The database keeps these. There is one interest adjustment for an account and a business date. It is of an account that exists, in that account's currency, and its first value date is before its business date. There is one adjusted day for an interest adjustment and an accrual date. It belongs to an interest adjustment that exists, is of a date that has an accrual of the account and is before the business date of its adjustment, is in the account's currency, and is by a rate set whose number is 1 or above. There is one interest write-off for an account and a business date, and one for a posting. It is of an account that exists, in its currency, of a posting that exists, of accrued interest below zero and of money above zero, with a reason and a name that are not empty. The database does not keep these: that the amount of an interest adjustment is the sum of its days; that it has a day for each accrual from its first value date on; that the two balances of an adjusted day are what the posting lines give; that its rate set is the one that its accrual names, and its amount what R10 gives; that an interest adjustment is of an account that earns interest; that the money of a write-off is its accrued interest, rounded, without its sign; and that no account has both an interest payment and a write-off of one business date. Code keeps them (R14, R20), and the check of R31 holds every test to them. | ADR 0002 points 13 and 17; ADR 0009 points 31 and 32 | The database; R14 and R20; the check of R31 |
| R3 | **The models.** `InterestDbContext` maps the three tables of R1 beside the three of PE2 R7, and no other. An unrounded amount, an amount, a currency, a business date and an instant are mapped as PE2 R4 and CH2 R7 say. `LedgerDbContext` does not change: no model of the new core names an index that is not a key. This adds to PE2 R7. | ADR 0002 points 22 and 24; CH2 R6, R7 and R13; PE2 R7 | Script tests (CH2 R13); tests |

### The ledger

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | **The back-dated lines of a business date.** A **back-dated line** of a business date `B` is a posting line that names an account and whose posting has the booking date `B` and a value date before `B`. The lines of a reversal that is booked on `B`, of a posting with an earlier value date, are such lines (CL4 R11), and nothing looks at what a posting reverses. By ADR 0008 point 35 the back-dated lines of `B` are the whole difference between an account's balance on a past value date as the books stood at the close of the date before `B` and as they stand at the close of `B`. The ledger's public interface has three reads of them. Each of the first two is given a module transaction or none: with one it reads in that transaction, and with none on a connection of its own. Each takes no lock, changes nothing, and asks nothing of `B`: for a date on which nothing was booked it finds nothing. **The accounts of a page, with their lines.** It is given `B`, an `AccountId` or none, and a number from 1 to 1,000. It gives the accounts that a back-dated line of `B` names and whose id is above the one given, in ascending order of their ids, as many as the number at most. For each it gives, for each value date that such a line of the account has, in ascending order, the sum of its debit lines and the sum of its credit lines of that value date, each a `Money` in the currency of the lines. Back-dated lines of one account in two currencies are a fault, not an answer (CL7 R12). The sums of one page are of one moment. **Whether one account has any.** It is given `B` and an `AccountId`, and answers yes or no. **The lines of a list of accounts**, since 2026-12-29. It is given a module transaction, `B`, and at most 1,000 `AccountId`s, and gives what the first read gives, for those of them that a back-dated line of `B` names. The pay step asks it which accounts it passes over (PE2 R23). All three find the postings of `B` whose value date is before `B` by `IX_Posting_BookingDate_ValueDate` (R1), and the lines of each by its primary key. This is the second of the two reads that CL4 named ("The reads that PE2 will need"). | ADR 0008 points 32 and 35; ADR 0001 points 18 and 20; ADR 0002 point 40; CL4 R11 and "The reads that PE2 will need"; PE roadmap, principle 10 | Tests |
| R5 | **The sums of many accounts by value date.** The ledger's public interface has a read that is given a module transaction or none; 1 to 1,000 accounts, in ascending order of their ids, each as an `AccountId` and the currency in which it is kept; and a value date `V`. For each account it gives two things. **The sums up to `V`**: the sum of the debit lines and the sum of the credit lines, over the lines that name the account and whose posting has a value date on or before `V`. That is what the read of CL4 R7 gives for one account, as the books stand. **The sums of each later value date**: for each value date after `V` that a line of the account has, in ascending order, the two sums of the lines of that value date. So the sums up to any value date after `V` are the sums up to `V` plus those of the value dates between, and one read gives the balance of every day from `V` on. It is as the books stand, and has no other form: it is over every line that has been recorded. An account that no line names has sums of zero, in the currency that was given, and no later date. A line of an account in another currency than the one given is a fault. The read takes no lock, changes nothing, and asks nothing of `V` and nothing of the business date. It is one statement, so its sums are of one moment. It finds the lines of each account by the index of an account and its line numbers, and the value date of each by its posting, as CL4 R7 does: it needs no index of its own ("What was found while this spec was written"). It is the first of the two reads that CL4 named, in the form that PE6 needs. It keeps no figure, and the ledger still keeps none for a past date (ADR 0008 point 39). | ADR 0008 points 34, 35 and 39; ADR 0001 points 18 and 20; ADR 0002 point 40; CL4 R7 and "The reads that PE2 will need"; PE roadmap, principle 10 | Tests |

### Products and accounts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **The rates of a run of dates.** `Core.Products` has a read that is given 1 to 100 product codes and two calendar dates, a first and a last, of which the first is not after the last. For each of the products that pays interest, and each date from the first to the last on which the product was open, it gives the number of the rate set that holds on the date (PE1 R11) and the part of a year that the date counts as by the day count of the product (PE1 R14). It gives the tiers of each rate set that it names, once. A product that pays no interest, and a code that no product has, give nothing. It is the read of PE1 R13 for many dates at once, in as many statements as that read has for one date. For a date that is not after the business date its answer never changes (PE1 R11). It takes no lock, and is answered whatever the state of the business date. This adds to PE1 R13. | PE1 R11, R13 and R14; ADR 0009 points 13 and 32; PE roadmap, principles 8 and 10 | Tests |
| R7 | **The accounts of a list.** The read of the accounts with their products (PE1 R18; PE2 R10) has a second form. It is given a module transaction or none, and 1 to 1,000 account ids. It gives each account that has one of the ids, in ascending order of the ids, with what PE2 R10 gives of an account: its product, its currency, its opening date, its state and its kept balance. An id that no account has gives nothing. This adds to PE1 R18. | ADR 0001 point 20; PE1 R18; PE2 R10 | Tests |
| R8 | **No closing on the day of a back-dated posting.** The operation that changes the state of an account (PE2 R13; CL5 R17) has one reason more at its step 5, for the state `closed`, looked for after the others: `backDatedToday`, with the business date, when a back-dated line of the business date names the account. It asks the ledger, by the read of R4, in its transaction and after it has taken the lock on the account. So no account is closed on a business date on which a back-dated posting was booked to it. What such a posting changes of the account's interest is worked out when that date closes (R14). An account that was closed before then would have interest that nothing could pay and nothing could take, because a closed account takes no posting (PE2 R11). The lock on the account makes the look safe: a back-dated posting that is made at the same moment has either committed before the lock was granted, and is found, or waits for the lock, and then finds a closed account and is refused (CL5 R7). The reason holds for every account, whether it earns interest or not: `Core.Accounts` knows nothing of interest, and the rule is about what the ledger holds. An operator who is told it closes the account on the next business date. This changes CL5 R17 and PE2 R13. | ADR 0009 points 29, 30 and 32; ADR 0002 point 39; CL5 R7 and R17; PE2 R11, R13 and R26 | Tests |

### What a back-dated posting changes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The two balances of a day.** For an account, a business date `B`, and a day `d` before `B`, each is a `Money` in the currency of the account. **The balance as it is** is the account's balance on the value date `d` as the books stand while `B` is closing: the credits less the debits of the sums of R5 up to `d`. **The balance as it was** is the balance as it is, less the credits less the debits of the back-dated lines of `B` (R4) whose value date is on or before `d`. That is the account's balance on the value date `d` as the books stood at the close of the date before `B` (ADR 0008 point 35). Both are domain code of `Core.Interest`, which is given the sums of R5 and of R4 for an account and gives the two balances of each day of a run of days, by going through the value dates once. That credits raise the balance of an account is the calculation of `Core.Accounts` (CL4 R12). Either balance may be below zero. Neither is read from an accrual or from an earlier adjusted day: what the ledger says decides, each time. For a day that no earlier back-dated posting has touched, the balance as it was is the balance that the accrual of the day holds; for one that an earlier one has touched, it is the balance as it is of the last adjusted day of that day. The check of R31 holds every test to both. | ADR 0009 point 32; ADR 0008 points 4, 34 and 35; CL4 R7 and R12 | Tests; the check of R31 |
| R10 | **What a day's interest changes by.** Domain code of `Core.Interest`. It is given the balance as it was and the balance as it is of one day, the tiers of the rate set that held on that day, and the part of a year that the day counts as. It gives an unrounded amount: the day's interest by the balance as it is (PE2 R15), less the day's interest by the balance as it was. Each of the two is worked out and rounded to eight decimal places by itself, exactly as an accrual is, and the subtraction of two unrounded amounts is exact. So the amount may be below zero, and is zero when both balances are zero or below, or are the same. It is not the day's interest of the difference of the two balances: with tiers that would be another figure, and with one tier it could differ in the eighth decimal place. Worked out this way, the accrual of a day and every later difference of that day add up to the day's interest by the balance as it is, to the last decimal place (R16). | ADR 0009 points 6, 7 and 32; ADR 0004 points 20 and 21; PE2 R15; PE roadmap, principles 4 to 6 | Tests |
| R11 | **An interest adjustment, and its days.** An **interest adjustment** is one row, written once: the account; the business date `B` on which the back-dated lines were booked, which is the date in whose close the row is written; its amount, an unrounded amount in the account's currency, which may be below zero and may be zero; and the first value date of the account for `B`. There is one for an account and a business date. An **adjusted day** is one row, written once, of one interest adjustment and one day `d`: the balance as it was, the balance as it is, the number of the rate set that held on `d`, and its amount, which is what R10 gives. An interest adjustment has one adjusted day for each accrual of its account whose date is on or after its first value date and before `B`, and no other. Its amount is the sum of the amounts of its days. A day in that run that has no accrual of the account was not accrued, and gets no adjusted day: nothing was earned for it, and nothing is changed for it. An interest adjustment may so have no day, and an amount of zero. Every account that earns interest and that a back-dated line of `B` names has an interest adjustment of `B` once the adjustment step of `B` has ended, also when no day's interest changed. So that such an account has none means that the adjustments of `B` are not done, and nothing else (ADR 0009 point 10, as the pattern). An account that does not earn interest has none. Only R14 writes an interest adjustment and an adjusted day. No operator route makes one or names its amount. | ADR 0009 points 31 and 32; ADR 0002 points 13 and 43; PE roadmap, principles 4 and 13 | The database; tests; the check of R31 |
| R12 | **The accrued interest, with adjustments.** An interest adjustment moves the interest row of its account by its amount, in the transaction that writes it, and leaves the date of the last accrual as it is. An account's accrued interest **starts again** from zero at an interest payment (PE2 R22) and at an interest write-off (R19). The accrued interest is then the sum of the account's accruals and of its interest adjustments whose business date is on or after the business date on which it last started again, and of all of them when it never has. The date itself counts, because what makes it start again on a business date `D` comes before the accrual and the interest adjustment of `D`: an interest payment on the cycle is made by the pay step, which is before both (R15), and an interest payment off the cycle and a write-off are made while `D` is open. So an interest payment that is booked on `D` pays the accruals and the interest adjustments from the date on which the accrued interest last started again to the day before `D`. The accrued interest may be below zero. The write of the interest row names the figure that it changes from, as every write of it does (PE2 R19). This changes PE2 R19 and R22. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R22) the opening accrued interest of an account that was taken on counts in the sum as an accrual of the day as at, which is before every date on which the accrued interest can start again. | ADR 0009 points 12, 32 and 33; PE2 R19 and R22; PE roadmap, principle 7 | Tests; the check of R31 |
| R13 | **The posting references.** `Core.Interest` makes two more forms of reference, each by one piece of domain code (PE2 R17). The posting of a page's interest adjustments: `INT-ADJ-`, the business date as `yyyy-MM-dd`, a hyphen, and the lowest account id among the interest adjustments that the page writes. The posting of an interest write-off: `INT-WOF-`, the business date on which it is booked, a hyphen, and the account id. An account has one interest adjustment and one write-off for a business date at most, so no two postings get one reference. An account id with more than 16 digits makes none, as in PE2 R17. This adds to PE2 R17. | ADR 0009 point 27; ADR 0008 points 14 to 16; PE2 R17 | Tests |
| R14 | **Adjusting a business date.** The public interface of `Core.Interest` has an operation that is given a business date `D` and the signal of a stop, and makes the interest adjustments of `D`. It first reads the rates of `D` for every product, as PE2 R20 does, to know which accounts earn interest. Then it goes through the accounts that a back-dated line of `D` names, in pages of 100, in ascending order of the account ids, from the first. Each page is one module transaction, run in the way of CL3 R1, which goes through these steps. (1) It takes the closing date `D` (PE3 R5). When `D` is not closing, the operation answers **not closing**, with the reason, and makes no further page. (2) It asks the ledger for the next 100 accounts with their back-dated lines of `D` (R4), in its transaction. (3) It reads those accounts (R7), in its transaction, and leaves out every account that does not earn interest (PE2 R20, step 3). A closed account is among those, and R8 keeps a closed account from having a back-dated line of `D`. (4) It reads which of the accounts that are left have an interest adjustment of `D`, and leaves those out. For the rest it reads their interest rows, and the accruals of each from its first value date to the day before `D`. An account that is left and has no interest row is a fault: the accrual step of `D` has ended (R15), so every account that earns interest has one. (5) It asks the ledger for the sums by value date of the accounts that are left (R5), with the day before the earliest of their first value dates as `V`, in its transaction; and `Core.Products` for the rates of their products from that earliest date to the day before `D` (R6). (6) For each account that is left, and each accrual of step 4, in the order of the dates, it works out the two balances of the day (R9) and what the day's interest changes by (R10), by the tiers of the rate set that held on the day and the part of a year that the day counts as. A rate set that is not the one that the accrual names is a fault. It writes the adjusted days and the interest adjustment (R11), and the interest row (R12). And it works out the account's GL amount: the accrued interest after the adjustment, rounded, less the accrued interest before it, rounded (PE2 R20). (7) It adds the GL amounts up for each pair of GL accounts of interest, and makes one posting for the close of `D`, of the kind `accrual`, under the reference of R13, with `eod` as who asks and no narrative. Its lines are those of PE2 R20, step 6, by the same domain code: a total below zero has the sides exchanged, and a page with no line makes no posting. An answer of the engine other than posted is a fault, and the page is rolled back. A page that the ledger gave fewer than 100 accounts is the last. After it the operation answers **adjusted**, with the number of the interest adjustments of `D`, read in one statement. A stop and "try again later" are as in PE2 R20. So the operation can be run again for `D` any number of times: an account that was adjusted is found adjusted, and a page that did not commit wrote nothing. While `D` is closing nothing books a back-dated line, so every run finds the same lines and works out the same figures. The interest adjustments, their days, the interest rows and the posting of a page are one transaction, so each interest payable GL account still holds the sum of the rounded accrued interest of its accounts at every moment (ADR 0009 point 17). The operation changes no accrual, no interest payment and no posting, and posts to no account. It reads no system time, and works for no other date than `D`. Only the adjustment step calls it. | ADR 0009 points 16, 17 and 31 to 33; ADR 0008 point 35; ADR 0002 points 23, 38 and 43; PE3 R5, R6 and R10; PE2 R19 and R20; PE roadmap, principles 1 to 5 and 10 | The database; tests; the check of R31 |
| R15 | **The adjustment step** is a step of `Core.Eod` (PE3 R10) with the name `adjustInterest`. For a business date `D` it calls the operation of R14. Adjusted is ended, with that number as the count: the interest adjustments of `D`, whichever attempt wrote them. Stopped is not ended, and so is "try again later". Not closing, because the date is closed, is date closed (PE3 R10); for any other reason it is thrown. Its place is after the accrual step and before the proof step. With PE6 the step list is `payInterest`, `accrueInterest`, `adjustInterest`, `proveBooks`; since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R11 `makeDormant` comes between the last two. The step books to no account, so the accrual step is still after every step that does (PE2 R21). It is after the accrual step for two reasons. Every account that it adjusts then has its accrual of `D`, and so an interest row. And a page of the pay step that another run has overtaken passes over an account that has an accrual of `D` (PE2 R23), so no interest payment that is booked on `D` ever holds an interest adjustment of `D`, which R12 relies on. The accrual of `D` itself needs no adjusting: it is made by the kept balance, which holds every back-dated line of `D`. This changes PE3 R11 and PE2 R24. | ADR 0009 points 2, 11 and 32; PE3 R10 and R11; PE2 R21, R23 and R24 | Tests; review, for the place of a later step |
| R16 | **What the step makes true, and what it does not.** When the adjustment step of `B` has ended, this holds for every account that earns interest and every business date `d` before `B` that has an accrual of the account: the amount of the accrual of `d`, plus the amounts of the adjusted days of `d` in all of the account's interest adjustments, is the day's interest (PE2 R15) by the account's balance on the value date `d` as the books stand, by the rate set and the day count of `d`. It holds to the last decimal place, because each adjusted day is the difference of two such figures (R10), and the balance as it was of one is the balance that the figure before it was worked out from (R9). So what an account has accrued for its past days, in all, is what it would have accrued if every posting had been booked on its value date and the interest payments had been what they were. Against the history in which the posting had been made on its value date, this follows. **When no interest payment and no interest write-off was booked after the value date and on or before `B`, and the pay step of `B` did not pass the account over**, the account's accrued interest after the step is the same in both histories, to the last decimal place, and so is every interest payment from then on. **Otherwise** the interest payments that were made stay as they are (ADR 0009 point 31), and the next one carries the difference. Two things then differ. Rounding: each interest payment drops a rounding difference of at most half a minor unit either way, in either history, so what the account is paid in all differs by at most one minor unit for each interest payment from the value date to the first one after `B`. And interest on interest: what the earlier interest payments would have held more, or less, was not in the balance between their dates and the next interest payment, and the balance as it is does not hold it. A credit that comes late so earns a little less than it would have, and a debit that comes late leaves the account a little more. Nothing books that part: it follows from ADR 0009 points 31 to 33, by which the difference is paid with the next interest payment and no day is worked out on a balance that the books never held. An interest write-off in between is one more thing that differs. It gave up what the account had accrued below zero without the posting, and that stays given up (R19). What the posting changes is not set against it. A credit that comes late is paid in full, where in the other history less would have been written off, or nothing. A debit that comes late leaves the accrued interest below zero again, where in the other history the write-off would have taken it in. And an account that the pay step of `B` passed over (PE2 R23) was paid on `B` in the other history, and here is not: what is left of its accrued interest is paid with the next interest payment, and earns no interest until then. The second table of "A back-dated posting, by hand" has the first two: the account is paid 17.73 in all where it would have been paid 17.74, of which 0.00651000 is interest on interest and the rest rounding. | ADR 0009 points 31 to 33; ADR 0004 points 26 and 27; PE roadmap, items, PE6, and principles 4 to 7 | Tests; the check of R31 |
| R17 | **How far back a value date may lie.** PE6 sets no limit. A value date is never before the opening date of an account that the posting names, and never before the first business date (CL4 R3 and R9), and interest adds nothing to that. A posting that is dated far back costs one adjusted day for each day between its value date and the date on which it is booked, and one read of the lines of its account, once, in one close. R32 measures it. If a close is then too long, a limit comes by a change of this rule: a number of business dates, a setting of the core, by which `Core.Accounts` refuses a value date for a reason of the bank's business (PE roadmap, section 7, row 24). | ADR 0009 point 35; ADR 0008 point 31; PE roadmap, section 7, row 24, and principle 14 | R32, by hand |

A back-dated posting, by hand (R9, R10, R14). `SNZD` pays 3.65 and `TNZD` 1.825 from 0.00, 3.65 from 10,000.00 and 5.475 from 50,000.00 (PE1 R25). The day count is actual/365, so a day's interest is the sum of the parts times their rates, divided by 36,500 (PE2 R15).

**A credit in the same month.** The account of PE2's "A month of one account, by hand": under `SNZD`, opened on 2026-11-01, credited 1,940.71 on the 1st and debited 808.55 on the 10th. On 2026-11-20 it is credited 1,000.00 with the value date 2026-11-15.

| Days | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---|---|---|---|---|
| 2026-11-15 to 2026-11-19 | 1,132.16 | 2,132.16 | 0.11321600 | 0.21321600 | 0.10000000 |

The interest adjustment of 2026-11-20 has five days and the amount 0.50000000. The accrual of 2026-11-20 is by the kept balance, 2,132.16, and is 0.21321600: it needs no adjusting. After it the accrued interest is 3.09201500, and after the adjustment 3.59201500. The GL amount is 3.59 less 3.09, which is 0.50. Had the credit been booked on the 15th, the account would have accrued 1.74663900 for the nine days to the 9th, 0.56608000 for the five to the 14th and 1.27929600 for the six to the 20th: 3.59201500.

**A credit before an interest payment that was made.** The same account with all four movements of PE2's month. It accrued 5.29481100 in November and was paid 5.29 on 2026-12-01, and holds 2,336.21. On 2026-12-05 it is credited 1,000.00 with the value date 2026-11-10.

| Days | Number | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---|---|---|---|---|---|
| 2026-11-10 to 2026-11-21 | 12 | 1,132.16 | 2,132.16 | 0.11321600 | 0.21321600 | 0.10000000 |
| 2026-11-22 to 2026-11-24 | 3 | 2,636.76 | 3,636.76 | 0.26367600 | 0.36367600 | 0.10000000 |
| 2026-11-25 to 2026-11-30 | 6 | 2,330.92 | 3,330.92 | 0.23309200 | 0.33309200 | 0.10000000 |
| 2026-12-01 to 2026-12-04 | 4 | 2,336.21 | 3,336.21 | 0.23362100 | 0.33362100 | 0.10000000 |

The interest adjustment of 2026-12-05 has 25 days and the amount 2.50000000. Before it the accrued interest is 1.26810500: four accruals of 0.23362100, and the accrual of 2026-12-05, which is 0.33362100. After it the accrued interest is 3.76810500, and the GL amount is 3.77 less 1.27, which is 2.50. No posting of November has changed, and the interest payment of 2026-12-01 is still 5.29. The 26 accruals to 2026-12-31 add 8.67414600, and on 2027-01-01 the account is paid 12.44, for 12.44225100. It was paid 17.73 in all. Had the credit been booked on 2026-11-10, November would have accrued 7.39481100 and paid 7.39, the account would have held 3,338.31 through December and accrued 0.33383100 a day, and it would have been paid 10.35 on 2027-01-01, for 10.34876100: 17.74 in all. The two histories accrued 17.73706200 and 17.74357200. They differ by 0.00651000, which is the interest of 31 days on the 2.10 that the first interest payment would have held more.

**A debit that crosses the edge of a tier.** An account under `TNZD` holds 10,500.00 from 2026-11-01, and accrues 0.55000000 a day: 10,000.00 at 1.825 and 500.00 at 3.65. On 2026-11-08 it is debited 1,000.00 with the value date 2026-11-05.

| Days | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---|---|---|---|---|
| 2026-11-05 to 2026-11-07 | 10,500.00 | 9,500.00 | 0.55000000 | 0.47500000 | −0.07500000 |

The 1,000.00 leaves 500.00 of the second tier and 500.00 of the first. The interest adjustment of 2026-11-08 is −0.22500000. Before it the accrued interest is 4.32500000, which rounds to 4.33, and after it 4.10000000. The GL amount is −0.23: the posting of the page debits interest payable and credits interest expense by 0.23.

**A reversal that takes back interest that was paid.** An account under `SNZD` is credited 1,000.00 on 2026-11-01. It accrues 0.10000000 a day, is paid 3.00 on 2026-12-01, and holds 1,003.00. On 2026-12-03 the credit is reversed: the reversal has the value date 2026-11-01, and the account holds 3.00.

| Days | Number | Balance as it was | Balance as it is | Interest as it was | Interest as it is | Each day changes by |
|---|---|---|---|---|---|---|
| 2026-11-01 to 2026-11-30 | 30 | 1,000.00 | 0.00 | 0.10000000 | 0.00000000 | −0.10000000 |
| 2026-12-01 to 2026-12-02 | 2 | 1,003.00 | 3.00 | 0.10030000 | 0.00030000 | −0.10000000 |

The interest adjustment of 2026-12-03 is −3.20000000. Before it the accrued interest is 0.20090000: two accruals of 0.10030000, and the accrual of 2026-12-03, which is 0.00030000. After it the accrued interest is −2.99910000, which rounds to −3.00. The GL amount is −3.00 less 0.20, which is −3.20. Nothing is debited from the account, which still holds the 3.00 of interest. On 2027-01-01 the accrued interest is −2.99070000, and no interest payment is made. An interest write-off on 2026-12-04 writes off 3.00, for −2.99910000: a debit of interest expense and a credit of interest payable of 3.00. The accrued interest starts again from zero, and the rounding difference of 0.00090000 is dropped.

### Accrued interest below zero

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **It is carried.** An interest adjustment below zero may take an account's accrued interest below zero. Nothing is debited from the account for it, by EOD or by anything else of the bank's own. While the accrued interest does not round to an amount above zero, the pay step makes no interest payment for the account (PE2 R23), a request for one off the cycle is answered nothing to pay (PE2 R25), and an account whose accrued interest does not round to zero is not closed (PE2 R26). The accruals of the days that follow raise it. When it rounds to an amount above zero again, the next interest payment pays what is left: so interest that was paid too much is taken from the interest that the account earns next, and from nothing else. The GL follows at every step: the interest payable of the account's product holds the rounded accrued interest of the account, with its sign (R14), and may itself be below zero. None of these rules of PE2 changes. | ADR 0009 point 33; PE2 R23, R25 and R26; PE roadmap, section 7, row 23 | Tests |
| R19 | **An interest write-off** is one row, written once: an id, which the database gives; the account; the business date on which it was booked; the accrued interest that it wrote off, an unrounded amount below zero; the money, which is that accrued interest rounded half away from zero, without its sign, and is above zero; its posting; a stated reason; the name of who asked; and the system time. There is one for an account and a business date at most. Its posting is of the kind `accrual`, under the reference of R13: a debit of the interest expense of the account's product and a credit of its interest payable, of the money, with the business date as its booking date and as its value date. It names no account. The posting, the row and the interest row, whose accrued interest goes to zero (R12), are written in one transaction. The rounding difference is dropped, and is not recorded. So a write-off gives up what the bank paid the account too much in interest: interest expense goes back up by what the interest adjustment took off it, and interest payable no longer holds a figure below zero for the account. No money of the customer moves. | ADR 0009 point 33; ADR 0004 points 23, 26 and 27; ADR 0002 point 13; PE2 R22, as the pattern | The database; tests; the check of R31 |
| R20 | **Writing off.** `Core.Interest` has a use case that is given an account number, which the rule has read, a stated reason and the name of who asks. It is one module transaction, run in the way of CL3 R1, and answers at the first of these steps that gives an answer. (1) It takes the business date. (2) It reads the account: **refused**, `unknownAccount`, when there is none. (3) It reads the interest write-off of the account that is booked on the business date. When there is one, the answer is **already written off**, with that write-off, whatever the state of the business date. (4) When the core is not taking business, the answer is "try again later". (5) **Refused**, `accountClosed`. (6) It reads the interest row. With none, or with accrued interest that does not round to an amount below zero, the answer is **nothing to write off**. (7) It reads the GL accounts of interest of the account's product, gives the engine the posting of R19, in its transaction and with the operator's name as who asks, writes the write-off and the interest row, and answers **written off**, with the write-off. When the engine answers already posted, another request wrote off at the same moment: the use case is run once more, and is answered at step 3. Any other answer of the engine is a fault. It is given no amount and no date, and writes off the whole of what the account has accrued below zero. It has no request id, as an interest payment off the cycle has none (PE2 R25): it names a state, "what this account has accrued below zero is given up", and a repeat is harmless on the same business date and on any later one. It takes no lock on the account: it posts to none. It is what an operator does before an account with accrued interest below zero is closed (PE2 R26), and for an account that holds too little to earn the amount back. Whether the bank also takes the money back from the customer is not the write-off's to say. An operator who does debits the account, as a movement (PE2 R12), and the guide says against which GL account. No write-off is made by EOD, and none without an operator's name and reason. Since 2026-12-29 the use case is also given the **expected amount**: the money, above zero, that the operator means to give up, which is the accrued interest as the operator read it, rounded and without its sign. It decides nothing of what is written off. It is only compared, and there are two steps more between steps 6 and 7. (6a) **Refused**, `notTheExpectedAmount`, with the accrued interest and the money that it rounds to, when that money is not the expected amount, in its currency too. (6b) **Refused**, `backDatedToday`, with the business date, when a back-dated line of the business date names the account (R4). So a request that is sent again on a later business date, because its answer was lost, does not give up what the account went below zero by since then, unless that is the same money. And accrued interest below zero is not given up while a posting that is booked already may raise it at the next close: an operator who is told `backDatedToday` reads the figure again on the next business date. The look at the back-dated lines takes no lock. A back-dated posting that comes right after it is like one that comes after the write-off (R16). | ADR 0009 points 29 and 33; ADR 0007 points 3, 29 and 31; PE2 R12, R25 and R26; PE roadmap, principle 13 | The database; tests |

### Reads

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **The interest adjustments of an account.** A read of `Core.Interest` that is given an account number and a business date, and gives the interest adjustments of the account whose business date is on or after that date, in the order of their dates, 100 at most, each with its business date, its amount and its first value date, and whether there are more. It answers **unknown account** for a number that no account has. It is one statement, by the primary key, and takes no lock. | PE roadmap, closing demo, step 6; ADR 0007 point 30; PE2 R28, as the pattern | Tests |
| R22 | **The days of an interest adjustment.** A read that is given an account number, the business date of an interest adjustment and a date, and gives the adjusted days of that interest adjustment whose date is on or after the date given, in the order of their dates, 100 at most, each with its date, the balance as it was, the balance as it is, the number of its rate set and its amount, and whether there are more. It answers **unknown account**, or **no adjustment** when the account has no interest adjustment of that business date. | PE roadmap, closing demo, step 6, and principle 6; ADR 0007 point 30 | Tests |
| R23 | **The interest write-offs of an account.** A read that is given an account number and an interest write-off id, and gives the write-offs of the account with a higher id, in the order of their ids, 100 at most, each with what R19 lists, the id of its posting among it, and whether there are more. Given zero it reads from the first. It answers **unknown account** for a number that no account has. | ADR 0007 point 30; PE2 R29, as the pattern | Tests |
| R24 | **The comparison of interest, and the interest of an account.** The comparison of interest (PE2 R30) counts as differing an account, not closed, whose accrued interest is not the sum of R12: of its accruals and of its interest adjustments since its accrued interest last started again, at an interest payment or at a write-off. Its two figures for a GL account are as before, and the second, the sum of the rounded accrued interest of the accounts, may be below zero. The read of the interest of an account (PE2 R27) gives what it gave: the accrued interest and what it rounds to may be below zero. This changes PE2 R30. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R29) the sum also counts the opening accrued interest of an account that was taken on, as an accrual of the day as at, and the read gives it. | ADR 0009 points 12, 17 and 43; PE2 R27 and R30; PE roadmap, principle 7 | Tests |

### Locks, and what is logged

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **The locks.** A page of R14 takes the business date lock in shared mode, by taking the closing date, and no other lock. The use case of R20 takes the business date lock in shared mode, by taking the business date, and no other. Neither posts to an account. What keeps two pieces of work from writing one thing twice is the key of an interest adjustment, the key of a write-off, the posting reference, and the write of an interest row that names the figure it changes from (PE2 R19). A transaction that loses to one of them is rolled back whole, and its page or its use case is run again and finds the work done. A write-off and an interest payment off the cycle of one account cannot both find work: one needs accrued interest above zero and the other below. A write-off and a page of a step are never at work together: the first needs an open business date and the second a closing one. The operation of R8 reads the ledger while it holds the lock on its account, and takes no further lock. So the order of ADR 0002 point 41 holds. This adds to PE2 R31. | ADR 0002 points 39, 41 and 42; ADR 0003 point 22; PE3 R5 and R16; PE2 R31 | Tests |
| R26 | **What is logged and counted.** By `Core.Interest`, one entry of level `Information` each, after the transaction has committed: when the interest adjustments of a business date are done, with the date and their number; and when accrued interest is written off, with the account number, the id of the write-off and who asked. A page logs one entry of level `Debug`. No entry holds an amount, a balance or a stated reason, and none of a step holds an account or a customer (PE3 R24). The meter `MyBank.Core` gets one counter: `mybank.core.interest.adjustments`, which goes up by the number of interest adjustments that a page wrote. A closing that is refused with `backDatedToday` is logged as every refusal of CL5 R17 is. This adds to PE2 R32. | PE3 R24; PE2 R32; PE roadmap, principle 11 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **Four routes, and one that changes.** The table of `Core.Interest` (PE2 R33) gets four routes, and then holds ten. `GET /operator/core/accounts/{accountNumber}/interest-adjustments/{fromBusinessDate}` gives the read of R21. `GET /operator/core/accounts/{accountNumber}/interest-adjustments/{businessDate}/days/{fromDate}` gives the read of R22. `POST /operator/core/interest-write-offs` calls the use case of R20. `GET /operator/core/accounts/{accountNumber}/interest-write-offs/{afterInterestWriteOffId}` gives the read of R23. **One route changes.** `POST /operator/core/account-state-changes` has the reason `backDatedToday` (R8): its request does not change. A value outside its form is refused with `invalidRequest` before anything is read: an account number, a date, an id that is not a whole number from 0 with at most 18 digits, and a stated reason outside its form. Each route does nothing but call its project and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. No route makes an interest adjustment, starts a step, or names the amount or the date of a write-off (PE roadmap, principle 13): the `expectedAmount` of a write-off is only compared with what the bank worked out (R20). `docs/operator-routes.md` gets a row and a `curl` request for each of the four new routes, and the changed text of the fifth, in the commit that adds or changes the route (CH2 R63). This adds to PE2 R33 and changes CL5 R22. | ADR 0007 points 3, 7 to 9, 28 to 31, 41, 43 to 46 and 48; PE roadmap, section 7, row 6, and principle 13; PE2 R33 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R28 | **Composing.** Both hosts compose, with the ledger, the reads of R4 and R5; with `Core.Products`, the read of R6; with `Core.Accounts`, the read of R7; and with `Core.Interest`, the operation of R14 and the reads of R21 to R23. Both compose the step list with the four steps of R15, and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R18 with a fifth. `bank-api` also composes the use case of R20, and hands the operator frame the table of `Core.Interest` with its ten routes. `bank-worker` runs the new step, as EOD runs every step, and serves no route of it. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches interest. This adds to PE2 R34 and PE3 R27. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R26 the table has fourteen routes, and both hosts also compose the tax rule and the reads of tax. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principle 16; PE2 R34; PE3 R27 | Architecture test (SK1 R7); tests |
| R29 | **Configuration.** No setting is added, and none changes. The size of a page is code. No health check is added: a step that fails is seen in `core:eod` (PE3 R25). | PE roadmap, principle 14; PE3 R25 and R28 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **The fixture.** `Testing` gives a test nothing new: a back-dated posting is a posting with a value date, which the fixtures of CL4 make, and a date that a fixture closes (PE3 R29) has its interest adjustments from PE6 on. No fixture writes an interest adjustment, an adjusted day or a write-off past `Core.Interest`. Two kinds of test write such a row past it, each into a fresh database: the tests of what the database refuses (R2), and the test of the check of R31. This adds to PE2 R36. | ADR 0002 points 27 to 29; PE2 R36; PE3 R29 | Tests |
| R31 | **The check of interest**, changed. The check of PE2 R37 learns the three tables. Two of its rules change. The accrued interest of an account that is not closed is the sum of R12. And the accrued interest of an interest payment is the sum of the accruals and of the interest adjustments from the date on which the accrued interest last started again before it, or from the first, to the day before its own date. It fails for these too, with a message that names the account, the date or the posting. An interest adjustment is of an account that has no product, or whose product pays no interest or names no GL accounts of interest; or has a business date after the business date, or on or after the date on which its account was closed. Its first value date is not the earliest value date of the back-dated lines of its business date that name its account. An account that earns interest and that a back-dated line of a business date names has no interest adjustment of that date, though the adjustment step of the date has ended. An interest adjustment has no adjusted day for an accrual of its account from its first value date to the day before its business date, or its amount is not the sum of its days. The balance as it is of an adjusted day is not the credits less the debits of the lines that name its account and whose posting has a value date on or before the day and a booking date on or before the business date of the adjustment; or its balance as it was is not the same over the lines that were booked before that business date. The rate set of an adjusted day is not the one that the accrual of the day names. The money of a write-off is not its accrued interest rounded half away from zero, without its sign; or its accrued interest is not the sum that R12 gives for the day before its own date. The posting of a write-off has not the kind `accrual`, the booking date and the value date of the write-off, who asked, and two lines of its money, a debit of the interest expense of the account's product and a credit of its interest payable. An account has an interest payment and a write-off of one business date. An account that is closed has a back-dated line of a business date on or after the one on which it was closed. The rules of PE2 R37 about the postings of the kind `accrual`, about the interest payable GL accounts and about the accruals stand as they are. The check still reads the tables itself, in one `SNAPSHOT` transaction, and rounds by `Primitives`. It works out the day's interest of an accrual (PE2 R37), and not what an adjusted day changes by: the tests of R10, R14 and R16 hold those amounts to figures that were worked out by hand and by a calculation of the tests' own. This changes PE2 R37. [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R29 adds to this check what it holds of tax. The rules above stand as they are. [MG3](mg3-the-load-path-in-the-new-core.md) R34 adds the opening accrued interest of an account that was taken on, which counts in the sum of R12 as an accrual of the day as at. | ADR 0009 point 43; PE roadmap, principles 7 and 12; PE2 R37 | Tests |
| R32 | **What a back-dated posting costs.** When PE6 has landed, these are measured once, on a developer's machine, and written into row 24 of section 7 of the PE roadmap: how long the adjustment step takes on a local bank on a date with no back-dated posting; how long it takes, in a test of `Core.Interest.Tests`, for one account with a posting that is dated 366 days back; and how long for 1,000 accounts, each with a posting that is dated 30 days back. One test of `Core.Interest.Tests` runs two months of business from a seed, with back-dated credits, back-dated debits and reversals of old postings, and holds R16 to a calculation of its own after every close: for every account and every past day, the accrual and the adjusted days add up to the day's interest by the balance that the test adds up from the postings that it made. Since [PE7](pe7-the-dcs-single-customer-view.md) R14 it also holds, after its last close, the single customer view of every customer to a calculation of its own. | PE roadmap, section 7, rows 24 and 31, and principles 6 and 11; PE2 R38 | By hand; tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **The local run.** The AppHost changes nothing, and a local bank needs no new reference data. A local bank whose database was made before PE6 gets the index and the three empty tables when the scripts are applied. Its business dates that closed before have no interest adjustment, and stay so: a back-dated posting that was booked on one of them changed no interest (ADR 0009 point 34), and never will. | ADR 0009 point 34; ADR 0002 point 37 | By hand |
| R34 | **Documents.** [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: a back-dated credit and what the next close makes of it, the interest adjustments of an account and the days of one, accrued interest below zero, a write-off, and a closing that is refused on the day of a back-dated posting; and the second table of "A back-dated posting, by hand". `docs/operator-routes.md` gets what R27 says. The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 7, row 6, and section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **Interest on interest that comes late** (R16). After an interest payment lies between a value date and its posting, the account has not been paid exactly what it would have been. Nothing works that part out, and no rule of the bank asks for it.
- **A back-dated posting from before PE6.** A posting that was booked on a business date that closed without the adjustment step changed no interest. A later interest adjustment of the same days starts from the balance that holds that posting, so it never brings the old difference in. Such postings are in local databases only.
- **A day with no accrual.** A day on which the account earned no interest by any rule, because the date closed before PE2 or the account did not yet earn interest, is not adjusted, whatever is booked back to it.
- **A rate that was wrong.** An adjusted day is by the rate set that held on its day. A back-dated posting does not put a wrong rate right, and a back-dated change of a rate does not exist (PE1 R11).
- **Tax on what was taken back.** From PE4 on tax is withheld from an interest payment. An interest adjustment below zero lowers later interest payments, and so their tax. Tax that was withheld from an interest payment that turned out too high is not given back, and a write-off changes no tax. What an operator can do about it is said by [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R19: the tax stays, and an operator who takes the money back by a debit gives the tax of it back by a credit.
- **An account that holds nothing and has accrued interest below zero.** It earns nothing, so the figure stays until an operator writes it off. Nothing tells an operator that there are such accounts: the comparison of interest agrees, and the interest payable of the product holds the figure, which is all that shows it.
- **A write-off that should not have been made.** Nothing takes one back. The accrued interest has started again from zero, and the account earns in full from then on.
- **A back-dated posting that comes after a write-off**, later on the same business date or on a later one. The write-off stays, and what the posting changes is carried in full (R16). The expected amount and the look of R20 see only what the books hold when the write-off is asked for.
- **Interest payable below zero.** A GL account that is a liability may hold a debit balance, when the accounts under a product have been paid more than they have since earned. Nothing keeps a liability from a debit balance (CL3, "What these rules do not see"), and the trial balance still balances.
- **An account that waits a business date to be closed** (R8). An account that does not earn interest waits too, though nothing would be worked out for it.
- **Many back-dated postings on one account in one page.** A page is 100 accounts, whatever the number of their days. An account with a posting that is dated ten years back has 3,650 adjusted days, written in one transaction with those of 99 others.
- **A posting to an account for a close.** Only a bank posting books to an account while a date is closing, and it has no value date (PE2 R11). A step of a later item that books a back-dated line while its date is closing would have to come before the adjustment step, and the accrual step before it would have read a balance that is right. Review keeps it.
- **A read while the step is at work.** An account's accrued interest that is read between two pages may hold its interest adjustment of the date while another account's does not yet (PE3 R23). The comparison of interest agrees at every moment, because each page is one transaction.
- **Who calls the reads of R4 and R5.** They are public, and take whatever date they are given. Nothing but review keeps another caller from reading a business date that is still open, whose back-dated lines are not all there yet.

## Domain types

### In `Core.Interest`

In the namespace `MyBank.Core.Interest.Domain`, beside the types of PE2. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The two balances of the days | For one account: the sums of R5, the back-dated sums of R4, a first day and a last day | R9: for each day from the first to the last, the balance as it is and the balance as it was, each a `Money`. |
| What a day's interest changes by | Two `Money`, tiers in their currency, and the part of a year | R10: an `UnroundedAmount`, the day's interest by the second less that by the first. It may be below zero. |
| The reference of a page's interest adjustments | A business date and an `AccountId` | R13: `INT-ADJ-`, the date, a hyphen and the id. It throws for an id of more than 16 digits. |
| The reference of a write-off | A business date and an `AccountId` | R13: `INT-WOF-`, the date, a hyphen and the id. |
| What a write-off writes off | An `UnroundedAmount` | R19: its rounding half away from zero, without its sign, when that rounding is below zero, and otherwise nothing. |

A GL amount and the lines of a page are the calculations of PE2, unchanged: R14 uses both. The answers of the operation of R14, of the use case of R20 and of the three reads are public types of `Core.Interest`. The operation, the use case and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

### In `Core.Ledger`, `Core.Products` and `Core.Accounts`

| Type or calculation | Changes |
|---|---|
| The back-dated lines of an account, of `Core.Ledger` | New (R4): an `AccountId`, and for each value date the sums of its debit lines and of its credit lines, as the sums of CL4 R7 are. |
| The sums of an account by value date, of `Core.Ledger` | New (R5): an `AccountId`, the sums up to a value date, and the sums of each later value date. |
| The rates of a run of dates, of `Core.Products` | New (R6): for a product, the number of the rate set and the part of a year of each date, and the tiers of each rate set. |
| The reason of a refusal, of a change of state | `backDatedToday` is added, with the business date (R8). |

## Tables

All text is matched exactly, in the binary collation, but for a stated reason. No column has a default. A business date is a `date`, and a system time a `datetimeoffset`.

### `core.Posting`, an index more

`IX_Posting_BookingDate_ValueDate`, over the booking date and then the value date. The reads of R4 find by it the postings of one booking date whose value date is before it. No column and no constraint of the table changes.

### `core.InterestAdjustment`

One row for each interest adjustment, written once by R14, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. |
| `BusinessDate` | `date` | No | The business date on which the back-dated lines were booked. With `AccountId` the primary key, `PK_InterestAdjustment`. |
| `Currency` | `char(3)` | No | The currency of `Amount`, which is the currency of the account: `FK_InterestAdjustment_Account`, over the account and the currency. |
| `Amount` | `decimal(23,8)` | No | The sum of the amounts of its days (R11). It may be below zero, and may be zero. |
| `FirstValueDate` | `date` | No | The earliest value date among the back-dated lines. Before `BusinessDate`, by `CK_InterestAdjustment_FirstValueDate`. |

`IX_InterestAdjustment_BusinessDate`, over the business date, is what R14 counts the interest adjustments of a date by.

### `core.InterestAdjustmentDay`

One row for each adjusted day, written once by R14, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. |
| `BusinessDate` | `date` | No | The business date of its interest adjustment: `FK_InterestAdjustmentDay_InterestAdjustment`, over the account and this date. |
| `AccrualDate` | `date` | No | The day whose interest it changes. With the two columns before it the primary key, `PK_InterestAdjustmentDay`. The account has an accrual of this date: `FK_InterestAdjustmentDay_Accrual`. Before `BusinessDate`, by `CK_InterestAdjustmentDay_AccrualDate`. |
| `Currency` | `char(3)` | No | The currency of the three amounts, which is the currency of the account: `FK_InterestAdjustmentDay_Account`. |
| `BalanceBefore` | `decimal(19,4)` | No | The balance as it was (R9). It may be below zero. |
| `BalanceAfter` | `decimal(19,4)` | No | The balance as it is. It may be below zero. |
| `RateSetNumber` | `int` | No | The number of the rate set of the account's product that held on `AccrualDate`. 1 or above. |
| `Amount` | `decimal(23,8)` | No | What the day's interest changes by (R10). It may be below zero. |

### `core.InterestWriteOff`

One row for each interest write-off, written once by R20, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `InterestWriteOffId` | `bigint`, `IDENTITY` | No | The id. The primary key, `PK_InterestWriteOff`. It may have gaps. |
| `AccountId` | `bigint` | No | The account. |
| `BusinessDate` | `date` | No | The business date on which it was booked. With `AccountId` unique: `UQ_InterestWriteOff_AccountId_BusinessDate`. |
| `Currency` | `char(3)` | No | The currency of the two amounts, which is the currency of the account: `FK_InterestWriteOff_Account`. |
| `AccruedInterest` | `decimal(23,8)` | No | The accrued interest that it wrote off. Below zero. |
| `Amount` | `decimal(19,4)` | No | The money that was booked. Above zero. |
| `PostingId` | `bigint` | No | Its posting: `FK_InterestWriteOff_Posting`, and unique, `UQ_InterestWriteOff_PostingId`. |
| `Reason` | `nvarchar(280)` | No | The stated reason. |
| `WrittenOffBy` | `nvarchar(35)` | No | The name of the operator who asked. |
| `WrittenOffAt` | `datetimeoffset` | No | The system time at which the row was written. It decides no order. |

### The scripts

`0025_posting_dates_index.sql`:

```sql
-- owner: Core.Ledger
-- The index by which the postings of a booking date are found by their value dates (PE6): the back-dated postings of a business date.

CREATE INDEX IX_Posting_BookingDate_ValueDate ON core.Posting (BookingDate, ValueDate);
```

`0026_interest_adjustments.sql`:

```sql
-- owner: Core.Interest
-- What a back-dated posting changes of interest (PE6): the interest adjustment of an account for the business date on which the
-- posting was booked, with one row for each day that it looked at, and the write-offs of accrued interest below zero.
-- None of them is ever updated or deleted.

CREATE TABLE core.InterestAdjustment
(
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    FirstValueDate date NOT NULL,
    CONSTRAINT PK_InterestAdjustment PRIMARY KEY (AccountId, BusinessDate),
    CONSTRAINT FK_InterestAdjustment_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_InterestAdjustment_FirstValueDate CHECK (FirstValueDate < BusinessDate)
);

CREATE INDEX IX_InterestAdjustment_BusinessDate ON core.InterestAdjustment (BusinessDate);

CREATE TABLE core.InterestAdjustmentDay
(
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    AccrualDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BalanceBefore decimal(19,4) NOT NULL,
    BalanceAfter decimal(19,4) NOT NULL,
    RateSetNumber int NOT NULL,
    Amount decimal(23,8) NOT NULL,
    CONSTRAINT PK_InterestAdjustmentDay PRIMARY KEY (AccountId, BusinessDate, AccrualDate),
    CONSTRAINT FK_InterestAdjustmentDay_InterestAdjustment FOREIGN KEY (AccountId, BusinessDate)
        REFERENCES core.InterestAdjustment (AccountId, BusinessDate),
    CONSTRAINT FK_InterestAdjustmentDay_Accrual FOREIGN KEY (AccountId, AccrualDate) REFERENCES core.Accrual (AccountId, BusinessDate),
    CONSTRAINT FK_InterestAdjustmentDay_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_InterestAdjustmentDay_AccrualDate CHECK (AccrualDate < BusinessDate),
    CONSTRAINT CK_InterestAdjustmentDay_RateSetNumber CHECK (RateSetNumber >= 1)
);

CREATE TABLE core.InterestWriteOff
(
    InterestWriteOffId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccruedInterest decimal(23,8) NOT NULL,
    Amount decimal(19,4) NOT NULL,
    PostingId bigint NOT NULL,
    Reason nvarchar(280) NOT NULL,
    WrittenOffBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WrittenOffAt datetimeoffset NOT NULL,
    CONSTRAINT PK_InterestWriteOff PRIMARY KEY (InterestWriteOffId),
    CONSTRAINT UQ_InterestWriteOff_AccountId_BusinessDate UNIQUE (AccountId, BusinessDate),
    CONSTRAINT UQ_InterestWriteOff_PostingId UNIQUE (PostingId),
    CONSTRAINT FK_InterestWriteOff_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_InterestWriteOff_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_InterestWriteOff_Amounts CHECK (Amount > 0 AND AccruedInterest < 0),
    CONSTRAINT CK_InterestWriteOff_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(WrittenOffBy) > 0)
);

DENY UPDATE, DELETE ON core.InterestAdjustment TO core_module;
DENY UPDATE, DELETE ON core.InterestAdjustmentDay TO core_module;
DENY UPDATE, DELETE ON core.InterestWriteOff TO core_module;
```

No table of PE2 changes. `core.AccruedInterest` already takes an amount below zero, and `core.InterestPayment` still takes only one above it. No table of `Core.Accounts` and none of `Core.Products` changes.

## Routes and wire shapes

PE6 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date, an instant, an id, an amount and an unrounded amount are written as PE2's "Routes and wire shapes" says.

**The interest adjustments of an account.**

```
GET /operator/core/accounts/99-0001-0000045-000/interest-adjustments/2026-12-01
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000045-000",
  "interestAdjustments": [
    {
      "businessDate": "2026-12-05",
      "amount": { "amount": "2.50000000", "currency": "NZD" },
      "firstValueDate": "2026-11-10"
    }
  ],
  "more": false
}
```

The list is always there, and has the interest adjustments from the date of the path on, 100 at most, in the order of their dates. `amount` is an unrounded amount, and may be below zero. `more` is `true` when the account has an interest adjustment of a later date than the last of the page: the next request names the day after that date. An account that no account number names is answered `200`, `{ "outcome": "unknownAccount" }`.

**The days of an interest adjustment.**

```
GET /operator/core/accounts/99-0001-0000045-000/interest-adjustments/2026-12-05/days/2026-11-30
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000045-000",
  "businessDate": "2026-12-05",
  "days": [
    {
      "date": "2026-11-30",
      "balanceBefore": { "amount": "2330.92", "currency": "NZD" },
      "balanceAfter": { "amount": "3330.92", "currency": "NZD" },
      "rateSetNumber": 1,
      "amount": { "amount": "0.10000000", "currency": "NZD" }
    },
    {
      "date": "2026-12-01",
      "balanceBefore": { "amount": "2336.21", "currency": "NZD" },
      "balanceAfter": { "amount": "3336.21", "currency": "NZD" },
      "rateSetNumber": 1,
      "amount": { "amount": "0.10000000", "currency": "NZD" }
    }
  ],
  "more": false
}
```

| Field | Holds |
|---|---|
| `date` | The day whose interest changed. |
| `balanceBefore` | An amount: the balance as it was. |
| `balanceAfter` | An amount: the balance as it is. |
| `rateSetNumber` | The number of the rate set that held on the day. |
| `amount` | An unrounded amount: what the day's interest changed by. |

The example is shortened: it shows the first two of the five days from that date on, and its `more` is that of a full answer. `more` is `true` when the interest adjustment has a day after the last of the page: the next request names the day after it. An account with no interest adjustment of the business date is answered `200`, `{ "outcome": "noAdjustment" }`, and an unknown account `{ "outcome": "unknownAccount" }`.

**Writing off accrued interest.**

```
POST /operator/core/interest-write-offs
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "accountNumber": "99-0001-0000046-000", "expectedAmount": { "amount": "3.00", "currency": "NZD" }, "reason": "The credit of 2026-11-01 was booked in error" }
```

| The use case answers | The route answers |
|---|---|
| Written off | `200`, `{ "outcome": "writtenOff", "interestWriteOff": { … } }`, with the write-off as the read below writes one |
| Already written off | `200`, `{ "outcome": "alreadyWrittenOff", "interestWriteOff": { … } }`, with the write-off of the account that is booked on the business date. A repeat on the same business date gets this. |
| Nothing to write off | `200`, `{ "outcome": "nothingToWriteOff" }` |
| Refused | `200`, `{ "outcome": "refused", "reason": "accountClosed" }`. The reasons are `unknownAccount` and `accountClosed`, with no field beside them; `notTheExpectedAmount`, with `accruedInterest`, an unrounded amount below zero, and `amount`, what it rounds to, without its sign; and `backDatedToday`, with `businessDate`. |
| "Try again later" | `503`, `unavailable` |
| A value outside its form, or a field that the route does not have | `400`, `invalidRequest`, with a `detail` that names the field |

`expectedAmount` is the money that the operator means to give up: an object with an `amount` above zero, no finer than its currency, and a `currency`, and nothing else. The bank writes off what the account has accrued below zero, all of it, or nothing. The route has no field for a date or for a request id.

**The interest write-offs of an account.**

```
GET /operator/core/accounts/99-0001-0000046-000/interest-write-offs/0
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0000046-000",
  "interestWriteOffs": [
    {
      "interestWriteOffId": "1",
      "businessDate": "2026-12-04",
      "accruedInterest": { "amount": "-2.99910000", "currency": "NZD" },
      "amount": { "amount": "3.00", "currency": "NZD" },
      "postingId": "512",
      "reason": "The credit of 2026-11-01 was booked in error",
      "writtenOffBy": "ana",
      "writtenOffDateTime": "2026-12-26T02:10:12Z"
    }
  ],
  "more": false
}
```

`accruedInterest` is an unrounded amount below zero, and `amount` an amount above zero. `more` is `true` when the account has a write-off with a higher id than the last of the page: the next request names that id.

**Changing the state of an account**, changed. The request and its other answers are as CL5 and PE2 have them. `refused` has one reason more:

| `reason` | Fields beside it | For |
|---|---|---|
| `backDatedToday` | `businessDate`: the business date. | `closed` |

## Test list

Tests are in these projects.

- `Core.Ledger.Tests`: the index, and the two reads of R4 and R5. `Core.Products.Tests`: the rates of a run of dates. `Core.Accounts.Tests`: the accounts of a list, and the closing that is refused.
- `Core.Interest.Tests`: the domain code, with no database; adjusting a business date, the write-off, the reads and the comparison, each against a fresh test database; and the operator routes.
- `Core.Eod.Tests`: the step list and the new step in a run.
- `SchemaApplicator.Tests`: the scripts and the models.
- `Testing.Tests`: the check of interest. `Hosts.Tests`, `Contract.Tests`, `Architecture.Tests`: what the hosts compose, and that the contract tests and the architecture test pass as they did.

"A core", "an account that holds" an amount, and how a date is closed are as in PE2's test list. A **back-dated credit** and a **back-dated debit** are a credit and a debit against `1010-NZD` with a value date before the business date. Every test that closes a date ends with the checks of R31. The second day count of the tests is that of PE2's test list.

### R1 to R3 The scripts, the rights and the models

In `SchemaApplicator.Tests`: the carried set builds a database and changes nothing when it is applied again. The model of `InterestDbContext` agrees with the database, and `Core.Interest` owns the three tables.

In `Core.Ledger.Tests`, on a fresh database: `core.Posting` has an index with the name `IX_Posting_BookingDate_ValueDate`, over the booking date and the value date in that order.

In `Core.Interest.Tests`, as `mybank_core`, on a fresh database: the inserts and the refusals that "What was found while this spec was written" lists, each with its error number; and as `mybank_channels` a `SELECT` from `core.InterestAdjustment` is refused.

### R4 The back-dated lines of a business date

- **What is one.** On 2026-11-20 a core books: for the account A, a credit of 100.00 and a debit of 30.00 with the value date 2026-11-15, and a credit of 50.00 with the value date 2026-11-18; for the account B, a credit with no value date; and a transfer of 20.00 from A to C with the value date 2026-11-12. The read of 2026-11-20 gives A, with three value dates and their sums, and C, with one. It does not give B.
- **A reversal.** A reversal that is booked on 2026-11-20, of a credit of 2026-11-05, gives its account a debit sum with the value date 2026-11-05. A reversal of a posting that was booked on 2026-11-20 with that date as its value date gives nothing.
- **A GL posting** with an earlier value date names no account, and gives nothing.
- **Another date.** Lines that were booked on 2026-11-19 are not in the read of 2026-11-20. A date on which nothing was booked, and one that the core has not had, give no account.
- **Pages.** With the number 2 and five accounts: two, two and one, each after the last id of the page before, and none after the fifth. The numbers 0 and 1,001 throw.
- **In a transaction.** Given a transaction in which a back-dated credit was made and not committed, the read gives its account; given none, it does not.
- **Whether one account has any.** Yes for A and for C, no for B, and no for an id that no account has.
- **Two currencies.** Lines of one account in NZD and in USD, which the test writes as the owner login, are a fault.
- **A list of accounts.** Of A, B and an id that no account has, the read of 2026-11-20 gives A alone, with its value dates and sums. A list with no id gives nothing, and one of 1,001 ids throws. It sees what its transaction wrote.

### R5 The sums of many accounts by value date

- **Up to a date, and after it.** The account of PE2's month, with its four movements, and a credit of 1,000.00 that is booked on 2026-12-05 with the value date 2026-11-10. With `V` as 2026-11-09: the sums up to `V` are the credit of 1,940.71 and no debit, and the later value dates are 2026-11-10, 2026-11-22, 2026-11-25 and 2026-12-01, each with its sums, the interest payment of 2026-12-01 among them.
- **It agrees with the read of one account.** For each day from `V` to the business date, the sums that the answer adds up to are those of the read of CL4 R7 for that day, as the books stand.
- **Many accounts.** Three accounts in one read, of which one has no line: that one has sums of zero in the currency that was given, and no later date.
- A list that is not in ascending order of the ids, an empty one and one of 1,001 throw. An account that is given in USD and has lines in NZD is a fault.
- **In a transaction.** Given a transaction with a credit that is not committed, the sums hold it.

### R6, R7 The rates of a run of dates, and the accounts of a list

In `Core.Products.Tests`:

- **A rate that changes in the run.** The rates of `SNZD` are changed to 7.3 from 2026-11-03. The read from 2026-11-01 to 2026-11-05 gives the rate set 1 for two dates and the rate set 2 for three, the tiers of both, once each, and 1 day of 365 for each date.
- For each date of a run, the read gives what the read of PE1 R13 gives for that date.
- By the day count of the tests it gives 2 days of 360 for the first day of a month and no day for the second.
- A product that was opened on 2026-11-03 has no date before that one in the run.
- A product that pays no interest and a code that no product has give nothing. A first date after the last throws, and so do no code and 101 codes.

In `Core.Accounts.Tests`:

- Three ids, of which one is no account's: the two accounts, in ascending order, each with its product, its state and its kept balance.
- Given a transaction in which a credit was made and not committed, the kept balance holds it.
- An empty list and one of 1,001 throw.

### R8 No closing on the day of a back-dated posting

In `Core.Accounts.Tests`, with the operation run in a transaction of the test:

- **Refused.** On 2026-11-20 an account is credited 100.00 with the value date 2026-11-15 and debited 100.00. It is asked to close: refused, `backDatedToday`, with 2026-11-20, and the account is open. After the close of 2026-11-20 the same request is answered changed.
- **A reversal.** An account whose credit of 2026-11-05 is reversed on 2026-11-20 is refused on that date.
- **What does not refuse.** An account whose back-dated posting was booked on the business date before; one whose postings of the business date all have that date as their value date; and a change to `dormant` on the day of a back-dated posting.
- **The other reasons come first.** An account with a back-dated credit of the business date that still holds money is refused, `balanceNotZero`.
- **An account that earns no interest** is refused in the same way: one under a product that pays none.
- **At once.** A back-dated debit that empties an account is held open by the test before it commits: the closing waits, and when the debit has committed it is refused, `backDatedToday`. The other way round, a closing is held open: a back-dated credit waits, and when the closing has committed it is refused, `accountClosed`.

In `Core.Interest.Tests`: the use case of PE2 R26 gives the refusal back as it is, and `POST /operator/core/account-state-changes` writes the reason and `businessDate`.

### R9, R10, R13 The two balances, what a day changes by, and the references

Domain code, with no database:

- **The two balances.** With sums up to 2026-11-09 of 1,940.71 in credits; later sums of a debit of 808.55 and a credit of 1,000.00 on 2026-11-10, a credit of 1,504.60 on 2026-11-22, a debit of 305.84 on 2026-11-25 and a credit of 5.29 on 2026-12-01; and back-dated sums of a credit of 1,000.00 on 2026-11-10: the days from 2026-11-10 to 2026-12-04 have the balances of the second table of "A back-dated posting, by hand".
- Back-dated sums on two value dates: a day between them has only the first in the difference of its two balances.
- A back-dated debit and a back-dated credit of the same amount on one value date: the two balances of every day are the same.
- **What a day changes by.** Each row of the four tables gives its figure.
- From 20.00 to −80.00 at 3.65 it is −0.00200000. From −80.00 to −20.00 it is zero. From 0.00 to 0.00 it is zero.
- **Two roundings, and no third.** At the rate 5, from 50.00 to 100.00 it is 0.00684931: 0.01369863 less 0.00684932. The day's interest of 50.00 alone is 0.00684932.
- **Tiers.** By the tiers of `TNZD`, from 10,500.00 to 9,500.00 it is −0.07500000. The day's interest of 1,000.00 alone is 0.05000000.
- By the day count of the tests: from 1,000.00 to 2,000.00 at 3.65 it is 0.20277778 for 2 days of 360, and zero for no day.
- Tiers in another currency than the balances, and two balances in two currencies, throw.
- **The references.** For 2026-12-05 and the account id 45: `INT-ADJ-2026-12-05-45`. For a write-off on 2026-12-04: `INT-WOF-2026-12-04-45`. Each is a posting reference (CL3 R11), and an account id of 17 digits throws.
- **What a write-off writes off.** `-2.99910000` gives 3.00; `-0.00500000` gives 0.01; `-0.00499999`, zero and `0.02000000` give nothing.

### R11, R12, R14, R15 Adjusting a business date

- **The four tables.** Each of the four examples of "A back-dated posting, by hand" is a test: the interest adjustment, its days with their two balances, their rate set and their amounts, the accrued interest before and after, and the posting of the page with its lines and its sides. In each, no accrual, no interest payment and no earlier posting has changed: the test reads them before and after.
- **Paid with the next interest payment.** In the second example the dates to 2027-01-01 are closed: the account is paid 12.44, for 12.44225100, and its two interest payments are 5.29 and 12.44.
- **A past day that goes below zero.** An account is credited 100.00 on 2026-11-01 and debited 80.00 on 2026-11-10. On 2026-11-15 the credit is reversed. The days to the 9th go from 100.00 to 0.00 and change by −0.01000000 each; the days from the 10th to the 14th go from 20.00 to −80.00 and change by −0.00200000 each. The interest adjustment is −0.10000000, and the accrued interest, which was 0.10000000, is zero.
- **Nothing changes.** A back-dated credit and its reversal on one business date: the account has an interest adjustment of zero, with a day of zero for each day, and the page makes no posting.
- **Two value dates.** A credit with the value date 2026-11-12 and a debit with the value date 2026-11-16, both booked on 2026-11-20: one interest adjustment, with the first value date 2026-11-12, whose days from the 16th on hold both.
- **A second time.** A credit that is booked on 2026-11-20 with the value date 2026-11-15, and another that is booked on 2026-11-25 with the value date 2026-11-12: for each day from the 15th to the 19th, the balance as it was of the second interest adjustment is the balance as it is of the first, and the accrual and the two adjusted days add up to the day's interest by the balance with both credits.
- **A rate that changes in the run.** The rates of `SNZD` are 7.3 from 2026-11-10. A credit of 1,000.00 with the value date 2026-11-08 is booked on 2026-11-12: the days of the 8th and the 9th change by 0.10000000 and are by the rate set 1, and those of the 10th and the 11th by 0.20000000 and the rate set 2.
- **A transfer.** A back-dated transfer between two accounts under `SNZD` gives each an interest adjustment, of the same amount with the other sign, and the page's amounts add up to nothing.
- **From the opening date.** A posting whose value date is the opening date of its account adjusts every day that the account has had.
- **Who gets one.** After a back-dated credit to each: a dormant account and a frozen one have an interest adjustment; an account under a product that pays no interest, one under a product of PE1 and one of CL have none.
- **A day with no accrual.** A date that the test closes by a run with the proof step alone has no accrual. A credit that is later dated back to it gives an interest adjustment with no day for that date.
- **No back-dated line.** On a date with none the operation answers adjusted, with 0, and writes nothing.
- **Pages.** With a page of 2 accounts and five accounts with a back-dated credit, a date has five interest adjustments and three postings of the kind `accrual` under `INT-ADJ-`, each under the lowest account id of its page. The operation answers adjusted, with 5.
- **Two pairs.** Accounts under two products with different GL accounts of interest are in one page: its posting has four lines.
- **A stop at every place.** With a page of 2 and five accounts, the operation is stopped before each page, and cut off inside each: after the adjusted days were written, after the interest rows, and after the posting, by a fault that the test brings about. After each stop the date is closing, the accounts of the pages that committed have their interest adjustment and the others none, and the comparison of interest agrees. The operation is run again: it answers adjusted, with 5, each account has one interest adjustment, and each interest row moved once.
- **The signal of a stop.** Signalled between two pages, the operation answers stopped and has begun no further page.
- **Not closing.** For a date that is open, and for one that has closed, the operation answers not closing, with the reason, and writes nothing.
- **Two at once.** Two runs of the operation for one date, begun together: every account has one interest adjustment, and each interest row moved once.
- **Run again when it has ended.** A second run for a date that is still closing writes nothing, and answers the same count.
- **It reads no clock.** The operation is given no clock, and gives the same figures with the test's clock a year on.
- **The step.** `adjustInterest` answers ended with the count of the interest adjustments; not ended when the operation is stopped or told "try again later"; and throws for a date that is not closing.
- **The step list** of the hosts is `payInterest`, `accrueInterest`, `adjustInterest`, `proveBooks`, and the record of a run has the four in that order by their step ids. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) `makeDormant` stands before the last.
- **An interest payment of the date holds no interest adjustment of the date.** The account is paid off the cycle, and credited with an earlier value date after that, on one business date: the payment is what had accrued up to the last close, and the interest adjustment of that date is in the accrued interest after the close. On a first of a month with a back-dated credit, the interest payment on the cycle is the accruals of the month before, and the interest adjustment is paid a month later.
- **An overtaken page of the pay step** pays nothing for an account that has its interest adjustment of the date: the test of PE2 R23 passes with the four steps (five since [PE5](pe5-dormancy-and-other-end-of-day-rules.md)).

### R16, R32 What the step makes true, and what it costs

- **Two months from a seed.** Six accounts under `SNZD`, under `TNZD` and under a product with the day count of the tests, with a change of rates in the second month. On each of 61 business dates the test draws postings from a seed: credits, debits, back-dated credits and debits with value dates up to 40 days back, and reversals of earlier postings. After every close it holds, for every account and every day before the business date, the accrual plus the adjusted days of that day to the day's interest that the test works out, with arithmetic of its own, from the balance that it adds up from the postings that it made. After the last close every interest payment is the sum of what the test worked out for its days, rounded.
- **As if on its value date.** One account, one back-dated credit with no interest payment between its value date and its booking date, and a second core in which the same credit is booked on its value date: after the close the two accounts have the same accrued interest, and the same interest payment on the next first of a month.
- **A posting that is dated a year back.** One account that holds money from 2026-11-01 is credited on 2027-11-02 with the value date 2026-11-01: the interest adjustment has 366 days, and the time that the step took is written to the output of the test.
- **Many accounts.** 1,000 accounts, each with a credit that is dated 30 days back: one close makes 1,000 interest adjustments in 10 pages, and the time is written to the output of the test.

### R18 to R20 Accrued interest below zero, and the write-off

- **Carried.** In the fourth example the dates to 2026-12-31 are closed. On 2027-01-01 the accrued interest is −2.99070000, the account still holds 3.00, and `2020-NZD` holds −2.99. A request for an interest payment off the cycle is answered nothing to pay. A closing is refused, `accruedInterest`, with both figures. The close of 2027-01-01 makes no interest payment.
- **It comes back.** In the fourth example the account is credited 10,000.00 on 2026-12-04. It accrues 1.00030000 a day, and on 2027-01-01 it is paid 25.01, for 25.00930000: 28 accruals less the 2.99910000 below zero.
- **Written off.** In the fourth example, on 2026-12-04: the use case answers written off, with a write-off of −2.99910000 and 3.00, by the operator's name and with the stated reason. Its posting has the kind `accrual`, the reference `INT-WOF-2026-12-04-` and the account id, the operator as who asked, a debit of `5010-NZD` and a credit of `2020-NZD` of 3.00, and names no account. The accrued interest is zero, `2020-NZD` holds zero, and the account's balance has not moved.
- **Already written off.** The same request again on that business date answers already written off, with the same write-off, and nothing is written. It answers so while the date is closing too.
- **Then closed.** After the write-off the account is debited 3.00 and closed: changed.
- **Nothing to write off** for accrued interest above zero; for zero; for `-0.00400000`, which rounds to zero; for an account that has had no accrual; and for an account of CL.
- **Refused**: `unknownAccount`; `accountClosed`.
- **Not the expected amount.** In the fourth example, on 2026-12-04, a request that expects 2.99, one that expects 3.01 and one that expects 3.00 in USD are refused, `notTheExpectedAmount`, with −2.99910000 and 3.00, and nothing is written.
- **Sent again on a later date.** An account whose accrued interest was written off goes below zero again by a second reversal. The first request, sent again on the business date after that, is refused, `notTheExpectedAmount`, and the accrued interest stands. The same request on a later business date on which nothing is below zero is answered nothing to write off.
- **Refused on the day of a back-dated posting**: `backDatedToday`, with the business date, after a credit with an earlier value date, and nothing is written. After the close the accrued interest holds what the credit gave back, and a request that expects what is left writes it off.
- "Try again later" while the date is closing and no write-off of the date is there.
- A frozen account and a dormant one are written off.
- **Two at once** for one account: one answers written off and the other already written off, and `2020-NZD` moved once.
- **It starts again.** After a write-off on 2026-12-04, the interest payment of 2027-01-01 is the accruals from 2026-12-04 on, rounded.
- **A later date.** An account that is written off, and goes below zero again by a second reversal, is written off again on a later business date.

### R21 to R24 Reads

- The interest adjustments of an account from a date: those of that date and after, in order; 100 of 130, with more; none from a date after the last; unknown account.
- The days of an interest adjustment from a date: the days of the second example from 2026-11-30, in order, with their balances; 25 of 25 from the first value date, with no more; no adjustment for a business date that has none; unknown account.
- The interest write-offs of an account after 0, and after the first; none for an account that never had one.
- **The comparison agrees** after each of the four examples, after a write-off, and at each moment of an adjustment step that the test holds between two pages. With accrued interest below zero, the figure of the accounts for `2020-NZD` is below zero, and agrees.
- **It finds a difference.** After the test changes an interest row as the owner login, the account is among those that differ.
- The interest of an account reads `-2.99910000` and `-3.00` in the fourth example.

### R25, R26 Locks, logs and counters

- A page of the adjustment step takes no lock on an account: a debit of an account of the page that the test holds open does not hold the page up. The use case of R20 is not held up by it either.
- The entries of R26 are logged once each, also when a page was run once more, and the counter moves by the interest adjustments that were written. No entry of a step holds an account number or an amount, and the entry of a write-off holds no amount and no reason.

### R27 The operator routes

In `Core.Interest.Tests`, with the table of `Core.Interest` in the operator frame:

- Each of the four new routes answers as "Routes and wire shapes" says: `found`, `unknownAccount` and `noAdjustment`; `writtenOff`, `alreadyWrittenOff`, `nothingToWriteOff`, `refused` and `503`.
- `400`: an account number outside its form; `2026-11-9` as a date; `x`, `-1` and a number of 19 digits as a write-off id; a body of `POST /operator/core/interest-write-offs` with no `reason`, with one of 141 characters, with a field `amount`, with no `expectedAmount`, and with one that is zero, is below zero, is finer than its currency, has no `currency` or has a field more.
- With no good credential each answers `401`.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/` and has its row in `docs/operator-routes.md`. The table of `Core.Interest` has ten routes.
- No route of any table of the new core has a path that names an interest adjustment to make: read from the tables.

### R28, R29 The hosts

In `Hosts.Tests`:

- **End to end, in fast-forward.** With `Core__Eod__Interval` of `00:00:01`: a bank as in the test of PE2 R34, with an account that is credited 1,940.71 on 2026-11-01. The dates to 2026-11-19 are closed, the account is credited 1,000.00 with the value date 2026-11-15, and a close of 2026-11-20 is asked for. The run of 2026-11-20 has four steps, each `ended`, with the counts 0, 1, 1 and 0 (since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) five, with the counts 0, 1, 1, 0 and 0). The account's interest adjustments read one, of `0.50000000`, with five days, and the comparison of interest reads `agree`.
- `bank-api` serves the ten routes of `Core.Interest`, and at the contract's address each of the new paths answers `404` with no body.
- `/health` of each host has the checks that it had, in their order.

In `Contract.Tests`: every contract test passes as it did. In `Architecture.Tests`, by the tests that are there: the references keep the allow-list.

### R30, R31 The fixture and the check

In `Testing.Tests`:

- **The check passes** on a database with an interest adjustment, its days and a write-off that the test wrote rightly, as the owner login, with the lines that they follow from.
- **The check finds what is wrong.** On databases whose rows the test wrote itself: for each thing that R31 lists, one database that has it. Each fails the check, with a message that names the account, the date or the posting.
- The check passes on a database with no interest adjustment, as before.

### R33, R34

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running, when PE6 landed: no tax was withheld then, and a run had four steps. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) the figures below are those of a customer who is exempt from RWT, and [../guides/using-the-bank.md](../guides/using-the-bank.md) has those of one who is taxed at 17.5%. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) a run has five steps.

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The first business date `2026-11-01` is set in fast-forward, and the chart and the products of PE2 R39 are made. A customer is opened, with two accounts under `SNZD`. The first gets the four movements of PE2's month on their dates, with the closes between them. The second is credited 1,000.00 on `2026-11-01`. A close of `2026-12-02` is asked for. The interest payments of the first account read one, of 5.29, and those of the second one, of 3.00.
2. On `2026-12-03` the credit of the second account is reversed, and a close of that date is asked for. The run reads four steps, `adjustInterest` with the count 1. The account's accrued interest reads `-2.99910000`, and the posting under `INT-ADJ-2026-12-03-` and its account id debits `2020-NZD` and credits `5010-NZD` by 3.20. The account still holds 3.00. A request for an interest payment answers `nothingToPay`.
3. On `2026-12-04` the second account is asked to close, and is refused: `accruedInterest`. `POST /operator/core/interest-write-offs`, with 3.00 as the expected amount, answers `writtenOff`, with 3.00. The account is debited 3.00 and closed. A close of `2026-12-04` is asked for.
4. On `2026-12-05` the first account is credited 1,000.00 with the value date `2026-11-10`. Its interest still reads what it read. A close of `2026-12-05` is asked for. The interest adjustments of the account read one, of `2.50000000`, from `2026-11-10`, and its days read 25, each of `0.10000000`. The accrued interest reads `3.76810500`. The interest payment of `2026-12-01` reads 5.29, as before, and its posting has not changed.
5. A close of `2027-01-01` is asked for. The interest payments of the first account read a second, of 12.44.
6. A third account is credited with an earlier value date, debited the same amount, and asked to close on that business date: refused, `backDatedToday`. After a close it is paid off the cycle what the days between earned it, if that rounds to an amount, is emptied, and is closed.
7. The comparison of interest reads `agree`, and so does the last proof run. The log of `bank-worker` has no entry of level `Error`.
8. What R32 asks for is measured, and the figures are written into the roadmap.
9. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The back-dated lines of a business date** (R1 for `0025`, R4). The red commit has the two reads with bodies that throw, and the tests, of which the one of the index fails because the database has none. The green commit adds the script and the reads.
2. **The sums of many accounts by value date** (R5). Red, then green.
3. **The rates of a run of dates** (R6). Red, then green.
4. **The accounts of a list** (R7). Red, then green.
5. **No closing on the day of a back-dated posting** (R8, and R27 for the reason of the route). Red, then green.
6. **The tables of the adjustments and the write-offs, and their rights** (R1 for `0026`, R2, R3). The red commit has the script without its three `DENY` lines, the models, and the tests of the database, which fail because an update of an interest adjustment succeeds. The green commit adds the three lines.
7. **The check of interest knows the adjustments and the write-offs** (R31). The red commit has the tests of `Testing.Tests`, of which the one with rows that are right fails, because the check holds the accrued interest to the accruals alone. From here on no step lands code that the check does not follow.
8. **The two balances, what a day changes by, and the references** (R9, R10, R13, and the domain code of R19). Red, then green.
9. **Adjusting a business date** (R11, R12, R14, with R25 and R26 for it). Red, then green. Nothing calls the operation yet but its tests.
10. **The comparison of interest counts the adjustments** (R24). Red, then green.
11. **The adjustment step** (R15). The step list gets `adjustInterest`, and both hosts compose the list with what the step calls. From here on a date that the fixture closes has its interest adjustments. Red, then green.
12. **Writing off** (R19, R20, with R25 and R26 for it, and R27 for its route). The green commit also has `bank-api` compose the use case. Red, then green.
13. **The reads of the adjustments and the write-offs, and their routes** (R21 to R23, R27). Red, then green.
14. **The hosts compose the reads** (R28, R29). The red commit has the tests of `Hosts.Tests`, which fail because nothing in `bank-api` answers the routes of the reads.
15. **Two months from a seed, and what a back-dated posting costs** (R16, R32). The four tests, which pass when they are written: they add no behaviour, and are held to the rules before them.
16. **Wiring: how to work** (R32 to R34). The guides, the nine steps shown by hand, and the figures of R32.

Packages used: none that the projects do not have.

PE6 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Interest adjustment" and "Interest write-off". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 7, rows 23 and 24: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0009-accrual-interest-payment-and-withholding-tax.md](../adr/0009-accrual-interest-payment-and-withholding-tax.md), Amendments | Points 29, 32, 33, 35 and 43, as this spec fixes them: no closing on the day of a back-dated posting; the interest adjustment, its days and its step; what stands between the two histories (R16); the write-off; no limit; and what the check holds. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Points 31, 33 and 35: no limit; a past day that goes below zero; and the two balances of a day, as this spec reads them from the ledger. Point 15: the two forms of reference. |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../README.md](../README.md) | Section 5, PE6: what is proved, and the form of the two reads. Section 7, rows 23 and 24, as decided. The tracking table. "Current work". |
| Step 1, step 2 | [cl4-back-dated-postings-and-the-balance-on-any-date.md](cl4-back-dated-postings-and-the-balance-on-any-date.md); [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | CL4, "The reads that PE2 will need", and R7: both reads, as built. ADR 0001 point 20: the ledger's reads over many accounts. |
| Step 3, step 4 | [pe1-products.md](pe1-products.md) | PE1 R13 and R18: the rates of a run of dates, and the accounts of a list. |
| Step 5 | [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [../operator-routes.md](../operator-routes.md) | CL5 R17 and R22, and PE2 R13 and R26: the reason `backDatedToday`. The changed text of the route. |
| Step 6 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: three more tables that are written once. |
| Step 7 | [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md) | PE2 R37: what the check holds since PE6. |
| Step 9 to step 11 | [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | PE2 R17, R19, R22, R24, R30 and R32, and "What these rules do not see": the references, what the accrued interest is the sum of, what an interest payment pays, the four steps, and that a back-dated posting now changes interest. PE3 R11: the four steps. CL3 R12: what a posting of the kind `accrual` may be for. |
| Step 12 to step 14 | [../operator-routes.md](../operator-routes.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The four routes of R27, with their `curl` requests. PE2 R33 and R34: ten routes, and what the hosts compose. CL1 R27: the same. |
| Step 16 | [../guides/using-the-bank.md](../guides/using-the-bank.md), [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md) | What R34 lists. LG6 R35: what the new core does where Fineract makes a posting anew, for MG8 to cite. |
| When PE6 lands | [../glossary.md](../glossary.md) | The rows "Back-dated posting", "Accrual", "Accrued interest", "Interest row", "Interest payment", "Interest payable", "Interest adjustment", "Interest write-off", "Posting kind", "Closed account" and "EOD step", as built. |
| When PE6 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. Section 7, row 24: the figures of R32. |
