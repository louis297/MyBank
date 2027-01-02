---
title: "PE5: Dormancy, and other end-of-day rules"
status: accepted
language: en
created: 2026-12-26
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/README.md
  - docs/roadmaps/pe-products-and-eod.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/operator-routes.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/lg2-reference-data.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
---

# PE5: Dormancy, and other end-of-day rules

The sixth item of the [PE roadmap](../roadmaps/pe-products-and-eod.md). It builds the rule that [CL5](cl5-holds-account-freezes-and-account-states.md) left: what makes an account dormant by itself. It relies on CL5 for the account states, for what a dormant account takes and refuses, and for the change of a state; on [ADR 0003](../adr/0003-clock-and-business-date.md) points 3 and 15 for a period that counts in business dates, and points 32 to 36 for what EOD does while a date is closing; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 14 and 16 to 22 for the core projects and for domain code; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 17, 23 and 38 to 43 for scripts, locks and work in pages; on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 36, 37 and 40 for the balance row and the comparison of the subledger with the GL; on [PE3](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) for a step, for taking the closing date and for the record of a run; on [PE1](pe1-products.md) for products and their parameters; on [CL7](cl7-postings-to-an-account.md) for account postings; on [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) for the proof of the books; and on [PE2](pe2-accrual-and-interest-payment.md) for the bank posting and for the use case that changes a state.

This spec was written on 2026-12-26, when PE4 had landed, and was accepted on that day.

## Summary

PE5 makes the new core set aside the accounts that nobody uses. After it a product may set a dormancy period, a number of business dates. An account under such a product that no customer has used for that long is made dormant by EOD, in the close of the business date on which the period is over. Use is a credit, a debit or a transfer. Interest that the bank pays, the tax on it, a reversal, a hold and an account freeze are not. A dormant account does what CL5 says of one: money comes in, none leaves, and it goes on earning interest. Only an operator makes it open again, and the period then counts anew. The money of a dormant account stays in it: the bank hands nothing over.

It adds:

- two schema scripts. One is `Core.Products`', and gives a product its dormancy period. The other is `Core.Accounts`', and gives the balance row the business date since which the account is unused. Neither adds a table;
- in `Core.Products`: the dormancy period of a product, in its opening and in its reads;
- in `Core.Accounts`: what a use is, and the date since which an account is unused, written by the opening of an account, by every account posting and by a change of state to `open`; the dormancy date of an account, and when an account is due; the operation that makes dormant the accounts of a business date, in pages; a ninth word of the comparison of the subledger with the GL; and the read of the changes of state of an account;
- in `Core.Ledger`: the last movement date, in the read of the lines of every account;
- in `Core.Eod`: the step `makeDormant`, after the steps of interest and before the proof step;
- one operator route in the table of `Core.Accounts`, and six routes that change;
- in `Testing`: a product with a dormancy period, and what the check of the subledger and the check of the runs hold of dormancy.

It adds no project, no setting and no health check. When PE5 has landed, the repository has these new files:

```
database/schema/
  0029_product_dormancy_period.sql
  0030_account_unused_since.sql
```

It leaves these to later items:

- handing unclaimed money over to Inland Revenue, a search for its owner, and a notice to a customer whose account is about to become dormant: not planned (PE roadmap, section 6). R13 says what the law asks of a bank, and what the core holds of it;
- a fee on a dormant account: not planned. No product has a fee (PE roadmap, section 6);
- a dormancy period that changes: not built. A product names its period once, as it names its day count (R4);
- a dormancy period for one account that is not its product's, and an account that is kept from becoming dormant: not planned;
- telling who made a credit: not built. The core does not know whether money that came in was sent by the customer (R5);
- a customer's contact with the bank that is no posting, such as a visit, a letter or a sign-in: not built. The core has no record of one. An operator who knows of such a contact makes the account open again (R12);
- a list of the dormant accounts, or of those that are about to become dormant: not built. The read of an account gives its dormancy date (R14);
- what a payment instruction is told when its account is dormant ([MG1](mg1-the-new-core-as-the-second-backend.md) R23), and dormant accounts in a migration: [MG2](mg2-data-profiling-and-the-mapping-spec.md) R29 says since when an account that is brought is unused, and the new core makes it dormant (ADR 0010 point 38). The legacy bank tracks no dormancy (LG2 R8);
- the DCS single customer view: PE7, which is optional;
- any other end-of-day rule. The roadmap kept a place for one that the earlier items might turn up. None did ("What was found while this spec was written").

### The choices the roadmap left

This spec decides row 29 of section 7 of the PE roadmap, and the bullets of its item PE5.

| Choice | Decided | Rule |
|---|---|---|
| The period (item PE5) | A parameter of the product: a whole number of business dates from 1 to 9,999, or none. It is given when the product is opened and never changes. A product that was opened before PE5 has none. | R4 |
| What use by a customer is (row 29) | An account posting that was posted: a credit, a debit or a transfer, for each account that it names, by its booking date. This is the suggestion of the roadmap, but for one thing: a reversal is a posting of the kind `movement` too, and is not use. | R5 |
| What is not use | A reversal, an interest payment and its tax, a hold and its release, an account freeze and its lifting, a change of state, a request that was refused, and a read. | R5 |
| What the rule reads (row 29) | One business date on the balance row: the date since which the account is **unused**. It is the latest of the opening date of the account, the booking date of its last use, and the business date on which it was last made open again. | R5 |
| Who keeps it, and its second path (principle 7) | `Core.Accounts`, on the row that every account posting writes already. The comparison of the subledger with the GL holds it to the records, by a ninth word, with the ledger's lines as the second path. | R5, R7, R8 |
| On which business date an account becomes dormant (row 29) | In the close of its **dormancy date**: the date since which it is unused plus the period, in days. So an account that is unused since 2026-11-01, under a period of 365, becomes dormant in the close of 2027-11-01. | R6 |
| Which accounts the rule passes over | One with no product, one whose product sets no period, and one that is not `open`. It looks at no balance, no hold and no account freeze: an account with money on hold, a frozen one and an empty one become dormant like any other. | R6, R9 |
| Whose code the rule is (row 2) | `Core.Accounts`', as the roadmap decided. The step of `Core.Eod` calls one operation of it. | R10, R11 |
| How EOD changes the state (item PE5) | By a change of state of CL5 R16, from `open` to `dormant`, written in a page of the operation for the close of the date. It is asked for by `eod`, under a request id that names the date and the account, with a stated reason that names the date and the period that the rule decided by. | R9, R10 |
| The place of the step | After `adjustInterest` and before `proveBooks`. Nothing that EOD books is use, so no other place gives another result. | R11 |
| What makes a dormant account open again without an operator (item PE5; row 29) | Nothing, as suggested. A credit is taken and leaves the account dormant. | R12 |
| What an operator's opening does to the period | It counts anew, from the business date on which the account was made open again. The roadmap does not say so. Without it the next close would make the account dormant again. | R5, R12 |
| Money that nobody claims (item PE5) | It stays in the account, which stays dormant. Nothing is handed over, nothing is charged, and interest is paid and taxed as before. | R13 |
| The periods of the local bank's products (row 29) | 365 business dates for `SNZD`, `SUSD` and `TNZD`. None for the two corporate products. | R23 |

Three of these differ from the suggestion of row 29, or add to it. The row has every posting of the kind `movement` be use: a reversal has that kind, is the bank's own correction of its books, and is not use. The row does not say what an operator's opening does to the period: here it counts anew. And the row leaves open whether the corporate products have a period: here they have none.

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-26, after the scripts `0001` to `0028`, in a database made for the trial and dropped after it. The dates of the table "The dormancy date, by hand" were worked out by hand from R6, and each was then checked with a calendar calculation that shares nothing with the bank. The rest was read in the repository, and in the documents of the first point.

