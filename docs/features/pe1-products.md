---
title: "PE1: Products"
status: accepted
language: en
created: 2026-12-25
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/pe-products-and-eod.md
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
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/lg2-reference-data.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
---

# PE1: Products

The first item of the [PE roadmap](../roadmaps/pe-products-and-eod.md). It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 13 to 22 for the core projects, their one direction and the transaction that they share; on [ADR 0002](../adr/0002-database-and-schema-management.md) for schema scripts, keys, rights and locks; on [ADR 0003](../adr/0003-clock-and-business-date.md) points 3, 15 and 33 for what counts in business dates and when the core takes business; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 5, 10, 14 and 21 for the one currency of a product and for what a rate is in code and in a column; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written and what makes a repeat harmless; on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) point 3 for the GL account that an account stands under; on [CL1](cl1-business-date-and-clock.md) for the business date, taking it and the module transaction; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the chart, and for a use case that is harmless to repeat by what it asks for; and on [CL2](cl2-customers-and-accounts.md) for customers and accounts, whose opening it changes. From [LG2](lg2-reference-data.md) it takes the legacy bank's four products, so that the two banks map product for product.

This spec is `accepted` since 2026-12-25. It was written on the same day, before PE opened, as the CL1 spec was written before CL opened (PE roadmap, section 7, row 1).

## Summary

PE1 gives the new core its products. After it an operator makes a product, with the GL account that its accounts stand under, whether it pays interest and, if it does, by which day count and at which rates. Rates can be changed from a business date that has not come, and what held on a past date never changes. An account is opened under a product, and runs under it for good. Nothing earns interest yet: PE1 holds the parameters, and PE2 is the first item that reads them.

It adds:

- the first core project of this roadmap, `Core.Products`, below `Core.Accounts`, with its test project, its row in the table of ADR 0001 point 5 and in the architecture test;
- two schema scripts. One is the first of `Core.Products`, with three tables: the products, their rate sets, and the tiers of each rate set. The module login can update and delete none of them. The other is `Core.Accounts`', and gives an account a column for its product;
- in `Core.Products`: the product code, the annual rate, a rate set with its tiers and the parts of a balance that lie in them, which rate set holds on a date, the day count with actual/365 as the first; the use cases that open a product and change its rates; and the reads of a product, of every product, and of the rates that hold on a business date;
- in `Core.Accounts`: an account that is opened under a product, in place of a GL account and a currency that the request names; the product in the reads of an account and of a customer; and a read of the accounts with their products, in pages, for the items that work over every account;
- five operator routes under `/operator/core/`, in a table of `Core.Products`' own, and one changed route of `Core.Accounts`;
- in both hosts: `Core.Products` composed, with the day count actual/365. No setting and no health check is added;
- under `tests/`: the test project `Core.Products.Tests`, and in `Testing` a product of a test's own, and the check of the products.

When PE1 has landed, the repository has these new files and folders:

```
database/schema/
  0020_products.sql
  0021_account_product.sql
src/Core.Products/
tests/Core.Products.Tests/
```

`Core.Products` references `Core.Ledger`, `Primitives` and `Platform`, and uses the ASP.NET Core framework for its logging and for what a host composes of it, as `Core.Accounts` does. It declares no package. `Core.Accounts`, `BankApi`, `BankWorker` and `Testing` reference `Core.Products`. `Core.Ledger` gets no code. Nothing of `Platform` or of `Primitives` changes.

It leaves these to later items:

- interest of any kind. `UnroundedAmount` and rounding, the formula of a day's interest, the accrual, the interest payment, and the GL accounts that interest is booked to: PE2. After PE1 an account runs under a product and earns nothing;
- what a back-dated posting does to interest: PE6. Tax, and a customer's tax data: PE4;
- the period after which an account becomes dormant, which is a parameter of a product: PE5, which adds it (PE roadmap, principle 14);
- a product that is withdrawn, so that no more accounts are opened under it: the item that needs one. A product is never closed or removed (R6);
- an account that changes its product, and a rate for one account that is not its product's: not planned (PE roadmap, section 6);
- a calendar of working days: the first activity that does not happen on some days (R15);
- fees, an overdraft, a minimum balance, a term, and a word that says "current" or "savings": not planned. Nothing decides by the name of a product;
- a second day count in the code of `src/`: the item that gives the bank a product that needs one (R14);
- the products of a migrated bank, the product of a migrated account, and what a migrated account's rates were before the new core's first business date: [MG2](mg2-data-profiling-and-the-mapping-spec.md) R25 and R32, and [MG3](mg3-the-load-path-in-the-new-core.md) R14;
- the read of the products of given accounts, by their ids: the item that needs it. PE1 builds the read in pages (R18);
- the new-core adapter, and whether `Backends.NewCore` may reference `Core.Products`: [MG1](mg1-the-new-core-as-the-second-backend.md) R1, which says that it does not.

### The choices the roadmap left

The PE roadmap left rows 7 to 11 of its section 7 to this spec, and proposed row 2. ADR 0003 left it the calendar of working days, ADR 0004 the rates, the tiers and the day count, and ADR 0008 whether an account may change its product.

| Choice | Decided | Rule |
|---|---|---|
| The project, and the direction of its references (row 2) | As the roadmap proposes: `Core.Products`, below accounts. It references `Core.Ledger`, and `Core.Accounts` references it, because an account names its product. No core project above it exists yet. | R1 |
| What names a product | A product code, which the operator who opens the product gives: 1 to 20 capital letters, digits and hyphens, the form of a GL account number. The legacy bank's `shortName`, such as `SNZD`, is one. | R6 |
| What a product holds, and what of it changes | Its code, its name, its currency, the GL account that its accounts stand under, whether it pays interest, and its day count; and since [PE2](pe2-accrual-and-interest-payment.md), [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) and [PE5](pe5-dormancy-and-other-end-of-day-rules.md) its GL accounts of interest, its tax payable and its dormancy period. None of them ever changes, and the database refuses the module login an update. Only the rates change, and each change is a new record. | R3, R6 |
| Under which GL account | The product names it: a liability with a subledger, in the product's currency. Several products may stand under one GL account. The database keeps the product to a GL account of its own currency, by the foreign key that an account has had since CL2. | R4, R6 |
| Whether a request names the currency, when the GL account has one | Yes, as CL2 chose for an account: a product in USD under `2010-NZD` is refused, and is not made in NZD. | R7 |
| Whether a product pays interest | A product says so, for good. One that pays none has no day count and no rate, and a change of its rates is refused. This is not a rate of zero: PE2 makes no accrual for such a product, and no later change can put an interest entry on its accounts. A rate of zero is still a rate, for a product that pays interest (row 8). | R6, R9 |
| What an annual rate is (row 8) | A percentage a year: a decimal from 0 to 100 with at most four decimal places, so 3.65 is 3.65% a year. Not a fraction such as 0.0365: the percentage is what an operator types and what a hand calculation starts from. | R9 |
| One rate, or tiers (row 8) | One form: a rate set has 1 to 10 tiers, each with the amount from which it begins and an annual rate. A product with one rate has one tier, from zero. | R10 |
| The whole balance, or the part inside the tier (row 8) | The part inside the tier. Interest then never falls when a balance rises, whichever way the rates run, and never jumps at an edge. The parts of a balance are a calculation of PE1, in money, with no rounding. | R10 |
| When a change holds (row 8) | From a business date after the core's business date. So what holds on the business date, or on any date before it, never changes. The first rates of a product come with its opening, and hold from the date of the opening. | R11, R12 |
| A change that was typed wrongly, for a date that has not come | It is replaced by a later change for the same date. Both records stay. Without this a wrong rate would have to hold for a day before another could follow it. A change is harmless to repeat by a request id, so that a request that arrives late cannot replace the one that put it right. | R11, R12 |
| The day count (row 9) | actual/365 first, as suggested: one day in 365 for every calendar date, 29 February included, so a leap year pays 366 days. A day count gives whole numbers, the days that a date counts as and the days of a year, and never a day's rate: a calculation multiplies before it divides (ADR 0004 point 21). The product names its day count by a word. The conventions that a core knows are what the hosts compose. | R14 |
| A calendar of working days (row 10) | None, as suggested. | R15 |
| How an account gets a product (row 7) | As suggested: at its opening, and for good. The request names the product in place of the GL account and the currency. The product is a column of the account's row, which is still written once, and a foreign key keeps the account in the currency and under the GL account of its product. | R4, R16, R17 |
| What the accounts of CL get (row 7) | No product. Such an account earns nothing, and no rule of a product applies to it. No schema script gives one a product, and nothing can later: the row of an account is never updated. | R16 |
| Whether an account may change its product (ADR 0008, "What is left open") | No. ADR 0008 point 3 stands. | R16 |
| The local bank's products (row 11) | The four of the legacy bank, by its codes and its names, and `TNZD`, with three tiers. The two savings products have the legacy bank's rates. The two corporate products paid no interest with PE1, where the legacy bank gives them a rate of 0: Fineract wants a rate of every product. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R31) they pay interest, at rates of their own. All stand under `2010-NZD` or `2010-USD`. An operator makes them, by five requests. | R25 |
| The reads that later items need | The rates of every product on a business date, with each product's day count; and the accounts with their products, in pages by the account id. | R13, R18 |
| How the two use cases are made harmless to repeat | Opening a product names a state, "the bank has this product", as opening a GL account does (CL3 R9). Changing the rates asks for an event, and has a request id. | R7, R12 |
| The request id | A type of `Core.Products`' own, in the form of CL2 R7. `Core.Products` is below `Core.Accounts` and cannot use its type. | R12 |

Two of these differ from what the roadmap suggests. Row 8 says of a rate of zero that "the corporate products have it": with PE1 they paid no interest and had no rate, and since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R31) they pay interest, at rates above zero. And row 8 has one record for a date: here a later record for the same date replaces an earlier one.

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-25, after the scripts `0001` to `0019`, in a database made for the trial and dropped after it. The parts of a balance below were worked out by hand. The rest was read in the repository.

- **The scripts do what they are there for.** As a member of `core_module`, three products were inserted, two of them under one GL account, and rate sets and tiers of one of them. These were refused with error 547: a product in USD under a GL account in NZD; a product under an asset, written with either answer about a subledger; one under a liability with no subledger, and one under a GL account number that the chart does not have; a product that pays interest with no day count or an empty one, and one that pays none with a day count; a product with an empty code or an empty name; a rate set of a product that pays no interest, written with either answer; a rate set in another currency than its product; a first rate set with a request id, or from another date than the one it was set on; a later rate set with no request id, with an empty one, or from a date that is not after the one it was set on; a tier in another currency than its rate set; a first tier from another amount than zero, and a later tier from zero; a rate above 100 or below zero; and a place of 0 or of 11. A second product with one code, a second rate set with one number and a second tier at one place or from one amount were refused with error 2627, and a second rate set with one request id with error 2601. An `UPDATE` and a `DELETE` of a product, of a rate set and of a tier were refused with error 229.
- **An account is kept to its product.** After the second script an account under a product was inserted, and one with no product. An account in USD under a product in NZD, one under the product and another GL account of the same currency, and one under a product code that no product has were refused with error 547. An `UPDATE` that gave the account with no product a product was refused with error 229: the row of an account has been closed to updates since CL2.
- **The second script applies to a table that has rows.** On a database with two accounts it added the column and the foreign key, the accounts had no product, and the foreign key was trusted.
- **Several rows may have no request id.** The unique index on the request id of a rate set leaves out the rows that have none, so the first rate sets of two products are two rows.
- **Which rate set holds is one statement.** With rate sets 1 from 2026-11-01, 2 and 3 from 2026-12-01, and 4 from 2026-11-20, the last rate set in the order of the date and then of the number, among those that hold from a date or an earlier one, was: none on 2026-10-31; 1 on 2026-11-01 and 2026-11-19; 4 on 2026-11-20 and 2026-11-30; 3 on 2026-12-01 and 2027-06-01.
- **A login that may not update a row may still lock it for an update**, as CL2 found for an account. A `SELECT` with `UPDLOCK` of a product was granted to the member of `core_module`.
- **The database does not keep the order of the tiers.** A fourth tier from 20,000.00 after a third from 50,000.00 was inserted. One piece of code keeps the order (R10), and the check of R24 holds every test to it.
- **The script tests know four owners and one direction.** `Core.Ledger`, `Core.Accounts`, `Channels`, `Payments` and `database` are the owners that a script may name (SK2 R32), and inside `core` the one foreign key that is refused is from a table of `Core.Ledger` to a table of `Core.Accounts` (SK2 R36). A script of `Core.Products` fails the first today, and a foreign key from a table of `Core.Products` to a table of `Core.Accounts` would pass the second. R2 changes both.
- **"The nine projects above the hosts" is written in five places**: SK1 R7, SK4, the glossary's "Business code", the architecture test and the model check of the script tests. With `Core.Products` they are ten (R1).
- **A read of a GL account is on a connection of its own** (CL3 R10), and an opening of an account asks for it outside its transaction (CL2, "What was found"). The read of a product is the same, and for the same reason: nothing of a product's row ever changes, and the foreign key of R4 holds the account to what was read.
- **Opening a GL account answers "try again later" to a repeat too**, while the core is not taking business (CL3 R9, and its code). Opening a product follows it. A change of rates follows the openings of CL2, which answer a repeat whatever the state of the business date.
- **`UnroundedAmount` does not exist** (ADR 0004 point 42 leaves it to PE2). So nothing of PE1 gives a result of a calculation with a rate: a day count gives two whole numbers, and the parts of a balance are money.
- **An id of `IDENTITY` is given before its row commits.** Of two openings of accounts at once, the one with the higher account id may commit first. A read in pages by the account id that runs between the two commits passes over the lower one (R18).
- **The legacy bank's rates give round figures.** 3.65% a year with 365 days is 0.01% a day, 1.825% is 0.005%, and 5.475% is 0.015% (LG2, "The products").

## Rules

