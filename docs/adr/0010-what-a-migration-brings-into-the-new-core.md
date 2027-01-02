---
title: What a migration brings into the new core
status: accepted
language: en
created: 2026-12-30
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/roadmaps/README.md
  - docs/roadmaps/mg-migration.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg8-the-parallel-run.md
  - docs/features/co2-the-change-of-backend.md
---

# What a migration brings into the new core

## Context

MG moves the legacy bank's customers, accounts, balances and accrued interest into the new core. Every rule of CL and PE was written for an account that the new core opened itself. Its opening date is a business date of the core. Every day of its interest has an accrual. The date since which it is unused comes from its own postings. Each tax that was taken from it has a withholding. A migrated account has a past that the new core did not record. This ADR says how much of that past is brought, by which path, and what stands in the new core for the rest.

Five items of MG stand on the answer, and two later roadmaps do. MG2 maps by it, MG3 and MG5 build it, MG9 packages for it, and MG8 compares by it. CO loads the VPS by it, and CX a second bank. Four ADRs each leave a part of it open by name. ADR 0002 leaves how a load records the batches it has seen (Consequences). ADR 0003 leaves the first business date of the new core in a migration (point 24 and Consequences). ADR 0008 leaves the opening date of a migrated account, what a value date before the first business date would mean, and the migration transit account (points 30 and 46, and "What is left open"). ADR 0009 leaves what the accrued interest of an account is on the day it is loaded, and which accruals stand behind it (Consequences). The MG roadmap asked whether these become one ADR before the MG2 spec is written ([../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), section 7, row 3), and the user decided on 2026-12-30 that they do.

Ten facts shape the decision:

- **The books of the new core begin on its first business date.** The ledger gives every posting the business date as its booking date, and no caller passes one in (ADR 0003 point 22). A value date is never before the first business date, nor before the opening date of an account that the posting names (ADR 0008 point 30).
- **Every figure that the new core keeps beside the ledger is held to its own records.** An account's accrued interest is the sum of its accruals and its interest adjustments since it last started again (ADR 0009 point 43; PE2 R19). The date since which it is unused is the latest of its opening, its last use and its last change to `open` (PE5 R5 and R8). Each tax payable holds the sum of its withholdings (PE4 R29). A migrated account arrives with such figures and with no record behind them.
- **The new core differs from Fineract on purpose** in how it works out interest and tax (ADR 0009 point 42). The legacy bank's history, booked again in the new core day by day, would not give the legacy bank's figures.
- **The legacy bank keeps less than the new core asks for.** Its accounting is cash based, so interest that is earned and not yet posted is not in its GL (LG2 R9). It tracks no dormancy (LG2 R8). It withholds one rate of tax from every customer (LG2 R6). Its figure of interest earned and not yet posted has the decimal places of the currency (LG6 R21).
- **The new core may not know Fineract**, and the migration tool loads through each module's public interface (ADR 0001 points 7, 9 and 36).
- **The two sides of a reconciliation come from two paths** ([../overview.md](../overview.md), section 5). A figure that the migration tool worked out from what it extracted proves only the transfer.
- **A load stops and is run again, and a batch must load once** (ADR 0002 point 43; ADR 0008, Context). A migration happens once on the VPS, whose database is never reset (ADR 0002 point 37), and dozens of times on a local machine.
- **The legacy bank and the VPS are not on one network** ([../overview.md](../overview.md), section 4.7). What passes between them is a package.
- **What a consumer was served is in the channel store**, entry for entry, and a change of backend changes none of it (ADR 0005 point 51).
- **On the real calendar the business date is never ahead of the New Zealand date, and a core whose date is due takes no business** (ADR 0003 points 26 and 33). A load is business.

This ADR settles how much of the legacy bank's history a migration brings; that a load reads a package and writes through the public interface of the core projects, in the bank's own words; on which business date a load books, and what the first business date of a loaded core is; what an opening posting and the migration transit account are, and what proves a load complete; the opening date of a migrated account; what stands behind its accrued interest, the tax of its past, and the date since which it is unused; what is done about a value date before the migration; and that a batch loads once.

It does not settle any table, column, file or route. It does not settle the extract, and how Fineract gives each figure as at one date (MG4); the mapping spec and the cleansing rules, what a customer and an account keep besides their numbers, the state of a migrated account, and the holds and the account freeze that it came with (MG2, MG3; MG roadmap, section 7, rows 17 and 18); whether reference data is migrated (MG2; row 16); whether the legacy bank gets tax numbers, and what tax data a migrated customer then has (the user, MG6 and MG2; row 20); what the corporate products do in a migration (the user; row 29); the form of a package and of its control file, and which control totals it holds (MG9; rows 23 and 24); the layers of the migration reconciliation (MG5; row 25); what the new-core adapter gives as activity for an opening posting (MG1, MG3; row 6); the allowed differences of a parallel run (MG8; row 28); how the channel store and the payments module's store move, and the intake position in the new backend (CO2); the freeze window, the delta and the runbook (CO3); or a second batch (CX4).