- **What was read of New Zealand's law**, on 2026-12-26. The Unclaimed Money Act 1971, version as at 1 April 2026: sections 4, 5, 5B, 8 and 11. The Taxation (Annual Rates for 2020–21, Feasibility Expenditure, and Remedial Matters) Act 2021, sections 205 to 217, which replaced section 4 on 30 March 2021. Inland Revenue's pages "Holding unclaimed money", last updated on 16 June 2021, and "Send us unclaimed money" and "Claiming unclaimed money", each last updated on 1 April 2026. The first two were read as copies of 1 November 2026 and of 22 July 2026: Inland Revenue's site did not give them on the day. The Banking Ombudsman's case note 96674, of October 2025. No copy of them is in the repository.
- **No law says what a dormant account is.** The Act has neither "dormant" nor "inactive". After how long a bank sets an account aside is the bank's own rule. So the period is a parameter of a product, and the 365 business dates of the local bank are the bank's choice (R23).
- **Money is unclaimed after five years, and the test is the owner's contact with the bank.** Section 4(3)(a): the money payable to an owner is more than $100, and "the owner during a period of 5 years does not request information from, and does not provide instructions or information to, the holder, whether about the money or about another matter". The roadmap summarised this as five years without use (section 7, row 29). The test is by owner and holder, and not by account: Inland Revenue's page says that "the owner's activity on one account will prevent the money in all of the owner's accounts from becoming unclaimed". Until 30 March 2021 the test of an account that bore interest was that the customer "has not operated on the account for a period of 25 years, whether by deposit, or withdrawal, or instruction in writing".
- **What the bank does itself is no contact.** The Act says nothing of interest. The Banking Ombudsman's case note has "only" the customer's "interactions with the account, and the bank" count, and not the bank's own letters. So an interest payment and its tax are not use (R5).
- **A holder of unclaimed money looks for its owner and pays the money to the Commissioner.** Section 5B(1): "A holder must make reasonable efforts to locate the owner of money that is, or will soon become, unclaimed money". Section 8(1): the holder pays it over "within a period of 1 month and 20 days from the end of the reporting period", which is a quarter. With it the holder gives, among other things, "the date the account was opened, and the date of the owner's last interaction with the account" (section 5B(2)(d), since 1 April 2026). PE builds none of this (PE roadmap, section 6). R13 says what the core holds of it.
- **No earlier item of PE left an end-of-day rule to PE5.** The specs of PE1, PE3, PE2, PE6 and PE4, the roadmaps and the ADRs name PE5 for dormancy and for nothing else. So PE5 has one step.
- **The use case that an operator's request reaches is `Core.Interest`'s** (PE2 R26), because a closing asks for the accrued interest. The steps of the change itself are an operation of `Core.Accounts` (PE2 R13; CL5 R17), which takes the business date, and so answers "try again later" while a date is closing. EOD does not call it. The rule of dormancy asks nothing of interest, so its operation is `Core.Accounts`' own, takes the closing date, and writes the same row (R9, R10).
- **The row of a change of state has what EOD needs**, and no column is added: the two states, a stated reason of up to 140 characters, the business date, the name of who asked and a request id of up to 35 characters, which is unique. `EOD-DOR-`, a date and an account id of 16 digits are 35 characters.
- **The route of a proof run refuses a request id that begins with `EOD-`** (CL6 R16), so that no operator takes a request id of EOD's. The route of a change of state refuses none so far. R12 has it refuse the same.
- **A script names the tables of its own project only** (SK2 R35). So the script of `Core.Accounts` cannot read the posting lines, and fills a balance row that is there from the opening date and the changes of state alone. Such rows are in local databases only (R23).
- **The read of the lines of every account reads every line that names an account** (CL6 R6), at every close, for the proof step. It joins no posting so far. R7 has it join each line to its posting, by the key of the posting. What that costs is measured (R22).
- **The scripts do what they are there for.** As a member of `core_module`, after the first script: products with a dormancy period of 365, of 1 and of 9,999, and one with none, were inserted. A period of 0, of -1 and of 10,000 was refused with error 547. An `UPDATE` that gave a product a period was refused with error 229. Before the second script, three accounts were written with their balance rows: one with no change of state, one that was made dormant and open twice, the second time on 2026-12-02, and one that was made dormant and left so. The script gave them the dates 2026-11-01, 2026-12-02 and 2026-11-05: the opening date of the first and of the third, and the date of the last opening of the second. After it, a balance row with no date was refused with error 515, and one with a date was inserted. An `UPDATE` of the date succeeded, also to a date before the opening date of the account, and one to no date was refused with error 515. A `DELETE` of the row was refused with error 229. A change of state with the request id `EOD-DOR-2027-12-09-1234567890123456`, which is 35 characters, was inserted. One with 36 characters was refused with error 2628, and a second with the same request id with error 2627. An `UPDATE` of a change of state was refused with error 229. A count of the changes whose request id begins with `EOD-DOR-2027-12-09-` found the two of that date and not the one of the next, by a seek of `UQ_AccountStateChange_RequestId`. A `SELECT` from `core.AccountBalance` by a member of `channels_module` was refused with error 229.
- **The database does not keep what the date is.** It took a date before the opening date of the account. Code keeps it (R5), the bank's own comparison finds a date that is wrong (R8), and the check of R21 holds every test to it.
- **Fineract can track dormancy, and the legacy bank does not** (LG2 R8; its products have `isDormancyTrackingActive` `false`). So no account of the legacy bank becomes dormant by itself, and an account of the new core under `SNZD`, `SUSD` or `TNZD` does. A migration brings the day since which an account is unused, and no state: the first close makes the account dormant when that is long enough ago ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R29; ADR 0010 points 35 and 38).

## Rules

The words of CL1, CL2, CL3, CL7, CL5, CL6, PE1, PE3 and PE2 hold here: the business date, taking the business date, taking the closing date, taking business, a module transaction, a picture, a use case, "try again later", who asks, a request id, a stated reason, a posting kind, an account posting, a credit, a debit, a transfer, a reversal, a bank posting, the balance row, the kept balance, the lock on an account, the account state, a change of state, the comparison, a proof run, a product, a step, the step list, a page, the count of a step. Words added below.

- **The dormancy period** of a product is the number of business dates after which an account under it that no customer has used becomes dormant. A product **sets** one, or none (R4).
- **A use** of an account is an account posting that was posted and names it (R5).
- An account is **unused since** a business date: the latest of its opening date, the booking date of its last use, and the business date on which it was last made open again (R5).
- **The dormancy date** of an account is the business date in whose close it becomes dormant when nothing happens before: the date since which it is unused, plus the dormancy period of its product (R6).
- An account is **due** on a business date when it is `open` and that date is not before its dormancy date (R6).
- **The last movement date** of an account, in the ledger, is the latest booking date of its lines of the kind `movement` whose posting is no reversal (R7).

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The two scripts.** `database/schema/0029_product_dormancy_period.sql`, owned by `Core.Products`, adds one column to `core.Product`: the dormancy period, in days, which may be empty, with a check. It fills none. `database/schema/0030_account_unused_since.sql`, owned by `Core.Accounts`, adds one column to `core.AccountBalance`: the business date since which the account is unused, which is never empty. For a row that is there when the script is applied it writes the latest of two dates that the tables of `Core.Accounts` hold: the opening date of the account, and the business date of its last change of state to `open`. It cannot read a posting line (SK2 R35), so a use from before the script is not in that date. Neither script adds a table, a key or an index, and neither grants or denies anything. If another script has taken a number on `master` first, these two take the next free numbers, in this order. No rule of the script tests changes. | ADR 0002 points 14 to 17 and 37; ADR 0001 point 17; SK2 R13, R32 and R35 | Script tests (SK2 R31 to R39; CH2 R12) |
| R2 | **The rights, and what the database keeps.** The row of a product stays closed to updates (PE1 R3), and the new column with it: a dormancy period is written when the product is opened, or never. The balance row stays open to updates and closed to deletion (CL7 R3), and the new column with it. A change of state is still written once (CL5 R2). The database keeps these: a dormancy period is from 1 to 9,999, or empty; and every balance row has a date since which its account is unused. The database does not keep these: that the date is the latest of the three of R5, and so is not before the opening date of the account and not after the business date; that an account which EOD made dormant was due; that a request id which begins with `EOD-` is EOD's; and that no open account is past its dormancy date once a date has closed. Code keeps them (R5, R9, R10, R12), the comparison of R8 finds a date that is wrong, and the checks of R21 hold every test to them. | ADR 0002 points 13 and 17; PE1 R3; CL7 R3; CL5 R2 and R3 | The database; R5 to R12; the checks of R21 |
| R3 | **The models.** `ProductsDbContext` maps the new column of `core.Product`, and `AccountsDbContext` that of `core.AccountBalance`. A business date is mapped as CH2 R7 says. A dormancy period is mapped to an `int` column by a type of `Core.Products`, which keeps a number outside 1 to 9,999 from reaching the driver. This adds to PE1 R5 and CL7 R4. | ADR 0002 points 22 and 24; CH2 R6, R7 and R13 | Script tests (CH2 R13); tests |

### Products, with their dormancy period

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | **The dormancy period of a product.** A product holds one thing more (PE1 R6): its **dormancy period**, or none. It is a whole number from 1 to 9,999, and counts business dates (ADR 0003 point 3). Every calendar day is a business date (ADR 0003 point 15), so it is a number of days, and a spec, a field and a column say "days". A product that sets none has accounts that never become dormant by themselves. Whether a product pays interest does not matter to it. The opening of a product (PE1 R7) is given the period, or none. It is content: a product of the code that sets another period, or sets one where the request sets none, answers **open otherwise**, and the period is given with what that product holds. The opening has no new reason to refuse: a period asks nothing of the chart. A number outside 1 to 9,999, and one that is no whole number, is outside its form. The period never changes, as nothing of a product does but its rates (PE1 R6): a product whose period should be another is opened under another code. So the dormancy date of an account never moves but by a use and by an opening (R6). A product that was opened before PE5 sets none, and nothing gives it one: the row of a product is never updated. Such products are in local databases only, which can be reset (ADR 0002 point 37). The two reads of a product (PE1 R8) give the period of a product that sets one. No code but that of R6 and R10 decides by it. This changes PE1 R4 and R6 to R8. | PE roadmap, item PE5, principles 8 and 14, and section 7, row 29; ADR 0003 points 3 and 15; glossary, "Dormant account"; PE1 R6 to R8 | The database; tests |

