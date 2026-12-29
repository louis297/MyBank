---
title: Accrual, interest payment and withholding tax
status: accepted
language: en
created: 2026-12-26
updated: 2026-12-29
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/roadmaps/README.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/consumers/mywealth.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
---

# Accrual, interest payment and withholding tax

## Context

The new core pays interest by itself. PE1 gave it products with their rates, their tiers and a day count, and PE3 an EOD of steps. What is missing is the rule that joins them: which balance earns a day's interest, how the day's interest is recorded, when it becomes money, what happens to it when history changes under it, and how tax follows it.

Three roadmap items build that rule, and two later ones stand on it. PE2 builds accrual and interest payment, PE6 what a back-dated posting changes, and PE4 the tax. MG5 loads the accrued interest of every migrated account, and MG8 compares every account's interest with Fineract's. The foundation ADRs leave the rule open by name: ADR 0004 leaves the interest formula, how accrual is recorded, whether accrued interest is posted to the GL, an interest payment that rounds to zero, and an account that closes between payments (its Context, its point 28 and "What is left open"); ADR 0008 leaves what interest does about a back-dated posting, and what a balance below zero on a past date means for interest (its points 31, 33 and 35). The PE roadmap asked whether these become one ADR before the PE2 spec is written ([../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), section 7, row 3), and the user decided that they do.

Nine facts shape the decision:

- **A day's interest is smaller than the minor unit, and rounded amounts do not add up** (ADR 0004, Context). So interest is an unrounded amount until it is paid, and the place of the one rounding decides what a customer gets.
- **EOD stops anywhere and is taken up again, and after an outage each date has a run of its own** (ADR 0003 points 32 and 36; ADR 0002 point 43; PE3 R10). So a day's interest must be a record that is made once for an account and a date, whoever makes it and however late.
- **The core takes no business while a date is closing** (ADR 0003 point 33). So the books stand still under a step, and the time that a close takes is time in which the bank answers "try again later".
- **A balance on a past value date is a sum over an account's lines, and the kept balance is one row** (ADR 0008 points 34 to 36, and "What it costs"). An accrual that added up every account's history at every close would grow slower with every day of the bank's life.
- **The ledger only appends, and a back-dated posting changes what a balance was on days whose interest has been accrued, and perhaps paid** (ADR 0008 points 32 and 35). Fineract answers this by marking the interest posting as reversed and making it anew (LG6 R35). The new core never remakes a posting.
- **A figure that is kept needs a second path** ([../overview.md](../overview.md), section 5; PE roadmap, principle 7). An account's accrued interest is such a figure, as its kept balance is.
- **The bank's figures are checked from outside, to the minor unit.** The closing demo of PE compares a year with a hand calculation. MG8 compares every account with Fineract, which rounds interest and tax half to even, works out an account's interest when the account is written to, and works it out on a balance from which the tax withheld was never taken off (LG5 R13; LG6 R15, R16 and R18). The legacy bank's accounting is cash based: interest that is earned and not yet posted is not in its GL (LG2 R9).
- **Tax law comes from outside the bank.** Which rate a customer's interest is taxed at, and how the tax is rounded, is Inland Revenue's to say and may change. The code that accrues and pays interest must not know it (PE roadmap, principle 9).
- **A first consumer knows an entry of interest and does not know one of tax** ([../consumers/mywealth.md](../consumers/mywealth.md), section 8). What a product whose accounts it uses then does is a question of the map of roadmaps, and is still open.

This ADR settles which balance earns a day's interest; what a day's interest is worked out from; what an accrual is, and what an account's accrued interest is; that accrued interest is in the GL, and how; what an interest payment is, when it is due and which dates it carries; what happens to interest that rounds to zero and to an account that closes; that nothing of interest is made anew, and what a back-dated posting does to interest; how tax follows an interest payment; and what a migration and a comparison may rely on.