## Decision

### What is brought

1. A migration brings what the legacy bank holds **as at one business date `D`**: the business date that it last closed (LG4 R15). Every figure of a batch is as at the close of `D`: the balance of each account, what is in place on it, its accrued interest, and the balance of each GL account. A batch has one `D`.
2. A migration brings **balances, and no history**. No transaction of the legacy bank becomes a posting of the new core, and none is kept in the new core as a record of another kind. A posting has the business date as its booking date and no value date before the first business date (ADR 0003 point 22; ADR 0008 point 30). So a transaction of the legacy bank cannot be a posting with its own dates, and with other dates it would be a posting of something that did not happen then.
3. Where a rule of the new core counts from an account's history, a migrated account brings a **starting point**: one record, written once, that says what the account started with. The rule then counts from that record, as it counts from the records of an account that the new core opened (MG roadmap, principle 9). There are two: the opening accrued interest (points 27 to 31) and the date since which the account is unused (points 35 to 38). Nothing else of the past is brought: no accrual, no interest payment, no withholding, no change of state, and no hold that was released.
4. The legacy bank's history stays readable outside the new core. The files of an extract hold the transactions of every account, and they are kept with the package as an archive that nothing writes to. Neither the new core nor a load reads it. Where it is kept, and for how long, is said by the spec that fixes those files, and for the VPS by CO.
5. What a consumer was served stays in the channel store, and a load changes nothing there (ADR 0005 point 51). How the two stores are moved is CO2's.
6. So the new core answers nothing for a day before its first business date: no balance, no interest and no tax. Its tax report begins with the first interest payment that it makes (PE4 R21).

### The path

7. **A package is the only way in.** A load reads a package and nothing else: not the legacy core, and not the files of an extract. A local mock run takes the path that the real migration takes (MG roadmap, principle 4).
8. A load writes to the new core only through the public interface of the core projects (ADR 0001 point 36), and connects as a module does (ADR 0002 point 10). It writes no posting, no posting line, no balance row and no record of interest by a path of its own. Double entry is never suspended.
9. What the new core offers a load is in the bank's own words. The new core **takes on** a customer or an account that was kept elsewhere, with what it brings. It does not know where that was. No name, id or wire shape of Fineract's is in `Core.*` or in a package (ADR 0001 points 7 and 9). The way from Fineract's shapes to the bank's is the transform, which is on the legacy side of the package. A second legacy core then needs an extract and a mapping spec of its own, and nothing new in the new core.
10. Taking on is held to what every caller of the new core is held to. It takes the business date, and is refused while the core takes no business (ADR 0003 points 23 and 33). A posting that it makes to an account takes the lock on that account (ADR 0008 point 37). It works in pages, each in a transaction of its own, and what a page writes has a key that the new core already has: a customer number, an account number, a posting reference (ADR 0002 point 43).
11. An account is taken on whole or not at all. The account, its opening posting and its starting points are written in one transaction, so no reader finds a migrated account without what it brought.

### The business date of a load

12. An account is taken on on a business date, **as at the close of the day before**. What it brings counts from that business date on: its balance by the value date of its opening posting (point 19), and its interest by the accrual that the close of that date makes (ADR 0009 points 2 and 10).
13. So a batch whose date is `D` is loaded on the business date after `D`, and on no other. A load on another date is refused. On a later date there would be days for which neither core worked out an account's interest, and on an earlier one days for which both did.
14. A core that has no business date yet gets the day after `D` as its **first business date**. The step of ADR 0003 point 24 sets it, with the calendar mode, before anything is loaded. This is what ADR 0003 left to MG5 and CO3.
15. A core that already has a business date is loaded on that date, and only when it is the day after `D`. This is what a second batch needs (CX4).
16. A batch is loaded whole on one business date. That date is not closed before the load has ended and the migration reconciliation has passed. Nothing in the new core holds a close back for a load: on a local machine the mock run keeps the order, and on the VPS the runbook does (MG7, CO3).

### Opening postings and the migration transit account