### Use, and the date since which an account is unused

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **A use, and the date since which an account is unused.** **A use** of an account is an account posting that was posted (CL7 R11 and R13) and names the account: a credit of it, a debit of it, and a transfer, which is a use of both of its accounts. The date of a use is the booking date of its posting, whatever its value date. These are no use. A reversal, which is the bank's correction of its own books (CL5 R8), also when it reverses a use. A bank posting: an interest payment, and the tax on it. A GL posting, which names no account. A hold and its release, an account freeze and its lifting, and a change of state. A request that was refused, or that was answered from a posting that is there. A read. An account is **unused since** the latest of three business dates: its opening date; the booking date of its last use; and the business date of its last change of state to `open` (R12). For an account that was taken on, the day since which it was unused where it was kept before stands in the place of its opening date ([MG3](mg3-the-load-path-in-the-new-core.md) R18): its opening date is not among the three, and its opening posting is no use. The balance row holds that date (CL7 R8; CL5 R5). Four pieces of code write it. The operation that takes accounts on writes the day that the account brings, with its first balance row (MG3 R18). The other three write it under the lock on the account, in the module transaction of the record that it writes. The opening of an account (CL2 R12) writes the opening date, with the row. An account posting writes its booking date on the balance row of each account that it names, where it writes the kept balance and the last line number: when the engine has answered **posted**, and only then (CL7 R10). A change of state to `open` writes the business date of the change (CL5 R17, step 6). Each of the three writes the business date of its moment, which never moves back, so the date never moves back. Nothing else writes it: not a reversal, not a bank posting, and not the operation of R10. So no use case leaves an account unused since a date that is after the business date. A row that was loaded, or put right by hand, may hold such a date. Since 2026-12-29 an account posting that names the account, and a change of its state to `open`, are then refused, `unusedSinceLaterDate`, with that date (CL7 R14; CL5 R17), until the business date has come to it: the date is not moved back, and the operator is told what is wrong with the account. The comparison of R8 finds the row. What writes no date goes on: a reversal, a bank posting, and every other change of state. A use is written whatever the state of the account: a credit of a dormant account moves the date and leaves the state (R12). The date holds nothing that the records do not say, as the kept balance holds nothing that the posting lines do not say. Its second path is R8. The core does not know who sent the money of a credit, and takes every credit as a use: the customer may have paid it in. This changes CL7 R8 and R10, CL5 R5 and R17, and CL2 R12. | PE roadmap, section 7, row 29, section 1, "What CL taught", and principle 7; Unclaimed Money Act 1971, section 4(3); ADR 0008 points 36 and 37; ADR 0001 point 19; CL7 R8 to R10; CL5 R5, R8 and R17 | Tests; the comparison of R8; the check of R21 |
| R6 | **The dormancy date, and when an account is due.** Both are domain code of `Core.Accounts`, given values and giving values back. **The dormancy date** is given the date since which an account is unused and the dormancy period of its product, or none. With a period of `N` it is that date plus `N` days, by the calendar. With none it is none: an account with no product, and one whose product sets no period, has no dormancy date. An account is **due** on a business date `D` when its state is `open`, it has a dormancy date, and `D` is not before that date. So an account that is unused since `S` under a period of `N` is due on `S` plus `N` days, having gone `N` business dates with no use: the dates from the day after `S` to its dormancy date, both included. A use on the dormancy date itself, before that date closes, moves the date since which the account is unused to that date, and the account is not due. Every calendar day counts, 29 February included, and no weekend and no public holiday is left out (ADR 0003 point 15). The rule reads no balance, no amount on hold and no account freeze. It reads no system time. An account is due on every date from its dormancy date on, and not on that date alone: a run of EOD closes each business date, so in a bank whose every close has the step an account becomes dormant in the close of its dormancy date and no later (R10). The table "The dormancy date, by hand" has examples, and the tests hold the code to them. | PE roadmap, section 7, row 29, and principles 3 and 6; ADR 0003 points 3, 15 and 32; ADR 0001 point 14; ADR 0002 point 23 | Tests |

The dormancy date, by hand (R6).

| Unused since | The period | The dormancy date | Why |
|---|---|---|---|
| 2026-11-01 | 365 | 2027-11-01 | No 29 February lies between the two. |
| 2027-11-01 | 365 | 2028-10-31 | 2028-02-29 is one of the 365. |
| 2026-11-20 | 365 | 2027-11-20 | |
| 2027-11-02 | 365 | 2028-11-01 | 2028-02-29 is one of the 365. |
| 2027-01-31 | 30 | 2027-03-02 | February 2027 has 28 days. |
| 2028-01-31 | 30 | 2028-03-01 | February 2028 has 29 days. |
| 2026-11-01 | 1 | 2026-11-02 | An account that is used on one date and not on the next is dormant after the next. |
| 2026-11-01 | 9,999 | 2054-03-18 | |
| 2026-11-01 | None | None | The account never becomes dormant by itself. |

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **The last movement date, in the ledger's read.** The read of the lines of every account, added up (CL6 R6), gives one thing more in each entry: the **last movement date**, which is the latest booking date among the lines of the entry whose posting has the kind `movement` and reverses no posting; or none, when the entry has no such line. It is read in the same statement, which now joins each line to its posting by the key of the posting. The ledger does not know what a use is, or what the date is for: it gives a date of its own lines, by a kind and by whether a posting is a reversal, both of which it holds (CL3 R12 and R19). Nothing else of the read changes. This changes CL6 R6. | ADR 0001 points 18 and 20; ADR 0008 points 10 and 40; PE roadmap, principles 7 and 10; CL6 R6; PE4 R7, as the pattern | Tests |
| R8 | **The comparison holds the date to the records.** The comparison of the subledger with the GL (CL6 R7 and R8) reads two things more from the tables of `Core.Accounts`, in its one picture: the opening date of each account, and the business date of the last change of state of each account that went to `open`. An account differs by one word more, the ninth, after `accountFreeze`: `unusedSince`, when the date on its balance row is not the latest of its opening date, its last movement date from the ledger (R7) and the date of its last change to `open`. For an account that was taken on it also reads the take-on record, whose day stands in the place of the opening date ([MG3](mg3-the-load-path-in-the-new-core.md) R18). Which words hold is still domain code. For each account that differs and has a balance row the comparison gives two dates beside the four `Money`: the date since which the account is unused, from the balance row, and the same from the records. An account that differs by `unusedSince` alone leaves its GL account agreeing, and the comparison as a whole does not agree, as with `amountOnHold`, `accountState` and `accountFreeze`. The first date was written by `Core.Accounts` on its balance row, and the second is read from the ledger's lines and from two other tables of `Core.Accounts`: so the date has two paths (PE roadmap, principle 7). A proof run counts such an account among the accounts that differ (CL6 R9), and `core:books` says so (CL6 R14). The comparison does not look at whether an account should be dormant: that an open account is not past its dormancy date is held by the check of R21 alone. This changes CL6 R7 and R8. | PE roadmap, principle 7; ADR 0008 point 40; ADR 0002 point 40; CL6 R7 to R9 and R14; CL5 R25 | Tests |