It does not settle any table, column or route, nor the formula in the order of its steps (the specs of PE2, PE6 and PE4; ADR 0004 point 21); the project that holds interest, which the PE roadmap drew (section 7, row 2) and which PE2 adds by an amendment of ADR 0001; rates, tiers and the day count (PE1); the steps of EOD and a run that is taken up again (PE3); the rules of RWT, a customer's tax data, and what is reported to Inland Revenue (PE4); whether a product whose accounts a first consumer uses pays interest in one entry, in two, or not at all (PE roadmap, section 7, row 27); how far back a value date may lie (PE6); how accrued interest is loaded in a migration (MG4, MG5); or which differences from Fineract are allowed (MG8).

## Decision

### The balance that earns interest

1. Interest is earned for each business date, by each account that runs under a product that pays interest (PE1 R6). Every calendar day is a business date (ADR 0003 point 15), so interest is earned for every day of the calendar, and no calendar of working days is asked.
2. The interest of a business date `D` is worked out from the account's balance on the value date `D` (ADR 0008 point 34), as the books stand when nothing more will be booked to an account on `D`. EOD works it out while `D` is closing, after everything that EOD itself books to an account on `D`. So the balance that the interest of `D` was worked out from is the balance on the value date `D` as the books stood at the close of `D` (ADR 0008 point 35), and whoever asks the ledger for that balance at any later time gets the figure that was used.
3. While `D` is closing, that balance is the account's kept balance. No posting has a value date after the business date (ADR 0008 point 29), so the sum over all of an account's lines is its balance on `D`, and the kept balance is that sum (ADR 0008 point 36). The day's accrual reads the kept balance and adds up no posting lines. That the two agree is proved, by the proof run that ends each close (PE3 R19) and by the check of point 43.
4. So an account earns from its opening date on. Money earns on the day from which a credit counts, and does not earn on the day from which a debit counts.
5. Nothing but the balance decides. A hold and an account freeze change no balance and so change no interest. A dormant account earns as an open one does. A closed account earns nothing, from the business date on which it was closed.
6. A day on which the balance is zero or below earns nothing. The bank charges no interest: no annual rate is below zero (PE1 R9), and no day's interest is. This is what ADR 0008 point 33 left open.
7. A day's interest is one unrounded amount for the account (ADR 0004 point 19). It is worked out from four things: the balance of point 2; the rate set of the account's product that holds on `D` (PE1 R11); the parts of the balance that lie in its tiers (PE1 R10); and the part of a year that `D` counts as by the product's day count (PE1 R14). Each part of the balance is multiplied by the annual rate of its tier, the products are added up, and the sum is multiplied by the days and divided, once, by the days of the year. The result is rounded to eight decimal places, half away from zero, as the last step (ADR 0004 point 21). It is domain code. The spec writes the formula in the order in which it is computed, with examples that were worked by hand.
8. Interest is worked out on the balance as it is. Interest that was paid into the account is in it, and tax that was withheld from the account is not. Fineract leaves the tax in (LG6 R18).

### Accrual

9. An **accrual** is the record of the interest of one business date for one account. It holds the unrounded amount, and what it was worked out from. It is written once and never changed, and the database refuses a change (ADR 0002 point 13). There is one accrual for an account and a business date, and a key keeps it so (ADR 0002 point 43).
10. Every account that runs under a product that pays interest, and is not closed, has an accrual for every business date from its opening date on. A day that earns nothing has an accrual of zero. So that an account has no accrual for a date means that the date's accruals are not done, and nothing else.
11. EOD makes the accruals of `D` as a step of the close of `D` (PE3 R10), and no other code makes one. A step is given one business date, so a run after an outage makes each date's accruals by that date's own balance and rates, and none is merged with another (ADR 0003 point 32). No operator route makes an accrual or names its amount.
12. An account's **accrued interest** is one unrounded amount: the sum of its accruals since its last interest payment. It is kept, as one figure for each account, beside the accruals, and it moves in the transaction of each accrual and of each interest payment. It is not part of the ledger, and it holds nothing that the accruals and the interest payments do not say. It is proved against them (point 43).
13. A parameter of interest holds from a business date, and what held on a date that has come never changes (PE1 R11). So the accrual of any past date can be worked out again from what the core holds, and gives what it gave.

### Accrued interest in the GL