17. The **migration transit account** is a GL account of the new core's chart, with no accounts under it, one for each currency that a batch brings (ADR 0008 points 1 and 3). It is one of the GL accounts that ADR 0008 point 46 left to the roadmap that books to them.
18. Every balance comes into the books by an **opening posting**: a posting of two lines, of which one is against the migration transit account. For an account that is taken on, the other line names the account, against the GL account that the account stands under, and is a credit of the account's balance. For a GL account that no account stands under, the other line is against that GL account, of its balance in the legacy bank's trial balance, on the side that raises it.
19. An opening posting is a posting like every other. Its booking date is the business date, and its value date is its booking date: an account that is taken on has no earlier day (point 25). It has a posting kind of its own (ADR 0008 point 10). Its posting reference is made in a form of its own, from the batch and from what the posting is for, so that a page that is run again finds its posting made (ADR 0008 points 15 and 16). It says that a load asked for it (ADR 0008 point 11).
20. An opening posting to an account goes through `Core.Accounts`, like every posting to an account (ADR 0001 point 19), by a way in of its own. It takes the lock on the account, its line takes the account's first line number, and the kept balance moves (ADR 0008 points 12 and 36). It is not checked against the available balance. It is **no use** of the account (PE5 R5). The operator's reversal does not reverse one: it reverses a movement and no other kind (CL7 R16; PE2 R12). An opening posting between GL accounts goes to the ledger.
21. A posting line is above zero (ADR 0008 point 6). So an account that brings a balance of zero has no opening posting, and a GL account with a balance of zero has none. A balance below zero is booked with the sides exchanged. For an account it is dirty data, and such an account is brought only where a cleansing rule says so (MG2).
22. The legacy bank's trial balance comes whole: every GL account that holds a balance, income and expense among them. The mapping spec says which GL account of the new core each becomes. No GL account that accounts stand under gets an opening posting of its own: its balance comes by the opening postings of its accounts.
23. **Zero is the proof.** When every opening posting of a batch is made, the migration transit account of each currency holds zero. The legacy bank's trial balance balanced, and its accounts added up to the GL accounts that they stand under, which its control report checks (LG5 R16). A balance that is not zero means that something is missing or was brought twice. The migration transit account is no place for a difference to stay, and no posting is made to bring it to zero.
24. A cleansing rule that leaves money out, or changes an amount, says by which posting the difference is booked, and against which GL account. That posting is part of the load. A rule that did not say so would leave the migration transit account away from zero, and the load would be held incomplete (ADR 0004 point 17; MG roadmap, principles 6 and 7).

### The opening date

25. The opening date of a migrated account is the business date on which the new core took it on. This is what ADR 0008 left to MG5. So ADR 0008 point 30 stands for every account. No posting to a migrated account has a value date before the migration (CL4 R9), no balance of it is answered for an earlier day (CL4 R12), and it has an accrual for every business date from its opening date on (ADR 0009 point 10). An account is not older than its product (PE1 R24).
26. The day on which the legacy bank opened the account is kept beside it, as a fact that no rule of the new core reads. A customer and an account keep their numbers (CL2 R6 and R10). What else each keeps is the mapping spec's.

### Accrued interest

27. An account that is taken on under a product that pays interest brings its **opening accrued interest**: one unrounded amount, as at the close of the day before, in a record that is written once and never changed (ADR 0002 point 13). The record names the day up to which it holds. An account that has earned nothing brings a record of zero, so that a missing record means that the account was not taken on whole, and nothing else. An account under a product that pays no interest brings none.
28. An account's accrued interest starts from that record. It is the opening accrued interest plus the accruals and the interest adjustments of the account, until its first interest payment or its first interest write-off. From then on it is what ADR 0009 point 12 says, and the record counts no more. This adds to ADR 0009 points 12 and 43, and it is what ADR 0009 left to MG5. No accrual is made for a day before the opening date, and none is made up to stand behind the figure.
29. The load puts the opening accrued interest into the GL, as a close does (ADR 0009 points 14 to 17). For the accounts of a page, the rounded opening accrued interest of each is added up and posted once, as a debit of interest expense and a credit of interest payable, by the GL accounts that each product names, in the transaction that writes the records. It is a posting of the kind `accrual`, and it is not against the migration transit account. So from the first moment each interest payable holds the sum of the rounded accrued interest of its accounts, and the comparison of interest agrees (PE2 R30).
30. The legacy bank's books have neither side of that posting (LG2 R9). So after a load the trial balances of the two cores differ by the opening accrued interest, in two GL accounts for each currency, and in nothing else. The migration reconciliation states that difference and proves the figure.
31. The amount is taken as the package has it (ADR 0004 point 16). It is the legacy core's own figure as at the close of `D`, with `D` counted and no day after it. The transform does not work it out again: that would be a copy of Fineract's arithmetic in the migration tool, and the figure would have no second path. The first interest payment of the new core pays it with what has accrued since (ADR 0009 points 19 and 22), and its tax is worked out by the new core's tax rule, from the whole.

### Tax of the past