### Making an account dormant

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **The change of state that EOD makes.** EOD makes an account dormant by a change of state (CL5 R16): one row, written once, from `open` to `dormant`, with the balance row, which gets the state `dormant`. It is written by a page of R10, for the close of a business date `D`, and by nothing else. Its business date is `D`. Who asked is `eod` (PE3 R6). Its request id is `EOD-DOR-`, `D` as `yyyy-MM-dd`, a hyphen, and the account id: an account has one change of state by EOD for a business date at most, so no two get one request id, and an account id with more than 16 digits makes none. Its stated reason is `Unused since `, the date since which the account was unused as `yyyy-MM-dd`, `, for `, the dormancy period of its product as digits, and ` business dates.`: so the row says by which date and by which period the rule decided, also after the date on the balance row has moved on. The request id and the stated reason are each made by one piece of domain code. The change asks nothing of the account but that it is due (R6). It moves no balance, no amount on hold, no account freeze and no date since which the account is unused, and it makes no posting and no line. An account with money on hold, one with an account freeze in place, one with a balance of zero and one with a balance below zero is made dormant like any other. The account is then dormant as CL5 R16 says: money comes into it, a reversal is taken, a hold on it is released, and an account freeze is placed on it and lifted; no money leaves it, and no hold is placed on it (CL5 R7 and R11). It goes on earning interest, and is paid it and taxed on it, as an open account is: a bank posting is refused for no dormant state (ADR 0009 point 5; PE2 R11; PE4 R16). No operator route makes a change with a request id of EOD's (R12), and none names an account for EOD to make dormant (PE roadmap, principle 13). This adds to CL5 R16. | PE roadmap, item PE5, section 7, row 29, and principles 1, 4 and 13; ADR 0003 point 34; ADR 0002 point 43; CL5 R7, R11 and R16; PE3 R6 and R10 | The database; tests; the check of R21 |
| R10 | **Making dormant the accounts of a business date.** The public interface of `Core.Accounts` has an operation that is given a business date `D` and the signal of a stop, and makes dormant every account that is due on `D`. It first reads every product, by the read of PE1 R8, for the dormancy periods. Then it goes through the accounts in pages of 500, in ascending order of the account ids, from the first. Each page is one module transaction, run in the way of CL3 R1, which goes through these steps. (1) It takes the closing date `D` (PE3 R5). When `D` is not closing, the operation answers **not closing**, with the reason, and makes no further page. (2) It reads the page, in its transaction, by the read of the accounts with their products (R14). (3) It leaves out every account that is not due on `D` (R6). When none is left, the page writes nothing. (4) It takes the lock on each account that is left, in ascending order of the ids (CL7 R9), reads its balance row again, and leaves out one that is no longer `open`: another run has made it dormant. (5) For each account that is left it writes the change of state of R9 and the balance row. A page with fewer than 500 accounts is the last. After it the operation answers **made dormant**, with the number of the changes of state of `D` that are EOD's, read in one statement by their request ids. When the stop is signalled it begins no further page, and answers **stopped**. When a page is given "try again later", so is the operation. So the operation can be run again for `D` any number of times: an account of a page that committed is found dormant and is passed over, and a page that did not commit wrote nothing. While `D` is closing no account posting is taken and no operator changes a state (CL7 R13; CL5 R17), so the date since which an account is unused, and whether it is due, is the same for every run of the operation. The change of state and the balance row of an account are one transaction, so the checks of the books hold between any two pages (PE3 R10). The operation decides by no system time, and reads it only for the system time of the changes that it writes (CL5 R16). It makes no posting, and works on no other date than `D`. Only the step of R11 calls it. | PE roadmap, items, PE5, section 7, rows 2 and 29, and principles 1 to 4 and 10; ADR 0002 points 23, 38 and 43; ADR 0003 points 32 and 34; PE3 R5 and R10; PE2 R20, as the pattern | The database; tests; the checks of R21 |
| R11 | **The dormancy step** is a step of `Core.Eod` (PE3 R10) with the name `makeDormant`. For a business date `D` it calls the operation of R10. Made dormant is ended, with that number as the count: the accounts that EOD made dormant for `D`, whichever attempt wrote them. Stopped is not ended, and so is "try again later". Not closing, because the date is closed, is date closed (PE3 R10); for any other reason it is thrown. Its place is after the adjustment step and before the proof step. With PE5 the step list is `payInterest`, `accrueInterest`, `adjustInterest`, `makeDormant`, `proveBooks`. The step books to no account, so the accrual step is still after every step that does (PE2 R21). Nothing that EOD books is a use (R5), and no step of interest reads a state that the dormancy step writes (ADR 0009 point 5), so no other place before the proof step would give another result. It is before the proof step so that the proof run of `D` is made over the states as `D` leaves them (PE3 R19). A business date that closed before a build with PE5 was deployed has no dormancy step (PE3 R11): no account of a product of that time has a dormancy period, so none was due. This changes PE3 R11, PE2 R24 and PE6 R15. | PE roadmap, items, PE5, and section 8; PE3 R10, R11 and R19; PE2 R21; PE6 R15 | Tests; review, for the place of a later step |
| R12 | **Open again, and dormant by hand.** Only an operator makes a dormant account open again, by the change of state of CL5 R17, through the use case of PE2 R26. Nothing else does: not a credit, which a dormant account takes and which leaves it dormant; not an interest payment; not a reversal; and not the lifting of an account freeze. The core cannot tell who sent a credit, and an operator who makes the account open has heard from the customer. The change to `open` writes the business date as the date since which the account is unused (R5): the dormancy period counts anew from that date, and the account has a new dormancy date. Without that the next close would make it dormant again. An operator still makes an account dormant by hand (CL5 R16), whatever its product and whether or not it is due, and such an account is opened again in the same way. An operator closes a dormant account as before: it is made open, paid its interest off the cycle when it has accrued some (PE2 R26), emptied, and closed. The route of a change of state refuses a request id that begins with `EOD-` as outside its form, as the route of a proof run does (CL6 R16): such a request id is EOD's (R9), and no operator's request takes one. The use case and the operation of CL5 R17 do not look at the request id for it: only the route is an operator's way in. This changes CL5 R16, R17 and R22. | PE roadmap, items, PE5, and section 7, row 29; CL5 R16 and R17; CL6 R16, as the pattern; PE2 R26 | Tests |
| R13 | **Money that nobody claims.** The money of a dormant account stays in it, and the account stays dormant until an operator makes it open or closes it. The bank does nothing more by itself, however long that is. It hands nothing over to Inland Revenue (PE roadmap, section 6). It charges no fee. It pays the interest and withholds the tax of every interest payment, as before (R9). It sends the customer no notice, before the account becomes dormant or after. It keeps no register of unclaimed money. The law asks more of a bank, once the owner of money above $100 has had no contact with it for five years: reasonable efforts to find the owner, and payment to the Commissioner after the quarter ("What was found while this spec was written"). The core holds two of the things that such a payment would need, and an operator reads them (R14): the opening date of the account, and the date since which it is unused. The second is not the date of the owner's last contact: it is of one account and not of every account of the customer, it counts a credit that another person sent, and it does not know a contact that was no posting. Dormancy is the bank's own rule, and no step of the law. | PE roadmap, item PE5, and section 6; Unclaimed Money Act 1971, sections 4, 5B and 8; CL5, "What these rules do not see" | Review |

Three accounts, by hand (R5, R6, R9, R12). `SNZD` sets a dormancy period of 365. A customer has three accounts under it, each opened on 2026-11-01. The first is credited 1,000.00 on that date and left alone. The second is credited 1,000.00 on that date and debited 100.00 on 2026-11-20. The third is never used.

| The account | Unused since | The dormancy date | What EOD does |
|---|---|---|---|
| The first | 2026-11-01, by the credit | 2027-11-01 | Twelve interest payments, from 2026-12-01 to 2027-11-01, each with its tax, move no date. In the close of 2027-11-01 the account is made dormant, under `EOD-DOR-2027-11-01-` and its account id, with the stated reason `Unused since 2026-11-01, for 365 business dates.` |
| The second | 2026-11-20, by the debit | 2027-11-20 | It is open after the close of 2027-11-01, and is made dormant in the close of 2027-11-20. |
| The third | 2026-11-01, by its opening | 2027-11-01 | It is made dormant in the close of 2027-11-01, with the first. The count of the step for that date is 2. |

On 2027-11-02 a debit of the first account is refused, `accountDormant`. A credit of 50.00 is posted: the account is unused since 2027-11-02, and is still dormant. An operator makes it open on that date: it is unused since 2027-11-02, its dormancy date is 2028-11-01, and the debit is posted when it is sent again.

### Reads

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **Three reads.** **The read of an account** (CL2 R13; CL5 R18) also gives the date since which the account is unused, read by the same statement as its balance row, and its dormancy date (R6), for an account that is `open` and has one. For the dormancy date it asks `Core.Products` for the product of the account, by the read of PE1 R8, after its own statement: the period of a product never changes, so the two are right together at any moment. The public interface has the account with its dormancy date as a read of its own, beside the read of the account alone, which other work of the core uses and which asks for no product. **The read of the accounts with their products**, by a page and by a list (PE1 R18; PE2 R10; PE6 R7; PE4 R5), also gives the date since which each account is unused, from the balance row, in the same statement as its state. **The changes of state of an account** is a new read of the public interface of `Core.Accounts`. It is given an account number, which the rule has read, and an id of a change of state, or 0. It answers **unknown account**; or the changes of state of the account with a higher id, in the order of the ids, 100 at most, and whether there are more. Of each it gives its id, the state that the account left, the state that it went to, the stated reason, the business date, who asked and the system time. It gives no request id. It is the first read of the records that CL5 R20 left in the store. It takes no lock, changes nothing, and is answered whatever the state of the business date and of the account. So an operator reads on which business date EOD made an account dormant, and by which date and period. An account whose day lies a dormancy period back when it is taken on is made dormant by the close of that business date, and the stated reason names the day that it brought ([MG3](mg3-the-load-path-in-the-new-core.md) R18). This adds to CL2 R13, CL5 R18 and R20, and PE1 R18. | PE roadmap, section 7, row 29, closing demo, step 11, and principle 10; ADR 0007 point 30; ADR 0001 point 20; CL5 R18 and R20 | Tests |