14. Accrued interest is posted to the GL at each close. This is what ADR 0004 point 28 left to PE2, and the user decided it on 2026-12-26. Interest expense then shows what the bank owes for each day, and not what it happened to pay on that day.
15. A product that pays interest names two GL accounts for its interest, for good, both in its own currency and with no accounts under them: **interest expense**, an expense, and **interest payable**, a liability that holds the interest that is owed and not yet paid. Several products may name the same two.
16. What is posted is money, by the rounded running total (ADR 0004 point 28): for an account and a business date, the account's accrued interest, rounded, after the day's accrual, less the same figure before it. The amounts of many accounts are added up and posted as one posting, a debit of interest expense and a credit of interest payable, which names no account. A total is the sum of the rounded amounts, never the rounding of a sum (ADR 0004 point 29). A total below zero, which only point 32 can give, is posted with the sides exchanged. The posting has a posting kind of its own.
17. That posting is made in the transaction that writes the accruals it is for. So at every moment the balance of an interest payable GL account is the sum of the rounded accrued interest of the accounts whose products name it. The two figures are written by different code in different tables, and comparing them is a comparison with two paths.
18. Nothing smaller than a minor unit reaches the ledger. On any day the GL differs from an account's unrounded accrued interest by at most half a minor unit, and the bank still has no GL account for rounding differences (ADR 0004 point 32).

### Interest payment

19. Interest becomes money at an **interest payment**, and nowhere before. The interest payment is the account's accrued interest, rounded once, half away from zero (ADR 0004 points 23 and 26). It is one posting, of the posting kind `interest`: a debit of interest payable and a credit of the account. It clears what point 16 posted for the account exactly.
20. After an interest payment the account's accrued interest starts again from zero. The rounding difference, at most half a minor unit either way, is dropped (ADR 0004 point 27).
21. Accrued interest that rounds to zero is not paid. No posting of zero is made, and the accrued interest stays, so the interest of a small balance is paid when it has grown to a minor unit. Nothing is ever dropped but the rounding difference of a payment that was made. This is what ADR 0004 left open. Fineract posts a transaction of zero (LG6 R19).
22. Interest is paid monthly. The interest of a calendar month is paid in the close of the first day of the next month. The posting has that day as its booking date, since it is the date that is closing (ADR 0003 point 34), and as its value date. It pays what had accrued up to the close of the day before, and it is made before that day's accrual. These are the dates on which the legacy bank's interest is posted (LG4 R10). Another cycle than monthly is a parameter of a product that is not built until a product has one.
23. So interest earns interest from the day on which it is paid: by point 2 the accrual of that day finds it in the balance.
24. An operator may ask for an interest payment **off the cycle**, for one account, on a business date that is open. It pays the accrued interest as it stands, which is what had accrued up to the last close, by points 19 to 21. It is what an account that is to be closed needs (point 29). No operator names the amount of an interest payment.
25. There is at most one interest payment for an account and a business date, and a key keeps it so. An interest payment is recorded once, with the accrued interest that it paid, the money, and its posting, and the record never changes.
26. An interest payment, and from PE4 its tax, is the bank's own posting to an account. It goes through `Core.Accounts`, like every posting to an account (ADR 0001 point 19), by a way in of its own that is not a credit or a debit of CL7: it takes the lock on the account, its line takes a line number, and the kept balance moves (ADR 0008 point 37). It is not checked against the available balance, and no hold, no account freeze and no dormant state refuses it. A closed account takes none. It is made in the transaction of its caller, so that the posting, the record of the interest payment and the accrued interest change together or not at all.
27. The posting references of interest are made in a form of their own, from the account and the business date (ADR 0008 point 15), so that a page of EOD that is run again finds its posting made. Who asked is EOD for a payment on the cycle, and the operator for one off it (ADR 0008 point 11).
28. A posting of interest is not reversed through the operator's reversal (CL7 R16), which reverses a movement and no other kind: a reversal alone would leave the accrued interest and the records of interest saying something else than the books. What was paid wrongly is put right by a new posting.

### An account that closes

29. An account is closed only when its accrued interest rounds to zero. An account that has accrued more is first paid its interest off the cycle (point 24), then emptied, then closed. What is left at the closing is less than half a minor unit: it is a rounding difference, and is never paid. Fineract closes an account and posts no interest (LG6 R23).
30. A closed account gets no accrual and no interest payment, and its accruals and its interest payments are read as before.