The words of CL1, CL3 and CL2 hold here: the business date, taking the business date, taking business, a module transaction, a use case, "try again later", who asks, the chart, a GL account that has a subledger, a request id, a repeat, a refusal, an account that stands under a GL account. Words added below.

- **A product** is the set of parameters that an account runs under (R6). **The product code** names it.
- A product **pays interest**, or pays none, for good (R6).
- **An annual rate** is a percentage a year (R9).
- **A rate set** is the rates of a product from a business date on: one or more **tiers** (R10). It **holds from** that date.
- A rate set **holds on** a date, or is **replaced** and holds on none (R11).
- **A day count** is the convention that says which part of a year a calendar day is (R14).
- **Opening a product** (R7) and **changing the rates** (R12) are the two use cases of `Core.Products` that write.
- An account **runs under** a product (R16). **An account of CL** is one that has no product: it was opened before PE1.

### The project

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **`Core.Products`.** A new project, `src/Core.Products/MyBank.Core.Products.csproj`, in the solution, with the test project `tests/Core.Products.Tests`. It holds the new core's products: their rates, their tiers and the day count, and its tables in the `core` module schema. It may reference `Core.Ledger`, `Primitives` and `Platform`, and no other project. `Core.Accounts` may reference it, beside what it may reference already. So the core projects are, from the bottom: `Core.Ledger`, `Core.Products`, `Core.Accounts`. "Any project above the hosts" means ten rows, with `Core.Products` among them, so both hosts and `Migration` may reference it. The row of `Backends.NewCore` does not change: MG1 says what that project needs. `Core.*` now has three projects, and ADR 0001 point 7 holds for each. The table of ADR 0001 point 5 gets the row by an amendment, in the same change as the table that the architecture test holds. Every check of the architecture test that reads the projects above the hosts reads `Core.Products` too: what its domain code may name, the clock, binary floating point and rounding, and the tables that it names (SK4 R3 to R8; CH2 R14 and R15). The model check of the script tests reads its `DbContext` (CH2 R13). | PE roadmap, section 7, row 2; ADR 0001 points 5, 6, 17, 22 and 44 to 46; SK1 R1, R2 and R7 | Architecture test |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **The two scripts.** `database/schema/0020_products.sql`, owned by `Core.Products`, creates three tables in the module schema `core`: `core.Product`, `core.RateSet` and `core.RateTier`. It inserts no row: no schema script makes a product. `database/schema/0021_account_product.sql`, owned by `Core.Accounts`, adds one column to `core.Account`, `ProductCode`, which may be empty, and one foreign key. It gives no account a product. If another script has taken a number on `master` first, these two take the next free numbers, in this order. The script tests learn the new project. `Core.Products` is an owner that a script may name, and a script of it names objects in `core` only and grants and denies only to `core_module`. Inside `core` a foreign key points from a table of a project to a table of the same project, or of a project that the first may reference by ADR 0001 point 5: from `Core.Products` to `Core.Ledger`, and from `Core.Accounts` to `Core.Products` and to `Core.Ledger`. Every other direction is a failure. This changes SK2 R32, R35 and R36. | ADR 0002 points 14 to 17; ADR 0001 point 17; SK2 R32, R35 and R36 | Script tests (SK2 R31 to R39; CH2 R12) |
| R3 | **Written once, by rights.** The first script denies `UPDATE` and `DELETE` on `core.Product`, on `core.RateSet` and on `core.RateTier` to `core_module`. So the module login can make a product and give it rates, and can never change or remove what it wrote. The row of an account was closed to updates by CL2 R2, and the new column with it: an account's product is written when the account is opened, or never. | ADR 0002 point 13; PE roadmap, principles 4 and 8 | The database; tests |
| R4 | **What the database keeps of products and rates**, beside the rights. There is one product for a product code. A product stands under a GL account that exists, that is in the product's currency, and that has a subledger: one foreign key over the three keeps it, with a check that the product says "has a subledger". A product that pays interest has a day count, and one that pays none has none. The GL accounts of its interest are kept since [PE2](pe2-accrual-and-interest-payment.md) (R6): both or neither, none for a product that pays none, two different ones that exist, in the product's currency and with no subledger. Its tax payable is kept since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R2): none for a product that names no GL accounts of interest, and otherwise none or a third one that exists, in the product's currency and with no subledger. Its dormancy period is kept since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R2): none, or a whole number from 1 to 9,999. A rate set is of a product that exists, that pays interest, and that is in the rate set's currency. There is one rate set for a product and a number, and no number is below 1. The first rate set of a product holds from the date on which it was set, and has no request id. Every later one holds from a later date than the one on which it was set, and has a request id, which no other rate set has. A tier is of a rate set that exists, in the currency of that rate set. There is one tier for a rate set and a place, the places are from 1 to 10, and no two tiers of a rate set begin at one amount. The first tier begins at zero, and no other does. An annual rate is from 0 to 100. An account that has a product is in the product's currency and stands under the product's GL account, by one foreign key over the three. The database does not keep these: that a product that pays interest names GL accounts of interest, that the one is an expense and that the other is a liability ([PE2](pe2-accrual-and-interest-payment.md) R6); that one which is opened after [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) names a tax payable, and that it is a liability ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R2); that a product that pays interest has a first rate set, set on the date on which the product was opened; that the numbers of a product's rate sets have no gap; that a rate set has a tier, that its places run from 1 with no gap, and that the amounts rise with the places; that an amount has no more decimal places than its currency; that a day count is one that the core knows; that a date was the business date; and that an account which is opened after PE1 has a product. Code keeps them (R7, R10, R12, R17), and the check of R24 holds every test to them. | ADR 0004 points 5, 13 and 14; ADR 0008 point 3; ADR 0002 points 13 and 17 | The database; R7 to R17; the check of R24 |
| R5 | **The models.** The `DbContext` of `Core.Products` is `ProductsDbContext`. It maps the three tables of R2, with the three columns that [PE2](pe2-accrual-and-interest-payment.md) added to `core.Product` (R7), the one that [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) added (R3) and the one that [PE5](pe5-dormancy-and-other-end-of-day-rules.md) added (R3), and no other. It is made through `Platform` from `ConnectionStrings:Core`: alone, for a read that needs no transaction, or in a module transaction (CL1 R3). A currency, an amount, a business date and an instant are mapped as CH2 R7 says: the amount from which a tier begins is read back with the currency of its own row. An annual rate is a `decimal`, in a `decimal(7,4)` column. The day count is written as its word, matched exactly. `AccountsDbContext` maps the new column of `core.Account`, and maps no table of `Core.Products`. This adds to CL2 R4. | ADR 0002 points 22 and 24; ADR 0001 point 20; ADR 0004 points 10, 14 and 15; CH2 R6, R7 and R13; CL2 R4 | Script tests (CH2 R13); tests |

### Products

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **A product** holds a product code, a name, a currency, the GL account that its accounts stand under, whether it pays interest, its day count when it pays interest, and since [PE2](pe2-accrual-and-interest-payment.md) (R8) the GL accounts of its interest expense and of its interest payable when it pays interest, and since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R4) that of its tax payable too, since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R4) its dormancy period or none, the business date on which it was opened, the name of who opened it, and the system time. The **product code** is 1 to 20 characters, each a capital letter `A` to `Z`, a digit or a hyphen, matched exactly, and no two products have one. The operator who opens the product gives it. No code reads anything from it: not a currency, and not whether the product pays interest. The name is 1 to 70 characters, none of them a control character, kept as it was given, and nothing decides by it. The currency is that of the GL account, which is a liability with a subledger (CL3 R8). The product names that GL account by its GL account number. Several products may name one GL account, and two products that differ in nothing but their code are two products. A product that **pays interest** has a day count (R14) and, on every date from the one on which it was opened, a rate set that holds (R11). A product that pays none has no day count, no rate set, no GL accounts of interest and no tax payable, ever. **A product of PE1** is one that pays interest and names no GL accounts of interest, because it was opened before [PE2](pe2-accrual-and-interest-payment.md): its accounts earn no interest, and nothing gives it its GL accounts ([PE2](pe2-accrual-and-interest-payment.md) R8). **A product of PE2** is one that names its GL accounts of interest and no tax payable, because it was opened before [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md): the interest of its accounts is paid in full, and nothing gives it a tax payable ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4). The **dormancy period** is the number of business dates after which an account of the product that no customer has used becomes dormant ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R6). A product may set none, whether it pays interest or not, and one that was opened before [PE5](pe5-dormancy-and-other-end-of-day-rules.md) sets none. Nothing of a product changes: not its name, its currency or its GL accounts, not whether it pays interest, not its day count, and not its dormancy period. A product is never closed or removed. What changes of a product is its rates, and each change is a record beside it (R10). A product says nothing else: no fee, no limit, no term, and no word that says whether its accounts are current or savings accounts. | PE roadmap, item PE1 and section 7, rows 7, 8 and 11; glossary, "Product"; ADR 0004 point 5; ADR 0008 point 3; CL3 R8 | The database; tests |
| R7 | **Opening a product.** `Core.Products` has a use case that is given a product code, what the product is to hold (a name, a currency, a GL account number, whether it pays interest, and for one that pays interest a day count, its first tiers and, since [PE2](pe2-accrual-and-interest-payment.md) (R8), its two GL accounts of interest and, since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R4), its tax payable; and for any product, since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R4), a dormancy period or none), and the name of who asks. A request that pays interest and lacks a day count, tiers, either of the two GL accounts or the tax payable, one that pays none and has any of these, one whose tax payable is one of its two GL accounts of interest, and one whose tiers are in another currency than the one it names, is outside its form: it makes no content of a product, and a route refuses it with `invalidRequest` (R21). The use case is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date (CL1 R13), and gives "try again later" when the core is not taking business. (2) It reads the product of the code. When there is one, with this name, this currency, this GL account, the same answer about interest, this day count, these two GL accounts of interest, this tax payable, this dormancy period and, as the tiers of its first rate set, these tiers, the answer is **already open**. When there is one that differs in any of these, the answer is **open otherwise**, with what that product holds and the tiers of its first rate set. (3) It answers **refused**, with the first of these reasons that holds. `unknownDayCount`: the core knows no day count of that word (R14). `unknownGlAccount`: the chart has no GL account of that number. `noSubledger`: that GL account has no subledger, so no account stands under it. `wrongCurrency`, with the currency of the GL account: the request names another. `interestGlAccount`, with a GL account number and what was found of it, `unknown`, `wrongCurrency`, `hasSubledger` or `wrongType`: the interest of the product cannot be booked to that GL account, first of the interest expense and then of the interest payable ([PE2](pe2-accrual-and-interest-payment.md) R8). `taxGlAccount`, with the same two: the tax on the interest of the product cannot be booked to the GL account that it names as its tax payable ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4). Since 2026-12-29 each of these two has one word more, `otherRole`, which is looked for after everything else: the interest payable is the tax payable of another product, or the tax payable is the interest payable of another. A GL account has one of the two roles, whichever product was opened first with it. With both, what the bank owes its customers and what it owes the tax office would be one figure, neither the comparison of interest nor the tax report could agree again, and no product can be changed. So that two openings at once cannot give one GL account both roles, an opening of a product that pays interest takes an application lock of its own before it looks, `MyBank.Core.Products.GlAccountRoles`, in exclusive mode, and holds it to the end of its transaction. The use case asks the ledger for the GL account, by the read of CL3 R10. (4) It writes the product, with the business date of step 1 as the date on which it was opened, and the system time, read once from the `TimeProvider`. For a product that pays interest it writes the first rate set too, with the number 1, the business date as the date from which it holds and on which it was set, no request id, and the tiers of the request. The answer is **opened**. The request names a state, "the bank has this product", so a repeat is harmless by what it asks for, on any later day: the first rate set never changes, whatever has been done to the rates since. Who asks is not content. Of two at once for one code, one writes, and the other is refused by the key, is run once more, and is answered at step 2. A refusal writes nothing. A product that was opened wrongly stays, and the right one is opened under another code. | PE roadmap, item PE1; ADR 0007 points 3, 29 and 31; ADR 0003 points 23 and 33; ADR 0002 point 42; ADR 0001 points 20 and 21; CL1 R13; CL3 R1, R9 and R10 | The database; tests |
| R8 | **Reading products.** The public interface of `Core.Products` has two reads that take no lock and change nothing, and are answered whatever the state of the business date. One gives every product, in the order of the product codes as the binary collation orders them, each with what R6 lists and with no rates. The other is given a product code and gives that product, with what R6 lists and with every rate set of it, in the order of their numbers; or **unknown product**. Of each rate set it gives the number, the date from which it holds, the business date on which it was set, who set it and when, its tiers in the order of their places, and one of these: the last date on which it holds; that nothing ends it yet; or the number of the rate set that replaced it (R11). It gives no request id. Since [PE2](pe2-accrual-and-interest-payment.md) R30 the first is also given a picture of its caller, and is then part of it. A core that has no business date has no product: every opening takes the business date first. | ADR 0007 point 30; ADR 0001 point 20 | Tests |