### Locks, and what is logged

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **The locks.** A page of R10 takes the business date lock in shared mode, by taking the closing date, and then the lock on each account that it makes dormant, in ascending order of the ids, and no other lock. A page that makes no account dormant takes the first alone. The lock on the account is needed though no business is taken while a date is closing: a page of the pay step of a run that another run has overtaken may write the same balance row (PE2 R23 and R31), and each writes it under the lock, so neither loses what the other wrote. What keeps an account from being made dormant twice for one date is the read of the balance row under the lock (R10, step 4), and behind it the key of the request id. An account posting and a change of state take the locks that they took, and write the date of R5 under them. `Core.Accounts` takes no lock on a product. So the order of ADR 0002 point 41 holds, and a page that the EOD lock no longer guards writes nothing twice (PE3 R16). | ADR 0002 points 39, 41 and 42; ADR 0003 point 22; CL7 R9; CL5 R6; PE3 R5 and R16; PE2 R31 | Tests |
| R16 | **What is logged and counted.** By `Core.Accounts`, one entry of level `Information`, after the last page has committed: when the accounts of a business date are made dormant, with the date and their number. A page logs one entry of level `Debug`. No entry of the operation holds an account or a customer (PE3 R24): which accounts were made dormant is read from their changes of state (R14). The entries of a change of state that an operator asks for are those of CL5 R21, unchanged. The meter `MyBank.Core` gets one counter: `mybank.core.accounts.made_dormant`, which goes up by the number of accounts that a page made dormant. The entries and the counters of the step are those of PE3 R24. This adds to CL5 R21. | PE3 R24; PE2 R32 and CL5 R21, as the pattern; PE roadmap, principle 11 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **One route, and six that change.** The table of `Core.Accounts` gets one route, and then holds twenty: `GET /operator/core/accounts/{accountNumber}/state-changes/{afterAccountStateChangeId}` gives the third read of R14. **Six routes change.** `POST /operator/core/products` takes `dormancyPeriodDays`, which may be left out (R4). `GET /operator/core/products` and `GET /operator/core/products/{productCode}` write the dormancy period of a product that sets one. `GET /operator/core/accounts/{accountNumber}` writes the date since which the account is unused, and its dormancy date when it has one (R14). `POST /operator/core/account-state-changes`, in the table of `Core.Interest`, refuses a request id that begins with `EOD-` (R12). `GET /operator/core/subledger-comparison` may write the word `unusedSince`, and writes two dates of each account that differs and has a balance row (R8). `GET /operator/core/eod-runs/{businessDate}` gives five steps for a date that closed with PE5: its shape does not change. A value outside its form is refused with `invalidRequest` before anything is read: a dormancy period that is no whole number from 1 to 9,999; an id of a change of state that is not written as digits with no sign and no leading zero, but for `0`; an account number that the rule does not read; and a request id of a change of state that begins with `EOD-`. Each route does nothing but call its project and write what it answers, as "Routes and wire shapes" says. No route makes an account dormant for EOD, names a date on which an account is to become dormant, or writes the date since which an account is unused (PE roadmap, principle 13). `docs/operator-routes.md` gets a row and a `curl` request for the new route, and the changed text of the six, in the commit that adds or changes the route (CH2 R63). This adds to CL5 R22 and CL6 R16, and changes PE1 R21 and PE2 R33. | ADR 0007 points 3, 7 to 9, 26, 28 to 32, 41, 43 to 46 and 48; PE roadmap, section 7, row 6, and principle 13; PE1 R21; CL5 R22; CL6 R16 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **Composing.** Both hosts compose, with `Core.Accounts`, the operation of R10, which is given the read of every product of `Core.Products`, and the reads of R14; and with the ledger, the read of R7 as it now is. Both compose the step list with the five steps of R11. `bank-api` hands the operator frame the table of `Core.Accounts` with its twenty routes. `bank-worker` runs the new step, as EOD runs every step, and serves no route of it. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches a state of an account of the new core. This adds to PE3 R27, PE6 R28, PE4 R26 and CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principle 16; PE3 R27; PE6 R28 | Architecture test (SK1 R7); tests |
| R19 | **Configuration.** No setting is added, and none changes. A dormancy period is reference data of a product, and no setting of a host. The size of a page is code. No health check is added: a step that fails is seen in `core:eod` (PE3 R25), and a date on a balance row that is wrong in `core:books` (R8). | PE roadmap, principle 14; PE3 R25 and R28 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The fixture.** A product of a test's own (PE1 R23) sets no dormancy period, unless the test gives one. So no account of an earlier test becomes dormant by itself, and every figure and every state of the tests of CL and of PE1 to PE4 stands as it was. A date that a fixture closes (PE3 R29) has the dormancy step from PE5 on, with the step list that the hosts compose. `Testing` gives a test nothing else of dormancy: a test that needs a dormant account closes dates until EOD makes it one, or asks for the change as an operator does. No fixture writes the date of R5 or a change of state past the use cases. Two kinds of test write them themselves, each into a fresh database: the tests of what the database refuses (R2), and the tests of the checks of R21. A test that closes a date still asks for a fresh test database. This adds to PE1 R23 and PE3 R29. | ADR 0002 points 27 to 29; ADR 0001 point 46; PE1 R23; PE3 R29; CL5 R24 | Tests |
| R21 | **The checks.** **The check of the subledger** (CL7 R24; CL5 R25) looks for these things more, and fails with a message that names the account when it finds one. A date on a balance row that is not the latest of the opening date of the account, the latest booking date of the lines that name it whose posting has the kind `movement` and reverses none, and the business date of its last change of state to `open`. For an account that was taken on, the day of its take-on record stands in the place of the opening date, here and in what follows ([MG3](mg3-the-load-path-in-the-new-core.md) R18 and R34). A change of state that `eod` asked for, or whose request id begins with `EOD-`, that is not what R9 says: from `open` to `dormant`, asked for by `eod`, under the request id of its business date and its account. One of an account that has no product, or whose product sets no dormancy period. One of an account that was not due on its business date, by the records: the latest of its opening date, the booking date of its last use up to that date, and the date of its last opening before the change, plus the period, is after that date. One whose stated reason is not that date and that period, in the words of R9. And, when the record of the runs has a business date for which the dormancy step ended: an account that is `open`, has a dormancy date, and whose dormancy date is not after the latest such business date. It still reads the tables itself, as the module login, in its one `SNAPSHOT` transaction, and not through the code that it checks: it adds the days with a calculation of its own. **The check of the runs** (PE3 R30) fails for one thing more, with a message that names the business date and the step: the dormancy step ended for a business date with a count that is not the number of the changes of state of that date that `eod` asked for. Every test that posts to an account, changes a state or closes a business date runs the first, as before, and every test that makes a run runs both. This adds to CL7 R24, CL5 R25 and PE3 R30. | PE roadmap, principles 7 and 12; ADR 0002 point 40; CL7 R24; CL5 R25; PE3 R30 | Tests |
| R22 | **Two months from a seed, with dormancy, and what the step costs.** The test of two months from a seed (PE6 R32; PE4 R30) gets a product with a dormancy period of 7 for some of its accounts, and draws two things more: a change of a dormant account to `open`, and a credit of a dormant account. It keeps, by a calculation of its own that shares no code with the bank's, the state of each account and the date since which it is unused. It holds every answer to that: a debit of an account that its calculation has as dormant is refused, `accountDormant`, and every other posting is answered as before. After every close the state of each account, its date and the count of the dormancy step are those of the calculation. The figures of interest and of tax stand: a dormant account earns as an open one. When PE5 has landed, these are measured once, on a developer's machine, and written into row 29 of section 7 of the PE roadmap: how long the dormancy step and the proof step take on a local bank, against what the proof step took before PE5; how long the dormancy step takes with 10,000 accounts of which none is due; and how long with 10,000 accounts that are all due, which a test of `Core.Accounts.Tests` opens under a product with a period of 1. | PE roadmap, closing demo, step 13, section 7, rows 29 and 31, and principles 6 and 11; PE6 R32; PE4 R30 | By hand; tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The local run.** The AppHost changes nothing, and the local bank's chart gets no GL account. Three of the five products of PE1 R25 are opened with a dormancy period of 365: `SNZD`, `SUSD` and `TNZD`. It is the bank's own choice, since no law sets one. It is a year but for the day of a leap year, a figure that is checked in the head, and one request for many dates reaches it (PE3 R17). The two corporate products, `CNZD` and `CUSD`, set none: an account that a corporate customer's systems pay from is not set aside because it was quiet. What a payment instruction is told when its account is dormant is MG1's to say, and with no period no first consumer meets that by the bank's own doing. The legacy bank tracks no dormancy for any product (LG2 R8), and nothing under `legacy/` changes. A local bank whose database was made before PE5 gets the two columns when the scripts are applied. Its products set no period, so none of its accounts becomes dormant by itself. The date of each of its balance rows is from its opening and its changes of state alone (R1): for an account that was used, the comparison says `unusedSince`, and `core:books` is `degraded` after the next proof run. A reset, and the requests of the guide, give a bank whose products set their periods and whose books agree. In the closing demo an account of steps 2 to 7 that nobody uses during the year of step 8 becomes dormant in that year: its interest and its tax are what they would have been (R9), and step 11 reads it. | PE roadmap, section 7, rows 11 and 29, and closing demo, steps 1 and 11; LG2 R8; PE1 R25; PE4 R31 | By hand |
| R24 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says which products of a local bank set a dormancy period, and that a database from before PE5 is reset. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: the products as they now are, the dormancy date of an account, a close that makes an account dormant, its changes of state, a credit that leaves it dormant, and an operator who makes it open again; and "Three accounts, by hand". Its sentence that nothing makes an account dormant by itself is changed. `docs/operator-routes.md` gets what R17 says. The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 7, row 6, and section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **Who sent a credit.** A credit from another person keeps an open account from becoming dormant, as one from the customer does. The law's own test would not count it.
- **A customer's contact that is no posting.** A customer who asks for a balance, signs in or writes to the bank has not used the account. Nothing but an operator's change of state records such a contact, and only for an account that is dormant: an operator cannot move the date of an open account.
- **The other accounts of the customer.** The rule is by account. A customer who uses one account every day has another one made dormant. The law's test is by owner.
- **A reversal of a use.** A use that was reversed still counts: the date since which the account is unused does not move back. The comparison and the check count it too.
- **A use from before PE5**, in a local database that was not reset (R23).
- **An account that is frozen for all activity.** No customer can use it, and it becomes dormant like any other. When the account freeze is lifted, an operator makes it open.
- **An account that is due and has money on hold.** It is made dormant, and the hold stays in place.
- **An account that was opened and never used.** It becomes dormant by its opening date, with a balance of zero. Nothing closes it.
- **A period that was chosen wrongly.** It never changes. The accounts of the product stay under it: an account does not change its product (PE1 R16).
- **A product with a period of a few days.** The rule takes it. A debit of such an account is refused soon after the customer stopped using it.
- **What a dormant account of a corporate customer does to a payment.** No corporate product of the local bank sets a period. An operator still makes such an account dormant by hand, and a product of another bank may set one. A payment instruction is then rejected with the reason of a blocked account, `AC06` ([MG1](mg1-the-new-core-as-the-second-backend.md) R23).
- **How long an account has been dormant.** It is read from its changes of state. Nothing counts the years, and nothing happens after five of them (R13).
- **A notice to the customer.** Nothing tells a customer that an account is about to become dormant, or has.
- **A business date that closed with no dormancy step.** Only a date from before PE5, and a date that a test closed with a step list of its own, has none. An account that was due on such a date is made dormant in the next close that has the step (R6).
- **Whether a change to `open` was right.** An operator who makes a dormant account open is believed. The stated reason says why, and nothing reads it.
- **A read while the step is at work.** An account of a page that has not come yet is still `open`. Each page is one transaction, so no reader finds a change of state without its balance row (PE3 R23).

## Domain types

### In `Core.Accounts`