### Nothing is made anew

31. No accrual and no interest payment changes after it is written, and none is removed, marked or made a second time, whatever is booked afterwards. When history changes under one of them, the difference is a new record, on the business date on which the change was booked (ADR 0008 point 35).
32. A posting that is booked on a business date `B` with an earlier value date, and a reversal of a posting of an earlier date, change the balance of days whose interest has been accrued. The close of `B` puts it right. For each such account and each such day, it works out the interest by the balance of that day as the books stand at the close of `B`, less the interest by the balance of that day as the books stood at the close of the day before `B`, each by the rate set and the day count of that day (point 7). The difference is recorded once, as a record of its own for `B`, and moves the account's accrued interest, and with it the GL (point 16). PE6 builds it.
33. So what a back-dated posting changes is paid, or taken, with the next interest payment, also when the day lies before an interest payment that has been made. Accrued interest may then be below zero. It is carried: no interest payment is made while the accrued interest does not round to an amount above zero, and nothing is debited from the account for it. The accruals of the days that follow bring it back up, or it stays, and point 29 then stands in the way of a closing until an operator has dealt with it. PE6 says how.
34. Until PE6 has landed, a back-dated posting changes no interest.
35. This ADR sets no limit on how far back a value date may lie (ADR 0008 point 31). By point 32 the cost of a posting dated far back is a longer calculation, once, at one close. PE6 measures it, and sets a limit if it must.

### Withholding tax

36. Tax is withheld from an interest payment, and from nothing else. It is worked out from the money of that payment, rounded once, by the mode that the tax rule names (ADR 0004 points 24 and 30). It is a posting of its own, of the posting kind `tax`: a debit of the account, by the way in of point 26, and a credit of a GL account for tax withheld. It is made in the transaction of the interest payment that it belongs to, so no reader ever finds one without the other (PE3 R23). What the customer keeps is the interest less the tax, by subtraction.
37. No tax is worked out from an accrual. An account's accrued interest, interest expense and interest payable are before tax.
38. The tax rule is replaceable, with New Zealand's RWT as the first. The code that accrues and pays interest hands the rule the money of an interest payment and the customer's tax data, and takes the tax from it. It holds no rate of RWT and no rule of Inland Revenue (PE roadmap, principle 9).
39. The tax of an interest payment is worked out by the tax data of the customer that holds on the business date of the payment. Tax data that turns out to have been wrong makes nothing anew (point 31).
40. Until PE4 has landed, interest is paid in full, and no posting has the kind `tax`.

### What a migration and a comparison may rely on

41. When a business date `D` has closed, every account that is not closed has been accrued up to `D`, `D` included. An account's accrued interest is then one figure as at one business date, the same date for every account. Fineract's figure is as at a different date for each account (LG5 R13).
42. The new core differs from Fineract in these, on purpose. It rounds interest half away from zero, where Fineract rounds half to even (LG6 R15). It accrues every account at every close, where Fineract works an account's interest out when the account is written to (LG5 R13). It works out interest on a balance from which the tax withheld has been taken off (point 8; LG6 R18). It posts no interest of zero (point 21; LG6 R19). It makes no posting anew after a back-dated posting (point 31; LG6 R35). And it pays an account its interest before the account is closed (point 29; LG6 R23). Each is a difference that MG8 writes down as allowed, or decides otherwise (LG6 R65).

### Checks and building

43. One check is written once, for every test project of the new core that accrues, and every test that closes a business date with accounts runs it after its own assertions, beside the checks of CL (ADR 0008 point 50; PE roadmap, principle 12). It asserts that each account's accrued interest is the sum of its accruals since its last interest payment; that each interest payment is the accrued interest of its moment, rounded; that each interest payable GL account holds the sum of the rounded accrued interest of its accounts; and that the balance that each accrual was worked out from is what the posting lines give for its date (point 3).
44. PE2 builds points 1 to 30, 41 and 43, with `UnroundedAmount` and rounding (ADR 0004 point 42). PE6 builds points 31 to 35. PE4 builds points 36 to 39.
45. With this ADR these were amended: ADR 0004, point 28 and "What is left open" (accrued interest is in the GL; interest that rounds to zero; an account that closes; interest that the bank charges); ADR 0008, points 31, 33, 35 and 46 (what interest does about a back-dated posting; a balance below zero on a past date; the GL accounts of interest); the glossary's rows "Accrual", "Interest payment" and "Rounding difference"; and the PE roadmap, section 7, rows 3, 18 to 20, 22 and 23. The specs of PE2, PE6 and PE4 amend what they build "as built", as the PE roadmap's section 9 says.