### Rates

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **An annual rate** is a percentage a year: a number from 0 to 100, with at most four decimal places. 3.65 is 3.65% a year. Zero is a rate: a tier that pays nothing has it. No rate is below zero: the bank charges no interest. In code it is a `decimal`, in a type of the domain code of `Core.Products`, and never a `double`. As text it is digits, and perhaps a point and one to four digits more: no sign, no exponent, no space, and no zero in front other than a single one before the point. The bank reads `3.65` and `3.6500` as one rate, and `03.65` as none. What it writes has no zero at the end and no point with nothing behind it: `3.65`, `1.825`, `0`, `100`. Two rates are the same when their values are, however they were written. The type reads and writes this text itself, in the invariant culture: a rate is not an amount, and `Primitives` has nothing for it. Nothing rounds a rate. | PE roadmap, section 7, row 8; ADR 0004 points 10, 11 and 14 | Tests; architecture test (SK4 R7 and R8) |
| R10 | **A rate set, and its tiers.** A rate set is of one product. It holds a number, the business date from which it holds, its tiers, the business date on which it was set, the name of who set it, the system time, and the request id of the change that made it, or none for the first (R7). The rate sets of a product are numbered from 1, in the order in which they were written, with no gap. A rate set has 1 to 10 **tiers**, in an order, at the places 1, 2 and so on. A tier holds an amount, in the currency of the product, and an annual rate. The amount is the balance from which the tier begins. The first tier begins at zero, and each later tier at an amount above that of the tier before it. A product with one rate has one tier. Tiers that do not keep this make no rate set: such a request is outside its form. **The parts of a balance.** A tier's rate is earned on the part of the balance that lies in the tier, and not on the whole balance. For a balance above zero, the part in a tier is the balance, or the amount at which the next tier begins when the balance is above that, less the amount at which the tier begins; and nothing when the balance is not above the amount at which the tier begins. The last tier has no end. A balance of zero or below has no part in any tier. The parts are money, they are worked out by subtraction alone, and for a balance above zero they add up to the balance exactly. This is a calculation of the domain code of `Core.Products`, which is given a `Money` and gives, for each tier in order, a `Money` and the tier's rate. It gives no interest: what a part earns in a day is PE2's formula. The table "The parts of a balance, by hand" below has examples, and the tests hold the code to them. Nothing of a rate set ever changes. | PE roadmap, item PE1, section 7, row 8, and principles 6 and 8; ADR 0004 points 20 to 22 | The database; tests; the check of R24 |
| R11 | **Which rate set holds.** Among the rate sets of a product that hold from one date, the one with the highest number **stands**, and each of the others is **replaced** by the next one in the order of the numbers. A replaced rate set holds on no date. On a date `D`, the rate set that **holds** is the one that stands with the latest date not after `D`. So a rate set that stands holds from its date to the day before the date of the next one that stands, and the last of them has no end yet. No rate set holds on a date before the one on which the product was opened. The first rate set is never replaced (R12), so on every date from the opening on exactly one rate set holds. This is a calculation of the domain code, over the numbers and the dates of a product's rate sets. **The past does not change.** A rate set other than the first is written with a date after the business date of that moment (R12), and the business date never moves back. So the rate set that holds on the core's business date, or on any date before it, is the same whenever it is asked for. What holds on a later date is as the records stand, and may change until that date is the business date. | PE roadmap, section 7, row 8, and principles 4 and 8; ADR 0003 point 21 | Tests; the check of R24 |
| R12 | **Changing the rates.** `Core.Products` has a use case that is given a request id, a product code, a business date from which the new rates hold, the tiers, and the name of who asks. A **request id** is 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly: the form of CL2 R7, in a type of `Core.Products`' own. The use case is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date. (2) It reads the rate set that holds the request id. When there is one, of this product, from this date and with these tiers, the answer is **already changed**, with its number. When there is one that differs in any of the three, the answer is **request id reused**, and one entry of level `Warning` is logged. Both are so whatever the state of the business date, and nothing is written. (3) When the core is not taking business, the answer is "try again later". (4) It answers **refused**, with the first of these reasons that holds. `unknownProduct`: no product has the code. `paysNoInterest`: the product pays none, and has no rates to change. `wrongCurrency`, with the currency of the product: the tiers are in another. `notAfterBusinessDate`, with the business date: the date from which the rates are to hold is the business date or an earlier date. (5) It reads the row of the product with an update lock, reads the highest number among its rate sets, and writes the rate set with the next number, the business date of step 1 as the date on which it was set, the system time, the request id and the tiers. The answer is **changed**, with the number. A change may name any later date, and need not come in the order of the dates: one that holds from an earlier date than a rate set that is there holds until that one begins. A change that names the date of a rate set that is there replaces it (R11): this is how a change that was typed wrongly is put right before its date has come, and a change with the tiers that held before it takes a change back. Tiers that are those in force are a change like any other. A rate set whose date has come is never replaced: step 4 refuses its date. What a wrong rate has paid by then is put right by an operator, as money (PE roadmap, section 6). Who asks is not content. Of two requests at once with one request id, one writes; the other is refused by the key, is run once more, and is answered at step 2. Two at once for one product with two request ids are made one after the other, by the lock of step 5, and get two numbers. A refusal writes nothing and uses up no request id and no number. | PE roadmap, item PE1, section 7, row 8, and principle 8; ADR 0007 points 29, 31 and 32; ADR 0002 points 39, 41 and 42; ADR 0003 points 23 and 33; CL2 R7 | The database; tests |
| R13 | **The rates on a business date.** The public interface of `Core.Products` has two reads that are given a calendar date. They take no lock and change nothing, and are answered whatever the state of the business date. One is given a product code too. It answers **unknown product**; or **not open on the date**, when the product was opened on a later date; or the product's code and currency and whether it pays interest, and for one that pays interest: the word of its day count, the two whole numbers that the day count gives for the date (R14), the two GL accounts of its interest, when it names them ([PE2](pe2-accrual-and-interest-payment.md) R9), its tax payable, when it names one ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4), and the rate set that holds on the date, with its number, the date from which it holds and its tiers. The other gives the same for every product that was open on the date, in the order of the product codes. It is the read by which a step of EOD learns the rates of a business date at once, and a bank has few products, so it has no pages. For a date that is not after the core's business date the answer never changes (R11). When the core does not know the day count of a product that the read is to answer for, the read fails, as a fault: no use case writes such a product (R7), and it means that the hosts were composed without a day count that an earlier build knew. A third read gives the rates of a run of dates ([PE6](pe6-interest-after-a-back-dated-posting.md) R6). It is given 1 to 100 product codes, and a first and a last date. For each of the products that pays interest it gives, for each date of the run on which the product was open, the number of the rate set that holds and the two whole numbers of the day count, and once the tiers of each rate set that it names. It takes as many statements as the read of one date. | PE roadmap, item PE1 and principle 10; ADR 0001 point 20; ADR 0007 point 30; PE6 R6 | Tests |

The parts of a balance, by hand (R10). The tiers are those of `TNZD` (R25): from 0.00 at 1.825%, from 10,000.00 at 3.65%, and from 50,000.00 at 5.475%.

| Balance | In the first tier | In the second | In the third |
|---|---|---|---|
| -5.00 | 0.00 | 0.00 | 0.00 |
| 0.00 | 0.00 | 0.00 | 0.00 |
| 0.01 | 0.01 | 0.00 | 0.00 |
| 4,000.00 | 4,000.00 | 0.00 | 0.00 |
| 10,000.00 | 10,000.00 | 0.00 | 0.00 |
| 10,000.01 | 10,000.00 | 0.01 | 0.00 |
| 50,000.00 | 10,000.00 | 40,000.00 | 0.00 |
| 60,000.00 | 10,000.00 | 40,000.00 | 10,000.00 |

Money at the edge of a tier is in the tier below it: a balance of exactly 10,000.00 has nothing in the second tier. This is not a rule, and it is here only to show that the three things PE1 gives are enough for a hand calculation: with actual/365, which gives 1 day of 365 (R14), the parts of 60,000.00 would earn 10,000.00 × 1.825 ÷ (100 × 365) = 0.50, 40,000.00 × 3.65 ÷ 36,500 = 4.00 and 10,000.00 × 5.475 ÷ 36,500 = 1.50, which is 6.00 for the day. The formula, its order and its rounding are PE2's.

### The day count

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **A day count** is domain code of `Core.Products` behind one interface. It has a word, by which a product names it: 1 to 20 characters, each a small letter `a` to `z` or a digit, matched exactly. And it answers one question: given a calendar date, it gives two whole numbers, **the days** that the date counts as, which are zero or more, and **the days of the year** that they are a part of, which are above zero. It gives no rate of a day and no quotient: a calculation multiplies before it divides (ADR 0004 point 21), and PE2 divides by the second number as late as it can. A day count reads nothing and keeps nothing. **actual/365** is the first, with the word `actual365`: for every calendar date, 29 February included, it gives 1 and 365. So a year of 366 days counts 366 days, each one of 365, and pays a day more than a year of 365. A product that pays interest names its day count when it is opened, for good. The day counts that a core knows are those that it is composed with (R22), and both hosts compose actual/365 and no other. The code of `src/` has no second one. No other code of `Core.Products`, and none of a project built on it, knows how many days a year has: each asks the day count of the product. The tests have a second day count, of another form, in which some date counts as no day and a year has another number of days, and open and read products by it. | PE roadmap, item PE1, section 7, row 9, and principle 9; glossary, "Day count"; ADR 0001 points 14 and 15; LG2 R8 | Tests |
| R15 | **No calendar of working days.** PE1 builds none, and no rule of this spec asks whether a date is a working day. A rate set holds from a business date, and every calendar day is one (ADR 0003 point 15). A day count is given a calendar date, and answers for every one. The first activity that does not happen on some days builds the calendar, with New Zealand's national and regional holidays. | PE roadmap, section 7, row 10; ADR 0003 point 15 and "What is left open" | Review |

### Accounts under a product

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **An account runs under a product.** An account that is opened from PE1 on holds the product code of its product, in its own row, written with the rest of the row when the account is opened. The product is the account's for its whole life: nothing gives an account another product, and the database refuses the module login an update of the row. The account is in the currency of its product and stands under the GL account of its product, and the database keeps both. So ADR 0008 point 3 stands: an account has no way from one GL account to another. A customer who wants another product opens another account. **An account of CL**, one that was opened before PE1, has no product. It is an account like any other to CL: it is posted to, held, frozen and closed as before. It earns nothing, and no rule of a product applies to it, in this roadmap or later. Nothing gives it a product. Such accounts are in local databases only, which can be reset (ADR 0002 point 37). This changes CL2 R11. | PE roadmap, section 7, row 7, and section 6; ADR 0008 point 3 and "What is left open"; CL2 R2 and R11 | The database; tests |
| R17 | **Opening an account, changed.** The use case of CL2 R12 is given a request id, a customer number, a product code and the name of who asks. It is given no currency and no GL account number: the product gives both. Its steps are those of CL2 R12, with these changes. In step 2 the content of a request is its customer and its product: an account of the same customer and the same product answers **already opened**, and one that differs in either answers **request id reused**. An account of CL has no product, so no request has its content: a request under its request id answers request id reused. In step 4 the reasons are `unknownCustomer`, and then `unknownProduct`: no product has the code. The use case asks `Core.Products` for the product, by the read of R8, on a connection of that read's own. The reasons `unknownGlAccount`, `noSubledger` and `wrongCurrency` are no longer reasons of this use case: a product was held to all three when it was opened (R7), and the use case asks the ledger nothing. In step 6 the row of the account is written with the product code, and with the currency and the GL account number of the product. Nothing else of CL2 R12 changes: the request id, the account number and its serial, the balance row, and `noAccountNumberLeft`. An account can be opened under any product, whether or not it pays interest, and for any customer, whatever its kind: which customers may have which product is not kept (LG2, "The products"). After PE1 no use case opens an account without a product. An account that is taken on gets its product, and by it its currency and its GL account, in the same way ([MG3](mg3-the-load-path-in-the-new-core.md) R14 and R15). This changes CL2 R12. | PE roadmap, section 7, row 7; ADR 0001 points 17, 20 and 21; CL2 R12 | The database; tests |
| R18 | **The reads of accounts.** The read of an account (CL2 R13) also gives the product code of the account, or none for an account of CL. The read of a customer (CL2 R8) gives it for each account of its list. The public interface of `Core.Accounts` has one more read, **the accounts with their products**, for the work that goes over every account. It is given an account id, or none, and a size from 1 to 1,000. It gives the accounts whose ids are above the one given, or from the first, in the ascending order of their ids, as many as the size at most: of each the account id, the account number, the product code or none, the currency and the opening date, and from [PE2](pe2-accrual-and-interest-payment.md) R10 on its account state and its kept balance, which are of one moment. Fewer accounts than the size means that there are no more. It is given a module transaction, in which it reads, or none, and then it reads on a connection of its own ([PE2](pe2-accrual-and-interest-payment.md) R10). It takes no lock, changes nothing, and is answered whatever the state of the business date. It names no table of `Core.Products`: what a product code means, its caller asks `Core.Products` (R13). It has no route. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R7 it has a second form: given 1 to 1,000 account ids in place of a position and a size, it gives the same of each account that has one of them, in the ascending order of the ids, and nothing for an id that no account has. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R5 both forms also give the customer number of the customer of each account and that customer's kind, read in the same statement; neither ever changes. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R14) both give the date since which each account is unused too, of the same moment as its state. Since [PE7](pe7-the-dcs-single-customer-view.md) R1 the read of the customers with their accounts gives the same of each account of a customer. This changes CL2 R8 and R13. | PE roadmap, item PE1 and principle 10; ADR 0001 point 20; ADR 0002 point 23; CL2 R8 and R13 | Tests |