In the namespace of the domain code of `Core.Accounts`, beside the types of CL5. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). The dormancy period is a public type of the domain code of `Core.Products`.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The balance of an account | The kept balance, the last line number, the amount on hold, the state, the account freeze in place, and the date since which the account is unused | R5: the date after a use, which is the booking date; the date after a change to `open`, which is the business date; and for a new account the opening date. It throws for a date that is before the one that it holds. |
| The dormancy date | The date since which an account is unused, and a dormancy period or none | R6: that date plus the period in days, or none. |
| Whether an account is due | A state, a dormancy date or none, and a business date | R6: yes when the state is `open` and the business date is not before the dormancy date. |
| The request id of EOD's change | A business date and an `AccountId` | R9: `EOD-DOR-`, the date, a hyphen and the id. It throws for an id of more than 16 digits. |
| The stated reason of EOD's change | The date since which the account is unused, and a dormancy period | R9: `Unused since 2026-11-01, for 365 business dates.` |
| Whether a request id is EOD's | A request id | R12: yes when it begins with `EOD-`. |
| The date by the records | An opening date, a last movement date or none, and the date of the last change to `open` or none | R8: the latest of them. |
| Which words hold | What a balance row says and what the records say (CL6 R8), with the two dates | R8: `unusedSince` when the two dates differ, after the eight words of CL6 R8. |

The operation of R10 and the reads of R14 reach the database and are not domain code: each is tested against a database (ADR 0001 point 15). Their answers are public types of `Core.Accounts`.

### In `Core.Products`, `Core.Ledger` and `Core.Eod`

| Type or calculation | Changes |
|---|---|
| A dormancy period, of `Core.Products` | New (R4): a whole number from 1 to 9,999. It writes itself as digits. |
| The content of a product | It has a dormancy period, or none (R4). |
| The total of an account, of `Core.Ledger` | It has the last movement date, or none (R7). |
| The step list, of `Core.Eod` | It has the step `makeDormant`, fourth of five (R11). |

## Tables

All text is matched exactly, in the binary collation. No column has a default. A business date is a `date`.

### `core.Product`, changed

The table of PE1, PE2 and PE4 gets one column and one check. No other column changes.

| Column | Type | Null | Holds |
|---|---|---|---|
| `DormancyPeriodDays` | `int` | Yes | The dormancy period of the product, in business dates (R4). Empty when the product sets none. From 1 to 9,999: `CK_Product_DormancyPeriodDays`. |

### `core.AccountBalance`, changed

The table of CL7 and CL5 gets one column. Its other columns, its key and its rights are as they were.

| Column | Type | Null | Holds |
|---|---|---|---|
| `UnusedSince` | `date` | No | The business date since which the account is unused (R5). |

No index is added. The operation of R10 reads the accounts by their ids, as the accrual does, and decides in code which are due (ADR 0002 point 23). The changes of state of an account are found by `IX_AccountStateChange_AccountId`, and those of EOD for a business date by `UQ_AccountStateChange_RequestId`, whose order has them together.

### `core.AccountStateChange`, unchanged

EOD's change of state is a row of the table of CL5, with no column more: `FromState` is `open`, `ToState` is `dormant`, `ChangedBy` is `eod`, and `Reason` and `RequestId` are those of R9.

### The scripts

`0029_product_dormancy_period.sql`:

```sql
-- owner: Core.Products
-- The dormancy period of a product (PE5): the number of business dates after which an account under it that no
-- customer has used becomes dormant. A product may set none, and one that was opened before the rule has none.

ALTER TABLE core.Product ADD
    DormancyPeriodDays int NULL,
    CONSTRAINT CK_Product_DormancyPeriodDays CHECK (
        DormancyPeriodDays IS NULL OR (DormancyPeriodDays >= 1 AND DormancyPeriodDays <= 9999));
```

`0030_account_unused_since.sql`:

```sql
-- owner: Core.Accounts
-- The business date since which no customer has used an account (PE5), on its balance row: the latest of its
-- opening date, the booking date of its last credit, debit or transfer, and the business date on which it was
-- last made open again. A row that is there gets the latest of the two dates that this project holds: a credit,
-- a debit or a transfer from before this script is not in it.

ALTER TABLE core.AccountBalance ADD UnusedSince date NULL;

GO

UPDATE core.AccountBalance
SET UnusedSince = (
    SELECT MAX(since.SinceDate)
    FROM (
        SELECT account.OpenedOn AS SinceDate
        FROM core.Account AS account
        WHERE account.AccountId = AccountBalance.AccountId
        UNION ALL
        SELECT change.ChangedOn
        FROM core.AccountStateChange AS change
        WHERE change.AccountId = AccountBalance.AccountId AND change.ToState = N'open'
    ) AS since);

GO

ALTER TABLE core.AccountBalance ALTER COLUMN UnusedSince date NOT NULL;
```

The second script has three batches: SQL Server does not know a column in the batch that adds it. The three and the journal row are one transaction (SK2 R13). The second names the table that it fills with its schema, as the script tests ask of every name (SK2 R34): the script of the trial ("What was found while this spec was written") named it by an alias there, and gave the same three dates. No table of the ledger changes, and none of `Core.Eod`: a step name is a word in a column that is wide enough (PE3, "Tables").

## Routes and wire shapes

PE5 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds no health check and no field of one.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date is `yyyy-MM-dd`, an instant is written as ADR 0006 point 54 writes one, an id is a string of digits, and a count is a JSON number. **A dormancy period** is a JSON number, whole, from 1 to 9999.

**The changes of state of an account.**

```
GET /operator/core/accounts/99-0001-0500007-000/state-changes/0
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0500007-000",
  "stateChanges": [
    {
      "accountStateChangeId": "1",
      "fromAccountState": "open",
      "accountState": "dormant",
      "reason": "Unused since 2026-11-01, for 365 business dates.",
      "changedDate": "2027-11-01",
      "changedBy": "eod",
      "changedDateTime": "2026-12-26T09:14:02Z"
    },
    {
      "accountStateChangeId": "3",
      "fromAccountState": "dormant",
      "accountState": "open",
      "reason": "The customer came to the branch with a passport",
      "changedDate": "2027-11-02",
      "changedBy": "local",
      "changedDateTime": "2026-12-26T09:20:40Z"
    }
  ],
  "more": false
}
```

| Field | Holds |
|---|---|
| The last part of the path | The id of a change of state, as digits: the read gives the changes of the account with a higher id. `0` reads from the first. |
| `stateChanges` | Always there, and empty for an account whose state never changed. In the order of the ids, 100 at most. The ids of one account rise, and may have gaps. |
| `fromAccountState`, `accountState` | The state that the account left, and the state that it went to: `open`, `dormant` or `closed`. |
| `reason` | The stated reason. For a change by EOD it is the text of R9. |
| `changedDate`, `changedBy`, `changedDateTime` | The business date of the change, who asked, and the system time. `changedBy` is `eod` for a change that EOD made. |
| `more` | `true` when the account has changes after the last one that is given. |

| The read answers | The route answers |
|---|---|
| The changes | `200`, as above |
| Unknown account | `200`, `{ "outcome": "unknownAccount" }` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Opening a product, changed** (PE1, "Routes and wire shapes"). The request has one field more, which may be left out:

```json
{ "productCode": "SNZD", "name": "Savings account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "dormancyPeriodDays": 365, "tiers": [ … ] }
```

| Field | Holds |
|---|---|
| `dormancyPeriodDays` | A dormancy period that may be left out, for a product that pays interest and for one that pays none. Left out, the product sets none. |

The answer `openOtherwise` has `dormancyPeriodDays` when the product of that code sets a period. `GET /operator/core/products` and `GET /operator/core/products/{productCode}` write `dormancyPeriodDays` after `dayCount`, for a product that sets one, and leave it out otherwise.

**Reading an account, changed** (CL5, "Routes and wire shapes"). The answer has two fields more, after `accountState`:

```json
{ "accountState": "open", "unusedSinceDate": "2026-11-01", "dormancyDate": "2027-11-01" }
```

| Field | Holds |
|---|---|
| `unusedSinceDate` | Always there: the business date since which the account is unused. |
| `dormancyDate` | Only for an account that is `open` and whose product sets a dormancy period: the business date in whose close the account becomes dormant, when it is not used before. It may be a date that has passed, for an account that the next close makes dormant. Left out otherwise. |

**Changing the state of an account, changed.** A `requestId` that begins with `EOD-` is answered `400`, `invalidRequest`, with a `detail` that names the field. Nothing else of the route changes: a change to `open` is answered as before, and the account then reads a new `unusedSinceDate`.

**The comparison of the subledger with the GL, changed** (CL6, "Routes and wire shapes"). `differences` may hold `unusedSince`, as its last word. An account of `accounts` that has a balance row has two fields more, after `holdsInPlace`: `unusedSinceDate`, from the balance row, and `recordsUnusedSinceDate`, the latest of the three dates of the records.

## Test list

Tests are in these projects.