## Consequences

What this gives:

- A day's accrual is one read of a page of balance rows and one calculation for each account. It adds up no history, so a close does not grow slower as the books grow.
- Accrued interest is one figure for each account as at one business date. MG5 can load it, a migration reconciliation can compare it, and a hand calculation can repeat it: eight decimal places a day, added up, rounded once at each payment.
- The GL shows what the bank owes in interest on every day, and the comparison of interest payable with the accounts' accrued interest is one more proof with two paths.
- An interest payment is right to within half a minor unit, however many days it covers. Small balances are paid in the end, and nothing but a rounding difference is ever dropped.
- Nothing is made anew. What the books said of interest at the close of any business date can be asked for at any later time, and the answer is the same.
- The two banks pay interest on the same dates, so two banks that started alike can be compared payment by payment.
- The code that accrues and pays interest knows no tax law. Another tax rule replaces RWT and changes nothing else.

What it costs:

- Every close writes a row for every account that can earn interest, also for a day that earned nothing. A year of a thousand accounts is 365,000 rows.
- Every close books postings to the GL that move no customer's money, and the chart has two GL accounts more for each currency. The trial balance of the new core differs from the legacy bank's by what has been earned and not yet posted, and MG5 has to say what that means for a migration.
- A product has two parameters more, which are GL accounts. A product that was opened before PE2 has neither.
- Interest is paid on the first day of the next month. A customer who looks on the last day of a month does not find the month's interest in the balance.
- An account cannot be closed in one request when it has earned interest: it is paid, emptied and closed.
- What a back-dated posting changes reaches the customer with the next interest payment, and not on the day it was booked. A back-dated debit that takes away interest already paid leaves accrued interest below zero, and the bank carries it.
- At each interest payment up to half a minor unit goes unpaid or is overpaid, and at each closing less than half a minor unit goes unpaid (ADR 0004, "What it costs").
- The accrual trusts the kept balance. A kept balance that is wrong gives a wrong accrual, and the proof run finds it at the end of the same close and not before.

What is left open or is weaker than it looks:

- Point 2 holds only while the step that accrues comes after every step that books to an account. The order of the steps is a list in code (PE3 R11), and review keeps it. The check of point 43 finds an accrual whose balance is not what the lines give.
- Point 17 can be broken from outside interest. An operator can make a GL posting to an interest payable GL account by hand (CL3 R20), and the comparison then differs. Nothing refuses such a posting.
- Point 21 and a balance that stays small. An account whose interest never grows to a minor unit keeps its accruals for good, and the sum of point 12 is over all of them.
- Point 28 leaves no way to take an interest payment back. A payment that was made to the wrong account, by a defect, is put right by postings that an operator makes, and the records of interest go on saying what was done.
- Point 33 and an account that is emptied. Accrued interest below zero on an account that holds nothing is never brought back up, and the account cannot be closed. What an operator does then is PE6's.
- Point 36 and the first consumer. Two postings on the account, of interest and of tax, are what this ADR gives every product that pays interest. Whether a product whose accounts a first consumer uses pays any is still the user's to decide (PE roadmap, section 7, row 27).
- Point 39 and tax data that was wrong. What an operator can do about it is PE4's.
- Point 41 and a migrated account. What the accrued interest of an account is on the day it is loaded, and which accruals stand behind it, is MG5's.
- The interest of a leap year. Every day is one of 365 (PE1 R14), so a year of 366 days pays a day more. What Fineract does with such a year is MG8's.
- The bank does not close a year, so interest expense only grows (CL roadmap, section 6).

## Alternatives considered