### Locks and logs

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | **The locks, and their order.** Opening a product takes the business date lock, in shared mode, by taking the business date, and no other lock: the key of the product code keeps two openings of one code apart. Changing the rates takes the business date lock first, in the same way, and then the update lock on the row of its product, which is "anything else" in the order of ADR 0002 point 41. It holds that lock to the end of its transaction, so the changes of one product are made one after the other, and the numbers of its rate sets are the order in which they were written. Changes of two products do not wait for each other. Neither use case takes a lock on an account. An opening of an account takes no lock on its product: nothing of a product's row changes. | ADR 0002 points 39 and 41; ADR 0003 point 22; CL2 R14 | Tests |
| R20 | **What is logged.** One entry of level `Information` each, by the use case, after its transaction has committed: when a product is opened, with the product code, the currency, the GL account number, whether it pays interest and who asked; when the rates are changed, with the product code, the number of the rate set, the date from which it holds, the request id and who asked; and when either is refused, with the product code and the reason. A request id that is reused is logged at level `Warning` (R12). The entry of an account that is opened (CL2 R15) names the product code in place of the GL account number. No entry holds a connection string. PE1 adds no metric. This changes CL2 R15. | CL2 R15, as the pattern | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **The table of `Core.Products`, and its five routes.** `Core.Products` gives its operator routes in one public table of its own (CH2 R61; CL1 R25), each under `/operator/core/`. `bank-api` hands it to the operator frame beside the tables of `Core.Ledger`, `Core.Accounts`, `Channels` and `Payments`, and `bank-worker` hands the frame none. `Core.Products` maps no route itself. `POST /operator/core/products` calls the use case of R7. `GET /operator/core/products` gives the first read of R8, and `GET /operator/core/products/{productCode}` the second. `POST /operator/core/products/{productCode}/rate-sets` calls the use case of R12. `GET /operator/core/products/{productCode}/rates/{businessDate}` gives the first read of R13. Each `POST` is given the operator's name by the frame, as who asks. The first is harmless to repeat by what it asks for: it names a state. The second has a request id, and is harmless to repeat by it: the same request id with the same content is told the number that the first was given, and nothing is written; the same request id with other content is the error `requestIdReused`. A request that is refused records nothing. A value outside its form is refused with `invalidRequest` before anything is read: a product code, a name, a currency that `Primitives` does not have, a GL account number, a word of a day count, a dormancy period, an annual rate, an amount, a date, a request id; tiers that R10 does not allow; and a product that pays interest with no day count, no tiers, not both of its GL accounts of interest or no tax payable, one that pays none with any of them, or one whose tax payable is one of its GL accounts of interest (R7). Each route does nothing but call `Core.Products` and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. **The changed route.** `POST /operator/core/accounts` (CL2 R16) takes `productCode`, and no longer `currency` and `glAccountNumber`: a request with either is refused with `invalidRequest`, as a request with any field that the route does not have is. `GET /operator/core/accounts/{accountNumber}` and `GET /operator/core/customers/{customerNumber}` write the product code. The table of `Core.Accounts` keeps its nineteen routes. `docs/operator-routes.md` gets a row and a `curl` request for each of the five, and the changed request, in the commit that adds or changes the route (CH2 R63). This changes CL1 R25 and CL2 R16. | ADR 0007 points 3, 7 to 9, 22 to 25, 28 to 32, 38, 41, 43 to 46 and 48; PE roadmap, section 7, row 6; CL1 R25; CL2 R16 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **Composing.** Both hosts compose `Core.Products`, after `Core.Ledger` and before `Core.Accounts`: its store over `ConnectionStrings:Core`, the day counts that the core knows, which are actual/365 and no other, and the reads of R8 and R13. It uses the runner of module transactions and the taking of the business date that the ledger gives (CL1 R3, R13), and the ledger's read of a GL account (CL3 R10). The opening of an account is composed with the read of a product, in place of the ledger's read of a GL account, and both hosts compose the read of R18. `bank-api` also composes the use cases of R7 and R12, and hands the operator frame the table of R21. `bank-worker` runs nothing new: nothing of PE1 is scheduled work. No setting is added, and no health check. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches a product. This adds to CL1 R27 and changes CL2 R17. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principle 16; CL1 R27; CL2 R17 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The fixture.** `Testing` references `Core.Products`. It gives a test a product code that no other test has, and a product of its own, opened by the use case of R7, as the module login, under the name `test-fixture`: under a liability with a subledger that `Testing` opens in the currency that the test names (CL3 R27), unless the test gives one; and paying no interest, unless the test gives a day count and tiers. One that pays interest names two GL accounts of interest that `Testing` opens in its currency, unless the test gives them ([PE2](pe2-accrual-and-interest-payment.md) R36), and a tax payable that `Testing` opens in the same way ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R28). A product of the fixture sets no dormancy period, unless the test gives one ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R20). It gives a test the day counts as the hosts compose them. An account of a test's own (CL2 R18) is opened under a product that the test gives, or under one that the fixture opens for it, which pays no interest: under the GL account that the test gives, when it gives one. So every account that a fixture opens has a product, and an account that holds money (CL7 R23) too. No fixture writes a row of the three tables past the use cases. On the shared test database the products of other tests are there, so a test that reads every product looks only at its own. A test that opens a product with a day count of its own asks for a fresh test database: on the shared one, the read of every product's rates would fail for every other test (R13). So does a test that asserts the number of a rate set beyond the first two, that begins two changes together, that holds the row of a product, or that moves the business date: each with a first business date and the ledger currencies that it needs. Four kinds of test write a row past the use cases, each into a fresh database: the tests of what the database refuses (R3, R4); the tests of a product of PE1 ([PE2](pe2-accrual-and-interest-payment.md) R8) and of one of PE2 ([PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R4), which no use case can open any more; the tests of an account of CL (R16, R18), which no use case can open any more; and the test of the check of R24, which writes what the use cases never would. This changes CL2 R18, and adds to CL3 R27 and CL7 R23. | ADR 0002 points 27 to 29; ADR 0001 point 46; CL2 R18; CL3 R27; CL7 R23 | Tests |
| R24 | **The check of the products.** `Testing` holds one more check, written once, that a test runs on a database after its own assertions, beside the checks of CL (CL1 R31; CL3 R28; CL7 R24). It reads the tables itself, as the module login, in one `SNAPSHOT` transaction, and not through `Core.Products`, whose code it checks. It fails, with a message that names the product, when: a product that pays interest has no rate set of the number 1, or that rate set was not set on the date on which the product was opened; the numbers of a product's rate sets do not run from 1 with no gap; a rate set was set before the one with the number below it, or was set on a date after the business date; a rate set has no tier, or more than ten; the places of its tiers do not run from 1 with no gap; the amount of a tier is not above that of the tier before it; an amount has more decimal places than its currency; a product was opened before its GL account was, or on a date after the business date; or a day count is not a word of R14's form. It fails, with a message that names the account, when an account that has a product was opened before its product was. An account that was taken on is held to that by its opening date, as every other is, and not by the day on which it was first opened ([MG3](mg3-the-load-path-in-the-new-core.md) R34). Every test of `Core.Products.Tests` that opens a product or changes rates runs it, and so does every test of `Core.Accounts.Tests` that opens an account. On the shared test database it reads what every test of the run has written. | PE roadmap, principles 7 and 12; ADR 0002 point 40; CL3 R28, as the pattern | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **The local bank's products.** The AppHost changes nothing. After a reset the new core has no product, and an operator makes them by hand, once the first business date is set and the chart of CL3 R29 is made. The local bank has the five products of the table below. Four are the legacy bank's, by its codes and its names (LG2 R7), and the two savings products by its rates and its day count (LG2 R8), so that the two banks map product for product. The two corporate products pay interest too, at rates of their own, since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R31): the user decided so on 2026-12-26 (PE roadmap, section 7, row 27), and those of the legacy bank pay none. The fifth has tiers. All stand under the customer deposits of their currency, `2010-NZD` or `2010-USD`: the local bank's chart gets no GL account from PE1. All five name `5010-<CUR>` and `2020-<CUR>` of their currency, which the chart gets from [PE2](pe2-accrual-and-interest-payment.md) (R39), and as their tax payable `2030-<CUR>`, which it gets from [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R31). Three set a dormancy period of 365, and the two corporate products set none, since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R23): it is the bank's own choice. The products of a database that a migration loads into are those of [MG2](mg2-data-profiling-and-the-mapping-spec.md) R32: the legacy bank's four by the same codes, and `SNZD-OLD` for the accounts that keep an earlier rate. | PE roadmap, section 7, row 11, and closing demo, step 1; LG2 R7 and R8; CL3 R29 | By hand |
| R26 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how a local bank gets its products, and that an account is opened under one. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: the five products, a change of rates, the rates on a date, and the opening of an account as it now is. `docs/operator-routes.md` gets what R21 says. The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

The local bank's products (R25).

| Product code | Name | Currency | GL account | GL accounts of interest | Tax payable | Day count | Dormancy period | First tiers |
|---|---|---|---|---|---|---|---|---|
| `SNZD` | `Savings account (NZD)` | NZD | `2010-NZD` | `5010-NZD`, `2020-NZD` | `2030-NZD` | `actual365` | 365 | From 0.00 at 3.65 |
| `SUSD` | `Savings account (USD)` | USD | `2010-USD` | `5010-USD`, `2020-USD` | `2030-USD` | `actual365` | 365 | From 0.00 at 1.825 |
| `CNZD` | `Corporate account (NZD)` | NZD | `2010-NZD` | `5010-NZD`, `2020-NZD` | `2030-NZD` | `actual365` | None | From 0.00 at 1.825 |
| `CUSD` | `Corporate account (USD)` | USD | `2010-USD` | `5010-USD`, `2020-USD` | `2030-USD` | `actual365` | None | From 0.00 at 0.73 |
| `TNZD` | `Tiered savings account (NZD)` | NZD | `2010-NZD` | `5010-NZD`, `2020-NZD` | `2030-NZD` | `actual365` | 365 | From 0.00 at 1.825, from 10,000.00 at 3.65, from 50,000.00 at 5.475 |

What these rules do not see:

- **Interest.** Nothing of PE1 multiplies an amount by a rate. That the parameters are enough, and that a hand calculation from them agrees with the bank, is PE2's to show.
- **A wrong rate whose date has come** stays, and has held on each date since. Nothing changes the rates of a past date (R11). What it paid is put right as money, by an operator.
- **A wrong first rate.** The first rate set of a product holds from the day of its opening and cannot be replaced. The earliest date from which another can hold is the day after. An operator who sees the mistake before an account is opened opens the product again, under another code.
- **A product that was opened wrongly** stays, with its code. Nothing keeps an operator from opening accounts under it, and nothing says that a product is no longer offered.
- **A change that was taken back stays in the way of an earlier one.** A change is taken back by a second one from its date, with the rates from before it. That second one is a rate set like any other, and holds from its date on. When another change is then decided for an earlier date, its rates hold only up to the date of the second one, and from there on the old rates come back, with nothing to say so. Whoever makes the earlier change makes it again from the later date. A record that takes a change back without rates of its own is not built.
- **A change may be repeated under two request ids.** It is then two rate sets, of which the second replaces the first, with the same tiers. Nothing is harmed, and both stay.
- **A request that arrives late.** A change that was replaced, and is sent again under its own request id, is answered "already changed", with its number. The answer does not say that the rate set was replaced. The read of the product does.
- **What holds on a date that has not come** may change until that date is the business date. A reader who needs an answer that stays asks for a date that is not after the business date.
- **Rates that fall as the balance rises.** Nothing asks that the rates of the tiers rise. With the part inside the tier, more money never earns less.
- **Whether a rate is sensible.** A rate of 100 is taken. So is a rate of zero in every tier, on a product that pays interest: such a product gets accruals of zero from PE2, where a product that pays none gets no accrual.
- **The day counts are composed, and not recorded.** A product holds the word of its day count. A database whose products name a day count that the hosts are no longer composed with has reads that fail (R13). Nothing checks for it when a host starts. There is one day count in the code of `src/`.
- **Two products that are the same** but for their code are two products. Nothing compares them.
- **Which customer may have which product.** The corporate products are for organisations by their names only. Nothing refuses a person an account under `CNZD`.
- **An account of CL.** Nothing tells an account that has no product because it is old from one that a defect opened without one. After PE1 only the use case of R17 opens an account, and it writes a product. A local bank that keeps such accounts keeps them for good, with no interest.
- **A repeat of an old opening.** A request under the request id of an account of CL is answered `requestIdReused`, whatever it holds: the old request cannot be sent any more, since the route no longer has its fields.
- **A page that is read while accounts are opened.** The read of R18 may pass over an account whose opening had not committed when a later id was read. A step of EOD reads while the core takes no business, so no account is opened under it. A caller that reads while the core takes business has to allow for it.
- **The products of many accounts, by their ids.** PE6 starts from lines of the ledger and not from a page. The read that it needs is the second form of R18, which it added.
- **Openings of accounts no longer ask the ledger.** That the GL account of a product exists and has a subledger was read when the product was opened, and the foreign keys hold the product and the account to it.
- **A request id that a person makes up**, and a request id that is of its route: as in CL2. The same request id may open a customer and change a rate.
- **The business date while a product is read.** A read is answered whatever the state of the business date, so the answer of "which rate set holds today" can be about a date that is closing.

## Domain types

### In `Core.Products`