32. Tax that the legacy bank withheld before `D` gets no posting of the kind `tax` and no withholding in the new core. It is in what is brought already: each account's balance is what was left after it, and the legacy bank's tax payable comes over as the balance of a GL account (point 22).
33. So every posting of the kind `tax` still has its withholding, and each tax payable still holds, by its lines of that kind, the sum of its withholdings (PE4 R29). What it holds beside them came by an opening posting.
34. A migration makes up nothing about a customer's tax. Tax data that a load sets is made from what the legacy bank holds of that customer, and holds from the business date of the load at the earliest (PE4 R13). A customer of whom the legacy bank holds nothing gets none, and the tax rule says what that means (PE4 R10). Whether the legacy bank holds a tax number at all is the user's to decide (MG roadmap, section 7, row 20).

### The date since which a migrated account is unused

35. An account that is taken on brings the date since which it is unused, as the legacy bank's history gives it by the new core's rule of a use: the day of its last deposit, withdrawal or transfer, or the day on which it was opened when it has had none (PE5 R5). The mapping spec says how that day is read from the legacy bank's records. It is a calendar day, and it may lie before the first business date. It is a record that is written once.
36. For an account that was taken on, that day stands where the opening date stands for an account that the new core opened. The account is unused since the latest of three dates: the day that it brought, the booking date of its last use in the new core, and the business date of its last change of state to `open`. Its opening date is not among them, and its opening posting is no use (point 20). So a migration does not start every account's dormancy period anew.
37. The comparison of the subledger with the GL and the check of the subledger hold the date to those three (PE5 R8 and R21). `Core.Accounts` writes the date on the balance row when it takes the account on, and the comparison reads the record.
38. An account whose day lies further back than the dormancy period of its product is due on the business date of the load, and the close of that date makes it dormant, as the rule says (PE5 R6). It is not taken on as dormant: the legacy bank tracks no dormancy, and the change of state is the new core's own, with its record.

### A value date before the migration

39. A posting with a value date before the migration stays refused, by ADR 0008 point 30 and point 25 of this ADR. The books of the new core have no such day, and an interest adjustment covers only days that have an accrual (PE6 R11).
40. A mistake in something that happened in the legacy bank is put right as money: by an operator's posting whose value date is the opening date of the account or later. What interest it is worth for the days before is worked out by hand, from the archive of point 4, and is part of that money.
41. Fineract takes such a transaction and makes its interest postings anew (LG6 R35). Nothing in the new core answers that. A parallel run books no business with a value date before the migration (MG8).

### A batch loads once

42. A batch is one package, with a batch number. A batch number loads once: a load of a batch number that has been loaded is refused.
43. That a batch was begun is a record in the database that it is loaded into, written in the transaction of the first thing that the batch writes. So the record and what was loaded are backed up, restored and reset together (ADR 0002 points 36 and 37). This is what ADR 0002 left to the MG roadmap.
44. A load that stopped is run again with the same package, and goes on: a page that was written is found by its keys, and nothing is taken on twice (point 10). The same batch number with another package is refused.
45. MG loads one batch, which is the whole bank. A batch number exists so that a second batch can come (CX4).

### Checks and building

46. No check of the new core is weakened for a migrated account. The checks of ADR 0008 point 50 and of ADR 0009 point 43, the check of the subledger, a proof run and the comparison of interest hold on a loaded core, and every test that takes an account on runs the checks after its own assertions. Each check and each comparison learns the records of points 27 and 35, and counts from them.
47. MG3 builds what the new core offers a load: points 9 to 12, 17 to 22, 25 to 29, 33 and 35 to 38, with the posting kind, the way in and the records. MG2 maps by points 1 to 3, 21, 22, 24, 26, 31, 32, 34 and 35. MG9 packages by points 1, 4, 7, 31 and 42. MG5 builds the load and the migration reconciliation: points 7, 8, 13 to 16, 23, 30 and 42 to 45. MG8 compares by points 31, 38 and 41.
48. With this ADR these were amended: ADR 0002, Consequences (how a load records a batch); ADR 0003, point 24 and Consequences (the first business date of a core that is loaded); ADR 0008, points 30 and 46 and "What is left open" (the opening date of a migrated account, a value date before the migration, and the migration transit account); ADR 0009, points 12, 41 and 43, and Consequences (the opening accrued interest); the glossary's rows "Migration", "Load", "Opening date" and "Migration transit account"; and the MG roadmap, section 7, rows 14, 15 and 18 to 23. The specs of MG amend what they build "as built", as the MG roadmap's section 9 says.

## Consequences

What this gives:

- A migrated account is an account like any other. Every rule of CL and PE holds for it from its opening date on, and where a rule counts from history, one record says what it counts from.
- The load is double entry from its first posting, and the migration transit account at zero proves that the whole trial balance came, by figures that the ledger added up itself.
- A migration brings as many postings as the bank has accounts with a balance, and a few for the GL. How long a load takes does not grow with the age of the legacy bank.
- The new core works out no interest for a day that it did not see, and holds no copy of Fineract's arithmetic. Every figure of interest that it holds is its own, or was brought as one amount that a reconciliation can compare.
- The new core knows nothing of Fineract. A second legacy core needs nothing new in it.
- The same package, the same load and the same checks serve a mock run, the real migration and a second batch.
- A load that stops goes on, and a batch that comes twice is refused, by a record that is restored with the data it describes.

What it costs:

- The new core cannot show a customer's history from before the migration. Whoever needs a transaction of the legacy bank reads the archive, and nothing of the bank serves it.
- An opening date says when the new core took an account on, and not how long the customer has had it. The older day is kept, and no rule reads it.
- A mistake of the legacy bank's days cannot be booked with its true value date. An operator books it as money and works its interest out by hand.
- The accrued interest that an account brings has the decimal places of the currency, where the new core's own has eight. The first interest payment of the two cores may then differ by a minor unit.
- The trial balances of the two cores do not map line for line: interest expense and interest payable differ by the opening accrued interest.
- The tax that the new core reports begins on its first business date. A report of a tax year that the migration falls into is made from two sources, by hand.
- A load has one business date to finish in. On the real calendar that date is the New Zealand date, and it is due at the EOD start time of the next calendar day. So the legacy bank has to have closed `D` the day before the load, and a load that has not ended when its date is due cannot go on (points 13 and 14; ADR 0003 points 26 and 33). The way back is then a restore.
- Accounts that nobody has used for longer than their dormancy period all become dormant in the first close.
- The chart has one GL account more for each currency, which holds zero from the end of a load on.

What is left open or is weaker than it looks:

- Point 16 is kept by whoever runs the load. Nothing in the new core refuses a close while a batch is loaded in part. Whether the core should hold a close back is CO3's to ask, when the real calendar makes it matter.
- Point 23 proves that the trial balance came whole, and not that each balance went to the right account: two accounts whose balances were exchanged leave the migration transit account at zero. The balance of each account is a layer of its own in the migration reconciliation (MG5).
- Point 23 rests on the legacy bank's own books. Where its accounts do not add up to its GL, the migration transit account says so, and a cleansing rule has to say what is done (point 24).
- Points 31 and 35 take a figure and a day from the legacy core. Both sides of their reconciliation read Fineract's figure, by two programs. That proves the transfer, and not that Fineract worked the interest out rightly. The parallel run is what looks at that (MG8).
- Point 31 needs every account's figure as at one date, which Fineract does not give by itself (LG5 R13). How the extract has it is MG4's.
- Point 34 and a customer without tax data, who is taxed at 45% from the first interest payment (PE4 R10). How many there are depends on what the user decides about the legacy bank (MG roadmap, section 7, row 20).
- Point 38 makes many accounts dormant in one close, and that step locks them one by one. What it costs is measured (MG roadmap, section 7, row 31).
- Point 20 leaves no way to take an opening posting back. A load that brought a wrong balance is found by the migration reconciliation, and the way back is a reset or a restore. Once the bank has gone on, it is put right by an operator's posting.
- Point 4 says that the archive is kept, and not who may read it or how. No law was read for how long it must be kept.
- A delta, which is business of the legacy bank after `D`, has no place in points 12 to 16. If CO3 needs one, it amends them.
- The holds and the account freeze that an account came with are no starting point of point 3: each is a record of the new core like any other, and MG2 and MG3 say how it is made.

## Alternatives considered