- **No ADR: the rules stay in the specs of PE2, PE6 and PE4**, with amendments of ADR 0004 and ADR 0008. It is how PE1 and PE3 decided what the roadmap left them. These rules bind three specs to each other, and MG5 and MG8 build on them. Rejected in favour of one document.
- **Accrued interest outside the ledger**, as the legacy bank has it: interest expense is booked when interest is paid. One GL account for each currency in place of three, no posting at a close, and a trial balance that maps to the legacy bank's line for line. The GL would then say nothing of what the bank owes in interest between two payments, and the accrued interest would have no second path but its own accruals. Rejected by the user's decision of point 14.
- **Posting each account's accrual to the GL by itself**, one posting for an account and a day. Each posting would say whose interest it is. A close would then write as many postings as the bank has accounts, and none of them moves a customer's money. Rejected in favour of totals (point 16).
- **Posting the unrounded accrual.** Ruled out by ADR 0004 point 22: the ledger takes only money.
- **The balance at the start of the day**, or the lowest balance of the day. Usual for some products. Money that arrived on a day would then earn nothing for it, and the lowest balance of a day is not something that the books hold. Rejected: the balance on the value date is what ADR 0008 defines, and what the ledger answers for any past date.
- **Adding up the posting lines for each accrual**, by the ledger's read of the sums up to a value date (CL4 R7). The accrual would not depend on the kept balance. It would read every line of every account at every close, for a figure that the balance row holds, and the two are proved against each other anyway. Rejected (point 3). The read over many accounts that CL4 named for PE2 is PE6's to build, for the past days that it needs.
- **No accrual for a day that earns nothing.** Fewer rows. A missing accrual would then mean either "nothing was earned" or "the step has not come to this account", and a run that is taken up again could not tell the two apart. Rejected (point 10).
- **Accrued interest worked out from the accruals each time**, with no kept figure. Nothing could drift. Every interest payment and every read would add up a month of rows for each account, and the comparison with the GL would have no figure to compare. Rejected (point 12).
- **Paying interest in the close of the last day of the month.** The month's interest would be in the balance when the month ends. The two banks would then pay on different dates, and every interest payment would differ from Fineract's by a day's value. Rejected (point 22).
- **A posting of zero**, for interest that rounds to zero, as Fineract makes. Every account would have a posting every month. A posting line has an amount above zero (ADR 0008 point 6). Rejected (point 21).
- **Dropping accrued interest that rounds to zero at each payment date.** Accrued interest would start every month from zero. An account with a small balance would then never be paid anything, however long it is kept. Rejected (point 21).
- **Carrying the rounding difference of a payment into the next month.** Rejected by ADR 0004, "Alternatives considered".
- **Closing an account with its interest, in one step.** The closing would pay the interest and pay the balance out. Where the money goes is not the core's to know: it leaves by a posting that names its other side (CL7 R15). Rejected (point 29).
- **Dropping the accrued interest of an account that closes**, as Fineract does. Simple, and the customer loses up to a month of interest. Rejected (point 29).
- **Remaking the interest payment after a back-dated posting**, as Fineract does. Ruled out before this ADR: the ledger only appends (ADR 0008, "Alternatives considered").
- **Booking the difference of a back-dated posting at once**, as money, in the transaction of that posting. The customer would have it on the day. Every posting with a value date would then work out interest, under the lock on its account, and a day's difference is seldom a minor unit. Rejected (point 32).
- **Debiting the account for accrued interest below zero.** The books would be even at once. The bank would take money from a customer by itself, for a correction of its own books, and perhaps from an account that does not hold it. Rejected (point 33).
- **Tax worked out from each day's accrual.** Ruled out by ADR 0004 point 30.
- **Interest paid net of tax, in one posting.** One entry on the account. A reader could not tell the interest from the tax, CH2 R20 asks every backend to tell them apart, and what is reported to Inland Revenue is both. Not built (point 36; PE roadmap, section 7, row 27).

## Amendments