In the namespace `MyBank.Core.Products.Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). They use the public types of the ledger's domain code where the ledger has one: who asks and the GL account number.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The product code | A text | R6: 1 to 20 capital letters, digits and hyphens. |
| The name of a product | A text | R6: 1 to 70 characters, none a control character. |
| The annual rate | A `decimal`, or a text | R9: from 0 to 100, with at most four decimal places. It reads its text and writes it, with no zero at the end. Two rates are compared by their values. |
| A tier | A `Money` and an annual rate | R10: the amount is not below zero. |
| The tiers | Tiers, in an order | R10: 1 to 10 of them, in one currency, the first from zero, each later one from an amount above the one before. Two sets of tiers are the same when they have the same amounts and the same rates, place for place. |
| The parts of a balance | Tiers and a `Money` in their currency | R10: for each tier in order, the part of the balance that lies in it, as `Money`, with the tier's rate. All zero for a balance of zero or below. |
| The word of a day count | A text | R14: 1 to 20 small letters and digits. |
| The part of a year | Two whole numbers | R14: the days, zero or more, and the days of the year, above zero. |
| The day count | Its word, and its one question | R14: given a calendar date, the part of a year that the date counts as. An interface. |
| actual/365 | Nothing | R14: the word `actual365`, and 1 day of 365 for every date. It is a day count. |
| The day counts of a core | The day counts that it is composed with | R14: the one of a word, or none. Two with one word make none. |
| The content of a product | A name, a currency, a GL account number, whether it pays interest, and for one that pays interest the word of a day count and the tiers, and since [PE2](pe2-accrual-and-interest-payment.md) (R8) the two GL accounts of its interest and since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) (R4) its tax payable; and for any product, since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R4), a dormancy period or none | R7: one that pays interest has a day count, tiers in the currency that it names, two GL accounts of interest and a tax payable that is neither of the two, and one that pays none has none of these. Whether a request has the content of the product that holds its code. |
| The number of a rate set | A whole number | R10: from 1. |
| Which rate set holds | The numbers and the dates of a product's rate sets, and a date | R11: the number of the rate set that holds on the date, or none. |
| The span of a rate set | The numbers and the dates of a product's rate sets | R11: for each, the last date on which it holds, or that nothing ends it yet, or the number of the rate set that replaced it. |
| The request id | A text | R12: 1 to 35 letters, digits and hyphens. |
| The content of a change | A product code, a date and tiers | R12: whether a request has the content of the rate set that holds its request id. |
| The reason of a refusal | `unknownDayCount`, `unknownGlAccount`, `noSubledger`, `wrongCurrency` with a currency, `interestGlAccount` and `taxGlAccount`, each with a GL account number and what was found of it, `unknownProduct`, `paysNoInterest`, or `notAfterBusinessDate` with a date | Written as these words (R7, R12). |

The answers of the two use cases and of the five reads, of which [PE6](pe6-interest-after-a-back-dated-posting.md) (R6) added the fifth, are public types of `Core.Products`, and so are the types of this table that a caller gives or is given. The use cases and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15). The day count is an interface because it has more than one implementation: actual/365, and the one of the tests.

### In `Core.Accounts`

| Type or calculation | Changes |
|---|---|
| The content of an opening | For an account it is the customer number and the product code (R17). The currency and the GL account number are no longer part of it. |
| The reason of a refusal | `unknownProduct` is added. `unknownGlAccount`, `noSubledger` and `wrongCurrency` are no longer reasons of `Core.Accounts` (R17). |

`Core.Accounts` uses the product code of `Core.Products`' domain code, as it uses the GL account number of the ledger's.

## Tables

All text is matched exactly, in the binary collation, but the name of a product, which nothing matches. No column has a default.

### `core.Product`

One row for each product, written once by the use case of R7, and never changed or removed (R3).

| Column | Type | Null | Holds |
|---|---|---|---|
| `ProductCode` | `nvarchar(20)` | No | The product code (R6). The primary key, `PK_Product`. |
| `Name` | `nvarchar(140)` | No | The name: at most 70 characters. |
| `Currency` | `char(3)` | No | The currency of the product, which is the currency of its GL account. |
| `GlAccountNumber` | `nvarchar(20)` | No | The GL account that the accounts of the product stand under. |
| `HasSubledger` | `bit` | No | Always 1: `CK_Product_HasSubledger`. It is there for the foreign key. |
| `PaysInterest` | `bit` | No | Whether the product pays interest. |
| `DayCount` | `nvarchar(20)` | Yes | The word of the day count. There exactly when the product pays interest: `CK_Product_DayCount`. |
| `OpenedOn` | `date` | No | The business date on which the product was opened. |
| `OpenedBy` | `nvarchar(35)` | No | The name of who opened it. |
| `OpenedAt` | `datetimeoffset` | No | The system time at which the row was written. |

[PE2](pe2-accrual-and-interest-payment.md) adds three columns, `InterestExpenseGlAccountNumber`, `InterestPayableGlAccountNumber` and `InterestHasSubledger`, with two foreign keys and a check. Its "Tables" says what they hold. [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) adds one more, `TaxPayableGlAccountNumber`, with a foreign key and a check, and its "Tables" says what it holds. [PE5](pe5-dormancy-and-other-end-of-day-rules.md) adds one more, `DormancyPeriodDays`, with a check, and its "Tables" says what it holds.

`FK_Product_GlAccount` points from `GlAccountNumber`, `Currency` and `HasSubledger` to the key of `core.GlAccount` that CL2 R1 added. So a product cannot stand under a GL account of another currency, or under one that has no subledger. It is the first foreign key from a table of `Core.Products` to a table of `Core.Ledger`. Two unique keys are there for foreign keys to point to, and say nothing new of a product: `UQ_Product_ProductCode_Currency_GlAccountNumber`, for an account, and `UQ_Product_ProductCode_Currency_PaysInterest`, for a rate set.

### `core.RateSet`

One row for each rate set, written once by the use case of R7 or of R12, and never changed or removed (R3).

| Column | Type | Null | Holds |
|---|---|---|---|
| `ProductCode` | `nvarchar(20)` | No | The product. |
| `RateSetNumber` | `int` | No | The number of the rate set, from 1 for each product. With `ProductCode` the primary key, `PK_RateSet`. |
| `Currency` | `char(3)` | No | The currency of the product. It is there for the foreign keys. |
| `PaysInterest` | `bit` | No | Always 1: `CK_RateSet_PaysInterest`. It is there for the foreign key. |
| `HoldsFrom` | `date` | No | The business date from which the rate set holds. |
| `SetOn` | `date` | No | The business date on which the rate set was written. |
| `SetBy` | `nvarchar(35)` | No | The name of who asked for it. |
| `SetAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `RequestId` | `nvarchar(35)` | Yes | The request id of the change. None for the first rate set, which the opening of the product wrote. |

`FK_RateSet_Product` points from `ProductCode`, `Currency` and `PaysInterest` to `core.Product`. So a product that pays no interest has no rate set. `CK_RateSet_HoldsFrom` keeps the first rate set to the date on which it was set and to no request id, and every later one to a later date and to a request id. `IX_RateSet_RequestId` is unique over the request ids that are there. `IX_RateSet_ProductCode_HoldsFrom`, over the product, the date and the number, is what the reads of R13 find the rate set of a date by. `UQ_RateSet_ProductCode_RateSetNumber_Currency` is there for the foreign key of a tier.

### `core.RateTier`

One row for each tier of a rate set, written once with its rate set, and never changed or removed (R3).

| Column | Type | Null | Holds |
|---|---|---|---|
| `ProductCode` | `nvarchar(20)` | No | The product. |
| `RateSetNumber` | `int` | No | The rate set. |
| `Place` | `int` | No | The place of the tier in its rate set, from 1 to 10. With the two above the primary key, `PK_RateTier`. |
| `Currency` | `char(3)` | No | The currency of `FromAmount`, which is the currency of the rate set. |
| `FromAmount` | `decimal(19,4)` | No | The balance from which the tier begins. Zero at the place 1, and above zero at every other. |
| `AnnualRate` | `decimal(7,4)` | No | The annual rate, as a percentage: from 0 to 100. |

`FK_RateTier_RateSet` points from `ProductCode`, `RateSetNumber` and `Currency` to `core.RateSet`, which keeps the amount of a tier in the currency of its product. `UQ_RateTier_ProductCode_RateSetNumber_FromAmount` keeps two tiers of a rate set from one amount.

### `core.Account`, changed

The table of CL2 gets one column and one foreign key. No other column changes.

| Column | Type | Null | Holds |
|---|---|---|---|
| `ProductCode` | `nvarchar(20)` | Yes | The product that the account runs under. None for an account of CL (R16). |

`FK_Account_Product` points from `ProductCode`, `Currency` and `GlAccountNumber` to `core.Product`. SQL Server does not hold a row to a foreign key while one of its columns is empty, so an account of CL passes. An account that has a product is in the product's currency and under the product's GL account. `FK_Account_GlAccount` stays as it is. It is the first foreign key from a table of `Core.Accounts` to a table of `Core.Products`.

### The scripts

`0020_products.sql`:

```sql
-- owner: Core.Products
-- The new core's products, and the rate sets that say what each pays from a business date on (PE1).
-- Nothing here is ever updated or deleted.

CREATE TABLE core.Product
(
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Name nvarchar(140) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    GlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    PaysInterest bit NOT NULL,
    DayCount nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_Product PRIMARY KEY (ProductCode),
    CONSTRAINT UQ_Product_ProductCode_Currency_GlAccountNumber UNIQUE (ProductCode, Currency, GlAccountNumber),
    CONSTRAINT UQ_Product_ProductCode_Currency_PaysInterest UNIQUE (ProductCode, Currency, PaysInterest),
    CONSTRAINT FK_Product_GlAccount FOREIGN KEY (GlAccountNumber, Currency, HasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Product_HasSubledger CHECK (HasSubledger = 1),
    CONSTRAINT CK_Product_DayCount CHECK (
        (PaysInterest = 1 AND DayCount IS NOT NULL AND DATALENGTH(DayCount) > 0)
        OR (PaysInterest = 0 AND DayCount IS NULL)),
    CONSTRAINT CK_Product_Texts CHECK (DATALENGTH(ProductCode) > 0 AND DATALENGTH(Name) > 0 AND DATALENGTH(OpenedBy) > 0)
);

CREATE TABLE core.RateSet
(
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RateSetNumber int NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PaysInterest bit NOT NULL,
    HoldsFrom date NOT NULL,
    SetOn date NOT NULL,
    SetBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_RateSet PRIMARY KEY (ProductCode, RateSetNumber),
    CONSTRAINT UQ_RateSet_ProductCode_RateSetNumber_Currency UNIQUE (ProductCode, RateSetNumber, Currency),
    CONSTRAINT FK_RateSet_Product FOREIGN KEY (ProductCode, Currency, PaysInterest)
        REFERENCES core.Product (ProductCode, Currency, PaysInterest),
    CONSTRAINT CK_RateSet_PaysInterest CHECK (PaysInterest = 1),
    CONSTRAINT CK_RateSet_RateSetNumber CHECK (RateSetNumber >= 1),
    CONSTRAINT CK_RateSet_HoldsFrom CHECK (
        (RateSetNumber = 1 AND HoldsFrom = SetOn AND RequestId IS NULL)
        OR (RateSetNumber > 1 AND HoldsFrom > SetOn AND RequestId IS NOT NULL AND DATALENGTH(RequestId) > 0)),
    CONSTRAINT CK_RateSet_SetBy CHECK (DATALENGTH(SetBy) > 0)
);

CREATE UNIQUE INDEX IX_RateSet_RequestId
    ON core.RateSet (RequestId)
    WHERE RequestId IS NOT NULL;

CREATE INDEX IX_RateSet_ProductCode_HoldsFrom ON core.RateSet (ProductCode, HoldsFrom, RateSetNumber);

CREATE TABLE core.RateTier
(
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RateSetNumber int NOT NULL,
    Place int NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    FromAmount decimal(19,4) NOT NULL,
    AnnualRate decimal(7,4) NOT NULL,
    CONSTRAINT PK_RateTier PRIMARY KEY (ProductCode, RateSetNumber, Place),
    CONSTRAINT UQ_RateTier_ProductCode_RateSetNumber_FromAmount UNIQUE (ProductCode, RateSetNumber, FromAmount),
    CONSTRAINT FK_RateTier_RateSet FOREIGN KEY (ProductCode, RateSetNumber, Currency)
        REFERENCES core.RateSet (ProductCode, RateSetNumber, Currency),
    CONSTRAINT CK_RateTier_Place CHECK (Place >= 1 AND Place <= 10),
    CONSTRAINT CK_RateTier_FromAmount CHECK ((Place = 1 AND FromAmount = 0) OR (Place > 1 AND FromAmount > 0)),
    CONSTRAINT CK_RateTier_AnnualRate CHECK (AnnualRate >= 0 AND AnnualRate <= 100)
);

DENY UPDATE, DELETE ON core.Product TO core_module;
DENY UPDATE, DELETE ON core.RateSet TO core_module;
DENY UPDATE, DELETE ON core.RateTier TO core_module;
```

`0021_account_product.sql`:

```sql
-- owner: Core.Accounts
-- The product that an account runs under, from its opening on and for good (PE1).
-- An account that was opened before there were products has none.

ALTER TABLE core.Account ADD
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_Account_Product FOREIGN KEY (ProductCode, Currency, GlAccountNumber)
        REFERENCES core.Product (ProductCode, Currency, GlAccountNumber);
```

## Routes and wire shapes

PE1 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" each of the two `POST` routes answers `503`, `unavailable`. That is the answer while the new core has no business date, while its business date is closing, and on the real calendar while it is due: to every request that opens a product, and to every change of rates but a repeat, which is told what exists (R7, R12).

A date is `yyyy-MM-dd`, and an instant is written as ADR 0006 point 54 writes one. An amount is the object of ADR 0006 point 55. An annual rate is a string, in the text of R9: a percentage a year. The number of a rate set, the place of a tier and the two numbers of a day count are JSON numbers: each is a count.

**A tier** is the same object wherever it is written:

```json
{ "fromAmount": { "amount": "10000.00", "currency": "NZD" }, "annualRate": "3.65" }
```

| Field | Holds |
|---|---|
| `fromAmount` | An amount that must be there: the balance from which the tier begins. Zero in the first tier of a list, and above the amount of the tier before it in every other. |
| `annualRate` | A string that must be there: `0` to `100`, with at most four decimal places. |

A list of tiers, `tiers`, has 1 to 10 of them, in the order of their amounts, all in one currency.

**Opening a product.**

```
POST /operator/core/products
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "productCode": "SNZD",
    "name": "Savings account (NZD)",
    "currency": "NZD",
    "glAccountNumber": "2010-NZD",
    "paysInterest": true,
    "interestExpenseGlAccountNumber": "5010-NZD",
    "interestPayableGlAccountNumber": "2020-NZD",
    "taxPayableGlAccountNumber": "2030-NZD",
    "dayCount": "actual365",
    "dormancyPeriodDays": 365,
    "tiers": [
      { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "3.65" }
    ]
  }
```

| Field | Holds |
|---|---|
| `productCode` | A string that must be there: 1 to 20 capital letters, digits and hyphens. |
| `name` | A string that must be there: 1 to 70 characters, none a control character. |
| `currency` | A string that must be there: the code of a currency. |
| `glAccountNumber` | A string that must be there: a GL account number (CL3 R8). The accounts of the product stand under this GL account. |
| `paysInterest` | `true` or `false`, and it must be there. |
| `interestExpenseGlAccountNumber` | A string: a GL account number. It must be there when `paysInterest` is `true`, and must not be when it is `false`. |
| `interestPayableGlAccountNumber` | The same, for the interest payable. |
| `taxPayableGlAccountNumber` | The same, for the tax payable. It is neither of the two before it. |
| `dayCount` | A string of 1 to 20 small letters and digits. It must be there when `paysInterest` is `true`, and must not be when it is `false`. |
| `tiers` | The first tiers of the product, in its currency. It must be there when `paysInterest` is `true`, and must not be when it is `false`. |
| `dormancyPeriodDays` | A JSON number that may be left out, whatever `paysInterest` is: a whole number from 1 to 9999, the dormancy period of the product. Left out, the product sets none ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R4). |