- **No ADR: the rules stay in the specs of MG2, MG3 and MG5**, with amendments of the four ADRs. These are directions that five items, CO and CX build on, and what one spec says of an opening date binds what another may say of interest and of dormancy. Rejected in favour of one document.
- **The whole history, or the recent part, as postings.** A customer's past would be in the new core. A posting cannot carry a booking date of its own, and a value date before the first business date is refused, so every transaction would be booked on the day of the load with a date that it did not have. Rejected (point 2).
- **Booking the history again day by day**, in a core that starts on the legacy bank's first day and closes each date. The new core would have accruals for every day. It would work out its own interest, which differs from Fineract's on purpose, and the balances at the end would not be the legacy bank's. A migration would also take as long as the legacy bank's life has business dates. Rejected.
- **A table of the new core that holds the legacy bank's transactions**, as records that are no postings, for an operator to read. One place to look. The new core would hold records that none of its rules reads and none of its checks proves, in shapes that another legacy core would not fit. Rejected in favour of the archive (point 4).
- **Writing the rows of a load straight into the tables**, with the balances set. It is fast, and it is what many real migrations do. Double entry would be suspended for the one event in which the most money moves, and nothing would prove that the books still balance. Ruled out before this ADR (ADR 0001 point 36; [../overview.md](../overview.md), section 4.6).
- **Opening an account and crediting it by the use cases that an operator has.** Nothing new in the core. The account would get a number that the core issues, the credit would be a use and a movement that a statement shows as money from outside, and it would be booked against a settlement account that received nothing. Rejected in favour of taking on (points 9 and 20).
- **Opening postings against equity**, or against the other side that each balance had in the legacy bank. No transit account. Nothing would then say whether the load was complete: a missing account would leave equity wrong by its balance, which nobody would see. Rejected (point 23).
- **The legacy bank's opening day as the opening date.** The account would show its true age. It would be older than the books, than its product and than the first business date, and ADR 0008 point 30, ADR 0009 point 10 and PE1 R24 would each need an exception. Rejected (point 25).
- **A first business date of `D`**, with the load on the date that the legacy bank last closed. The two cores would have closed the same dates. The close of `D` in the new core would then accrue a day that the opening accrued interest already holds. Rejected (points 12 and 14).
- **A load on any business date after `D`.** A load would not be tied to one day. Every day between would be a day without interest for every account, and nothing would say so. Rejected (point 13).
- **Accruals made up for the days behind the opening accrued interest**, one for each day of the month so far. The sum of ADR 0009 point 12 would need no change. Each would be a record of a calculation that the new core never made, by a balance and a rate that it never held. Rejected (point 28).
- **Working the opening accrued interest out again in the transform**, with eight decimal places, from the balances of each day. The figure would be as exact as the new core's own. It would be Fineract's arithmetic written a second time, in the migration tool, with nothing to compare it with. Rejected (point 31).
- **Paying the interest out in the legacy bank before the extract**, so that no account brings any. Fineract posts interest on the first day of a month and when it is asked to. Every migration would then have to fall on such a day, or the legacy bank would pay interest off its cycle and withhold tax at its own rate, for the sake of the tool. Rejected.
- **The opening accrued interest booked against the migration transit account.** One kind of posting for everything that a load books. The legacy bank's trial balance holds no such liability, so the migration transit account would not come to zero. Rejected (points 23 and 29).
- **Withholdings for the tax of the past.** The tax report would cover the legacy bank's days. Fineract rounded that tax half to even and by one rate for everybody (LG6 R16; LG2 R6), so the check that each withholding is what the tax rule gives would fail for most of them. Rejected (point 32).
- **The dormancy period counted from the day of the migration.** No new record. Every account that is not used again would become dormant on one night, a period later, and an account that nobody has touched for years would count as fresh. Rejected (point 36).
- **The opening posting as a use.** The same, by another way. Rejected (point 20).
- **Taking an account on as dormant**, when its day lies far enough back. The state would be right from the first moment. The load would then decide a change of state that the new core's own rule decides, and the record of that change would have no close behind it. Rejected (point 38).
- **A value date before the migration, taken for a migrated account.** A mistake could be booked with its true date. The balance of a day that the books do not have would change, and the interest of days that have no accrual would have to be worked out by a rule that the new core does not have. Rejected (point 39).
- **The record of a batch in a file beside the migration tool.** No table. A restore of the database would then leave a record that says "loaded" beside a core that is empty, or the other way round. Rejected (point 43).

## Amendments