- **2026-12-26, point 15** ([PE2](../features/pe2-accrual-and-interest-payment.md) R5 and R8). The product names the two GL accounts: its row holds both, written when it is opened and never changed. The database keeps each in the product's currency and without accounts under it, and the two apart. Code keeps the one an expense and the other a liability. A product that was opened before PE2 names neither, and the accounts under it earn no interest.
- **2026-12-26, point 16** ([PE2](../features/pe2-accrual-and-interest-payment.md) R14 and R20). The posting kind is `accrual`. There is one posting for each page of accounts, in the transaction that writes the page's accruals, with a debit and a credit for each pair of GL accounts that the products of the page name. A page whose amounts add up to nothing makes none.
- **2026-12-26, point 22** ([PE2](../features/pe2-accrual-and-interest-payment.md) R16 and R24). Interest is due on a business date that is the first day of a calendar month. This is one piece of domain code, and no product says when it pays. The step that pays is before the step that accrues.
- **2026-12-26, point 26** ([PE2](../features/pe2-accrual-and-interest-payment.md) R11). The way in is the bank posting: 1 to 1,000 at once, in ascending order of the account ids, in the transaction of the caller, on the business date or for the close of one. Each is answered by itself, and the caller decides what an answer means.
- **2026-12-26, point 27** ([PE2](../features/pe2-accrual-and-interest-payment.md) R17). The reference of an interest payment is `INT-PAY-`, the business date, a hyphen and the account id, on the cycle and off it. That of the posting of a page's accruals is `INT-ACC-`, the business date, a hyphen and the lowest account id among them.
- **2026-12-26, point 29** ([PE2](../features/pe2-accrual-and-interest-payment.md) R13 and R26). The use case that changes the state of an account is `Core.Interest`'s, with its route, for all three states. It refuses to close an account whose accrued interest does not round to zero, whether that is above zero or below. `Core.Accounts` keeps the steps of the change, as an operation in its caller's transaction. What is left on the interest row of a closed account stays there, and nothing reads it.
- **2026-12-26, point 29** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R8). An account is not closed on a business date on which a back-dated posting was booked to it, whether it earns interest or not. `Core.Accounts` refuses it, under the lock on the account. What the posting changes of the account's interest is worked out when that date closes, and a closed account could neither be paid it nor give it back.
- **2026-12-26, point 32** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R9 to R11, R14 and R15). The record is an interest adjustment: one for an account and the business date on which the postings were booked, with one adjusted day for each past day that has an accrual, from the earliest of their value dates on. An account that was looked at has one also when nothing changed. Each day's interest is worked out and rounded by itself, once by each of its two balances, and the amount is the difference. EOD makes them in a step of its own, `adjustInterest`, after the accrual step and before the proof step, in pages of 100 accounts with one posting of the kind `accrual` for each page.
- **2026-12-26, points 32 and 33, what stands between the two histories** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R16). For every past day, the accrual and the adjusted days add up to the day's interest by the balance of that day as the books stand. An account to which no interest was paid between the value date and the booking of the posting has accrued what it would have if the posting had been made on its value date, to the last decimal place. Otherwise two things differ: the rounding of each interest payment, and the interest on the interest that came late, or that was paid too much.
- **2026-12-26, point 33** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R18 to R20). What an operator does about accrued interest below zero is an interest write-off. The bank gives up the whole of it, by one posting between interest expense and interest payable, with the operator's name and a stated reason. No money of the customer moves, and the accrued interest starts again from zero. EOD makes none.
- **2026-12-26, point 35** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R17). There is no limit.
- **2026-12-26, point 43** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R31). The check learns the interest adjustments, their days and the write-offs. An account's accrued interest is the sum of its accruals and its interest adjustments since it last started again, at an interest payment or at a write-off. The two balances of each adjusted day are what the posting lines give, and every account that earns interest and that a back-dated line names has its interest adjustment once the step of the date has ended.
- **2026-12-26, point 36** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4, R15 to R18). The GL account for tax withheld is the tax payable of the account's product: a liability in the product's currency, with no accounts under it, which the product names when it is opened. The tax of an interest payment is recorded as a withholding, one for each interest payment under a product that names a tax payable, also when the customer is exempt and when the tax rounds to zero. A tax of zero makes no posting. The posting is a bank posting, made right after that of the interest, with the reference `INT-TAX-`, the business date, a hyphen and the account id. A product that was opened between PE2 and PE4 names no tax payable, and the interest of its accounts is paid in full.
- **2026-12-26, point 36 and "Alternatives considered"** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R18; PE roadmap, section 7, row 27). The user decided for two entries on every account that is paid interest, that of a corporate customer included. The corporate products of the new core pay interest.
- **2026-12-26, point 38** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R8 to R11). The tax rule answers four questions: which text is a tax number; which tax data a customer of a kind may have; how a customer is treated, and at which rate; and what is withheld from an amount of interest at a rate. It names the mode by which it rounds. The kernel holds it to three things: the tax is in the currency of the interest, is not below zero, and is not more than the interest.
- **2026-12-26, point 39** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R12, R13 and R17). Tax data is held as records that are written once, each from a business date that is the one on which it is written or a later one. The record that a tax was worked out by is the one that held at the moment of the interest payment, and the withholding names it. On the cycle that is every record that holds on the date, because none is written while it closes. Off the cycle, tax data that is set later on the same date changes nothing of the payment.
- **2026-12-26, point 43** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R29). The check learns the tax data and the withholdings. Each interest payment under a product that names a tax payable has a withholding, by the tax data that held and of what the tax rule gives, with its posting when it is above zero. No other posting is of the kind `tax`, and each tax payable holds, by its lines of that kind, the sum of the withholdings of its accounts.
- **2026-12-27, point 12** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R12). An account's accrued interest is the sum of its accruals and its interest adjustments since it last started again from zero, at an interest payment or at an interest write-off. It moves in the transaction of each of the four, and it may be below zero.
- **2026-12-27, point 29, corrected** ([PE2](../features/pe2-accrual-and-interest-payment.md) R26, R27 and R30). The amendment of 2026-12-26 says that nothing reads what is left on the interest row of a closed account. No use case does. The read of the interest of an account still gives it, and the comparison of interest counts it as what it rounds to, which is zero.
- **2026-12-27, points 32 and 33, what stands between the two histories, corrected** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R16). The amendment of 2026-12-26 names an interest payment between the value date and the booking of the posting, and leaves out an interest write-off. The two histories are the same to the last decimal place only when neither lies between. What a write-off gave up stays given up, and what the posting changes is not set against it: a late credit is paid in full, and a late debit leaves accrued interest below zero again.
- **2026-12-27, "What is left open", point 39 and tax data that was wrong** ([PE4](../features/pe4-rwt-and-what-is-reported-to-inland-revenue.md) R19). Nothing is made anew. An operator sets new tax data, and the interest payments from then on are taxed by it. A tax that was right when it was withheld is not given back by the bank. What the bank withheld wrongly is put right by an operator's movement on the account against the tax payable, which is no withholding and is not in the tax report.
- **2026-12-27, "What is left open", interest expense** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R14). Interest expense does not only grow: an interest adjustment below zero credits it. What the line is about stands. The bank does not close a year, so nothing sets the balance of interest expense back to zero.
- **2026-12-29, points 22 and 33** ([PE2](../features/pe2-accrual-and-interest-payment.md) R23; [PE6](../features/pe6-interest-after-a-back-dated-posting.md) R4 and R16). The close of the first day of a month does not pay an account whose balance on a past day was lowered by a posting that was booked on that day with an earlier value date, or by a reversal. The books say already that a part of its accrued interest was not earned, and the same close takes that part back. The account is paid what is left with the next interest payment. A credit that comes late stops no interest payment. The step that pays stays before the step that accrues and the one that adjusts.
- **2026-12-29, point 24** ([PE2](../features/pe2-accrual-and-interest-payment.md) R25). An interest payment off the cycle is refused on a business date on which a back-dated posting was booked to the account, as its closing is (point 29). An operator asks again on the next business date.
- **2026-12-29, point 33** ([PE6](../features/pe6-interest-after-a-back-dated-posting.md) R20). An operator who asks for an interest write-off says which amount is expected to be given up. The bank works the amount out by itself, as before, and refuses when the two are not the same. So a request that is sent again on a later date does not give up something that nobody looked at. A write-off is also refused on a business date on which a back-dated posting was booked to the account, as an interest payment off the cycle is (point 24): the close of that date may give back what would be given up.