The route has no field for a date: the first tiers hold from the business date of the opening.

| The use case answers | The route answers |
|---|---|
| Opened | `200`, `{ "outcome": "opened" }` |
| Already open | `200`, `{ "outcome": "alreadyOpen" }`. A repeat gets this, on any later day, whatever has been done to the rates since. |
| Open otherwise | `200`, `{ "outcome": "openOtherwise", "name": "Savings account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "dormancyPeriodDays": 365, "tiers": [ … ] }`, with what the product of that code holds, and the tiers of its first rate set. `dayCount` and `tiers` are there only for a product that pays interest, and the two GL accounts of interest and the tax payable only for one that names them. `dormancyPeriodDays` comes after `dayCount`, and is there only for a product that sets a dormancy period. |
| Refused | `200`, `{ "outcome": "refused", "reason": "wrongCurrency", "currency": "NZD" }`. The reasons are `unknownDayCount`, `unknownGlAccount` and `noSubledger`, with no field beside them; `wrongCurrency`, with `currency`, the currency of the GL account; and `interestGlAccount` and `taxGlAccount`, each with `glAccountNumber` and `found`, which is `unknown`, `wrongCurrency`, `hasSubledger`, `wrongType` or `otherRole`. |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading every product.**

```
GET /operator/core/products
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "products": [
    {
      "productCode": "PNZD",
      "name": "Plain account (NZD)",
      "currency": "NZD",
      "glAccountNumber": "2010-NZD",
      "paysInterest": false,
      "openedDate": "2026-11-01",
      "openedBy": "local",
      "openedDateTime": "2026-12-25T01:02:03Z"
    },
    {
      "productCode": "SNZD",
      "name": "Savings account (NZD)",
      "currency": "NZD",
      "glAccountNumber": "2010-NZD",
      "paysInterest": true,
      "interestExpenseGlAccountNumber": "5010-NZD",
      "interestPayableGlAccountNumber": "2020-NZD",
      "taxPayableGlAccountNumber": "2030-NZD",
      "dayCount": "actual365",
      "dormancyPeriodDays": 365,
      "openedDate": "2026-11-01",
      "openedBy": "local",
      "openedDateTime": "2026-12-25T01:02:04Z"
    }
  ]
}
```

The list is always there, and is empty in a core with no product. It is in the order of the product codes. It gives no rates.

**Reading a product.**

```
GET /operator/core/products/SNZD
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "productCode": "SNZD",
  "name": "Savings account (NZD)",
  "currency": "NZD",
  "glAccountNumber": "2010-NZD",
  "paysInterest": true,
  "interestExpenseGlAccountNumber": "5010-NZD",
  "interestPayableGlAccountNumber": "2020-NZD",
  "taxPayableGlAccountNumber": "2030-NZD",
  "dayCount": "actual365",
  "dormancyPeriodDays": 365,
  "openedDate": "2026-11-01",
  "openedBy": "local",
  "openedDateTime": "2026-12-25T01:02:04Z",
  "rateSets": [
    {
      "rateSetNumber": 1,
      "holdsFromDate": "2026-11-01",
      "holdsToDate": "2026-11-19",
      "setDate": "2026-11-01",
      "setBy": "local",
      "setDateTime": "2026-12-25T01:02:04Z",
      "tiers": [ { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "3.65" } ]
    },
    {
      "rateSetNumber": 2,
      "holdsFromDate": "2026-12-01",
      "replacedBy": 3,
      "setDate": "2026-11-05",
      "setBy": "local",
      "setDateTime": "2026-12-25T01:05:00Z",
      "tiers": [ { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "36.5" } ]
    },
    {
      "rateSetNumber": 3,
      "holdsFromDate": "2026-12-01",
      "setDate": "2026-11-06",
      "setBy": "local",
      "setDateTime": "2026-12-25T01:06:00Z",
      "tiers": [ { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "3.65" } ]
    },
    {
      "rateSetNumber": 4,
      "holdsFromDate": "2026-11-20",
      "holdsToDate": "2026-11-30",
      "setDate": "2026-11-07",
      "setBy": "local",
      "setDateTime": "2026-12-25T01:07:00Z",
      "tiers": [ { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "4.38" } ]
    }
  ]
}
```

| Field | Holds |
|---|---|
| `interestExpenseGlAccountNumber`, `interestPayableGlAccountNumber` | There only for a product that names its GL accounts of interest: not for one that pays none, nor for a product of PE1 (R6). |
| `taxPayableGlAccountNumber` | There only for a product that names a tax payable: not for one that pays no interest, nor for a product of PE1 or of PE2 (R6). |
| `dayCount` | There only for a product that pays interest. |
| `dormancyPeriodDays` | After `dayCount`, here and in the read of every product. There only for a product that sets a dormancy period. |
| `rateSets` | Always there, in the order of the numbers, and empty for a product that pays no interest. |
| `holdsFromDate` | The business date from which the rate set holds, as the change named it. |
| `holdsToDate` | The last date on which the rate set holds. Left out while nothing ends it, and for a rate set that was replaced. |
| `replacedBy` | The number of the rate set that replaced this one. There only for a rate set that was replaced: it holds on no date. |
| `setDate`, `setBy`, `setDateTime` | The business date on which the rate set was written, the operator who asked, and the system time. |

| The read answers | The route answers |
|---|---|
| The product | `200`, as above |
| Unknown product | `200`, `{ "outcome": "unknownProduct" }` |
| A value in the path that is no product code | `400`, `invalidRequest`, with a `detail` that names it |

**Changing the rates.**

```
POST /operator/core/products/SNZD/rate-sets
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-12-25-rates-1",
    "holdsFromDate": "2026-11-20",
    "tiers": [
      { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "4.38" }
    ]
  }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: 1 to 35 letters, digits and hyphens. The operator makes it up, new for each change. |
| `holdsFromDate` | A date that must be there: the business date from which the rates hold. It is after the core's business date. |
| `tiers` | The tiers that must be there, in the currency of the product. |

| The use case answers | The route answers |
|---|---|
| Changed | `200`, `{ "outcome": "changed", "rateSetNumber": 4 }` |
| Already changed | `200`, `{ "outcome": "alreadyChanged", "rateSetNumber": 4 }`. A repeat gets this, on any later day. |
| Refused | `200`, `{ "outcome": "refused", "reason": "notAfterBusinessDate", "businessDate": "2026-11-07" }`. The reasons are `unknownProduct` and `paysNoInterest`, with no field beside them; `wrongCurrency`, with `currency`, the currency of the product; and `notAfterBusinessDate`, with `businessDate`, the core's business date. |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**The rates on a business date.**

```
GET /operator/core/products/TNZD/rates/2026-11-15
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "productCode": "TNZD",
  "businessDate": "2026-11-15",
  "currency": "NZD",
  "paysInterest": true,
  "interestExpenseGlAccountNumber": "5010-NZD",
  "interestPayableGlAccountNumber": "2020-NZD",
  "taxPayableGlAccountNumber": "2030-NZD",
  "dayCount": "actual365",
  "days": 1,
  "daysInYear": 365,
  "rateSetNumber": 1,
  "holdsFromDate": "2026-11-01",
  "tiers": [
    { "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "1.825" },
    { "fromAmount": { "amount": "10000.00", "currency": "NZD" }, "annualRate": "3.65" },
    { "fromAmount": { "amount": "50000.00", "currency": "NZD" }, "annualRate": "5.475" }
  ]
}
```

| Field | Holds |
|---|---|
| `businessDate` | The date of the path. It may be any calendar date, also one that has not come. |
| `interestExpenseGlAccountNumber`, `interestPayableGlAccountNumber`, `taxPayableGlAccountNumber` | As in the read of a product. |
| `days`, `daysInYear` | What the day count of the product gives for the date (R14). |
| `rateSetNumber`, `holdsFromDate`, `tiers` | The rate set that holds on the date. |

For a product that pays no interest the answer ends after `paysInterest`, which is `false`. For a date that is not after the core's business date the answer never changes.

| The read answers | The route answers |
|---|---|
| The rates | `200`, as above |
| Unknown product | `200`, `{ "outcome": "unknownProduct" }` |
| Not open on the date | `200`, `{ "outcome": "notOpenOnDate", "openedDate": "2026-11-01" }`, with the date on which the product was opened |
| A value in the path that is no product code, or no date | `400`, `invalidRequest`, with a `detail` that names it |

**Opening an account, changed** (CL2, "Routes and wire shapes").

```
POST /operator/core/accounts
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-25-account-1", "customerNumber": "C100001", "productCode": "SNZD" }
```

| Field | Holds |
|---|---|
| `requestId` | As before. |
| `customerNumber` | As before. |
| `productCode` | A string that must be there: 1 to 20 capital letters, digits and hyphens. The account runs under this product, in its currency and under its GL account. |

The route has no field `currency` and no field `glAccountNumber` any more. Its answers are those of CL2, but for the reasons of a refusal, which are `unknownCustomer`, `unknownProduct` and `noAccountNumberLeft`, each with no field beside it.

**Reading an account and reading a customer, changed.** The answer of `GET /operator/core/accounts/{accountNumber}` has one more field, `productCode`, after `customerNumber`. In the answer of `GET /operator/core/customers/{customerNumber}` each account of `accounts` has it, after `accountNumber`. It is left out for an account of CL.

## Test list

Tests are in these projects.

- `Core.Products.Tests`, which is new: the domain code, with no database; the two use cases and the reads, four with PE1 and five since [PE6](pe6-interest-after-a-back-dated-posting.md) (R6), each against a database; and the operator routes, with the table of `Core.Products` in the operator frame.
- `Core.Accounts.Tests`: the opening of an account under a product, the reads, and the changed route.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script checks, the scripts and the models; the references.
- `Testing.Tests`: the fixture, and the check of the products.
- `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise, it runs on the shared test database, whose business date is 2030-01-01, in fast-forward, and whose ledger currencies are NZD, USD, JPY and KWD (CL3 R27). It opens GL accounts, products and customers of its own, so it meets no other test. In a test, **deposits** is a liability with a subledger and **cash** is an asset, each in NZD and each opened for that test; "deposits in USD" is the same in another currency. **A savings product** is a product of the test's own under deposits, which pays interest, with actual/365 and one tier from 0.00 at 3.65. **A plain product** is one under deposits that pays none. **The three tiers** are those of `TNZD` (R25). "A core in fast-forward" is a fresh test database whose first business date is 2027-03-01, with the ledger currency NZD and deposits. "A start alone" is what it is in the test list of CL1. The day counts are those that the hosts compose, unless the test names another.

### R1 The project

In `Architecture.Tests`, by the tests that are there, with these cases beside them:

- The table has sixteen rows. `Core.Products` may reference `Core.Ledger`, `Primitives` and `Platform`. `Core.Accounts` may reference `Core.Products`.
- A reference from `Core.Products` to `Core.Accounts`, to `Channels`, to `Payments` or to `Backends.Port` is a failure. So is one from `Core.Ledger` to `Core.Products`, and one from `Channels` to `Core.Products`.
- `DateTime.UtcNow` in a type of `Core.Products` is a failure, and so is `Math.Round` of a `decimal` there, and a conversion of a `decimal` to a `double` in its domain code.
- The solution lists `Core.Products` and `Core.Products.Tests`, and the real tree has no failure.

### R2 to R5 The scripts, the rights and the models

In `SchemaApplicator.Tests`, the checks, each on a set of scripts that the test makes:

- A script whose owner is `Core.Products` and that creates a table in `core` has no failure. One that creates a table in `channels` is a failure, and so is one that denies a right to `channels_module`.
- A foreign key from a table of `Core.Products` to a table of `Core.Ledger`, and one from a table of `Core.Accounts` to a table of `Core.Products`, have no failure. One from a table of `Core.Products` to a table of `Core.Accounts`, and one from a table of `Core.Ledger` to a table of `Core.Products`, are each a failure. The failure of SK2 R36 that was there is still one.

By the tests that are there: both scripts keep SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; the model of `ProductsDbContext` agrees with the database, and its project owns its three tables; the model of `AccountsDbContext` agrees with the database, with the new column; and the model of `LedgerDbContext` agrees as it did.

In `Core.Products.Tests`, as `mybank_core`, on a fresh test database, with rows that the test writes itself, with deposits, deposits in USD, a second liability with a subledger in NZD, a liability with no subledger, and cash:

- Three products are inserted: one that pays interest and one that pays none, both under deposits, and one that pays interest under deposits in USD.
- **A product.** These are refused: a second product with one code; a product in USD under deposits in NZD; one under cash, written with either answer about a subledger; one under the liability with no subledger; one under a GL account number that the chart does not have; one that pays interest with no day count, and with an empty one; one that pays none with a day count; an empty code; an empty name.
- **A rate set.** The first rate set of a product is inserted, and a second and a third from one later date, and a fourth from a date between. These are refused: a first rate set with a request id; a first that holds from another date than the one it was set on; a number of 0; a rate set of the product that pays none, written with either answer; a rate set in USD of a product in NZD; a rate set of a product code that no product has; a later rate set with no request id, and with an empty one; a later one that holds from the date it was set on, and from an earlier date; a second rate set with one number; a second with one request id. The first rate sets of two products, each with no request id, are both inserted.
- **A tier.** A tier from zero at the place 1 is inserted, and three tiers of another rate set, the last at a rate of 0, and a tier at a rate of 100. These are refused: a first tier from 100.00, and from -1.00; a second tier from zero; a rate of 100.0001, and of -0.0001; a place of 0, and of 11; a tier in USD of a rate set in NZD; a tier of a rate set that is not there; two tiers of one rate set from one amount; a second tier at one place.
- An `UPDATE` and a `DELETE` of a product, of a rate set and of a tier are refused with SQL Server's error 229.
- **An account.** With a customer: an account under the product, in NZD under deposits, is inserted, and an account with no product. These are refused: an account in USD under the product in NZD; an account under the product and under the second liability; an account under a product code that no product has. An `UPDATE` that gives the account with no product a product is refused with error 229.
- As `mybank_channels`: a `SELECT` from `core.Product` is refused.