- **2026-12-30, with the [MG6 spec](../features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md).** Point 34, and Context: the user decided that the legacy bank holds tax numbers. Every customer of every bank that the legacy tooling builds has an IRD number, which Fineract keeps as a client identifier, and in a bank with dirty data some customers have none, or one that does not pass, or a text (MG6 R6 to R8, R18 and R19). What tax data a migrated customer then has is still MG2's to say.
- **2026-12-30, with the [MG4 spec](../features/mg4-the-extract.md).** Point 4: the archive is the folder of an extract, seven data files of text and a manifest with the SHA-256 of each. It is kept outside the repository, whole, with the package that is made from it, and nothing writes to it once its manifest is there (MG4 R24 to R28). For how long it is kept is still CO's to say.
- **2026-12-30, with the [MG4 spec](../features/mg4-the-extract.md).** Point 31: how the figure as at the close of `D` is had. The legacy bank has Fineract work it out for every active account in the advance that closes `D`, while `D` is still its business date: asked for afterwards, it would count the open date too. The extract asks for nothing. It reads the date beside each figure, and is refused when an active account's is not `D` (MG4 R12 to R14).
- **2026-12-31, with the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md).** Point 21: no account is brought with a balance below zero. Where the legacy bank shows one, the balance is what the account's transactions give, by the cleansing rule `CR7`, or the transform stops (MG2 R26).
- **2026-12-31, with the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md).** Point 24: one cleansing rule leaves money out, `CR3`. A closed account that holds a balance is not brought, and the sum of these balances in a currency is booked as a liability of the bank on the GL account `2040-<CUR>`, by one opening posting. `CR7` changes an amount and needs no posting: the legacy bank's GL holds what the transactions give (MG2 R26, R30 and R38).
- **2026-12-31, with the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md).** Point 26: a customer keeps its number, its kind and its name, and an account its number, its product, its balance, its holds and its block, which becomes an account freeze (MG2 R22, R24 and R27). An account whose rate is not its product's is taken on under a product of that rate (MG2 R25).
- **2026-12-31, with the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md).** Point 34: the tax data of a migrated customer. A person with a tax number that passes gets it and a chosen rate of 17.5, the rate that the legacy bank withheld at. An organisation gets its number and no chosen rate. A customer with no number, with one that fails or with a text gets no tax data (MG2 R23).
- **2026-12-31, with the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md).** Point 35: the day is read from the date that Fineract keeps as an account's last active transaction. It is the date that the transaction carries, and not the day on which it was booked (MG2 R29).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Points 12 and 13: the new core keeps its own part of them. A taking on of accounts and the opening posting of a GL account each name the day as at which they hold, and the core refuses either unless that day is the day before its business date, in each transaction, under the business date lock. What a load does before it begins is still MG5's (MG3 R6).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Point 17: the caller of a taking on names the migration transit account of each currency. The ledger holds it to its currency and to having no accounts under it, and nothing in the chart says which GL account is one. In the chart of a core that is loaded it is `1090-<CUR>`, an asset (MG3 R7 and R36).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Point 19: the posting kind is `opening`. The posting references of a taking on begin with `OPN-` and the batch number, which is a whole number from 1 to 999,999 that the caller gives. The core writes it on what it takes on, and keeps no record of a batch itself (MG3 R4, R5 and R8).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Points 11 and 20: the way in. The use case that a load calls for accounts is `Core.Interest`'s, so that an account and its opening accrued interest are one transaction. It asks `Core.Accounts`, whose operation writes the account and makes its opening posting, and nothing else makes one to an account. The opening posting of a GL account is a use case of the ledger (MG3 R9, R16, R19 and R24).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Points 3, 26 and 35: the records. An account that was taken on has one take-on record, written once: the batch number, the day as at, the day on which it was first opened, and the day since which it was unused. A customer has one too, with the batch number, which this ADR did not ask for (MG3 R12 and R15).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Point 27: an amount above zero for an account under a product that pays no interest is refused, and not dropped (MG3 R21).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Point 37: the comparison of the subledger with the GL reads the take-on record in the place of the opening date (MG3 R18).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** "What is left open", the holds and the account freeze that an account came with: each is a row of CL5 like any other, written in the transaction that takes the account on. The holds add up to no more than the balance, and the account freeze does not stand in the way of the holds (MG3 R17).
- **2026-12-31, with the [MG3 spec](../features/mg3-the-load-path-in-the-new-core.md).** Point 47: MG3 builds no record of a batch and no read of what a batch took on. Both are MG5's, and the take-on records hold the batch number so that the reads can be made (MG3 R5 and R29).
- **2026-12-31, with the [MG9 spec](../features/mg9-transform-and-package.md).** Point 4: a package names the extract that it was made from by the SHA-256 of the extract's manifest, which is in its control file. So an archive of extracts can be searched for the one behind a package, and the package holds no transaction itself (MG9 R17).
- **2026-12-31, with the [MG9 spec](../features/mg9-transform-and-package.md).** Point 42: the batch number is given when a package is made, as an argument of the verb `package`, and is in the control file and in no other file of the package. The verb keeps no list of the numbers that it was given. That a number loads once is for the load to keep, in the database that it loads into (MG9 R4 and R17).
- **2027-01-01, with the [MG5 spec](../features/mg5-load-and-the-migration-reconciliation.md).** Point 14: an operator sets the first business date before a load, and before the reference data: a GL account and a product are opened on a business date. The load sets none. It is refused when the core has no business date, or one that is not the day after `D` (MG5 R14).
- **2027-01-01, with the [MG5 spec](../features/mg5-load-and-the-migration-reconciliation.md).** Points 16 and 44: a load ends when the core has answered every record of the package as taken on or as there already, and says so by a use case of its own. A load that finds the business date of its batch closed cannot go on, and stops. No close is held back. A migration reconciliation is refused once the date of the load is closed, because the books are then no longer as at `D`: the first close accrues every account (MG5 R11, R18 and R25).
- **2027-01-01, with the [MG5 spec](../features/mg5-load-and-the-migration-reconciliation.md).** Point 23: a load reads what each migration transit account holds when the batch has ended, writes it, and says by its exit status whether each is zero. It makes no posting to bring one there. The migration reconciliation then says by how much the two sides differ, and where (MG5 R20 and R31).
- **2027-01-01, with the [MG5 spec](../features/mg5-load-and-the-migration-reconciliation.md).** Points 42 to 44, the record of a batch: two tables of the module schema `core`, owned by `Core.Ledger`, each written once. One says that a batch was begun, with the SHA-256 of the control file of its package and the day as at, and the other that it ended. Beginning a batch is the first thing that a load writes, in a transaction of its own. A batch number that has ended is refused, one that was begun with another package is refused, and one that was begun with the same package and has not ended goes on. That a batch has ended says that a load said so: the core does not know whether a batch is whole. The takings on do not read the record (MG5 R9 to R12 and R19).
- **2027-01-01, with the [MG5 spec](../features/mg5-load-and-the-migration-reconciliation.md).** "What is left open", the balance of each account: the layer `records` of the migration reconciliation sets every customer and every account of the package against the core, with all that each brought, and finds two accounts whose balances were exchanged. That nothing holds a close back while a batch is loaded in part is as it was (MG5 R12 and R30).
- **2027-01-01, with the [MG7 spec](../features/mg7-the-mock-run-by-one-command.md).** Point 14: a mock run resets the local core and then sets its first business date itself, by the operator route that sets any: the day after `D`, in fast-forward, before it makes the reference data (MG7 R10 and R11).
- **2027-01-01, with the [MG7 spec](../features/mg7-the-mock-run-by-one-command.md).** Point 16: a mock run keeps the order by what it does not do. The core is in fast-forward, the run asks for no close, the migration reconciliation follows the load at once, and nothing is booked between them. Nothing keeps an operator from asking for a close meanwhile: the reconciliation is then refused (MG7 R13; MG5 R25).
- **2027-01-01, with the [MG8 spec](../features/mg8-the-parallel-run.md).** Point 31: the opening accrued interest is Fineract's figure, rounded to the decimal places of the currency. That is half a minor unit of the margin that a parallel run allows the first interest payment (`AD6`). The interest on the tax that Fineract withheld before the migration counts for the days after `D` alone, because the figure itself is Fineract's (`AD5`) (MG8 R25).
- **2027-01-01, with the [MG8 spec](../features/mg8-the-parallel-run.md).** Points 39 to 41: the business of a parallel run is the legacy bank's plan, and a plan may hold a step that rewrites a day before the migration, or a month whose interest was paid. Fineract is given the step. The new core is not: the account leaves the run there, and the report names it (`AD1`; MG8 R18).
- **2027-01-02, from a review of MG.** Consequences, "What this gives", that the same package, the same load and the same checks serve a second batch: they serve a mock run and the real migration, and not yet a second batch. What is there for one is the batch number with its record, and a load that does not ask whether the core is empty (points 15, 43 and 45; MG5 R14). The checks were built for a core that held nothing before the load. In the migration reconciliation the layer `trial-balance` reads the books whole, and so differs by what was there; the layers `counts` and `records` miss a customer whom another batch brought; and the cleansing rules are known by the ids of one mapping ([MG5](../features/mg5-load-and-the-migration-reconciliation.md), "What these rules do not see"). A package of a part of a bank, and a migration transit account for each batch, are not built either (MG9 and MG3, Summary). All of this is CX4's.
- **2027-01-03, from a review of MG.** Points 10 and 20, the lock on the account: a taking on takes none. Every row that it writes of an account is new, and nobody can read or lock the account before the transaction commits, so there is nothing for a lock to keep out. What keeps two takings on apart is the key of the account number, and what keeps a close out is the business date lock (MG3 R26).
- **2027-01-03, from a review of MG.** Point 47: MG9 packages by points 9 and 24 too. The package names a customer, an account and a product in the bank's words and holds no name of Fineract's, and the cleansing report says what each rule left out or changed, with its sum (MG9 R11, R15 and R16).
- **2027-01-03, with the [CO2 spec](../features/co2-the-change-of-backend.md).** Point 5: the two stores are moved as a backup of the whole of the bank's database, which is taken after both hosts have stopped and while its core is empty, and is restored whole. It travels beside the package and is no file of it: a package is the same, byte for byte, for the same input, and a backup is not. A load still changes nothing in the two stores. What it booked to an account that has a feed is never an entry: the carry-over puts the feed's intake position after it, and holds the balance that the load brought against the feed's last statement balance (CO2 R10 and R24).