- `Core.Accounts.Tests`: the domain code, with no database; the date since which an account is unused, the comparison, the operation of R10 and the reads, each against a fresh test database; and the operator routes, with the table of `Core.Accounts` in the operator frame.
- `Core.Products.Tests`: the dormancy period of a product. `Core.Ledger.Tests`: the last movement date. `Core.Eod.Tests`: the step and the step list. `Core.Interest.Tests`: the route of a change of state, and the two months from a seed.
- `SchemaApplicator.Tests`: the scripts and the models. `Architecture.Tests`: by the tests that are there.
- `Testing.Tests`: the fixture and the checks. `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise: "a core" has the first business date 2026-11-01 in fast-forward, NZD as a ledger currency, and the chart of PE4's test list; "a product with a period of" a number is a product of the test's own that pays no interest and sets that dormancy period; "an account" is opened on the first business date under such a product, by a customer of the fixture; and every test that posts, changes a state or closes a date ends with the checks of R21.

### R1 to R3 The scripts, the rights and the models

In `SchemaApplicator.Tests`: the carried set builds a database and changes nothing when it is applied again. The models of `ProductsDbContext` and of `AccountsDbContext` agree with the database. A database with the scripts `0001` to `0028`, into which the test wrote the three accounts of "What was found while this spec was written", gets the three dates that are listed there when the two scripts are applied.

In `Core.Products.Tests` and `Core.Accounts.Tests`, as `mybank_core`, on a fresh database: the inserts, the updates and the refusals that "What was found while this spec was written" lists, each with its error number.

### R4 The dormancy period of a product

- A product is opened with a period of 365, and the read of it and of every product give 365. One that is opened with none is read with none.
- A product that pays interest and one that pays none are each opened with a period.
- The same request again answers already open. With a period of 366, and with none, it answers open otherwise, with the period that the product holds.
- A dormancy period: 1, 365 and 9,999 are periods; 0, -1 and 10,000 are none, and the type throws.
- **A product of before PE5.** A row that the test writes with no period is read with none. A request under its code with a period answers open otherwise.
- `POST /operator/core/products` with `dormancyPeriodDays` answers `opened`; with `0`, with `10000`, with `1.5` and with `"365"` it answers `400`.

### R5 A use, and the date since which an account is unused

- **A new account** is unused since its opening date.
- **A credit, a debit and a transfer.** After closes up to 2026-11-05, a credit of the account: unused since 2026-11-05. After a close, a debit: 2026-11-06. After a close, a transfer to a second account: both are unused since 2026-11-07.
- **By the booking date.** A credit on 2026-11-10 with the value date 2026-11-03 gives 2026-11-10.
- **What is no use.** After each of these, on a later business date, the date has not moved: a reversal of the credit; a hold and its release; an account freeze and its lifting; a change to `dormant`; a debit that is refused, `insufficientFunds`; a credit that is sent again under its reference, and is answered already posted; a GL posting; and the reads of the account.
- **An interest payment and its tax.** An account under a product that pays interest is credited on 2026-11-01. After the close of 2026-12-01 it has an interest payment and a withholding, and is unused since 2026-11-01.
- **Open again.** An account that an operator made dormant on 2026-11-03 is made open on 2026-11-09: unused since 2026-11-09.
- **A use of a dormant account.** A credit of a dormant account on 2026-11-12 is posted: unused since 2026-11-12, and still dormant.
- **Unused since a later date.** The test writes a date after the business date on the balance row. A credit, a debit and a transfer from it and to it are refused, `unusedSinceLaterDate`, with the account number and that date, and write nothing, and so is a change of the account to `open`. A posting that was made before is answered already posted, and a reversal is posted. A debit of more than the account holds is refused `insufficientFunds`. On that date the credit is posted.
- **Two at once.** A credit and a debit of one account, begun together on one date: both are posted, and the date is that date.
- Domain code: the balance after a use on an earlier date than the one that it holds throws.

### R6 The dormancy date, and when an account is due

Domain code, with no database:

- Each row of the table "The dormancy date, by hand" gives its dormancy date.
- **Due.** An open account with the dormancy date 2027-11-01 is not due on 2027-10-31, and is due on 2027-11-01, on 2027-11-02 and on 2030-01-01. A dormant one and a closed one are not due on any of them. An account with no dormancy date is not due on any date.
- The request id of EOD's change for 2027-11-01 and the account id 17 is `EOD-DOR-2027-11-01-17`. An account id of 16 digits gives 35 characters, and one of 17 throws. The stated reason for 2026-11-01 and 365 is `Unused since 2026-11-01, for 365 business dates.`, under a culture whose dates are written otherwise too.
- `EOD-DOR-2027-11-01-17` and `EOD-PROOF-2027-11-01` are EOD's. `eod-1`, `2026-EOD-1` and `EOD` are not.

### R7, R8 The last movement date, and the comparison

In `Core.Ledger.Tests`:

- An account with a credit booked on 2026-11-03, an interest payment booked on 2026-12-01 and a reversal of the credit booked on 2026-12-05 has the last movement date 2026-11-03. One with an interest payment alone has none. The sums, the number of lines and the highest line number of each entry are what they were.

In `Core.Accounts.Tests`:

- **The comparison agrees** after the tests of R5, on their database.
- **It finds a date that is wrong.** After the test writes another date on a balance row, as the owner login: that account differs by `unusedSince` alone, with both dates; its GL account agrees; and the comparison as a whole does not agree. A proof run then records `differ`, with one account that differs, and `core:books` is `degraded`.
- Domain code: the date by the records is the latest of the three, with one, with two and with all of them. With the words of CL6 R8 that hold too, `unusedSince` is the last.

### R9 to R11 Making dormant

In `Core.Accounts.Tests`, with a product with a period of 3 and with the operation called while the date is closing, by a run with a step list of the test's own:

- **Made dormant on its dormancy date.** An account that is credited on 2026-11-01 is `open` after the closes of 2026-11-01, 2026-11-02 and 2026-11-03, and `dormant` after the close of 2026-11-04. It has one change of state: from `open` to `dormant`, on 2026-11-04, by `eod`, under `EOD-DOR-2026-11-04-` and its account id, with the stated reason `Unused since 2026-11-01, for 3 business dates.` Its balance, its last line number and its date have not moved, and no posting was made.
- **A use on the dormancy date.** The same account, debited on 2026-11-04 before the close: it is `open` after that close, and `dormant` after the close of 2026-11-07.
- **Never used.** An account that was opened on 2026-11-02 and never used is dormant after the close of 2026-11-05.
- **What is passed over.** After the close of 2026-11-04: an account under a product with no period is `open`; one that an operator made dormant on 2026-11-02 has one change of state, the operator's; and one that was closed has no change by EOD.
- **What does not stand in the way.** An account with money on hold, one with an account freeze that blocks all activity, one with a balance of zero and one with a balance below zero, by a reversal, are each made dormant on their dormancy date. The hold and the account freeze are in place afterwards.
- **A dormant account.** After the close that made it dormant: a debit and a hold are refused, `accountDormant`; a credit is posted; and a reversal is taken.
- **It earns.** An account under a product that pays interest and has a period of 3 is credited on 2026-11-01. It has an accrual for each date up to 2026-11-30, and after the close of 2026-12-01 an interest payment and a withholding, though it is dormant since the close of 2026-11-04.
- **The count.** With five accounts of which three are due, the operation answers made dormant, with 3. Run again for the same date, it answers 3, and no account has a second change.
- **Pages, and a stop at every place.** With a page of 2 and five accounts that are due: the operation is stopped before each page and cut off inside each, after the change of state and after the balance row. After each stop the accounts of the pages that committed are dormant, with one change each, and the others are open, with none. Run again, each is dormant, with one change.
- **Two at once.** Two runs of the operation for one date, begun together: each account has one change of state.
- **With a bank posting at the same moment.** A page of the operation and a bank posting to one of its accounts, begun together: the account is dormant, and its kept balance has moved by the bank posting.
- **Not closing.** For a date that is open, for one that has closed and for one that has not come, the operation answers not closing, with the reason, and writes nothing.
- **Stopped** when the stop is signalled before the first page, and nothing is written.
- **Late.** A date is closed with a step list that has no dormancy step, and the account is due on it. The close of the next date makes it dormant, on that next date.
- **No product sets a period.** The operation answers made dormant, with 0.

In `Core.Eod.Tests`:

- The step list of the bank is `payInterest`, `accrueInterest`, `adjustInterest`, `makeDormant`, `proveBooks`. The read of a run of a date with one account that was due gives five steps, `makeDormant` with the count 1, begun after `adjustInterest` and before `proveBooks`.
- The step answers not ended when the operation is stopped or is told "try again later", and throws when it is told not closing.
- The proof run of a date on which accounts were made dormant says `agree`.

### R12 Open again, and dormant by hand

- **Open again.** An account that EOD made dormant in the close of 2026-11-04 is made open by an operator on 2026-11-06: changed, with `dormant` and `open`. It is unused since 2026-11-06, its dormancy date is 2026-11-09, and it is `open` after the closes of 2026-11-06 to 2026-11-08 and `dormant` after that of 2026-11-09, with three changes of state.
- **A credit does not open it.** A dormant account that is credited is dormant after the credit, and after the next close.
- **By hand.** An operator makes an account under a product with no period dormant, and one that is not due. Each is opened again by an operator.
- **Closed.** An account that EOD made dormant, with a balance of zero and no accrued interest, is closed by an operator: changed, with `dormant` and `closed`.
- `POST /operator/core/account-state-changes` with the request id `EOD-DOR-2026-11-04-1`, and with `EOD-1`, answers `400`, with a `detail` that names `requestId`, and writes nothing. With `eod-1` it answers `changed`.

### R14 Reads

- The read of an account gives the date since which it is unused. For an open account under a product with a period of 365, opened on 2026-11-01, it gives the dormancy date 2027-11-01. For a dormant one, a closed one, one under a product with no period and one with no product it gives none.
- **A dormancy date that has passed.** An account that is due and whose date has not closed yet reads a dormancy date that is not after the business date.
- The page and the list of the accounts with their products give the date of each account.
- **The changes of state.** The account of "Open again" reads three changes, in the order of their ids, each with its two states, its stated reason, its date and who asked: `eod`, the operator, `eod`. Read after the first id, it gives two. An account whose state never changed gives none. Unknown account for a number that no account has.
- **Pages.** With 130 changes of one account, the changes after 0 are 100, with more, and those after the hundredth are 30, with no more.

### R15, R16 Locks, logs and counters

- A page of the operation, held open by the test after its step 4, holds up a bank posting to an account that it makes dormant, and holds up none to an account that it passed over. A finish of the close waits for it.
- The entry of R16 is logged once for a date, with the date and the number, also when the operation was run again. No entry of the operation holds an account number. The counter moves by the number of accounts that were made dormant, and by nothing when the operation is run again.

### R17 The operator routes

In `Core.Accounts.Tests`, with the table of `Core.Accounts` in the operator frame:

- The new route answers as "Routes and wire shapes" says: `found`, with `more`, and `unknownAccount`.
- `GET /operator/core/accounts/{accountNumber}` writes `unusedSinceDate`, and `dormancyDate` when the account has one. `GET /operator/core/subledger-comparison` writes the two dates of an account that differs, and the word `unusedSince`.
- `400`: an account number outside its form; `-1`, `01` and `abc` as the id of a change of state.
- With no good credential the new route answers `401`.
- The test of the tables (CH2 R61) passes: the new route is under `/operator/core/` and has its row in `docs/operator-routes.md`. The table of `Core.Accounts` has twenty routes.
- No route of any table of the new core has a field that names the date since which an account is unused, or a date on which an account is to become dormant, in a request: read from the tables.

### R18, R19 The hosts

In `Hosts.Tests`:

- **End to end, in fast-forward.** The first business date 2026-11-01 is set at the operator listener of `bank-api`, with the chart and a product with a period of 3. A customer gets two accounts, each credited on that date, and the second is debited on 2026-11-03. A close of 2026-11-04 is asked for. The first account reads `dormant`, and its changes of state read one, by `eod`, on 2026-11-04. The second reads `open`, with the dormancy date 2026-11-06. The run of 2026-11-04 reads five steps, `makeDormant` with the count 1. A debit of the first account answers `refused`, `accountDormant`. A change to `open` answers `changed`, the account reads the dormancy date 2026-11-08, and the debit is then posted. The last proof run reads `agree`.
- `bank-api` serves the route of R17, and at the contract's address its path answers `404` with no body.
- `/health` of each host has the checks that it had, in their order.

In `Contract.Tests`: every contract test passes as it did. In `Architecture.Tests`, by the tests that are there: the code of `Core.Accounts` keeps SK4 and CH2 R14 and R15, with the operation in it.

### R20 to R22 The fixture, the checks, and two months from a seed

In `Testing.Tests`:

- A product of the fixture sets no dormancy period. One that a test asks for with a period of 3 sets it, and an account under it is dormant after the fixture has closed four dates.
- **The check of the subledger finds what is wrong.** On databases whose rows the test wrote itself, as the owner login: for each thing that R21 lists of it, one database that has it. Each fails the check, with a message that names the account.
- **The check of the runs finds a count that is wrong**, on a database whose record the test wrote.
- **The checks pass** on a database with an account that EOD made dormant, an operator made open, and EOD made dormant again; and on one with a date that was closed with no dormancy step, on which an account was due.

In `Core.Interest.Tests`: the two months of R22. In `Core.Accounts.Tests`: the two tests of 10,000 accounts of R22, which hold the count of the step and no figure of time.

### R23, R24

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running:

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The first business date `2026-11-01` is set in fast-forward. The chart of PE4 R31 is made, and the five products of PE1 R25: `SNZD`, `SUSD` and `TNZD` with `dormancyPeriodDays` `365`, and `CNZD` and `CUSD` with none. `SNZD` reads `365`. A sixth product with a period of `0` is answered `400`.
2. A customer is opened, with three accounts under `SNZD` and one under `CNZD`. The first, the second and the fourth are each credited 1,000.00. The first reads `unusedSinceDate` `2026-11-01` and `dormancyDate` `2027-11-01`. The fourth reads no `dormancyDate`.
3. A close of `2026-11-19` is asked for. On `2026-11-20` the second account is debited 100.00, and reads `dormancyDate` `2027-11-20`.
4. One request asks for the close of `2027-10-31`. The first account reads eleven interest payments, and `unusedSinceDate` `2026-11-01`, as before. It is `open`.
5. A close of `2027-11-01` is asked for. The run reads five steps, `makeDormant` with the count 2. The first and the third account read `dormant`, each with one change of state, by `eod`, with the stated reason `Unused since 2026-11-01, for 365 business dates.` The second and the fourth read `open`. The first account reads twelve interest payments.
6. On `2027-11-02` a debit of the first account answers `refused`, `accountDormant`. A credit of 50.00 is posted, and the account reads `dormant` and `unusedSinceDate` `2027-11-02`. An operator makes it open: it reads `dormancyDate` `2028-11-01`, and the debit is posted.
7. A change of state with the request id `EOD-DOR-2027-11-02-2` is answered `400`.
8. A close of `2027-11-20` is asked for. The run of `2027-11-20` reads `makeDormant` with the count 1, and the second account reads `dormant`. The fourth is `open`.
9. The comparison of the subledger with the GL reads `agrees` `true`, and so does the last proof run. The log of `bank-worker` has no entry of level `Error`.
10. What R22 asks for is measured, and the figures are written into the roadmap.
11. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The dormancy period of a product** (R1 for `0029`, R3 for it, R4, and R17 for the three routes of products). The fixture's product can be given a period (R20). Red, then green.
2. **The date since which an account is unused** (R1 for `0030`, R2, R3, R5, and R14 and R17 for the date in the read of an account and in the reads of many). The red commit has the script, the model, and an opening that writes the opening date: the tests of a use and of an opening again fail, because nothing moves the date. The green commit has the account postings and the change of state write it.
3. **The last movement date** (R7). Red, then green.
4. **The comparison holds the date to the records** (R8, and R17 for its route). Red, then green.
5. **The checks know dormancy** (R21). The red commit has the tests of `Testing.Tests`, of which those with rows that are wrong fail, because the checks do not read the date, the periods or EOD's changes. From here on no step lands code that the checks do not follow.
6. **The dormancy date, when an account is due, and what EOD's change holds** (R6, the domain code of R9 and R12, and R14 and R17 for the dormancy date in the read of an account). Red, then green.
7. **A request id of EOD's is refused from an operator** (R12, R17). Red, then green.
8. **The changes of state of an account** (R14, R17). The green commit also has `bank-api` serve the route. Red, then green.
9. **Making dormant the accounts of a business date** (R9, R10, with R15 and R16 for it). Red, then green. Nothing calls the operation yet but its tests.
10. **The dormancy step** (R11). The step list gets `makeDormant`, and both hosts compose the list with what the step calls (R18). From here on a date that the fixture closes has its dormancy step (R20). Red, then green.
11. **The hosts** (R18, R19). The tests of `Hosts.Tests`, which pass when they are written, if step 8 and step 10 composed what they say: they add no behaviour.
12. **Two months from a seed, with dormancy, and 10,000 accounts** (R22). The tests, which pass when they are written: they add no behaviour, and are held to the rules before them.
13. **Wiring: how to work** (R22 to R24). The guides, the eleven steps shown by hand, and the figures of R22.

Packages used: none that the projects do not have.

PE5 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Dormancy period", "Use of an account" and "Dormancy date". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 7, row 29: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | ADR 0008 points 36 and 40: the date since which an account is unused, on the balance row, and that the comparison holds it to the records. ADR 0001 points 20 and 22: the rule of dormancy in `Core.Accounts`, and the last movement date in the ledger's read. ADR 0003 point 3: the dormancy period, as the first period of the bank's business that a product sets, counted in business dates. |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../README.md](../README.md) | Section 7, row 29, as decided. The tracking table. Section 3, the closing demo, step 11: the period of the local bank's products. "Current work". |
| Step 1 | [pe1-products.md](pe1-products.md), [../operator-routes.md](../operator-routes.md) | PE1 R4 to R8, R21, R23 and R25: the dormancy period of a product, and those of the local bank's products. The changed text of the three routes of products. |
| Step 2 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [pe1-products.md](pe1-products.md), [../operator-routes.md](../operator-routes.md) | CL7 R8 and R10, CL5 R5, R17 and R18, and CL2 R12 and R13: the date since which an account is unused, and who writes it. PE1 R18: the date in the reads of many accounts. The changed text of the read of an account. |
| Step 3, step 4 | [cl6-the-subledger-against-the-gl-and-the-trial-balance.md](cl6-the-subledger-against-the-gl-and-the-trial-balance.md), [../operator-routes.md](../operator-routes.md) | CL6 R6 to R8: the last movement date, and the ninth word. The changed text of the route of the comparison. |
| Step 5 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) | CL7 R24, CL5 R25 and PE3 R30: what the checks hold since PE5. |
| Step 7, step 8 | [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL5 R20 and R22, and PE2 R33: the read of the changes of state, the twenty routes, and a request id that is refused. The new route, with its `curl` request, and the changed text of the route of a change of state. CL1 R27: what `bank-api` composes. |
| Step 9, step 10 | [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL5 R16, R21 and "What these rules do not see": who makes an account dormant, and what is logged. PE3 R11, R27 and R29, PE2 R24 and PE6 R15 and R28: the five steps, what the hosts compose, and what a date of the fixture has. CL1 R27: the same. |
| Step 13 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md), [lg2-reference-data.md](lg2-reference-data.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | What R24 lists. LG2 R8: that the new core's products set a dormancy period where the legacy bank's track none, for MG to cite. Section 7, row 29: the figures of R22. |
| When PE5 lands | [../glossary.md](../glossary.md) | The rows "Dormant account", "Account state", "Balance row", "Product", "Reference data", "Request id", "Stated reason", "EOD step", "Proof run", "Dormancy period", "Use of an account" and "Dormancy date", as built. |
| When PE5 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. |