### R6, R9, R10 What a product and its rates hold

With no database:

- **The product code.** `SNZD`, `A`, `SAVER-2027` and a code of 20 characters make one. The empty text, 21 characters, `snzd`, `S NZD` and `SNZD` with a space after it make none.
- **The name.** As the name of a GL account (CL3): 70 characters are taken, the empty text, 71 characters and a name with a line feed are not.
- **The annual rate, read.** `3.65`, `1.825`, `0`, `0.0001`, `100`, `100.0000` and `3.6500` each make a rate. The empty text, `-1`, `+1`, `100.0001`, `101`, `3.65000`, `3.`, `.5`, `03.65`, `1e1`, `3,65`, `3.65` with a space after it and `1 000` make none.
- **The annual rate, written.** 3.65 is `3.65`, 1.825 is `1.825`, 0 is `0`, 100 is `100`, and the rate that `3.6500` made is `3.65`. The rates that `3.65` and `3.6500` made are the same.
- **The tiers.** One tier from 0.00 makes tiers. So do the three tiers, and ten tiers. These make none: no tier; eleven tiers; a first tier from 0.01; a second tier from the amount of the first; a third tier from below the second; a tier from below zero; tiers in NZD and in USD together.
- **Tiers in other currencies.** Tiers in JPY from 0 and from 1000000 make tiers, and so do tiers in KWD from 0.000 and from 1000.500.
- **The same tiers.** The three tiers, and the three tiers written again, are the same. They are not the same as the three tiers with one rate changed, with one amount changed, or with the third left out.
- **The parts of a balance.** For the three tiers, each row of the table "The parts of a balance, by hand" gives its parts, with the rates 1.825, 3.65 and 5.475 beside them. For every balance of the table above zero the parts add up to the balance.
- **The parts, with one tier.** For one tier from 0.00 at 3.65: 250.00 gives 250.00, and -250.00 and 0.00 give 0.00.
- **The parts, in other currencies.** For the tiers in JPY, a balance of 1500000 gives 1000000 and 500000. For the tiers in KWD, a balance of 1000.501 gives 1000.500 and 0.001.
- A balance in USD against tiers in NZD is a mistake of the caller, and throws.

### R11 Which rate set holds

With no database, with the rate sets of "What was found": 1 from 2026-11-01, 2 from 2026-12-01, 3 from 2026-12-01 and 4 from 2026-11-20.

- **On a date.** None holds on 2026-10-31. 1 holds on 2026-11-01 and on 2026-11-19. 4 holds on 2026-11-20 and on 2026-11-30. 3 holds on 2026-12-01 and on 2027-06-01.
- **The spans.** 1 holds to 2026-11-19. 2 is replaced by 3. Nothing ends 3 yet. 4 holds to 2026-11-30.
- With the first rate set alone: it holds on its date and on every later one, and nothing ends it.
- With three rate sets from one date, 2, 3 and 4: 2 is replaced by 3, 3 by 4, and 4 holds.
- With no rate set, none holds on any date.

### R14 The day count

With no database:

- **The word.** `actual365`, `a` and a word of 20 characters make one. The empty text, 21 characters, `Actual365`, `actual/365` and `actual 365` make none.
- **actual/365.** Its word is `actual365`. It gives 1 day of 365 for 2027-03-01, for 2028-02-28, for 2028-02-29, for 2028-12-31 and for 2027-12-31. Over the 366 dates of 2028 it gives 366 days, and over the 365 of 2027 it gives 365.
- **The day counts of a core.** Composed with actual/365, they give it for `actual365` and none for `actual360`. Two day counts with one word make none.
- **Another day count.** A day count of the test's own, `test360`, gives 1 day of 360 for every date but the 31st of a month, for which it gives 0 of 360. Composed beside actual/365, both are given by their words.

### R7, R8 Opening and reading a product

- **Opened, with interest.** A savings product is opened: the answer is opened. The row holds the code, the name, NZD, the GL account number of deposits, that it pays interest, `actual365`, the business date 2030-01-01, the name of who asked and the test's instant. It has one rate set: the number 1, from 2030-01-01, set on 2030-01-01, with no request id, and one tier from 0.00 at 3.65.
- **Opened, with none.** A plain product is opened. Its row has no day count, and it has no rate set.
- **Opened, with tiers.** A product with the three tiers is opened, and its first rate set has them, at the places 1 to 3.
- Two products under one GL account are both opened. A product under deposits in USD, with a tier in USD, is opened.
- **A repeat.** The same request again answers already open, also under another name of who asks. There is one row, and one rate set.
- **Open otherwise.** The code of a savings product with another name; with the plain content; with another day count that the core knows, composed with `test360`; with a rate of 3.66; with a second tier; and under a second liability with a subledger: each answers open otherwise, with the name, the currency, the GL account number, that it pays interest, `actual365` and the one tier of the product that is there. Nothing is written.
- **A repeat after a change.** After a change of the rates of a savings product (R12), the request that opened it answers already open.
- **Refused**, each with its reason, and each leaving no row: the day count `actual360`, `unknownDayCount`; a GL account number that the chart does not have, `unknownGlAccount`; cash, `noSubledger`; a liability with no subledger, `noSubledger`; USD under deposits in NZD, with a tier in USD, `wrongCurrency`, with NZD. A request with an unknown day count and an unknown GL account is refused `unknownDayCount`. A request that was refused is opened under the same code once what was wrong is put right.
- **The content.** With no database: a content that pays interest with no day count, with no tiers, or with tiers in another currency than its own makes none, and so does one that pays none with a day count or with tiers.
- **Two at once.** On a core in fast-forward, two requests for one code with the same content, begun together: one answers opened, the other already open, and there is one row and one rate set. Two for one code with two names: one answers opened, the other open otherwise.
- **One role for a GL account.** With a product open, another whose interest payable is the tax payable of the first is refused, `interestGlAccount` with `otherRole`, and one whose tax payable is the interest payable of the first, `taxGlAccount` with `otherRole`. One that names the same GL accounts in the same roles is opened. Two products of two codes that give two GL accounts opposite roles, begun together: one is opened and the other is refused.
- **Not taking business.** After a start alone, an opening gives "try again later", with no row, and so does the repeat of a product that was opened before the start. On a fresh database with no first business date an opening gives "try again later".
- **Read.** The read of a savings product gives what the opening wrote, with its one rate set, which nothing ends yet. The read of a plain product gives no day count and no rate set. A code that no product has answers unknown product. The read gives no request id.
- **Every product.** Three products that a test opens, with the codes that the fixture made, are in the list of every product, in the order of their codes as the binary collation orders them, each with what the opening wrote and with no rates. On a core in fast-forward with no product the list is empty.
- After a start alone both reads answer as before.

### R12 Changing the rates

- **Changed.** The rates of a savings product are changed from 2030-01-02 to one tier at 4.38: the answer is changed, with the number 2. The rate set holds the number, the date, the business date 2030-01-01 as the date on which it was set, the name of who asked, the test's instant, the request id and the tier.
- **To tiers, and back.** A change to the three tiers, and a later one to one tier, are each changed.
- **A repeat.** The same request again answers already changed, with the same number, also under another name of who asks. There is one rate set for the request id.
- **Request id reused.** The request id of a change with another date, with another rate, with a second tier, and for another product each answer request id reused. Nothing is written, and one entry of level `Warning` is logged.
- **Refused**, each with its reason, and each leaving no rate set: a code that no product has, `unknownProduct`; a plain product, `paysNoInterest`; a tier in USD for a product in NZD, `wrongCurrency`, with NZD; the date 2030-01-01, `notAfterBusinessDate`, with 2030-01-01; the date 2029-12-31, the same. A request with a tier in USD and the date 2030-01-01 is refused `wrongCurrency`. A request that was refused for its date is changed under the same request id with a later date.
- **The numbers.** On a core in fast-forward, three changes of one product are the rate sets 2, 3 and 4. A refusal between them takes no number. The changes of a second product begin at 2 again.
- **Out of the order of the dates.** On a core in fast-forward: a change from 2027-04-01, and then one from 2027-03-20. On 2027-03-19 the first rate set holds, on 2027-03-20 and on 2027-03-31 the rate set 3, and on 2027-04-01 the rate set 2.
- **Replaced.** On a core in fast-forward: a change from 2027-04-01 at 36.5, and then one from 2027-04-01 at 3.65. On 2027-04-01 the rate set 3 holds. The read of the product gives the rate set 2 as replaced by 3, and both rows are there. The request of the rate set 2 again, under its own request id, answers already changed, with the number 2, and writes nothing: the rate set 3 still holds.
- **Taken back.** A change from 2027-04-01 at 4.38, and then one from 2027-04-01 with the tiers of the first rate set: on 2027-04-01 the rates are 3.65.
- **The past does not change.** On a core in fast-forward: a savings product is opened on 2027-03-01, and its rates are changed from 2027-03-03. The business date is moved to 2027-03-03. A change from 2027-03-03 is refused, `notAfterBusinessDate`, with 2027-03-03, and so is one from 2027-03-02. A change from 2027-03-04 is the rate set 3. The rates on 2027-03-01 and 2027-03-02 are those of the rate set 1, and on 2027-03-03 those of the rate set 2, as they were before the last change.
- **Two at once.** On a core in fast-forward, two requests with one request id, begun together: one answers changed, the other already changed, with one number, and there is one rate set. Two for one product with two request ids, begun together: both answer changed, with the numbers 2 and 3.
- **One after the other.** The test holds the row of the product with an update lock, in a transaction of its own, as the module login. A change of that product that is begun then waits, and `sys.dm_tran_locks` shows a request that waits (CL1 R32, as the way to see one). When the test ends its transaction, the change ends, and answers changed. A change of another product does not wait for that row, and neither does an opening of an account under the product.
- **Not taking business.** After a start alone, a change gives "try again later", with no rate set. The repeat of a change that was made before the start answers already changed.

### R13 The rates on a business date

- **One product.** For a savings product, on 2030-01-01: NZD, that it pays interest, `actual365`, 1 day of 365, the rate set 1 from 2030-01-01, and its tier. After a change from 2030-01-05: the rate set 1 on 2030-01-04, and the rate set 2 on 2030-01-05 and on 2031-01-01.
- For a product with the three tiers the read gives them in the order of their places.
- For a plain product: that it pays none, and no day count, no numbers and no rate set.
- For 2029-12-31, the day before the product was opened: not open on the date, with 2030-01-01. A code that no product has answers unknown product.
- **A leap day.** For 2032-02-29 the read gives 1 day of 365.
- **Another day count.** On a core in fast-forward, composed with `test360` beside actual/365: a product is opened with `test360`. On 2027-03-30 the read gives 1 day of 360, and on 2027-03-31 it gives 0 of 360.
- **A day count that the core does not know.** On a core in fast-forward: a product is opened with `test360`, and is then read by a core that is composed with actual/365 alone. The read of the rates fails, and gives no answer. The read of the product gives its word.
- **Every product.** On a core in fast-forward: a savings product and a plain product are opened on 2027-03-01, the business date is moved to 2027-03-02, and a third product is opened. For 2027-03-01 the read gives the first two, in the order of their codes. For 2027-03-02 it gives the three. For 2027-02-28 it gives none.
- After a start alone both reads answer as before.

### R16 to R18 An account under a product

In `Core.Accounts.Tests`. The tests of CL that open an account do so under a product from now on, by the fixture (R23), and pass as they did.

- **Opened.** With a customer and a savings product of the test's own, an account is opened. The row holds the product code, NZD and the GL account number of deposits. The read of the account gives the product code, and the read of the customer gives it for the account.
- An account under a plain product is opened, and one under a product in USD is in USD, under deposits in USD.
- **A repeat.** The same request again answers already opened, with the same account number.
- **Request id reused.** The request id of an account with another customer, and with another product of the same currency and the same GL account, each answer request id reused.
- **Refused.** A product code that no product has: `unknownProduct`, with no row, and the count of the series as it was. A request with an unknown customer and an unknown product is refused `unknownCustomer`.
- **Nothing is booked**, and the account has its balance row, as in CL2 and CL7.
- **Posted to.** An account under a savings product is credited and debited (CL7), and its balance is what the postings made it: no interest is added.
- **An account of CL.** On a fresh test database, with an account that the test writes itself, with its balance row and with no product: the read of the account gives no product code, and so does the read of its customer. A credit to it is posted. A request under its request id, with its customer and a product, answers request id reused.
- **In pages.** On a core in fast-forward, with five accounts under two products and the account of CL of the test above as a sixth, written by the test: with no id and the size 4 the read gives the first four, in the order of their ids, each with its account id, its account number, its product code or none, NZD and its opening date. With the fourth id and the size 4 it gives the last two. With the sixth id it gives none. With the size 1,000 it gives the six.
- A size of 0 and one of 1,001 are a mistake of the caller, and throw.
- After a start alone the read in pages answers as before.

### R19, R20 What is logged

- An opening of a product logs one entry of level `Information`, with the product code, the currency, the GL account number, whether it pays interest and who asked. A change logs one, with the product code, the number of the rate set, the date, the request id and who asked.
- A refusal logs one entry of level `Information`, with the product code and the reason. A repeat logs none.
- An opening of an account logs the product code, and no GL account number.
- **Run once more.** The test holds the table of the tiers so that it is read and not written, and lets it go when the second run is about to write. With a lock time-out of 200 milliseconds the first run of an opening of a product loses the lock, and the second opens the product: there is one row and one rate set, and one entry is logged. The same for a change: there is one rate set of the number 2, and one entry.

### R21 The operator routes

In `Core.Products.Tests`, with the table of `Core.Products` in the operator frame, on the shared test database unless the test needs a core of its own.

- `POST /operator/core/products` answers `opened`, then `alreadyOpen`; `openOtherwise` for the code with another name, with `name`, `currency`, `glAccountNumber`, `paysInterest`, the two GL accounts of interest, `dayCount` and `tiers`; and for a plain product `openOtherwise` with neither `dayCount` nor `tiers`. It answers `refused` with each of `unknownDayCount`, `unknownGlAccount`, `noSubledger` and `wrongCurrency`, the last with `currency`.
- It answers `400`, and writes nothing, for: no `productCode`; a code in small letters; no `name`; a name of 71 characters; the currency `XXX`; a GL account number in small letters; no `paysInterest`; `paysInterest` as the string `yes`; `paysInterest` `true` with no `dayCount`, and with no `tiers`; `paysInterest` `false` with a `dayCount`, and with `tiers`; the day count `Actual365`; `tiers` that is empty; eleven tiers; a first tier from `1.00`; a second tier from the amount of the first; a tier in another currency than `currency`; an amount `10.005` in NZD; an `annualRate` that is a JSON number; the rates `100.0001`, `-1` and `3.65000`; and a body with a field `holdsFromDate`.
- `GET /operator/core/products` gives `products`, with the test's products among them, in order, and a plain product with no `dayCount`.
- `GET /operator/core/products/{productCode}` gives `found` with the fields of "Routes and wire shapes"; `annualRate` as `3.65` for a rate that was sent as `3.6500`; and `unknownProduct`. It answers `400` for `snzd`.
- `POST /operator/core/products/{productCode}/rate-sets` answers `changed` with `rateSetNumber` 2, then `alreadyChanged` with the same, `409` for the request id with another date, and `refused` with each of `unknownProduct`, `paysNoInterest`, `wrongCurrency` with `currency`, and `notAfterBusinessDate` with `businessDate`.
- It answers `400`, and writes nothing, for: no `requestId`; a request id of 36 characters; no `holdsFromDate`; the date `2030-02-30`; no `tiers`; tiers that R10 does not allow; and a body with a field `dayCount`.
- On a core in fast-forward, after the changes of "Out of the order of the dates" and one that replaces: the read of the product gives `holdsToDate` for a rate set that another ends, neither field for the one that nothing ends, and `replacedBy` with no `holdsToDate` for the one that was replaced.
- `GET /operator/core/products/{productCode}/rates/{businessDate}` gives `found` with the fields of "Routes and wire shapes", `days` and `daysInYear` as numbers; for a plain product `found` with `paysInterest` `false` and nothing after it; `notOpenOnDate` with `openedDate`; and `unknownProduct`. It answers `400` for the date `2030-13-01` and for `today`.
- Each `POST` leaves the operator's name in the row that it wrote.
- On a database with no first business date each `POST` answers `503`, `unavailable`, and each `GET` its result.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`.

In `Core.Accounts.Tests`:

- `POST /operator/core/accounts` with `productCode` answers `opened`, then `alreadyOpened`, `409` for the request id with another product, and `refused` with `unknownProduct`.
- It answers `400`, and writes nothing, for: no `productCode`; a product code in small letters; a body with a field `currency`; and a body with a field `glAccountNumber`.
- `GET /operator/core/accounts/{accountNumber}` gives `productCode`, and `GET /operator/core/customers/{customerNumber}` gives it for each account.

### R22 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. NZD and USD are kept, and a liability with a subledger is opened in each. The five products of R25 are opened under them, and each is read. A customer is opened, and gets an account under `SNZD` and one under `CUSD`: `99-0001-0500007-000` in NZD and `99-0001-0500015-000` in USD, each read with its product code. The rates of `SNZD` are changed from 2027-03-03. The date is closed twice by close requests, with `Core__Eod__Interval` of `00:00:01`. The rates of `SNZD` on 2027-03-02 are those of the rate set 1, and on 2027-03-03 those of the rate set 2. The balance of each account is zero.
- **The hosts stop and start.** In a run of its own, with the products and the accounts of the run above, both hosts are stopped and started on the same database: the products, their rate sets and the accounts are as they were.
- `/health` of both hosts is what it was before PE1.
- At the contract's address each of the five paths answers `404` with no body, and `bank-worker` serves none of them.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Products` and its references keep the allow-list, its domain code keeps SK4, and its code names no table of another project (CH2 R14 and R15). The code of `Core.Accounts` names no table of `Core.Products`.

### R23, R24 The fixture and the check

In `Testing.Tests`:

- Two product codes that the fixture makes differ.
- A product that the fixture opens is read, with the name of `test-fixture` as who opened it. With nothing given it pays no interest, and stands under a liability with a subledger, in the currency that the test named, that the chart has. Given a day count and tiers it pays interest, and has them. Given a GL account of the test's own, it stands under that one.
- An account that the fixture opens has a product, which pays no interest. Given a product, the account runs under that one. An account that holds money has a product too.
- On a database with no first business date the fixture throws.
- **The check passes** on a core in fast-forward after products were opened, rates were changed, one of them replaced, and accounts were opened.
- **The check fails**, each on a fresh database with rows that the test writes as the owner login, and each with a message that names the product or the account: a product that pays interest with no rate set; a first rate set that was set on another date than the one on which its product was opened; rate sets with the numbers 1 and 3; a rate set that was set before the one below it; a rate set that was set on a date after the business date; a rate set with no tier; tiers at the places 1 and 3; a third tier from below the second; an amount of 10.005 in NZD; a product that was opened before its GL account; a day count `Actual/365`; and an account that was opened before its product.

### R25, R26

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running, when PE1 landed: the products named no GL account of interest or of tax then, and `CNZD` and `CUSD` paid no interest. The requests are those of "Routes and wire shapes".

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The first business date `2026-11-01` is set, in fast-forward (CL1), and the chart of CL3 R29 is made. The list of the products is empty.
2. The five products of R25 are made: each answers `opened`. `SNZD` again answers `alreadyOpen`. `SNZD` with another name answers `openOtherwise`, with what `SNZD` holds.
3. Each of these answers `refused` with its reason: a product in USD under `2010-NZD`; one under `1010-NZD`; one under `9999-NZD`; and one with the day count `actual360`. A product that pays interest with no tiers answers `400`.
4. The list has the five, in the order `CNZD`, `CUSD`, `SNZD`, `SUSD`, `TNZD`. The read of `TNZD` gives its three tiers. The rates of `TNZD` on `2026-11-01` give `days` 1 and `daysInYear` 365, and on `2026-10-31` the answer is `notOpenOnDate`.
5. A person is opened, `C100001`, and gets an account under `SNZD`: `99-0001-0500007-000`. Its read gives `productCode` `SNZD`, `currency` `NZD` and `glAccountNumber` `2010-NZD`. An account under `XNZD` answers `refused`, `unknownProduct`. A request with `currency` and `glAccountNumber`, as it was before PE1, answers `400`.
6. The rates of `SNZD` are changed from `2026-11-03` to 4.38: `changed`, with `rateSetNumber` 2. The same request again answers `alreadyChanged`. A change from `2026-11-01` answers `refused`, `notAfterBusinessDate`. A change of `CNZD` answers `refused`, `paysNoInterest`.
7. A change of `SNZD` from `2026-12-01` to 36.5, and then one from `2026-12-01` to 3.65. The read of `SNZD` gives the rate set 3 with `replacedBy` 4, the rate set 1 with `holdsToDate` `2026-11-02`, and the rate set 2 with `holdsToDate` `2026-11-30`.
8. The account is credited with 500.00 (CL7), and the business date is closed twice (CL1). It reads `2026-11-03`. The rates of `SNZD` on `2026-11-02` are 3.65, and on `2026-11-03` they are 4.38. A change from `2026-11-03` is refused. The balance of the account is 500.00: nothing earns interest yet.
9. The AppHost is stopped and started without `--reset`. The products, their rate sets and the account are as they were.
10. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The project `Core.Products`, and what may reference it** (R1). The red commit has the project, with its three references, and its test project, both in the solution; the tests of `Architecture.Tests` fail because the table has no such project. The green commit adds the row and the reference that `Core.Accounts` may have, and the amendment of ADR 0001.
2. **The script checks know `Core.Products`** (R2, for SK2 R32, R35 and R36). Red, then green.
3. **The tables of products and rates, and their rights** (R2 to R5). The red commit has the first script without its three `DENY` lines, `ProductsDbContext`, and the tests of the database, which fail because an update of a product succeeds. The green commit adds the three lines.
4. **What a product and its rates hold** (R6, R9, R10 and R11, with no database): the product code, the annual rate, the tiers and the parts of a balance, which rate set holds, and the spans. Red, then green.
5. **The day count** (R14). Red, then green.
6. **Opening a product, and reading products** (R7, R8, and R19 and R20 for them). Red, then green.
7. **Changing the rates** (R12, and R19 and R20 for it). Red, then green.
8. **The rates on a business date** (R13). Red, then green.
9. **The fixture's products, and the check of the products** (R23 for a product, R24). `Testing` references `Core.Products`. Red, then green.
10. **The product of an account, in the database** (R2 to R5, for the second script). The red commit has the script with the column and without the foreign key, the model, and the tests of the database, which fail because an account in USD under a product in NZD is inserted. The green commit adds the foreign key.
11. **An account is opened under a product** (R16, R17, the first part of R18, R20 for it, R23 for an account, and R21 for the changed route and the two changed reads). `Core.Accounts` references `Core.Products`. The fixture opens every account under a product, and the tests of CL that open an account pass by it. The route that opens an account takes the product code from this step on, since what it calls is given nothing else. Both hosts compose the store, the day counts and the reads of `Core.Products` from this step on (R22), since the opening of an account asks for a product. The tests of the hosts open the products that they need by the fixture until step 14. Red, then green.
12. **The accounts with their products, in pages** (R18). Red, then green.
13. **The operator routes of products** (R21). The table of `Core.Products`, and `docs/operator-routes.md`. Red, then green.
14. **`bank-api` serves the routes of products** (R22). It composes the use cases of R7 and R12, and hands the operator frame the table of step 13. The red commit has the tests of `Hosts.Tests`, which fail because `bank-api` does not serve those routes.
15. **Wiring: how to work** (R25, R26). The guides, and the ten steps shown by hand.

Packages used: none that the projects do not have.

PE1 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Product code", "Annual rate", "Rate set" and "Tier". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 7, rows 7 to 11: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | "What is left open": PE1 builds no calendar of working days, and nothing of a product asks for one (R15). Point 3, as first used by a parameter: a rate set holds from a business date, and one that is written holds from a date after the core's business date (R11, R12). |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Context: rates, tiers and the day count are fixed by PE1, and the formula is still PE2's. Points 10 and 14: an annual rate is a percentage, a `decimal` from 0 to 100 with four decimal places, in a `decimal(7,4)` column (R5, R9). Point 13: the currency of the amount of a tier is a column of its own row, and a foreign key keeps it the currency of the product (R4). Point 21: a day count gives whole numbers and no quotient (R14). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31: opening a product names a state, and a change of rates has a request id, because a late repeat of a change that was replaced would otherwise replace the one that put it right (R7, R12). |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Point 3 and "What is left open": an account does not change its product, so it never moves from one GL account to another. A product names the GL account that its accounts stand under, and several products may name one (R6, R16). |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../README.md](../README.md) | Section 7, rows 7 to 11, as decided. The tracking table. "Current work". |
| Step 1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments; [../adr/README.md](../adr/README.md) | Points 5 and 17: the row of `Core.Products`, what it may reference, and that `Core.Accounts` may reference it. Point 22 and "What is left open": the direction between accounts and products is drawn, with products below. The change that `adr/README.md` expects. |
| Step 1 | [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md), [sk4-code-checks-of-the-architecture-test.md](sk4-code-checks-of-the-architecture-test.md), [../glossary.md](../glossary.md) | SK1 R7, and SK4's "The projects above the hosts": ten rows, with `Core.Products`. "Business code": the same. |
| Step 2 | [sk2-schema-applicator-and-test-database.md](sk2-schema-applicator-and-test-database.md); [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | SK2 R32, R35 and R36: the owner `Core.Products`, and the directions of a foreign key inside `core` (R2). ADR 0002 points 16 and 17: the same. |
| Step 3 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: a product, a rate set and a tier are written once (R3). Point 17: the first foreign key from a table of `Core.Products` to a table of `Core.Ledger`. |
| Step 9 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | R27 and R28: what `Testing` gives a test of products, and the check that stands beside the ledger's (R23, R24). |
| Step 10 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md); [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | CL2 R3, R4 and "Tables": the column, and what keeps an account to its product (R4, R5). ADR 0002 point 17: the first foreign key from a table of `Core.Accounts` to a table of `Core.Products`. |
| Step 11 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | CL2 R8, R11 to R13, R15 and R18, "Domain types" and "What these rules do not see": an account under a product (R16 to R18, R20, R23). CL7 R23: the account that holds money has a product. CL2 R16 and "Routes and wire shapes": the fields of the three changed routes. |
| Step 11 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 20: `Core.Accounts` asks `Core.Products` for a product through its public read, and holds the product code. It no longer asks the ledger for a GL account when it opens an account (R17). |
| Step 11 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The changed request that opens an account (R21). CL1 R27: the store, the day counts and the reads of `Core.Products` that both hosts compose, and CL2 R17: with what `Core.Accounts` is composed (R22). |
| Step 12 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 20: the first read of `Core.Accounts` over many accounts at once, in pages by the account id (R18). |
| Step 13 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The five routes of R21, each with its `curl` request. CL1 R25: `Core.Products` gives a table of its own, with five routes. |
| Step 14 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | CL1 R27: the use cases and the table of `Core.Products` that `bank-api` composes (R22). |
| Step 15 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R26 lists. |
| When PE1 lands | [../glossary.md](../glossary.md) | The rows "Product", "Day count", "Account", "Reference data", "Request id" and "Dormant account", as built. |
| When PE1 lands | [lg2-reference-data.md](lg2-reference-data.md) | LG2 R7: where the new core's corporate products differ from the legacy bank's, which have a rate of 0 (R25). |
| When PE1 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. |
