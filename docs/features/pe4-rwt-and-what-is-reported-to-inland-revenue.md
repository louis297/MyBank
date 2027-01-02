---
title: "PE4: RWT, and what is reported to Inland Revenue"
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
  - docs/consumers/mywealth.md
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
  - docs/features/lg2-reference-data.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe1-products.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# PE4: RWT, and what is reported to Inland Revenue

The fifth item of the [PE roadmap](../roadmaps/pe-products-and-eod.md). It builds points 36 to 39 of [ADR 0009](../adr/0009-accrual-interest-payment-and-withholding-tax.md), which say how tax follows an interest payment. It relies on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 23 to 25 and 29 to 32 for rounding and for a tax amount that is worked out from money; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 14 and 16 to 22 for the core projects and for domain code; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 17 and 38 to 43 for tables that are written once, locks, and work in pages; on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 10, 15, 37 and 46 for the posting kind, the posting reference and the GL accounts of a posting to an account; on [PE2](pe2-accrual-and-interest-payment.md) for the interest payment, the bank posting, the pay step and rounding; on [PE6](pe6-interest-after-a-back-dated-posting.md) for what a back-dated posting changes of interest; on [PE1](pe1-products.md) for products and for a parameter that holds from a business date; and on [CL2](cl2-customers-and-accounts.md) for customers, the customer kind, and a rule that is replaceable.

This spec was written on 2026-12-26, when PE6 had landed, and was accepted on that day. One of its choices was the user's to make first, and the user made it on the same day: a product whose accounts a first consumer uses pays interest, with two entries, the interest and the tax (PE roadmap, section 7, row 27; "The choices the roadmap and ADR 0009 left").

## Summary

PE4 makes the new core withhold tax from the interest that it pays. After it every interest payment, on the cycle and off it, has its tax: the tax rule is given the money of the payment and the tax data of the customer, and gives the tax, which is debited from the account in the transaction of the payment and credited to a GL account for tax payable. The first tax rule is New Zealand's resident withholding tax, with a rate for each customer, and it can be replaced. An operator gives a customer its tax data, which holds from a business date and never changes afterwards. An operator reads what the bank would report to Inland Revenue for a calendar month or for a year: each account's interest and tax, and totals that are set against what the GL holds.

It adds:

- two schema scripts. One is `Core.Products`', and gives a product the GL account that its tax is booked to. The other is `Core.Interest`'s, with two tables, each written once: the tax data of the customers, and the withholdings;
- in `Core.Ledger`: the posting kind `tax`, and a read of the lines of a GL account that have one posting kind;
- in `Core.Products`: the tax payable of a product, in its opening and in its reads;
- in `Core.Accounts`: the customer of an account, with its kind, in the reads over many accounts, and a read of the customers of a list;
- in `Core.Interest`, in a namespace of its own: the tax rule, as an interface, and New Zealand's rule; a customer's tax data, with the use case that sets it and its reads; the withholding of an interest payment, on the cycle and off it; the tax in the read of the interest payments; and the tax report, with its lines;
- four operator routes in the table of `Core.Interest`, and six routes that change;
- in both hosts: the tax rule that the core is composed with. No setting, no health check and no step of EOD is added;
- in `Testing`: a product that names its tax payable, a customer with tax data, and the check of tax.

It adds no project. When PE4 has landed, the repository has these new files:

```
database/schema/
  0027_product_tax_gl_account.sql
  0028_tax.sql
```

It leaves these to later items:

- the file that Inland Revenue takes, and sending it: not planned (PE roadmap, section 6). PE4 builds the figures, as a read. The file would also need what the bank does not hold: a contact address and a date of birth of each customer (R22);
- paying the tax over to Inland Revenue: not built. It is a GL posting that an operator can make since CL3, and the tax report is not moved by it (R21);
- an amount in NZD for tax that was withheld in USD: not planned (ADR 0004 point 5);
- trustees, Māori authorities, joint accounts, non-residents and the non-resident withholding tax, the approved issuer levy, and a tax certificate for a customer: not planned (PE roadmap, section 6). A customer is a person or an organisation, an organisation is taken to be a company, and an account has one customer (R10);
- reading Inland Revenue's register of exemptions: not built. An operator looks a customer up there, and says in the tax data that the customer is exempt (R10);
- a record of a tax that an operator put right by hand: not built. What was withheld wrongly is put right as money, and the tax report does not hold it (R19);
- a net form of interest, in one posting: not built. The user decided for two entries (ADR 0009, "Alternatives considered"; PE roadmap, section 7, row 27);
- interest on the corporate products of the legacy bank: not planned. They have a rate of 0 (LG2 R7), and those of the new core do not (R18). A migration changes nothing about it: a corporate account is taken on under `CNZD` or `CUSD`, brings no interest, and earns from the business date of the load ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R32);
- a product of PE2 that gets its tax payable later: not planned. A local database is reset (R4);
- interest and tax as statement entries, and the new-core adapter: [MG1](mg1-the-new-core-as-the-second-backend.md) R10 and R38. The comparison of the new core's tax with Fineract's, which rounds a half to even (LG6 R16): MG8. PE4 says what the new core does;
- the year of the closing demo, as a table by hand: the guide that says how the demo is run (PE roadmap, section 7, row 6). PE4 has the examples of its own rules, and a test that holds a year of tax to a calculation of its own (R30).

### The choices the roadmap and ADR 0009 left

ADR 0009 settles how tax follows an interest payment (points 36 to 39). This spec decides rows 25, 26 and 28 of section 7 of the PE roadmap, and holds what the user decided of row 27.

| Choice | Decided | Rule |
|---|---|---|
| Where tax is (row 2) | In `Core.Interest`, apart by the namespace `MyBank.Core.Interest.Tax` and by the interface of the tax rule. Its domain code is in `MyBank.Core.Interest.Tax.Domain`, where ADR 0001 point 14 wants it. No project is added. | R8 |
| What the tax rule answers (row 25) | Four questions: which text is a tax number; which tax data a customer of a kind may have; how a customer is treated, and at which rate; and what is withheld from an amount of interest at a rate. The suggestion had two. | R8 |
| Who is taxed at which rate (row 25) | As Inland Revenue's rule says, read on 2026-12-26. A person who gave an IRD number chooses 10.5%, 17.5%, 30%, 33% or 39%, and is taxed at 33% with none chosen. An organisation is taken to be a company: it chooses 28%, 33% or 39%, and is taxed at 28% with none chosen. Whoever gave no IRD number is taxed at 45%. A customer who is exempt has nothing withheld. | R10 |
| The rounding mode of RWT (ADR 0004 point 24) | Half away from zero, which is the bank's own mode. No rule that was read names one: the Acts and the payer's guide say nothing of rounding, and Inland Revenue takes amounts in whole cents. | R11 |
| A tax that rounds to zero (row 25) | It makes no posting, as suggested. The withholding is still written, with an amount of zero. | R15 |
| What a customer's tax data is (row 26) | Records that are written once, each with a number of its customer and a business date from which it holds: a tax number or none, a chosen rate or none, and whether the customer is exempt. A customer with no record that holds has given nothing. | R12 |
| Whose records they are (row 26) | `Core.Interest`'s, as suggested: `Core.Accounts` learns nothing of tax. It gives the customer of an account, with its kind, where it gives the accounts of a page. | R5, R12 |
| From which date a change may hold | From the business date on which it is written, or a later one. This differs from the rates of a product, which hold from a later date only (PE1 R12): the law has a chosen rate apply from the day on which the customer gives notice of it. | R12, R13 |
| The check of an IRD number (row 26) | The rule's: eight or nine digits with a check digit, by the steps that Inland Revenue publishes. A text that the rule does not read reaches no use case. | R9 |
| Which record names the GL account for tax (row 11) | The product: one column more of its row, `2030-<CUR>` in the local bank. It is the pattern of the GL accounts of interest (PE2 R8). | R4, R31 |
| What a product that pays interest and was opened before PE4 does | It is a product of PE2: interest is paid in full, with no tax, as before PE4. Such products are in local databases only. | R4 |
| What records the tax of an interest payment | A withholding: one row for each interest payment under a product that names its tax payable, also when the customer is exempt and when the tax is zero. It names the tax data that it was worked out by. | R15 |
| How the tax reaches the account (row 21) | A second bank posting, of the kind `tax`, given to `Core.Accounts` in the same call as the interest, right after it. A page of 500 accounts is at most 1,000 bank postings, which is what one call takes. | R16 |
| The form of the posting reference (ADR 0009 point 27) | `INT-TAX-`, the business date and the account id. | R15 |
| One entry or two, and the corporate products (row 27) | **Decided by the user on 2026-12-26**, and not as the roadmap suggests. The corporate products pay interest, as every other product of the local bank does, and every product that pays interest has two postings on the account, the interest and the tax. `CNZD` pays 1.825% a year and `CUSD` 0.73%. | R18, R31 |
| What is reported (row 28) | A read, for a run of 1 to 12 calendar months and one currency: totals, and a line for each account with its customer, the interest, the tax, the rate and the tax number. No file. | R21, R22 |
| What the totals are proved against (principle 7) | The lines of the kind `tax` that were booked in the period against the GL accounts that the products of the currency name as their tax payable. Not the balance of those GL accounts, which falls when the bank pays the tax over. | R7, R21 |
| Tax in USD (row 28) | Withheld in USD, to a GL account in USD, as the law allows, and reported once for each currency. | R4, R21 |
| Tax data that was wrong (item PE4) | Nothing is made anew. New tax data holds from today on. What the bank itself withheld wrongly is put right by an operator, as a movement against tax payable. | R19 |

Four of these differ from what the roadmap says. Row 25 has the tax rule answer two questions: it answers four, so that the kernel knows neither what a tax number looks like nor how a tax is rounded. Principle 8 and row 26 have tax data hold "from a business date" and do not say which: here it may be the business date itself, which the rates of PE1 may not. And row 28 sets the totals of a month against "the lines of the GL account for tax withheld that were booked in it": here they are the lines of the kind `tax` only, so that a posting by which an operator pays the tax over does not make the two differ. And row 27 suggests that the corporate products pay no interest: the user decided that they do, with two entries.

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022 (16.0.4255.1), on 2026-12-26, after the scripts `0001` to `0026`, in a database made for the trial and dropped after it. The figures of the tables "The tax of an interest payment, by hand" and "One interest payment and four customers, by hand" were worked out by hand from R11, and each was then checked with a calculator of decimal numbers that shares nothing with the bank. The rest was read in the repository, and in the documents of the first point.

- **What was read of Inland Revenue's rule**, on 2026-12-26. Inland Revenue's guide IR283, "Resident withholding tax on interest (RWT) payer's guide", of April 2025. Inland Revenue's "Investment Income Reporting File Upload Specification", version V1.6, of February 2026: its section 3.5, the file for RWT on interest, and its section 4.3, the validation of an IRD number. Inland Revenue's pages "Using the right resident withholding tax (RWT) rate", last updated on 23 September 2026, "Payers of interest - reporting requirements", of 28 May 2024, and "Resident withholding tax exemption register", of 20 December 2023. The Income Tax Act 2007, as at 4 September 2026: sections RE 2, RE 4, RE 5, RE 10, RE 12, RE 19, RE 27 and RE 29, and schedule 1, part D, clauses 3 and 4, with their tables 2 and 3. The Tax Administration Act 1994, as at 1 October 2026: sections 25D to 25F, 26B and 32E, and schedule 6, table 1. No copy of them is in the repository.
- **The rates are those that the roadmap summarised** (section 7, row 25). Table 2 of the schedule has 0.450 for a payer who "has not been supplied with the tax file number" of the person; 0.330 for one who has it and has received no choice of a rate; and 0.390, 0.330, 0.300, 0.175 and 0.105 for a person who chose that rate. Table 3, for a company that is no Māori authority, has 0.280 with a tax file number and no choice, 0.330 and 0.390 for a choice, and 0.450 with no tax file number. The guide says that a payer need not confirm a person's income: "you can accept the rate they provide". Trustees and Māori authorities may choose other rates, and a company must tell the payer that it is one: the new core has two customer kinds, and R10 says what it does with them.
- **The guide has one more rate than the law.** IR283 gives 17.5% for "individuals, Māori authorities and trusts who have not chosen a rate (if they have not opened a new account since 31 March 2010)". Table 2 has no such row. The bank has no account from before that day, and the rule has no such rate.
- **Nothing names a rounding mode.** Section RE 12 gives the tax as the tax rate times the interest paid, and says nothing of a fraction of a cent. Neither Act has a rule that rounds an amount of RWT: the only rounding in part R of the Income Tax Act is of provisional tax, to whole dollars. The guide's examples come out even: 33% of $100 and 10.5% of $100. The file takes money "in cents; the decimal point is implied". So a tax is a whole number of cents, and which way half a cent goes is the bank's to say. ADR 0004, "What is left open", gave that case to the mode of its point 23.
- **A chosen rate applies from the day of the notice.** Section RE 19(4): the rate chosen "applies to amounts of tax withheld from the date on which notice is given". A rate that Inland Revenue tells the bank to use is to be used "as soon as reasonably practicable" (section 26B). So tax data that an operator writes today may hold from today (R13).
- **Tax that was right when it was withheld is not given back by the bank.** The guide: when a customer who was taxed at 45% gives an IRD number later, "you cannot refund the extra RWT deducted", because the rate was correct at the time, and the customer recovers it in the income tax assessment. A mistake of the payer is another thing: too little is taken from a later payment or asked of the customer, and too much may be refunded until 20 April after the tax year. R19 follows both.
- **The guide wants the net amount credited**: "If you make automatic interest payments, you must deduct RWT and credit only the net amount to the recipient's account." ADR 0009 point 36 has two postings, the interest and the tax, in one transaction. No reader finds the account with the interest and without the tax (PE3 R23), and the account is richer by the net amount and no more.
- **Tax on interest in another currency is withheld in that currency.** Section RE 4(5), and the guide: "deduct RWT in the same currency". Only what is paid over to Inland Revenue is converted, which the bank does not build.
- **A customer who is exempt is not in the monthly report**, and the payer keeps a record of the interest that it paid such a customer (IR283, "RWT exempt status" and "Record keeping"). The lines of R22 have that interest in a figure of its own.
- **An IRD number is valid from 10,000,000 to 200,000,000**, by section 4.3 of the file specification. Its six examples are the first tests of R9: `49091850`, `35901981`, `49098576` and `136410132` are valid, `136410133` has the wrong check digit, and `9125568` is below the range.
- **The scripts do what they are there for.** As a member of `core_module`: two products that pay interest were inserted with the same tax payable, one that pays interest with the GL accounts of interest and no tax payable, as a product of PE2 is, and one that pays none. These were refused with error 547: a product whose tax payable is in another currency, is a GL account number that the chart does not have, or has a subledger; one that pays no interest and has a tax payable; one that names no GL accounts of interest and has one; and one whose tax payable is its interest payable, or its interest expense. An `UPDATE` that gave the product of PE2 its tax payable was refused with error 229. Tax data with a tax number and a rate, a second record of the same customer from the same date with nothing given, and a record that holds from the date on which it was set were inserted. A second record of one customer and number, and a second of one request id, were refused with error 2627. These were refused with error 547: tax data of a customer that is not there, with the number 0, that holds from a date before the one on which it was set, with a rate above 100 or below zero, with an empty tax number, and with an empty name. A withholding with a posting, one of zero with no posting and no tax data, and one that is exempt were inserted. A second withholding of one interest payment was refused with error 2627, and a second of one posting with error 2601. These were refused with error 547: a withholding of an interest payment that is not there, in another currency than its account, of a customer that is not there, by tax data that is not there, and of a posting that is not there; with a treatment that is no word of the list; exempt with a rate, or with an amount; not exempt with no rate, or with a rate above 100; of a chosen rate, or exempt, with no tax data; with an amount below zero; with an amount and no posting; and with a posting and no amount. An `UPDATE` and a `DELETE` of each of the two tables were refused with error 229, and so was a `SELECT` by a member of `channels_module`.
- **The database does not keep the type of a tax payable**, as it does not keep that of a GL account of interest (PE2, "What was found while this spec was written"): a product whose tax payable was an asset was inserted. It does not keep what the tax rule says either: tax data with a chosen rate, exempt and with no tax number was inserted, and so was a withholding of another customer than the account's, of more than the interest. Code keeps these (R4, R13, R16), and the check of R29 looks for them.
- **A rate came back as it was written**: `17.50` from a `decimal(5,2)` column.
- **The reads of the accounts of a page and of a list give no customer** (PE1 R18; PE2 R10; PE6 R7). The row of an account names its customer by the customer number, and the row of a customer has its kind (CL2, "Tables"). R5 adds both to the reads.
- **One call takes 1,000 bank postings**, in ascending order of the account ids, "those of one account together and in the order in which they are to be posted" (PE2 R11). So the interest and the tax of an account are two bank postings of one call, and a page of the pay step needs no second call.
- **The database holds the word of a posting kind, and not the list** (CL3 R12). The kind `tax` needs no script. The outward contract has had the entry kind `tax` since CH3 R5, and the backend port the movement kind since CH2 R20: nothing of the new core fills them before MG1.
- **The lines of a GL account are found by an index that holds their side and their amount** (`IX_PostingLine_GlAccountId`; CL3, "Tables"). The read of R7 goes by it, and looks each posting up for its kind and its booking date. It reads every line of one GL account, which for a tax payable is one line for each withholding that has a posting.
- **Every figure of the tests of PE2 and PE6 was worked out with no tax.** A customer with no tax data is one who gave no IRD number, and is taxed at 45%. So the fixture gives a customer of a test tax data that makes it exempt, unless the test says otherwise, and those figures stand (R28). A figure that is read after an interest payment to a customer who is not the fixture's changes, and R32 says where there is one.
- **Fineract rounds its withholding tax half to even** (LG6 R16): interest of 0.60 at 17.5% gave 0.10, and 31.00 gave 5.42. R11 gives 0.11 and 5.43. Fineract's one rate of 17.5% is one of the rates that a person may choose (LG2 R6).

## Rules

The words of CL1, CL2, CL3, CL7, PE1, PE3, PE2 and PE6 hold here: the business date, taking the business date, taking the closing date, taking business, a module transaction, a picture, a use case, "try again later", who asks, a request id, a posting reference, a posting kind, a customer, the customer kind, a product that pays interest, the GL accounts of interest, a product of PE1, an account that earns interest, the accrued interest, the interest row, an interest payment, on the cycle and off the cycle, a bank posting, the pay step, a page, rounding. Words added below.

- **The tax rule** is the one piece of code that knows a tax law (R8). **RWT** is New Zealand's, and the first (R9 to R11).
- **A tax number** is what a customer gives the bank so that the tax office knows whose interest it was. Under RWT it is an **IRD number** (R9).
- **A tax rate** is a percentage from 0 to 100 with at most two decimal places (R8).
- **The tax data** of a customer is what the bank holds of the customer for the tax rule: a tax number or none, a chosen rate or none, and whether the customer is exempt. **A tax data record** is one writing of it, which **holds** from a business date (R12).
- **A treatment** is the word that says why an interest payment was taxed as it was: `chosenRate`, `defaultRate`, `noTaxNumber` or `exempt` (R8).
- **The tax payable** of a product is the GL account that the tax of its accounts is booked to (R4). **A product of PE2** pays interest, names its GL accounts of interest, and names no tax payable.
- **A withholding** is the record of the tax of one interest payment, with its posting when the tax is above zero (R15).
- **The tax report** is the read of R21, and **a line** of it is the figures of one account (R22).

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The two scripts.** `database/schema/0027_product_tax_gl_account.sql`, owned by `Core.Products`, adds one column to `core.Product`: the GL account number of its tax payable, which may be empty, with a foreign key and a check. It fills none. `database/schema/0028_tax.sql`, owned by `Core.Interest`, creates two tables in the module schema `core`: `core.CustomerTaxData` and `core.Withholding`. Neither inserts a row. If another script has taken a number on `master` first, these two take the next free numbers, in this order. The foreign keys of the second point to tables of `Core.Interest`, of `Core.Accounts` and of `Core.Ledger`, which SK2 R36 allows since PE2 R5: `core.Customer` is the first table of customers that a table of `Core.Interest` points to. No rule of the script tests changes. | ADR 0002 points 14 to 17; ADR 0001 point 17; SK2 R32, R35 and R36; PE2 R5 | Script tests (SK2 R31 to R39; CH2 R12) |
| R2 | **The rights, and what the database keeps.** The second script denies `UPDATE` and `DELETE` on its two tables to `core_module`. So a tax data record and a withholding are written once. The row of a product stays closed to updates (PE1 R3), and the new column with it. The database keeps these. A product that names a tax payable names its GL accounts of interest too; its tax payable is a GL account that exists, in the product's currency, with no subledger, and is neither of the other two. There is one tax data record for a customer and a number, and one for a request id. It is of a customer that exists, has a number of 1 or above, holds from a date that is not before the one on which it was set, and has a chosen rate from 0 to 100 or none. There is one withholding for an interest payment, and one for a posting. A withholding is of an interest payment that exists, of an account that exists and in its currency, of a customer that exists, by a tax data record of that customer that exists or by none, and of a posting that exists or of none. Its treatment is one of the four words. One that is exempt has no rate and an amount of zero, and every other has a rate from 0 to 100. One of a chosen rate, and one that is exempt, names a tax data record. Its amount is not below zero, and it has a posting when its amount is above zero and none otherwise. The database does not keep these: that a tax payable is a liability; that a product which is opened after PE4 and pays interest names one; that tax data is what the tax rule allows; that the numbers of a customer's records have no gap; that the account and the customer of a withholding are those of its interest payment; that its tax data record is the one that held; that its amount is what the tax rule gives, and is not more than the interest; and that every interest payment under a product that names a tax payable has a withholding. Code keeps them (R4, R13, R16, R17), and the check of R29 holds every test to them. | ADR 0002 points 13 and 17; ADR 0009 points 36 and 39; ADR 0004 point 13 | The database; R4 to R17; the check of R29 |
| R3 | **The models.** `InterestDbContext` maps the two tables of R1 beside the six of PE2 R7 and PE6 R3, and no other. A tax rate is mapped to a `decimal(5,2)` column by a mapping of `Core.Interest`'s own, as `Core.Products` maps an annual rate (PE1 R5): the types keep a rate with more than two decimal places from reaching the driver. An amount, a currency, a business date and an instant are mapped as CH2 R7 says. `ProductsDbContext` maps the new column of `core.Product`. This adds to PE2 R7 and PE1 R5. | ADR 0002 points 22 and 24; CH2 R6, R7 and R13; PE2 R7 | Script tests (CH2 R13); tests |

### Products, with their tax payable

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | **The tax payable of a product.** A product that pays interest holds one thing more (PE2 R8): the GL account number of its **tax payable**, the GL account that holds the tax that was withheld from the interest of its accounts and has not been paid over. It is a GL account of the chart, in the product's currency, with no subledger, and a liability. It is neither the interest expense nor the interest payable of the product. Several products may name the same one, and it never changes. A product that pays no interest has none. The opening of a product (PE1 R7; PE2 R8) is given it for a product that pays interest, and not for one that pays none: a request that does otherwise is outside its form. It is content: a product of the code that names another tax payable answers **open otherwise**, and it is given with what that product holds. At step 3 the use case has one reason more, looked for after `interestGlAccount`: `taxGlAccount`, with the GL account number and one of the four words of PE2 R8. `unknown`: the chart has no GL account of that number. `wrongCurrency`: it is in another currency than the product. `hasSubledger`: accounts stand under it. `wrongType`: it is no liability. Since 2026-12-29 there is a fifth: `otherRole`, when it is the interest payable of another product (PE1 R7). A request whose tax payable is one of its two GL accounts of interest is outside its form. **A product of PE2** is one that pays interest, names its GL accounts of interest and names no tax payable: it was opened before PE4. Its accounts earn interest and are paid it in full, with no tax and no withholding, as before PE4, and nothing gives it a tax payable: the row of a product is never updated. Such products are in local databases only, which can be reset (ADR 0002 point 37). After PE4 no use case opens a product that pays interest without a tax payable. The two reads of a product (PE1 R8) and the reads of the rates on a date (PE1 R13) give the tax payable of a product that names one, beside its GL accounts of interest: so the pay step learns it from the read that it makes already (PE2 R9). This changes PE1 R4, R6 to R8 and R13, and PE2 R8 and R9. | ADR 0009 point 36; ADR 0008 point 46; PE roadmap, items, PE4, section 7, row 11, and closing demo, step 1; PE2 R8 and R9; CL3 R8 and R10 | The database; tests |

### Accounts and customers, for tax

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The customer of an account, and the customers of a list.** The two forms of the read of the accounts with their products, by a page and by a list (PE1 R18; PE2 R10; PE6 R7), also give, of each account, the customer number of its customer and that customer's kind, read in the same statement. Neither ever changes (CL2 R5 and R11). `Core.Accounts` has one read more: it is given 1 to 1,000 customer numbers, and gives each customer that has one of them, in ascending order of the numbers, with its customer number, its kind and its name. A number that no customer has gives nothing. It takes no lock, changes nothing, and is answered whatever the state of the business date. `Core.Accounts` learns nothing of tax by either: it gives what it holds of a customer, as it does in the read of one (CL2 R8). No rule of CL2 decides by the customer kind, and R10 is the first that does. This adds to PE1 R18 and CL2 R8. | ADR 0001 point 20; PE roadmap, principle 10, and section 1, "Left to"; CL2 R5, R8 and R11; PE2 R10; PE6 R7 | Tests |

### The ledger

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **One posting kind.** The list of the ledger's code (CL3 R12; PE2 R14) gets `tax`: the tax that was withheld from an interest payment, a debit of the account and a credit of a tax payable. The list then has four: `movement`, `accrual`, `interest` and `tax`. The engine still decides nothing by a kind. A posting of the kind `tax` is not reversed through the operator's route, as no posting is that is no movement (PE2 R12). This changes CL3 R12. | ADR 0008 point 10; ADR 0009 point 36; CL3 R12; PE2 R12 and R14; CH2 R20 | Tests |
| R7 | **The lines of a GL account of one posting kind.** The ledger's public interface has a read that is given a GL account number, a posting kind, and two business dates or none, of which the first is not after the second. It gives the GL account, the sum of its debit lines and the sum of its credit lines, each a `Money` in the currency of the GL account, over the lines whose posting has that kind; with dates, over those of them whose posting has a booking date from the first to the second, both included. It answers **unknown GL account** for a number that the chart does not have. A GL account with no such line has sums of zero. It is given a picture of its caller (CL7 R1), or none: with one it is part of it, and with none it is one statement on a connection of its own. It takes no lock, changes nothing, and asks nothing of the dates: for a date that has not come it finds nothing. It finds the lines by the index of a GL account, and the kind and the booking date of each by its posting ("What was found while this spec was written"). It keeps no figure. For a run of dates that have all closed its answer never changes: no later posting gets a booking date that has closed (CL3 R22). | ADR 0008 points 10, 35 and 39; ADR 0001 points 18 and 20; ADR 0002 point 40; CL3 R22; PE roadmap, principles 7 and 10 | Tests |

### The tax rule

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **A tax rule** is domain code of `Core.Interest` behind one interface, in the namespace `MyBank.Core.Interest.Tax.Domain`. It reads nothing and keeps nothing. It has a word, 1 to 20 characters, each a small letter `a` to `z`, a capital letter or a digit, which only a log entry and a read name. It answers four questions. **Reading a tax number**: given a text, it gives the tax number that the text spells, or none. To every other part of the core a **tax number** is a text of 1 to 20 characters, each a capital letter `A` to `Z` or a digit, matched exactly. **Whether tax data may be**: given a customer kind, tax data and the business date from which it is to hold, it answers that it may, or that it may not, with a word of its own that says why. **The treatment**: given a customer kind, the tax data that holds or none, and a business date, it gives a **treatment** and a tax rate, or the treatment `exempt` and no rate. The treatment is one of four words, which are the kernel's: `chosenRate`, the rate is the one that the tax data names; `defaultRate`, the rule gave the rate, to a customer who chose none; `noTaxNumber`, the rule gave the rate because the bank holds no tax number of the customer; and `exempt`, nothing is withheld. **The tax of an amount of interest**: given a `Money` above zero and a tax rate, it gives the tax, a `Money`. It rounds, through `Primitives`, by a mode that it names (ADR 0004 points 24 and 25). A **tax rate** is a type of the same namespace: a percentage, a `decimal` from 0 to 100 with at most two decimal places. So money times a rate, divided by one hundred, has at most eight decimal places for every currency, and is an unrounded amount with nothing rounded away (PE2 R2). The kernel holds the rule to three things, whatever the rule: the tax is in the currency of the interest, is not below zero, and is not more than the interest. A rule that breaks one is a fault, and nothing is written. No other code of `Core.Interest`, and none of another project, knows a rate of a tax, a customer kind that a tax decides by, the form of a tax number or the mode by which a tax is rounded: each asks the rule. A core has one tax rule, which is the one that it is composed with (R26), whatever the currency of the interest. The code that accrues, adjusts and pays interest is given no rule and names none: only the withholding of R16 and R17, the use case of R13 and the read of R14 ask it. The tests have a second rule, of another form, and withhold by it (R28). | ADR 0009 point 38; PE roadmap, principle 9, and section 7, rows 2 and 25; [../overview.md](../overview.md), section 4.2; ADR 0001 points 14 and 15; ADR 0004 points 24 and 30; CL2 R9, as the pattern | Tests |
| R9 | **RWT: the IRD number.** New Zealand's rule has the word `nzRwt`. Its tax number is the **IRD number**. The rule reads a text of eight or nine digits, and no other spelling: no hyphen and no space. A text of nine digits may begin with `0`, and spells the same number as its last eight. The number that the rule gives is the digits with no zero before them. It reads a text by the steps of Inland Revenue's file specification, section 4.3. (1) The number is from 10,000,000 to 200,000,000, or the text is none. (2) Its last digit is the check digit, and the digits before it are the base, with a zero before them when they are seven. (3) Each of the eight digits of the base is multiplied by its weight, which from the left are 3, 2, 7, 6, 5, 4, 3 and 2, and the products are added up. The sum is divided by 11. With no remainder the calculated check digit is 0, and otherwise it is 11 less the remainder. (4) When that is 10, step 3 is taken again with the weights 7, 4, 3, 2, 5, 2, 7 and 6, and when it is 10 again the text is none. (5) The text is an IRD number when the calculated check digit is its last digit. The rule does not know whether Inland Revenue has given the number to anyone, or to this customer: it reads the form. The legacy side of the migration tool reads the same form by code of its own, to say what becomes of a legacy bank's tax numbers ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R9 and R12). This rule is still the one that decides: it reads each number again when a load brings it. | Inland Revenue, "Investment Income Reporting File Upload Specification" V1.6, section 4.3; PE roadmap, section 7, row 26; CL2 R10, as the pattern | Tests |
| R10 | **RWT: the tax data that a customer may have, and the treatment.** A customer of the kind `person` is a person who is resident in New Zealand. A customer of the kind `organisation` is a company that is no Māori authority and has told the bank that it is a company: the operator who opened it as an organisation said so. **Tax data may be** when all of these hold, and otherwise may not, with the first word that applies. `rateWithoutTaxNumber`: a rate is chosen and no IRD number is given. `exemptWithoutTaxNumber`: the customer is said to be exempt and no IRD number is given: Inland Revenue's register lists who is exempt by IRD number. `rateNotOffered`: the chosen rate is not one that the kind may choose. A person may choose 10.5, 17.5, 30, 33 or 39. An organisation may choose 28, 33 or 39. Tax data with nothing given may be, and so may tax data that is exempt and has a chosen rate, which is not used while the customer is exempt. **The treatment** is the first of these that holds. `exempt`, with no rate: the tax data says that the customer is exempt. `noTaxNumber`, at 45: there is no tax data that holds, or it has no IRD number. `chosenRate`, at the chosen rate: it has one. `defaultRate`, at 33 for a person and at 28 for an organisation. The rule is given the business date and has one table of rates, which it gives for every date: when the law changes a rate, the rule gets a second table with the date from which it holds, in its code, and a rate of a date that has come is not changed (PE roadmap, principle 8). The rule takes a person's choice as it is given, and asks nothing of the person's income. That a customer is exempt is said by the operator, who has looked the customer up in Inland Revenue's register: the bank reads no register. The rule has no rate for a trustee, for a Māori authority, for an account of two customers or for a non-resident, and no rate of 17.5 for a customer who chose none. | Income Tax Act 2007, sections RE 2(3), RE 5, RE 19, RE 27 and RE 29, and schedule 1, part D, clauses 3 and 4; IR283, "Deducting RWT", "RWT rates" and "RWT exempt status"; PE roadmap, section 7, rows 25 and 26; CL2 R5 | Tests |
| R11 | **RWT: the tax of an amount of interest.** It is worked out in this order. (1) The money times the tax rate, in `decimal`. The product is exact: an amount has at most four decimal places and a rate at most two. (2) That product divided by one hundred, which is exact too. (3) The result, made an unrounded amount (PE2 R2): it has at most eight decimal places, so nothing is rounded here. (4) That unrounded amount rounded to the minor unit of the currency, **half away from zero** (PE2 R3). So the tax of NZD 0.60 at 17.5 is 0.11, for 0.105. The rule names the mode itself. It is the mode of ADR 0004 point 23, because no rule of Inland Revenue that was read names another ("What was found while this spec was written"): if one is found, it is named here, by ADR 0004 point 24, and `Primitives` gets the mode. The tax is worked out from the money of one interest payment, once, and from nothing else: not from an accrual, and not from a sum of payments. It is zero for interest so small that the tax rounds to zero, and is never more than the interest: the highest rate is 45. The table "The tax of an interest payment, by hand" has examples, and the tests hold the code to them. | Income Tax Act 2007, section RE 12; ADR 0004 points 21, 23, 24 and 30; ADR 0009 point 36; PE roadmap, principles 5 and 6; PE2 R2 and R3 | Tests |

The tax of an interest payment, by hand (R10, R11).

| Interest | The customer | Treatment | Rate | The quotient of step 2 | Tax | The customer keeps |
|---|---|---|---|---|---|---|
| NZD 5.29 | A person, IRD number, chose 17.5 | `chosenRate` | 17.5 | 0.92575 | 0.93 | 4.36 |
| NZD 5.29 | A person, IRD number, chose 10.5 | `chosenRate` | 10.5 | 0.55545 | 0.56 | 4.73 |
| NZD 5.29 | A person, IRD number, chose 30 | `chosenRate` | 30 | 1.587 | 1.59 | 3.70 |
| NZD 5.29 | A person, IRD number, chose 39 | `chosenRate` | 39 | 2.0631 | 2.06 | 3.23 |
| NZD 5.29 | A person, IRD number, no rate chosen | `defaultRate` | 33 | 1.7457 | 1.75 | 3.54 |
| NZD 5.29 | A person, no tax data | `noTaxNumber` | 45 | 2.3805 | 2.38 | 2.91 |
| NZD 5.29 | An organisation, IRD number, no rate chosen | `defaultRate` | 28 | 1.4812 | 1.48 | 3.81 |
| NZD 5.29 | An organisation, IRD number, exempt | `exempt` | None | None | 0.00 | 5.29 |
| NZD 0.60 | A person, chose 17.5 | `chosenRate` | 17.5 | 0.105 | 0.11 | 0.49 |
| NZD 31.00 | A person, chose 17.5 | `chosenRate` | 17.5 | 5.425 | 5.43 | 25.57 |
| NZD 0.20 | A person, chose 17.5 | `chosenRate` | 17.5 | 0.035 | 0.04 | 0.16 |
| NZD 0.03 | A person, chose 17.5 | `chosenRate` | 17.5 | 0.00525 | 0.01 | 0.02 |
| NZD 0.02 | A person, chose 17.5 | `chosenRate` | 17.5 | 0.0035 | 0.00 | 0.02 |
| NZD 0.02 | A person, no tax data | `noTaxNumber` | 45 | 0.009 | 0.01 | 0.01 |
| NZD 0.01 | A person, no tax data | `noTaxNumber` | 45 | 0.0045 | 0.00 | 0.01 |
| USD 100.00 | A person, chose 33 | `chosenRate` | 33 | 33 | 33.00 | 67.00 |
| JPY 30 | A person, chose 17.5 | `chosenRate` | 17.5 | 5.25 | 5 | 25 |
| JPY 10 | A person, no tax data | `noTaxNumber` | 45 | 4.5 | 5 | 5 |
| KWD 1.234 | A person, chose 17.5 | `chosenRate` | 17.5 | 0.21595 | 0.216 | 1.018 |

Half to even would give 0.10 for the interest of 0.60, 5.42 for 31.00 and JPY 4 for JPY 10: those are Fineract's figures for the first two (LG6 R16).

### Tax data

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R12 | **A tax data record, and which one holds.** A **tax data record** is one row, written once: the customer number; its **number**, which is 1 for the first record of its customer and one more for each later one; the business date from which it holds; a tax number, or none; a chosen rate, which is a tax rate, or none; whether the customer is exempt; the business date on which it was set; the name of who set it; the system time; and the request id. Among the records of a customer that hold from one date, the one with the highest number **stands**, and each of the others is **replaced** by the next one in the order of the numbers. A replaced record holds on no date. On a date `D`, the record that **holds** is the one that stands with the latest date not after `D`. A customer with no record that holds on `D` has, on `D`, given the bank nothing: no tax number, no rate, and no exemption. That is a state like any other, and the tax rule says what it means (R10). This is a calculation of the domain code, over the numbers and the dates of a customer's records, by the pattern of PE1 R11. **The past does not change.** A record is written with a date that is not before the business date of that moment (R13), and the business date never moves back. So the record that holds on a date that has closed is the same whenever it is asked for. What holds on the business date may still change until that date closes, and what holds on a later date is as the records stand. A tax number is personal data: no log entry, no trace and no metric holds one (R24). | ADR 0009 point 39; PE roadmap, section 7, row 26, and principles 4 and 8; ADR 0002 point 13; ADR 0003 point 21; PE1 R11, as the pattern | The database; tests; the check of R29 |
| R13 | **Setting tax data.** `Core.Interest` has a use case that is given a request id, a customer number, a business date from which the tax data holds, a tax number or none, a chosen rate or none, whether the customer is exempt, and the name of who asks. A **request id** is 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly: the form of CL2 R7, in a type of `Core.Interest`'s own. One that begins with `TKO-` is a load's: the tax data that a customer brings who is taken on has the request id `TKO-T-` and the customer number, made by one piece of domain code of `Core.Interest` ([MG5](mg5-load-and-the-migration-reconciliation.md) R16). The tax number is one that the tax rule has read (R8): a text that the rule does not read reaches no use case. The use case is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date. (2) It reads the tax data record that holds the request id. When there is one, of this customer, from this date and with the same tax number, rate and exemption, the answer is **already set**, with its number. When there is one that differs in any of the five, the answer is **request id reused**, and one entry of level `Warning` is logged. Both are so whatever the state of the business date, and nothing is written. (3) When the core is not taking business, the answer is "try again later". (4) It answers **refused**, with the first of these reasons that holds. `unknownCustomer`: no customer has the customer number; the use case asks `Core.Accounts`, by the read of CL2 R8, which gives the customer kind too. `beforeBusinessDate`, with the business date: the date from which the tax data is to hold is before the business date. `taxDataNotAllowed`, with the word of the tax rule: the rule says that a customer of this kind may not have this tax data from this date (R8, R10). (5) It reads the highest number among the records of the customer, and writes the record with the next number, the business date of step 1 as the date on which it was set, and the system time. The answer is **set**, with the number. A change may name the business date or any later date, and need not come in the order of the dates. One that names the date of a record that is there replaces it (R12): this is how tax data that was typed wrongly is put right, and how a change that is dated ahead is taken back before its date has come. Tax data that is the same as what holds is a change like any other. A record whose date has closed is never replaced: step 4 refuses its date. Who asks is not content. Of two requests at once with one request id, one writes; the other is refused by the key, is run once more, and is answered at step 2. Of two at once for one customer with two request ids, one writes; the other is refused by the key of the number, is run once more, and takes the next number. Since 2026-12-29 a request that loses a key again is run again, ten times in all, so more than two at once for one customer are all set, each with a number of its own. A key that is lost in the tenth run is a fault. A refusal writes nothing and uses up no request id and no number. The use case writes nothing of the customer: nothing of a customer changes (CL2 R5), and the tax data is kept beside it. No interest payment that was made is changed by it (R19). | ADR 0009 point 39; Income Tax Act 2007, section RE 19(4); PE roadmap, section 7, row 26, and principle 8; ADR 0007 points 29, 31 and 32; ADR 0002 points 39, 41 and 42; ADR 0003 points 23 and 33; PE1 R12, as the pattern | The database; tests |
| R14 | **Reading tax data.** The public interface of `Core.Interest` has two reads of it. They take no lock and change nothing, and are answered whatever the state of the business date. **The tax data of a customer** is given a customer number. It answers **unknown customer**; or the customer number, the customer kind, the word of the tax rule, and every tax data record of the customer in the order of the numbers, each with what R12 lists but the request id, and with where it stands: the date to which it holds, when a later record that stands begins after it; that it holds with no end yet; or the number of the record that replaced it. Beside them it gives the number of the record that holds on the business date, or none, and the treatment and the rate that the tax rule gives the customer on the business date (R8): what an interest payment of today would be taxed by. In a core with no business date it gives neither. A customer has few records, so the read has no pages. **The tax data of many customers on a date** is given a module transaction or none, 1 to 1,000 customer numbers and a business date, and gives, for each of them that has a record that holds on the date, that record. It is the read by which a page of the pay step learns the tax data of its customers at once, in its own transaction. | PE roadmap, items, PE4, closing demo, step 2, and principle 10; ADR 0007 point 30; ADR 0001 point 20 | Tests |

### Withholding

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R15 | **A withholding** is one row, written once, of one interest payment: the interest payment; its account and its currency; the customer of the account; the number of the tax data record of that customer that held, or none when none held; the treatment; the tax rate, or none when the treatment is `exempt`; the tax, a `Money` that is zero or above; and its posting, or none when the tax is zero. Every interest payment under a product that names a tax payable has one, also when the customer is exempt and when the tax rounds to zero: so that an interest payment has none says that its product is a product of PE2, and nothing else. An interest payment under a product of PE2 has none. Its posting is a bank posting (PE2 R11) of the kind `tax`: a debit of the account and a credit of the tax payable of the account's product, of the tax, with the business date of the interest payment as its booking date and as its value date. Its posting reference is `INT-TAX-`, the business date on which it is booked as `yyyy-MM-dd`, a hyphen, and the account id, made by one piece of domain code beside those of PE2 R17: an account has one interest payment for a business date at most, so no two postings of tax get one reference, and an account id with more than 16 digits makes none. Who asked is who asked for the interest payment: `eod` on the cycle, and the operator's name off it. A tax of zero makes no posting: a posting line has an amount above zero (ADR 0008 point 6). The withholding is written in the transaction that writes its interest payment, with the posting of the interest and the posting of the tax, so that no reader ever finds one without the other (PE3 R23). What the customer keeps is the money of the interest payment less the tax, by subtraction: it is not recorded, and nothing rounds it. Only R16 and R17 write a withholding. No operator route makes one or names its amount or its rate. This adds to PE2 R17 and R22. The first interest payment of an account that was taken on is taxed as a whole, with the opening accrued interest in it ([MG3](mg3-the-load-path-in-the-new-core.md) R22). | ADR 0009 points 36 and 39; ADR 0004 points 30 and 32; ADR 0008 points 6, 10 and 15; ADR 0002 point 13; PE2 R11, R17 and R22; PE roadmap, principles 1, 4 and 13 | The database; tests; the check of R29 |
| R16 | **Withholding on the cycle.** A page of the operation that pays the interest of a business date `D` (PE2 R23) changes at three of its steps. After step 4, for the accounts that are left and whose product names a tax payable, it reads the tax data of their customers that holds on `D` (R14), in its transaction, and asks the tax rule for the treatment of each customer on `D`, by the customer kind that the page gives (R5), and for the tax of the money that the account is to be paid (R8). At step 5 it gives `Core.Accounts`, for each such account whose tax is above zero, a second bank posting right after that of its interest, for the close of `D` and with `eod` as who asks: the reference of R15, the kind `tax`, a debit of the tax, with the tax payable of the account's product as the other side. So the bank postings of a page are in ascending order of the account ids, with the interest of an account before its tax, and a page of 500 accounts gives 1,000 at most, which is what one call takes (PE2 R11). At step 6, for each account whose interest is answered posted and whose tax, when it has one, is answered posted too, it writes the interest payment, the withholding (R15) and the interest row. An account whose interest and tax are both answered already posted was paid by another run, and nothing is written for it. Any other answer, and an interest that is posted with a tax that is not, or the other way round, is a fault, and the page is rolled back. The debit of the tax is refused for no hold, no account freeze and no dormant state, and is not checked against the available balance (PE2 R11): it is taken from the interest that came with it. An account under a product of PE2 is paid as PE2 R23 says, with one bank posting and no withholding. Nothing else of the operation changes: when interest is due, which accounts are paid, what they are paid, the count that it answers, and that it can be run again for `D`. While `D` is closing no tax data is set (R13, step 3), so every run of the operation finds the same tax data and works out the same tax. The tax of `D` is in the balance that the accrual of `D` reads, because the pay step is before the accrual step: interest is worked out on a balance from which the tax has been taken off (ADR 0009 point 8). This changes PE2 R23. | ADR 0009 points 8, 26, 36 and 39; ADR 0002 point 43; PE2 R11, R23 and R24; PE3 R5 and R6; PE roadmap, principles 1 to 5 and 10 | The database; tests; the check of R29 |
| R17 | **Withholding off the cycle.** The use case of an interest payment off the cycle (PE2 R25) changes at its step 7, for an account whose product names a tax payable. It reads the customer of the account and the tax data of that customer that holds on the business date, in its transaction, asks the tax rule as R16 does, and gives `Core.Accounts` the bank posting of the interest and, when the tax is above zero, that of the tax right after it, with no date of a close and the operator's name as who asks. Answered posted for both, it writes the interest payment, the withholding and the interest row, and answers **paid**, with the interest payment and its withholding. Answered already posted for both, another request paid at the same moment: the use case is run once more, and is answered at step 3. Since 2026-12-29 the answer for the interest alone says so. The other request may have read other tax data, when tax data was set between the two: its tax was then zero or another, and the tax of this one is answered posted, or refused because its reference holds another posting. Nothing of this run stays, the tax that it posted least of all, and the use case is run once more. The answer **already paid** gives the interest payment with its withholding. So an account that is to be closed is paid its interest with its tax, emptied and closed, as before (PE2 R26): the money that it is emptied of is the balance after the tax. The tax data that is used is what holds at the moment of the payment. Tax data that is set later on the same business date, from that date, changes nothing of the payment, and its withholding names the record that it was worked out by. This changes PE2 R25. | ADR 0009 points 24, 29, 36 and 39; PE2 R25 and R26; PE roadmap, section 7, row 22, and closing demo, step 7 | The database; tests; the check of R29 |
| R18 | **What tax is not worked out from, and who is not taxed.** No tax is worked out from an accrual, from an interest adjustment or from an interest write-off: an account's accrued interest, interest expense and interest payable are before tax (ADR 0009 point 37). What an interest adjustment adds or takes is taxed with the interest payment that pays it, and a write-off changes no tax. An account under a product that pays no interest is paid none and taxed none. Every product that pays interest and names a tax payable has two postings on the account for an interest payment whose tax is above zero, the interest and the tax, each of its own kind. The corporate products are no exception: the user decided on 2026-12-26 that they pay interest, with two entries (PE roadmap, section 7, row 27), and the two of the local bank do (R31). So an account that a first consumer uses gets a posting of interest and one of tax, once a backend is the new core. A consumer that does not know an entry of the kind `tax` treats it as a movement that it cannot classify (CH3 R5), and has to learn the kind before it is connected to such a bank ([../consumers/mywealth.md](../consumers/mywealth.md), section 8). No entry of either kind reaches a consumer before MG1: until then the feed is Fineract's, whose corporate products pay none. No product has a parameter that says whether or how it is taxed: the tax rule decides by the customer, and the product names only the GL account. | ADR 0009 points 36 and 37; PE roadmap, section 7, row 27; [../roadmaps/README.md](../roadmaps/README.md), section 7, question 5; [../consumers/mywealth.md](../consumers/mywealth.md), section 8; CH3 R5; PE1 R25; PE6, "What these rules do not see" | Tests |
| R19 | **Tax that was wrong.** No withholding changes after it is written, and none is made anew, whatever is learned afterwards (ADR 0009 points 31 and 39). The spec builds no use case that takes a tax back or adds to one. An operator has three things to do, and the guide says so. **Tax data that the customer gave late or changed**: the operator sets new tax data, from the business date or a later one (R13). The interest payments from then on are taxed by it. What was withheld before was right when it was withheld, and the bank gives none of it back: the customer recovers it from Inland Revenue. **A mistake of the bank's that withheld too much**: the operator credits the account, by a credit of the kind `movement` with the tax payable of the product as its other side (CL7 R12 and R15). **One that withheld too little**: the operator debits the account in the same way, when the customer agrees, or leaves it to the customer and Inland Revenue. Both are postings of an operator, under the operator's name and reference, and neither is a withholding: the tax report does not hold them, and the comparison of R21 is not moved by them, because it reads the lines of the kind `tax` only. What the bank then tells Inland Revenue of the correction is told by hand. **Interest that was paid, taxed and then taken back by a back-dated posting** (PE6 R18): the tax of that interest payment stays. When the bank writes the interest off, the customer has kept interest that was taxed rightly. When an operator takes the money back by a debit, the operator gives the tax of it back as a mistake that withheld too much is put right. | ADR 0009 points 28, 31 and 39; IR283, "Non-declaration rate" and "If you make a mistake when deducting RWT"; PE roadmap, items, PE4; PE2 R12; PE6 R18 to R20 | Review; by hand |

One interest payment and four customers, by hand (R10, R11, R15, R16). Four accounts under `SNZD` are each credited 1,940.71 on 2026-11-01 and left alone. Each accrues 0.19407100 a day, and on 2026-12-01 each is paid 5.82, for 5.82213000 (PE2 R15 and R22). `SNZD` names `2030-NZD` as its tax payable.

| The customer | Treatment | Rate | The quotient | Tax | Keeps | Balance after the pay step | The accrual of 2026-12-01 |
|---|---|---|---|---|---|---|---|
| A person, IRD number `49091850`, chose 17.5 | `chosenRate` | 17.5 | 1.0185 | 1.02 | 4.80 | 1,945.51 | 0.19455100 |
| A person, no tax data | `noTaxNumber` | 45 | 2.619 | 2.62 | 3.20 | 1,943.91 | 0.19439100 |
| An organisation, IRD number `35901981`, exempt | `exempt` | None | None | 0.00 | 5.82 | 1,946.53 | 0.19465300 |
| A person, IRD number `49098576`, no rate chosen | `defaultRate` | 33 | 1.9206 | 1.92 | 3.90 | 1,944.61 | 0.19446100 |

After the close of 2026-12-01, `2030-NZD` holds 5.56, by three postings of the kind `tax`. The tax report of December 2026 in NZD reads interest of 17.46, tax withheld of 5.56 and exempt interest of 5.82, in four lines, and its two figures of the tax agree. On 2026-12-02 the second customer gives the IRD number `136410132` and chooses 10.5, from 2026-12-02. An interest payment off the cycle on that date pays the account 0.19, for 0.19439100, and withholds 0.02, for 0.01995: the account holds 1,944.08. The tax of 2026-12-01 stays 2.62.

Two corporate accounts, by hand (R10, R11, R15, R16, R18). An organisation gave the IRD number `10000009` and chose no rate, so it is taxed at 28. It has an account under `CNZD`, at 1.825% a year, and one under `CUSD`, at 0.73%. Each is credited 10,000.00 on 2026-11-01 and left alone.

| The account | Accrues a day | Accrued up to 2026-11-30 | Paid on 2026-12-01 | Tax | Keeps | Balance after the pay step | The accrual of 2026-12-01 |
|---|---|---|---|---|---|---|---|
| Under `CNZD` | 0.50000000 | 15.00000000 | NZD 15.00 | NZD 4.20 | NZD 10.80 | 10,010.80 | 0.50054000 |
| Under `CUSD` | 0.20000000 | 6.00000000 | USD 6.00 | USD 1.68 | USD 4.32 | 10,004.32 | 0.20008640 |

Each has two lines on that date beside the one that brought the money: a credit of the kind `interest`, and a debit of the kind `tax`. `2030-NZD` gets 4.20 and `2030-USD` 1.68.

### Reads

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The interest payments of an account, with their tax.** The read of PE2 R29 also gives, of each interest payment that has a withholding, the treatment, the rate or none, the tax, the id of the posting of the tax or none, the number of the tax data record or none, and what the customer kept, which is the money less the tax. An interest payment with no withholding is given as before. The answers of an interest payment off the cycle give the same (R17). It is still one read of `Core.Interest`'s own tables after the read of the account. This adds to PE2 R29. | PE roadmap, closing demo, step 4; ADR 0007 point 30; PE2 R29 | Tests |
| R21 | **The tax report.** A read of `Core.Interest` that changes nothing and is made in one picture (CL7 R1). It is given a currency, a first calendar month and a last one, of which the first is not after the last and which are 12 months at most. **The period** is from the first day of the first month to the last day of the last. A month is of the calendar, and business dates are what it counts (ADR 0003 point 3). The read counts the interest payments that have a withholding, are in the currency and have a business date in the period. It answers **unknown currency** for one that is no ledger currency; or these. The currency, the two dates of the period, and whether the period **has closed**, which is that its last date is before the business date. The **interest**: the sum of the money of the counted interest payments whose treatment is not `exempt`. The **tax withheld**: the sum of the tax of their withholdings. The **exempt interest**: the sum of the money of those whose treatment is `exempt`. The number of the counted interest payments, and the number of the lines of R22. Then, for each GL account that a product of the currency names as its tax payable, in the order of the GL account numbers: the credits less the debits of its lines of the kind `tax` whose posting was booked in the period, from the ledger's read of R7, which is given the picture. Their sum is **the tax in the GL**. It gives the difference, the tax withheld less the tax in the GL, and whether the two **agree**, which is that the difference is zero. The two figures are written by different code in different tables: the first by `Core.Interest`, on the withholdings, and the second by the ledger, from the postings that `Core.Accounts` gave it. A total is a sum of the amounts of the withholdings, never a rate times a sum (ADR 0004 points 29 and 30). One calendar month is what the bank would report to Inland Revenue by the 20th of the next: the interest and the tax withheld are the two totals of its file, and the interest of the customers who are exempt is not reported, and is kept. Twelve months are the figures of a year. For a period that has closed the answer never changes: no interest payment gets a business date that has closed. The read records nothing, logs nothing and changes no health check: a difference is a result. It is by currency, and nothing converts: tax that was withheld in USD is reported in USD (ADR 0004 point 5). A GL posting by which an operator pays the tax over, and a movement by which an operator puts a tax right (R19), are not of the kind `tax`, and move neither figure. | PE roadmap, items, PE4, section 7, row 28, closing demo, step 8, and principle 7; Tax Administration Act 1994, sections 25D and 25F, and schedule 6, table 1; IR283, "Information required" and "RWT exempt status"; ADR 0002 point 40; ADR 0004 points 5, 29 and 30; PE2 R30, as the pattern | Tests |
| R22 | **The lines of the tax report.** A read of `Core.Interest` that is given what R21 is given, and an account number, which the rule has read, or none. Each account that has a counted interest payment in the period has one **line**. The lines are in ascending order of the account ids, and the read gives those of the accounts with a higher account id than the account of that number, or the first ones when it is given none, 100 at most, and whether there are more. The account that it reads after need not have a line. (Until 2026-12-29 it was given a number of lines to pass over, and gave each line its place. In a period that has not closed, an account that was paid between two reads then moved every line after it, and one was given twice.) A line holds: the account number; the customer number, the customer kind and the name of its customer; the interest, the tax withheld and the exempt interest of the account in the period, each added up as in R21; the number of its counted interest payments, and the business date of the last of them; the treatment of that last one; the rate of the last of them that was not exempt, or none; and the tax number of the tax data record that the withholding of the last one names, or none. So the sums of all the lines are the totals of R21. A line whose interest is zero is of a customer who was exempt through the period: the bank would not report it, and keeps it. The rate and the tax number are those that the file of Inland Revenue asks for: the last rate that was used in the period, and the IRD number that the bank held, which the file writes as nine zeros when the bank held none. The read answers **unknown currency** as R21 does, and **unknown account** when no account has the account number. It reads the withholdings and the interest payments in one statement of its own, and then asks `Core.Accounts` for the accounts and the customers of the page (R5; PE6 R7), and its own table for the tax numbers. It is not one picture with R21: for a period that has closed both never change, and for one that has not, a line may be of a later moment than the totals. The bank holds no contact address and no date of birth of a customer (CL2 R5), so a line has neither. | PE roadmap, items, PE4, section 7, row 28, and closing demo, step 8; Inland Revenue, "Investment Income Reporting File Upload Specification" V1.6, section 3.5; ADR 0007 point 30; ADR 0001 point 20 | Tests |

### Locks, and what is logged

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The locks.** The use case of R13 takes the business date lock in shared mode, by taking the business date, and no other lock: the key of a customer's number, and the key of the request id, keep two writings apart, and the one that loses is run again (R13). A page of the pay step and the use case of an interest payment off the cycle take what PE2 R31 says, and nothing more for tax: the lock on each account that is paid is taken once, inside the operation of PE2 R11, for the interest and the tax together. `Core.Interest` takes no lock on a tax data record or on a withholding. What keeps a withholding from being written twice is the key of its interest payment, and the posting reference of the tax. Tax data cannot change under a page of the pay step: the page holds a date that is closing, and R13 writes nothing then. Tax data that is set while an interest payment off the cycle is at work is read by it or not, and the withholding names what was read. So the order of ADR 0002 point 41 holds. This adds to PE2 R31. | ADR 0002 points 39, 41 and 42; ADR 0003 point 22; PE2 R31; PE3 R16 | Tests |
| R24 | **What is logged and counted.** By `Core.Interest`, one entry of level `Information` each, after the transaction has committed: when tax data is set, with the customer number, the number of the record, the date from which it holds, the request id, who asked, whether a tax number was given, whether a rate was chosen and whether the customer is exempt; and when it is refused, with the customer number and the reason. A request id that is reused is logged at level `Warning` (R13). The entries of an interest payment are those of PE2 R32, unchanged. No entry holds a tax number, an amount or a rate, and none of a step holds an account or a customer (PE3 R24). No trace and no metric holds a tax number, and the operator frame logs no body (ADR 0007 point 39): the routes of tax data have the customer number in their path, and the tax number only in a body. The meter `MyBank.Core` gets one counter: `mybank.core.interest.withholdings`, which goes up by 1 with each withholding, with the attribute `treatment`. This adds to PE2 R32. | PE roadmap, section 7, row 26; ADR 0007 points 26 and 39; PE2 R32; PE3 R24 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **Four routes, and six that change.** The table of `Core.Interest` (PE2 R33; PE6 R27) gets four routes, and then holds fourteen. `POST /operator/core/customers/{customerNumber}/tax-data` calls the use case of R13. `GET /operator/core/customers/{customerNumber}/tax-data` gives the first read of R14. `GET /operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}` gives the read of R21. `GET /operator/core/tax-reports/{currency}/{firstMonth}/{lastMonth}/lines/{afterAccountNumber}` gives the read of R22, from the first line for `0`. **Six routes change.** `POST /operator/core/products` takes `taxPayableGlAccountNumber`, and has the reason `taxGlAccount` (R4). `GET /operator/core/products`, `GET /operator/core/products/{productCode}` and `GET /operator/core/products/{productCode}/rates/{businessDate}` write the tax payable of a product that names one. `GET /operator/core/accounts/{accountNumber}/interest-payments/{afterInterestPaymentId}` and `POST /operator/core/interest-payments` write the tax of an interest payment (R20): the request of the second does not change. A value outside its form is refused with `invalidRequest` before anything is read: a customer number; a request id, and since [MG5](mg5-load-and-the-migration-reconciliation.md) R16 one that begins with `TKO-`; a date; a tax number that the tax rule does not read; a chosen rate that is no tax rate; a currency that the bank cannot represent; a month that is not `yyyy-MM`; a first month after the last, or a run of more than 12; an account number to read after that is neither `0` nor an account number of the bank; a GL account number; and a product that pays interest with no tax payable, one that pays none with one, or one whose tax payable is one of its GL accounts of interest. Each route does nothing but call its project and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`, and a request id that is reused is `409`, `requestIdReused`. The route that sets tax data is harmless to repeat by its request id; the others that are added are reads. No route names the amount, the rate or the treatment of a withholding, makes one, or takes one back (PE roadmap, principle 13). `docs/operator-routes.md` gets a row and a `curl` request for each of the four new routes, and the changed text of the six, in the commit that adds or changes the route (CH2 R63). This adds to PE2 R33, and changes PE1 R21. Since [PE7](pe7-the-dcs-single-customer-view.md) R10 the table holds sixteen routes: also the two reads of the single customer views. | ADR 0007 points 3, 7 to 9, 26, 28 to 32, 41, 43 to 46 and 48; PE roadmap, section 7, row 6, and principle 13; PE2 R33; PE6 R27 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **Composing.** Both hosts compose the tax rule that the core has, which is `nzRwt` and no other, with `Core.Interest`; the operation of the pay step with the tax rule and the second read of R14; with the ledger, the read of R7; with `Core.Accounts`, the read of the customers of a list (R5); and with `Core.Interest`, the reads of R14, R21 and R22. `bank-api` also composes the use case of R13, the use case of an interest payment off the cycle with the tax rule, and hands the operator frame the table of `Core.Interest` with its fourteen routes. `bank-worker` runs no new step: the tax is withheld by the pay step. The code of `src/` has no second tax rule. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches tax. This adds to PE2 R34, PE6 R28 and CL1 R27. Since [PE7](pe7-the-dcs-single-customer-view.md) R11 both hosts also compose the protection rule and the reads of the single customer views, and the table has sixteen routes. | ADR 0001 points 5, 7, 8, 23 and 24; PE roadmap, principles 9 and 16; PE2 R34; PE6 R28; CL2 R17, as the pattern | Architecture test (SK1 R7); tests |
| R27 | **Configuration.** No setting is added, and none changes. Which tax rule a core has, the rates of RWT and its rounding mode are code. No health check is added: a page of the pay step that fails over a tax is seen in `core:eod` (PE3 R25). The step list does not change. | PE roadmap, principles 9 and 14; PE3 R25 and R28 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R28 | **The fixture.** A product of a test's own that pays interest (PE2 R36) names a tax payable too, which `Testing` opens in the currency of the product, a liability with no subledger, unless the test gives one. `Testing` composes the tax rule `nzRwt`, as the hosts do, unless the test gives another. A customer of a test gets tax data when the fixture opens it, by the use case of R13, from the business date: the IRD number `49091850`, no chosen rate, and exempt. So an account of a test is paid its interest with a withholding of zero, and every figure of the tests of PE2 and PE6 stands as it was worked out. A test of tax asks for a customer with other tax data, or with none. No fixture writes a tax data record or a withholding past `Core.Interest`. Three kinds of test write a row past the use cases, each into a fresh database: the tests of what the database refuses (R2); the tests of a product of PE2 (R4), which no use case can open any more; and the test of the check of R29. The tests of `Core.Interest.Tests` have a second tax rule, of the tests' own, with the word `flat`. Its tax number is the letter `T` and four digits. It refuses a chosen rate, with the word `noChoice`. It treats a customer who is said to be exempt as `exempt`, one with a tax number as `defaultRate` at 10, and any other as `noTaxNumber` at 20, whatever the customer kind; and from 2027-01-01 at 15 and at 25. It rounds as RWT does. This adds to PE2 R36. Since [PE7](pe7-the-dcs-single-customer-view.md) R13 `Testing` also composes the protection rule of the hosts, `nzDcs`, unless the test gives another. | ADR 0002 points 27 to 29; ADR 0001 point 46; PE roadmap, principle 9; PE2 R36; CL2 R9, as the pattern | Tests |
| R29 | **The check of tax.** The check of interest (PE2 R37; PE6 R31) learns the two tables and the new column. It is given the tax rule of the test. It still reads the tables itself, as the module login, in one `SNAPSHOT` transaction, and not through `Core.Interest`. It fails for these too, with a message that names the account, the customer, the date or the GL account. An interest payment under a product that names a tax payable has no withholding, or one under a product that names none has one. The account or the currency of a withholding is not that of its interest payment, or its customer is not the customer of the account. The tax data record that a withholding names, or that it names none, is not what held for the customer on the business date of its interest payment. For an interest payment on the cycle that is by all the records of the customer: it is made in the close of the date, when no more is set. For one off the cycle it is by the records that were set before that date and, of those that were set on it, the first few in the order of their numbers, for some number of them from none to all: the payment was made at some moment of the date, and the check does not know which. The treatment and the rate of a withholding are not what the tax rule gives for the customer kind, the tax data record that it names and that business date; or its amount is not what the rule gives for the money of the interest payment at that rate; or its amount is more than that money. The posting of a withholding has not the kind `tax`, the booking date and the value date of the interest payment, who asked for the interest payment, and two lines of the tax, a debit that names the account and a credit of the tax payable of the account's product. A posting of the kind `tax` belongs to no withholding. A GL account that a product names as its tax payable does not hold, by its lines of the kind `tax`, the sum of the withholdings of the accounts whose products name it. A product names a tax payable that is no liability. The numbers of a customer's tax data records are not 1 and up with no gap, or a record was set on a date after the business date. The rules of PE2 R37 and PE6 R31 stand as they are, and the posting of an interest payment is still held to its own two lines. The check works out no tax itself: the tests of R11 hold the rule to figures that were worked out by hand, and the tests of R30 to a calculation of the tests' own. Every test that closes a business date runs it, and so does every test that asks for an interest payment or sets tax data. This changes PE2 R37. | ADR 0009 point 43; PE roadmap, principles 7 and 12; ADR 0002 point 40; PE2 R37; PE6 R31 | Tests |
| R30 | **A year, and two months from a seed, with tax.** The test of a year (PE2 R38) gets a customer for each of its three accounts: a person who chose 17.5, a person with no tax data, and an organisation that is exempt. It holds every withholding of the year, and every balance after it, to a figure that the test works out by a calculation of its own, which shares no code with the bank's and no code with the tax rule. During the year the first customer changes to 33, from a date in the middle of a month, and the next interest payment is taxed at 33 in whole. At its end the tax reports of each month and of the twelve months agree, and their totals are the sums that the test adds up. The test of two months from a seed (PE6 R32) gets customers whose tax data the seed draws and changes, and holds every withholding to the same calculation. No figure of time is measured: PE4 adds no step and no page. | PE roadmap, closing demo, steps 8 and 13, and principles 6 and 11; PE2 R38; PE6 R32 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R31 | **The local run.** The AppHost changes nothing. The local bank's chart gets two GL accounts more, by two requests of an operator: for each of NZD and USD, `2030-<CUR>`, `Withholding tax payable (<CUR>)`, a liability with no subledger. They have the number and the name of the legacy bank's (LG2 R3), so the chart is fourteen requests. The five products of PE1 R25 all pay interest, and are opened with the tax payable of their currency. The two corporate ones paid none before PE4. Now `CNZD` pays 1.825% a year and `CUSD` 0.73%, each on every balance and by `actual365`, and they name `5010-<CUR>` and `2020-<CUR>` of their currency as the others do. The legacy bank's corporate products keep their rate of 0 (LG2 R7), and nothing under `legacy/` changes. A local bank whose database was made before PE4 gets the column and the two empty tables when the scripts are applied. Its products that pay interest are products of PE2, and its accounts are paid in full: a reset, and the requests of the guide, give a bank that withholds. A customer of a local bank has no tax data until an operator sets it, and is taxed at 45% until then. | PE roadmap, section 7, row 11, and closing demo, steps 1 and 2; LG2 R3; CL3 R29; PE2 R39 | By hand |
| R32 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says which GL accounts and products a local bank needs before it withholds tax, and that a database from before PE4 is reset. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: the chart and the products as they now are, the tax data of a customer, an interest payment with its tax, the tax report and its lines, and what an operator does about tax that was wrong (R19); and "One interest payment and four customers, by hand". Its "The interest of one account, by hand" and its closing of an account that has earned interest get their figures after tax, for a customer who is named. `docs/operator-routes.md` gets what R25 says. A figure that was read after an interest payment to a customer who is not the fixture's is changed in the commit that makes the pay step withhold. There is one such test: that of `Hosts.Tests` which runs a month end to end (PE2 R34), whose customer has no tax data, so its account is paid 5.82 and taxed 2.62, and its accrual of 2026-12-01 is `0.19439100`. The steps that PE2 and PE6 showed by hand read balances after an interest payment too: they were shown once, and the guide has their figures after tax. The documents in the table at the end of this spec are changed when it says. | PE roadmap, section 7, row 6, and section 9; ADR 0007 point 48; PE2 R34 and R40 | Review; tests (CH2 R61) |

What these rules do not see:

- **Whether an IRD number is the customer's.** The rule reads the form and the check digit. A number that passes and belongs to someone else, or to nobody, is taken, and the customer is taxed as one who gave a number.
- **Whether a customer is exempt.** The bank reads no register. An operator who says so is believed, and nothing ends an exemption but a new tax data record. Inland Revenue gives a payer five working days after it cancels one.
- **What an organisation is.** Every organisation is taxed as a company that has said that it is one. A trust, a Māori authority, a society or a partnership that is opened as an organisation is taxed at a company's rates, which are not its own.
- **A rate that Inland Revenue tells the bank to use** (Tax Administration Act 1994, section 26B). An operator sets it as a chosen rate. The record does not say who chose.
- **A person's income.** A person who chooses 10.5 is taxed at 10.5. The law has the person expect an income that fits the rate, and the bank need not ask.
- **Tax data that is set after an interest payment of the same business date.** A record that holds from today may be written after an interest payment off the cycle was made today by the record before it. What holds on that date, as it is read later, is then not what that payment was taxed by. The withholding names its record, and the check of R29 allows this one case.
- **A tax that an operator put right by hand** (R19). It is a movement, and neither the withholdings nor the tax report know it. Two operators could put one mistake right twice.
- **A mistake that is found when the account is closed** (R19). A closed account takes no credit and no debit (CL5 R7), and is never opened again. What the bank withheld too much is then given back by a GL posting, which debits the tax payable and credits the settlement account that the money leaves from (CL3 R20). It names no account, and its narrative is all that says whose tax it was.
- **A correction counts as a use.** The credit and the debit of R19 are account postings, so each moves the date since which the account is unused to its business date ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5), though no customer asked for it. The account becomes dormant a dormancy period after the correction. An account that is dormant already takes the credit and stays dormant, and refuses the debit.
- **Tax that was withheld from interest which a back-dated posting later took back** (R19; PE6 R18). Nothing tells an operator that there is such tax.
- **A posting of the kind `tax` by hand.** An operator's GL posting has the kind `movement` (CL3 R20), and no route makes a posting of the kind `tax`. A GL posting may name a tax payable: the tax report is not moved by it, and the balance of the GL account is.
- **What the bank owes Inland Revenue now.** It is the balance of each tax payable, which an operator reads from the GL. Nothing pays it over, and nothing says when it is due.
- **A tax payable in NZD for tax in USD.** Nothing converts. Tax that was withheld in USD is owed in NZD, at a rate of exchange that the bank does not hold.
- **What a trust account is.** A first consumer holds the money of its clients on a corporate account. The bank does not know whose money it is: it taxes the interest as that of the organisation that is its customer.
- **A corporate customer with no tax data.** It is taxed at 45%, as every customer is until an operator sets its tax data. Nothing tells an operator that the tax data of a corporate customer is missing.
- **A product of PE2.** Nothing tells a product that names no tax payable because it is old from one that a defect opened without one. After PE4 only the use case of R4 opens a product.
- **A tax rule that is changed under a core.** A core that was composed with one rule and is then composed with another keeps tax data that the new rule might not allow, and withholdings that it would not give. The check of R29 would fail on such a database. No core is composed with a second rule but in the tests.
- **A rate of the law that changes.** The rule's table holds for every date until the code gets a second table. Nothing reminds anyone that the law has changed.
- **The 20th of the next month.** The tax report is a read. Nothing sends it, and nothing says that a month was reported.
- **A customer's contact address and date of birth.** The bank holds neither, and Inland Revenue's file asks for the first and takes the second.
- **An account of two customers.** An account has one customer (CL2 R11).
- **A read while the pay step is at work.** A tax report that is read between two pages of the pay step holds the interest and the tax of the accounts that are paid, and its two figures agree at every moment, because each page is one transaction.
- **Who calls the read of R7.** It is public, and takes whatever kind and dates it is given.

## Domain types

### In `Core.Interest`, for tax

In the namespace `MyBank.Core.Interest.Tax.Domain`, but for the reference of a tax, which is beside those of PE2 R17 in `MyBank.Core.Interest.Domain`. The use case of R13 and the reads of R14, R21 and R22 are in `MyBank.Core.Interest.Tax`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). They use the public types of the domain code of `Core.Accounts` and of the ledger where there is one: the customer number, the customer kind, the `AccountId`, the posting reference.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A tax number | A text | R8: 1 to 20 characters, each a capital letter or a digit. Only a tax rule makes one. |
| A tax rate | A `decimal` | R8: from 0 to 100, with at most two decimal places. It writes itself as PE1 writes an annual rate: `17.5`, `33`. |
| A treatment | One of four values | R8: `chosenRate`, `defaultRate`, `noTaxNumber` and `exempt`, written as these words. |
| Tax data | A tax number or none, a tax rate or none, and whether exempt | R12: the content of a tax data record, and what a request to set tax data asks for. |
| The tax rule | The four questions of R8 | R8: an interface. Its word, a tax number or none for a text, whether tax data may be, a treatment with a rate or none, and the tax of an amount at a rate. |
| RWT | The tax rule `nzRwt` | R9 to R11. |
| The IRD number of a text | A text | R9: the number, as digits with no zero before them, or none. |
| The tax of an amount, under RWT | A `Money` above zero and a tax rate | R11: the money times the rate, divided by one hundred, rounded half away from zero. |
| Which tax data record holds | The numbers and the dates of a customer's records, and a date | R12: the record that holds on the date, or none; and of each record whether it stands, to which date it holds, or which one replaced it. |
| The reference of a tax | A business date and an `AccountId` | R15: `INT-TAX-`, the date, a hyphen and the id. It throws for an id of more than 16 digits. |
| What is withheld | A `Money` above zero, a customer kind, the tax data that holds or none, a business date, and the tax rule | R8, R16: the treatment, the rate or none, and the tax; a fault when the tax is in another currency, below zero or more than the money. |
| A calendar month | A year and a month | R21: its first and its last date. It is read from `yyyy-MM`. |
| The period of a tax report | Two calendar months | R21: its two dates. It throws when the first is after the last, or the run is more than 12 months. |
| The comparison of a tax report | The tax withheld, and the credits and the debits of each tax payable | R21: the tax in the GL, the difference, and whether they agree. |

The answers of the use case of R13 and of the reads of R14, R21 and R22 are public types of `Core.Interest`. The use case and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

### In `Core.Products`, `Core.Accounts` and `Core.Ledger`

| Type or calculation | Changes |
|---|---|
| The content of a product | It has the GL account number of its tax payable, for a product that pays interest (R4). One that pays interest has all three GL accounts of PE2 R8 and of R4, each another, and one that pays none has none of them. |
| The reason of a refusal, of `Core.Products` | `taxGlAccount` is added, with a GL account number and one of `unknown`, `wrongCurrency`, `hasSubledger`, `wrongType` and `otherRole` (R4). |
| An account with its product, of `Core.Accounts` | It has the customer number and the customer kind of its customer (R5). |
| A customer of a list | New (R5): the customer number, the kind and the name. |
| The posting kind, of `Core.Ledger` | `tax` is added (R6). |
| The lines of a GL account of one kind | New (R7): the GL account, the sum of the debit lines and the sum of the credit lines. |

## Tables

All text is matched exactly, in the binary collation. No column has a default. A business date is a `date`, and a system time a `datetimeoffset`.

### `core.Product`, changed

The table of PE1 and PE2 gets one column, one foreign key and one check. No other column changes.

| Column | Type | Null | Holds |
|---|---|---|---|
| `TaxPayableGlAccountNumber` | `nvarchar(20)` | Yes | The GL account of the product's tax payable (R4). |

`CK_Product_TaxPayableGlAccount` lets the column be empty, or be there beside the two GL accounts of interest and differ from both. By `CK_Product_InterestGlAccounts` such a product pays interest, and its `InterestHasSubledger` is 0. `FK_Product_TaxPayableGlAccount` points from the column, `Currency` and `InterestHasSubledger` to the key of `core.GlAccount` that CL2 R1 added. So a tax payable exists, is in the product's currency, and has no subledger. A product that names none passes, as in PE2.

### `core.CustomerTaxData`

One row for each tax data record, written once by R13, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `CustomerNumber` | `nvarchar(7)` | No | The customer: `FK_CustomerTaxData_Customer`. |
| `TaxDataNumber` | `int` | No | The number of the record among those of its customer, from 1. With `CustomerNumber` the primary key, `PK_CustomerTaxData`. |
| `HoldsFrom` | `date` | No | The business date from which it holds. Not before `SetOn`. |
| `TaxNumber` | `nvarchar(20)` | Yes | The tax number, as the tax rule read it. Empty when none was given. |
| `ChosenRate` | `decimal(5,2)` | Yes | The chosen rate, a percentage. Empty when none was chosen. |
| `Exempt` | `bit` | No | 1 when the customer is said to be exempt. |
| `SetOn` | `date` | No | The business date on which it was set. |
| `SetBy` | `nvarchar(35)` | No | The name of who asked. |
| `SetAt` | `datetimeoffset` | No | The system time at which the row was written. It decides no order. |
| `RequestId` | `nvarchar(35)` | No | The request id. Unique: `UQ_CustomerTaxData_RequestId`. |

The records of a customer are read by the primary key.

### `core.Withholding`

One row for each withholding, written once by R16 or R17, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `InterestPaymentId` | `bigint` | No | The interest payment: `FK_Withholding_InterestPayment`. The primary key, `PK_Withholding`. |
| `AccountId` | `bigint` | No | The account of the interest payment. |
| `Currency` | `char(3)` | No | The currency of `Amount`, which is the currency of the account: `FK_Withholding_Account`, over the account and the currency. |
| `CustomerNumber` | `nvarchar(7)` | No | The customer of the account: `FK_Withholding_Customer`. |
| `TaxDataNumber` | `int` | Yes | The number of the tax data record of the customer that held. Empty when none held. With `CustomerNumber`, `FK_Withholding_CustomerTaxData`. |
| `Treatment` | `nvarchar(12)` | No | `chosenRate`, `defaultRate`, `noTaxNumber` or `exempt`. |
| `Rate` | `decimal(5,2)` | Yes | The tax rate, a percentage. Empty when the treatment is `exempt`. |
| `Amount` | `decimal(19,4)` | No | The tax. Zero or above. |
| `PostingId` | `bigint` | Yes | Its posting: `FK_Withholding_Posting`. Empty when `Amount` is zero. Unique among the rows that have one, by `IX_Withholding_PostingId`. |

The withholdings of a period are found from the interest payments of its dates, by `IX_InterestPayment_BusinessDate` (PE2, "Tables"), each by its primary key.

### The scripts

`0027_product_tax_gl_account.sql`:

```sql
-- owner: Core.Products
-- The GL account that the tax withheld from the interest of a product is booked to (PE4): tax payable.
-- A product that pays no interest has none, and neither has one that was opened before tax was withheld.

ALTER TABLE core.Product ADD
    TaxPayableGlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_Product_TaxPayableGlAccount FOREIGN KEY (TaxPayableGlAccountNumber, Currency, InterestHasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Product_TaxPayableGlAccount CHECK (
        TaxPayableGlAccountNumber IS NULL
        OR (InterestExpenseGlAccountNumber IS NOT NULL
            AND TaxPayableGlAccountNumber <> InterestExpenseGlAccountNumber
            AND TaxPayableGlAccountNumber <> InterestPayableGlAccountNumber));
```

`0028_tax.sql`:

```sql
-- owner: Core.Interest
-- The tax that is withheld from interest (PE4): the tax data of each customer, from the business date from which each
-- record holds, and the withholding of each interest payment.
-- Neither is ever updated or deleted.

CREATE TABLE core.CustomerTaxData
(
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    TaxDataNumber int NOT NULL,
    HoldsFrom date NOT NULL,
    TaxNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    ChosenRate decimal(5,2) NULL,
    Exempt bit NOT NULL,
    SetOn date NOT NULL,
    SetBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_CustomerTaxData PRIMARY KEY (CustomerNumber, TaxDataNumber),
    CONSTRAINT UQ_CustomerTaxData_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_CustomerTaxData_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT CK_CustomerTaxData_TaxDataNumber CHECK (TaxDataNumber >= 1),
    CONSTRAINT CK_CustomerTaxData_HoldsFrom CHECK (HoldsFrom >= SetOn),
    CONSTRAINT CK_CustomerTaxData_ChosenRate CHECK (ChosenRate IS NULL OR (ChosenRate >= 0 AND ChosenRate <= 100)),
    CONSTRAINT CK_CustomerTaxData_Texts CHECK (
        (TaxNumber IS NULL OR DATALENGTH(TaxNumber) > 0) AND DATALENGTH(SetBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE TABLE core.Withholding
(
    InterestPaymentId bigint NOT NULL,
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    TaxDataNumber int NULL,
    Treatment nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Rate decimal(5,2) NULL,
    Amount decimal(19,4) NOT NULL,
    PostingId bigint NULL,
    CONSTRAINT PK_Withholding PRIMARY KEY (InterestPaymentId),
    CONSTRAINT FK_Withholding_InterestPayment FOREIGN KEY (InterestPaymentId) REFERENCES core.InterestPayment (InterestPaymentId),
    CONSTRAINT FK_Withholding_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_Withholding_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT FK_Withholding_CustomerTaxData FOREIGN KEY (CustomerNumber, TaxDataNumber)
        REFERENCES core.CustomerTaxData (CustomerNumber, TaxDataNumber),
    CONSTRAINT FK_Withholding_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_Withholding_Treatment CHECK (Treatment IN (N'chosenRate', N'defaultRate', N'noTaxNumber', N'exempt')),
    CONSTRAINT CK_Withholding_Rate CHECK (
        (Treatment = N'exempt' AND Rate IS NULL AND Amount = 0)
        OR (Treatment <> N'exempt' AND Rate IS NOT NULL AND Rate >= 0 AND Rate <= 100)),
    CONSTRAINT CK_Withholding_TaxData CHECK (Treatment NOT IN (N'chosenRate', N'exempt') OR TaxDataNumber IS NOT NULL),
    CONSTRAINT CK_Withholding_Amount CHECK (
        (Amount = 0 AND PostingId IS NULL) OR (Amount > 0 AND PostingId IS NOT NULL))
);

CREATE UNIQUE INDEX IX_Withholding_PostingId ON core.Withholding (PostingId) WHERE PostingId IS NOT NULL;

DENY UPDATE, DELETE ON core.CustomerTaxData TO core_module;
DENY UPDATE, DELETE ON core.Withholding TO core_module;
```

No table of the ledger and none of `Core.Accounts` changes: a posting kind is a word in a column that is wide enough (CL3 R12), and the reads of R5 and R7 go by keys and an index that are there. SQL Server does not hold a row to a foreign key while one of its columns is empty, so a withholding that names no tax data record, and one that has no posting, pass.

## Routes and wire shapes

PE4 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". A date is `yyyy-MM-dd`, a month is `yyyy-MM`, an instant is written as ADR 0006 point 54 writes one, an id is a string of digits, and a count is a JSON number. An amount is the object of ADR 0006 point 55, and an unrounded amount that of PE2. **A tax rate** is a string, a percentage with at most two decimal places and no zeros at its end, as PE1 writes an annual rate: `"17.5"`, `"33"`.

**Setting the tax data of a customer.**

```
POST /operator/core/customers/C100001/tax-data
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-11-01-tax-1",
    "holdsFromDate": "2026-11-01",
    "taxNumber": "49091850",
    "chosenRate": "17.5",
    "exempt": false
  }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: 1 to 35 letters, digits and hyphens. The operator makes it up, new for each change. |
| `holdsFromDate` | A date that must be there: the business date from which the tax data holds. It is the core's business date or a later date. |
| `taxNumber` | A string that may be left out: a tax number that the tax rule reads. Under RWT it is an IRD number of eight or nine digits. Left out, the customer has given none. |
| `chosenRate` | A tax rate that may be left out. Left out, the customer has chosen none. |
| `exempt` | `true` or `false`, and must be there. |

| The use case answers | The route answers |
|---|---|
| Set | `200`, `{ "outcome": "set", "taxDataNumber": 1 }` |
| Already set | `200`, `{ "outcome": "alreadySet", "taxDataNumber": 1 }`. A repeat gets this, on any later day. |
| Refused | `200`, `{ "outcome": "refused", "reason": "taxDataNotAllowed", "ruleReason": "rateNotOffered" }`. The reasons are `unknownCustomer`, with no field beside it; `beforeBusinessDate`, with `businessDate`, the core's business date; and `taxDataNotAllowed`, with `ruleReason`, the word of the tax rule, which under RWT is `rateWithoutTaxNumber`, `exemptWithoutTaxNumber` or `rateNotOffered`. |
| Request id reused | `409`, `requestIdReused` |
| "Try again later" | `503`, `unavailable` |
| A value outside its form, or a field that the route does not have | `400`, `invalidRequest`, with a `detail` that names the field, and never the value of `taxNumber` |

**The tax data of a customer.**

```
GET /operator/core/customers/C100001/tax-data
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "customerNumber": "C100001",
  "customerKind": "person",
  "taxRule": "nzRwt",
  "taxData": [
    {
      "taxDataNumber": 1,
      "holdsFromDate": "2026-11-01",
      "holdsToDate": "2026-12-14",
      "taxNumber": "49091850",
      "chosenRate": "17.5",
      "exempt": false,
      "setOnDate": "2026-11-01",
      "setBy": "local",
      "setDateTime": "2026-12-26T02:10:12Z"
    },
    {
      "taxDataNumber": 2,
      "holdsFromDate": "2026-12-15",
      "taxNumber": "49091850",
      "chosenRate": "33",
      "exempt": false,
      "setOnDate": "2026-12-03",
      "setBy": "local",
      "setDateTime": "2026-12-26T02:14:40Z"
    }
  ],
  "holdsNow": 1,
  "treatment": "chosenRate",
  "rate": "17.5"
}
```

| Field | Holds |
|---|---|
| `taxData` | A list, which is empty for a customer who has none. A record that stands and has a later one after it has `holdsToDate`. The last that stands has none. A record that was replaced has `replacedBy`, the number of the record that replaced it, and no `holdsToDate`. `taxNumber` and `chosenRate` are left out of a record that has none. |
| `holdsNow` | The number of the record that holds on the core's business date. Left out when none holds, and in a core with no business date. |
| `treatment`, `rate` | What the tax rule gives the customer on the business date. `rate` is left out for `exempt`. Both are left out in a core with no business date. |

A customer number that no customer has is answered `200`, `{ "outcome": "unknownCustomer" }`. A customer number outside its form is answered `400`, `invalidRequest`.

**The tax report.**

```
GET /operator/core/tax-reports/NZD/2026-12/2026-12
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "currency": "NZD",
  "firstDate": "2026-12-01",
  "lastDate": "2026-12-31",
  "periodClosed": true,
  "interest": { "amount": "17.46", "currency": "NZD" },
  "taxWithheld": { "amount": "5.56", "currency": "NZD" },
  "exemptInterest": { "amount": "5.82", "currency": "NZD" },
  "interestPayments": 4,
  "lines": 4,
  "glAccounts": [
    {
      "glAccountNumber": "2030-NZD",
      "taxCredits": { "amount": "5.56", "currency": "NZD" },
      "taxDebits": { "amount": "0.00", "currency": "NZD" }
    }
  ],
  "taxInGl": { "amount": "5.56", "currency": "NZD" },
  "difference": { "amount": "0.00", "currency": "NZD" },
  "tax": "agree"
}
```

| Field | Holds |
|---|---|
| `periodClosed` | `true` when the last date of the period is before the core's business date. The figures of such a period never change. |
| `interest` | The interest that tax was worked out from: the interest payments of the period that were not exempt. |
| `exemptInterest` | The interest of the interest payments of the period that were exempt. It is not in `interest`. |
| `glAccounts` | A list, which is empty when no product of the currency names a tax payable. The two sums are of the lines of the kind `tax` that were booked in the period. |
| `taxInGl` | The credits less the debits of the list. |
| `difference` | `taxWithheld` less `taxInGl`, with its sign. |
| `tax` | `agree` or `differ` (R21). |

A currency that is no ledger currency is answered `200`, `{ "outcome": "unknownCurrency" }`. A currency that the bank cannot represent, a month outside its form, a first month after the last and a run of more than 12 months are answered `400`, `invalidRequest`.

**The lines of the tax report.**

```
GET /operator/core/tax-reports/NZD/2026-12/2026-12/lines/0
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "currency": "NZD",
  "firstDate": "2026-12-01",
  "lastDate": "2026-12-31",
  "lines": [
    {
      "accountNumber": "99-0001-0500007-000",
      "customerNumber": "C100001",
      "customerKind": "person",
      "customerName": "Aroha Ngata",
      "taxNumber": "49091850",
      "interest": { "amount": "5.82", "currency": "NZD" },
      "taxWithheld": { "amount": "1.02", "currency": "NZD" },
      "exemptInterest": { "amount": "0.00", "currency": "NZD" },
      "interestPayments": 1,
      "lastPaidDate": "2026-12-01",
      "treatment": "chosenRate",
      "rate": "17.5"
    }
  ],
  "more": true
}
```

`taxNumber` is left out when the tax data of the last interest payment had none, or when none held. `rate` is left out of a line that was exempt through the period. `more` is `true` when the report has a line after the last of the page: the next request names the `accountNumber` of that last one in place of `0`. An account number that no account has is answered `200`, `{ "outcome": "unknownAccount" }`, and one outside its form `400`, `invalidRequest`. The other answers are those of the read above.

**The interest payments of an account**, changed, and **an interest payment off the cycle**, changed. An interest payment that has a withholding is written with two fields more:

```json
{
  "interestPaymentId": "12",
  "businessDate": "2026-12-01",
  "accruedInterest": { "amount": "5.82213000", "currency": "NZD" },
  "amount": { "amount": "5.82", "currency": "NZD" },
  "postingId": "431",
  "occasion": "cycle",
  "paidBy": "eod",
  "paidDateTime": "2026-12-26T02:10:12Z",
  "tax": {
    "treatment": "chosenRate",
    "rate": "17.5",
    "amount": { "amount": "1.02", "currency": "NZD" },
    "postingId": "432",
    "taxDataNumber": 1
  },
  "netAmount": { "amount": "4.80", "currency": "NZD" }
}
```

`rate` is left out for `exempt`, `postingId` when the tax is zero, and `taxDataNumber` when no tax data held. An interest payment under a product of PE2 has neither `tax` nor `netAmount`. The request of `POST /operator/core/interest-payments` and its outcomes are PE2's.

**Opening a product**, changed. The request has one field more:

| Field | Holds |
|---|---|
| `taxPayableGlAccountNumber` | A string: a GL account number. It must be there when `paysInterest` is `true`, and must not be when it is `false`. It is neither of the two GL accounts of interest. |

`refused` has one reason more: `{ "outcome": "refused", "reason": "taxGlAccount", "glAccountNumber": "2030-USD", "found": "wrongCurrency" }`, where `found` is `unknown`, `wrongCurrency`, `hasSubledger`, `wrongType` or `otherRole`. `openOtherwise`, the two reads of a product and the read of the rates on a date write the field for a product that names a tax payable, and leave it out for one that names none.

## Test list

Tests are in these projects.

- `Core.Interest.Tests`: the tax rule and the other domain code, with no database; setting and reading tax data, withholding on the cycle and off it, the read of the interest payments, and the tax report with its lines, each against a fresh test database; and the operator routes, with the table of `Core.Interest` in the operator frame.
- `Core.Products.Tests`: the tax payable of a product. `Core.Accounts.Tests`: the customer of an account in the two reads, and the customers of a list. `Core.Ledger.Tests`: the posting kind, and the lines of a GL account of one kind.
- `SchemaApplicator.Tests`: the scripts and the models. `Architecture.Tests`: by the tests that are there.
- `Testing.Tests`: the fixture and the check of tax. `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise: "a core" is that of PE2's test list, with the GL account `2030-NZD` and with `SNZD` naming it as its tax payable; "an account that holds" an amount is an account under `SNZD` of a customer of the fixture, opened on the first business date and credited that amount on that date; "a customer with" tax data is a customer of a test's own whose tax data the test sets from the first business date, and "a customer with no tax data" has none; and every test that closes a date, asks for an interest payment or sets tax data ends with the checks of R29.

### R1 to R3 The scripts, the rights and the models

In `SchemaApplicator.Tests`: the carried set builds a database and changes nothing when it is applied again. The models of `InterestDbContext` and of `ProductsDbContext` agree with the database, and each project owns its tables. A model that maps a tax rate to a `decimal(7,4)` column fails the model check.

In `Core.Products.Tests` and `Core.Interest.Tests`, as `mybank_core`, on a fresh database: the inserts and the refusals that "What was found while this spec was written" lists, each with its error number; and as `mybank_channels` a `SELECT` from `core.CustomerTaxData` and one from `core.Withholding` are refused.

### R4 The tax payable of a product

- A product that pays interest is opened with `5010-NZD`, `2020-NZD` and `2030-NZD`, and the reads of it, of every product and of its rates on a date give all three.
- The same request again answers already open. With another liability as its tax payable it answers open otherwise, with what the product holds.
- **Refused**, `taxGlAccount`, each with its GL account number: `unknown`; `wrongCurrency` for `2030-USD`; `hasSubledger` for `2010-NZD`; `wrongType` for an asset and for an expense. With an interest GL account that is wrong too, `interestGlAccount` is the reason. Nothing is written.
- A request that pays interest with no tax payable, one that pays none with one, and one whose tax payable is its interest payable are no content of a product: the type throws, and the route answers `400`.
- **A product of PE2.** A row that the test writes, which pays interest and names its GL accounts of interest and no tax payable, is read with no tax payable. A request under its code with a tax payable answers open otherwise.
- `POST /operator/core/products` with the field answers `opened`; with a refusal it writes the reason, the GL account number and `found`.

### R5 The customer of an account, and the customers of a list

- The page of three accounts of two customers, a person and an organisation, gives each account with its customer number and its customer kind. The read of a list gives the same.
- The customers of a list: three numbers, of which one is no customer's, give two customers in the order of their numbers, each with its kind and its name. An empty list and one of 1,001 throw.

### R6, R7 The posting kind, and the lines of a GL account of one kind

- `tax` is a posting kind, written as this word. A reversal of a posting of the kind `tax` is refused, `notAMovement`.
- After a bank posting of the kind `tax` of 0.93 and one of 2.38 against `2030-NZD`, and a GL posting of the kind `movement` that debits `2030-NZD` by 3.00: the lines of the kind `tax` have credits of 3.31 and debits of zero, and those of the kind `movement` debits of 3.00. With the dates of the first posting alone, the credits are 0.93. With a run of dates on which nothing was booked, and for a GL account with no line, both sums are zero.
- Unknown GL account for a number that the chart does not have. A first date after the second throws.
- Given a picture in which a posting was made and not committed, the read gives its lines; given none, it does not.

### R8 to R11 The tax rule

Domain code, with no database:

- **The IRD number.** `49091850`, `35901981`, `49098576` and `136410132` are read, and `049091850` is read as `49091850`. `136410133` is none, for its check digit. `9125568` and `200000001` are none. `09999996` and `200000005` have the right check digit, and are none for the range alone. `88888888` is none: its check digit is 10 by both sets of weights. `10000009` and `199999990` are read. None is read from `49-091-850`, from `4909185`, from ten digits, from an empty text or from letters.
- **Tax data that may be**, for a person: nothing given; an IRD number alone; an IRD number with each of 10.5, 17.5, 30, 33 and 39; an IRD number, exempt; an IRD number, a rate and exempt. For an organisation: an IRD number with each of 28, 33 and 39.
- **Tax data that may not be**: a rate and no IRD number, `rateWithoutTaxNumber`; exempt and no IRD number, `exemptWithoutTaxNumber`; a person with 28, with 45, with 0 and with 17.25, and an organisation with 17.5 and with 10.5, each `rateNotOffered`. With a rate that is not offered and no IRD number, the word is `rateWithoutTaxNumber`.
- **The treatment**: each row of the table "The tax of an interest payment, by hand" gives its treatment and its rate. Tax data that is exempt and has a chosen rate gives `exempt`. The same is given for 2026-11-01 and for 2036-11-01.
- **The tax**: each row of the table gives its tax. A tax rate of 12.34 on NZD 5.29 gives 0.65, for 0.652786.
- **The bounds.** A rule of the test that gives a tax in another currency, one below zero and one of more than the interest: what is withheld is a fault for each.
- A tax rate: `17.5`, `33`, `0` and `100` are rates; `17.255`, `-1` and `100.01` are none. Its text is `17.5` and `33`, under a culture whose decimal separator is a comma too.
- **The second rule.** By the rule `flat`: `T1234` is read and `49091850` is none; a chosen rate may not be, `noChoice`; a customer with a tax number is taxed at 10 before 2027-01-01 and at 15 from it, whatever its kind.
- No type of `MyBank.Core.Interest` outside the namespace `Tax` names RWT, and none but the tax rule and its tests holds the numbers 10.5, 17.5, 28, 30, 33, 39 or 45: read from the assembly and from the sources.

### R12 to R14 Tax data

- **Which record holds.** Domain code: records 1 from 2026-11-01, 2 from 2026-12-15 and 3 from 2026-12-15. On 2026-10-31 none holds; on 2026-11-01 and 2026-12-14 record 1; on 2026-12-15 and after, record 3. Record 2 is replaced by 3, record 1 holds to 2026-12-14, and record 3 has no end.
- **Set.** On 2026-11-01, for a person: the IRD number `49091850` and 17.5 from 2026-11-01 answers set, with the number 1. The read of the customer gives the record, that it holds now, and `chosenRate` at 17.5.
- **Already set**, with the same request again, on that date and after two closes, and while a date is closing. **Request id reused** with another rate under the same request id, with one entry of level `Warning`.
- **A later change.** A second request, with 33 from 2026-12-15, answers set, with the number 2. On 2026-11-01 record 1 holds, to 2026-12-14. After the closes up to 2026-12-15 record 2 holds, and the treatment reads 33.
- **A change that is put right.** A third request from 2026-12-15, with 30, replaces the second before its date has come: the read gives record 2 as replaced by 3.
- **From today.** On 2026-11-05 a request from 2026-11-05 is set, and holds at once.
- **Refused**: `unknownCustomer`; `beforeBusinessDate`, with the business date, for 2026-10-31 on 2026-11-01; `taxDataNotAllowed`, with `rateNotOffered`, for a person with 28. With an unknown customer and a date that has passed, `unknownCustomer` is the reason. Each writes nothing and uses up no number.
- "Try again later" while the date is closing and the request id is new.
- **Two at once** for one customer with two request ids: both are set, with the numbers 1 and 2. With one request id: one answers set and the other already set. A request that finds its number taken twice, because another request is set each time before it writes, answers set, with the number 3.
- **Nothing given.** A request with no tax number, no rate and not exempt is set: the treatment reads `noTaxNumber` at 45, as it does for a customer with no record.
- **Many customers on a date.** For three customers, of which one has no record and one has a record that holds from a later date, the read gives one record.
- No log entry of the test holds the IRD number, and the entry of a set holds that one was given.
- By the rule `flat`, a request with `T1234` is set, and one with a chosen rate is refused, `taxDataNotAllowed`, with `noChoice`.

### R15 to R18 Withholding

- **Four customers.** The accounts of the table "One interest payment and four customers, by hand", each credited 1,940.71. After the close of 2026-12-01 each has one interest payment of 5.82 and one withholding, with the treatment, the rate, the tax and the tax data record of the table. The three with a tax have a posting of the kind `tax`, booked and valued on 2026-12-01 by `eod`, under `INT-TAX-2026-12-01-` and the account id, with a debit that names the account and a credit of `2030-NZD`. The exempt one has no posting of tax. The balances and the accruals of 2026-12-01 are those of the table, `2030-NZD` holds 5.56, and `2020-NZD` holds the four rounded accruals of that date.
- **Half away from zero.** An account whose interest payment is 0.60, of a customer who chose 17.5, is taxed 0.11.
- **A tax of zero.** An account that holds 5.00 is paid 0.02 on 2026-12-01. Its customer chose 17.5: the withholding has an amount of zero and no posting, and the account holds 5.02. For a customer with no tax data the tax is 0.01, and the account holds 5.01.
- **What does not refuse the tax.** An account that is dormant, one that is frozen for all activity, and one whose money is all on hold are each paid and taxed.
- **A product of PE2.** An account under a product that the test wrote with no tax payable is paid in full, with one bank posting and no withholding.
- **A product that pays no interest** has no interest payment, no withholding and no posting of the kind `tax`.
- **Corporate accounts.** The table "Two corporate accounts, by hand", with a product in NZD at 1.825 and one in USD at 0.73: after the close of 2026-12-01 each account has the interest payment, the withholding, the balance and the accrual of the table, and two more lines, a credit of the kind `interest` and then a debit of the kind `tax`.
- **Tax data that changes.** A customer changes from 17.5 to 33 from 2026-11-20. The interest payment of 2026-12-01 is taxed at 33, in whole, by record 2. A change that holds from 2026-12-02 does not touch it.
- **Pages, and a stop at every place.** With a page of 2 and five accounts that have accrued, of customers with different tax data: the operation is stopped before each page and cut off inside each, after the bank postings and after the rows. After each stop the accounts of the pages that committed have their interest payment, their withholding and both postings, and the others none of the four. Run again, each account has one interest payment, one withholding and one posting of each kind.
- **The order of the bank postings.** A page of three accounts, of which the second is exempt, gives `Core.Accounts` five bank postings: interest, tax, interest, interest, tax.
- **Two at once.** Two runs of the pay step for one date, begun together: each account has one withholding, and its balance moved once by the interest and once by the tax.
- **A rule that breaks a bound.** With a rule of the test whose tax is more than the interest, the page fails as a fault and writes nothing.
- **By another rule.** With the rule `flat`, a customer with a tax number is taxed 0.58 on 5.82, at 10, and one without 1.16, at 20: nothing but the rule was changed.
- **Off the cycle.** An account that holds 1,940.71, of a customer who chose 17.5, after nine closes: paid, with an interest payment of 1.75 and a withholding of 0.31, for 0.30625. The balance is 1,942.15. The answer has `tax` and a `netAmount` of 1.44. The same request again answers already paid, with the same withholding.
- **Off the cycle, by the tax data of the moment.** The second customer of the table, on 2026-12-02: tax data with `136410132` and 10.5 is set from that date, and an interest payment off the cycle pays 0.19 and withholds 0.02, by record 1. Tax data with 17.5 from the same date is then set: the withholding still names record 1 and holds 0.02, the read of the customer gives record 1 as replaced by 2, and the check of R29 passes.
- **Paid, emptied and closed.** An account with accrued interest is asked to close and refused, `accruedInterest`. It is paid off the cycle with its tax, debited its balance after the tax, and closed.
- **Two at once, off the cycle**: one answers paid and the other already paid, and the account has one withholding. The same when tax data is set between the two, so that the first is exempt and the second taxed, or the two are taxed at two rates: the account has the withholding of the first, and no posting of the kind `tax` that no withholding names.
- **No tax from an accrual, an adjustment or a write-off.** After a close with accruals, a close with an interest adjustment, and a write-off, no posting has the kind `tax` and no withholding is there.

### R20 to R22 Reads

- The interest payments of an account give `tax` and `netAmount` for each that has a withholding: with a rate and a posting; exempt, with neither; and of zero, with a rate and no posting.
- **The tax report of one month.** After the four customers of the table: the figures of the example under "Routes and wire shapes", with `agree`. For November 2026 every figure is zero, and it agrees.
- **A run of months.** After two interest payments, on 2026-12-01 and on 2027-01-01, the report of 2026-12 to 2027-01 has the sums of both, and each month alone has its own.
- **A period that has not closed** says so, and has the interest payments that were made off the cycle in it so far.
- **It finds a difference.** After the test writes a withholding of another amount as the owner login, the report differs, by that amount.
- **What does not move it.** After a GL posting that debits `2030-NZD` and credits `1010-NZD`, and after a credit of an account against `2030-NZD`, the report agrees as before.
- **By currency.** With an account under `SUSD` that is paid and taxed, the report in USD has its figures and `2030-USD`, and the report in NZD has none of them.
- **Unknown currency** for JPY in a core that keeps no books in it. In a core with no product that names a tax payable the list of GL accounts is empty, and the report agrees.
- **The lines.** The four lines of the table, in the order of the account ids, each with its customer, its sums, its treatment, its rate and its tax number: the second has no tax number, and the third has an interest of zero, an exempt interest of 5.82 and no rate. Their sums are the totals of the report.
- **A line of two interest payments.** An account that is paid on the cycle and, later in the month, off it, after its customer changed from 45 to 10.5: one line, with the sums of both, the rate 10.5 and the IRD number of the later record.
- **Pages.** With 130 accounts, the first lines are 100, with more, and those after the last of them are 30, with no more. After the last account there are none. An account that is paid between the two reads, and has a lower account id than the last of the first page, changes nothing of the second: no line is given twice. The lines after an account that has none are those of the accounts with a higher account id. An account number that no account has is unknown.

### R23, R24 Locks, logs and counters

- A request that sets tax data, held open by the test after its step 1, holds up no credit of an account of the customer, and a start of a close waits for it.
- The entries of R24 are logged once each, also when a use case was run once more. The counter of the withholdings moves by one for each, with its treatment.
- No entry, and no activity of a trace that the test collects, holds the IRD number of a request that set tax data or of one that was refused with `400`.

### R25 The operator routes

In `Core.Interest.Tests`, with the table of `Core.Interest` in the operator frame:

- Each of the four new routes answers as "Routes and wire shapes" says: `set`, `alreadySet`, `refused` with each reason, `409` and `503`; `found` and `unknownCustomer`; `found` with `agree` and with `differ`, and `unknownCurrency`; the lines, with `more`.
- The two changed routes of interest payments write `tax` and `netAmount`.
- `400`: a customer number outside its form; `136410133` and `49-091-850` as a tax number, with a `detail` that names the field and not the value; `17.255` as a chosen rate; a body with no `exempt`; `2026-13` and `2026-1` as a month; a first month after the last; a run of 13 months; `XXX` as a currency; and `-1` as the number of lines.
- With no good credential each answers `401`.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/` and has its row in `docs/operator-routes.md`. The table of `Core.Interest` has fourteen routes.
- No route of any table of the new core has a path or a field that names the amount of a tax to withhold: read from the tables.

### R26, R27 The hosts

In `Hosts.Tests`:

- **End to end, in fast-forward.** The test of PE2 R34, with `2030-NZD` in the chart and in `SNZD`. Its customer has no tax data. After the close of 2026-12-01 the account's interest payments read one, of 5.82, with a tax of 2.62 at 45 and the treatment `noTaxNumber`; its accrual of 2026-12-01 is `0.19439100`; the tax report of 2026-12 reads a tax withheld of 2.62 and `agree`; and the comparison of interest reads `agree`.
- A second customer is given tax data by the route, and reads it back.
- `bank-api` serves the four routes of R25, and at the contract's address each of the new paths answers `404` with no body.
- `/health` of each host has the checks that it had, in their order, and the step list is the four steps of PE6 (five since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R11).

In `Contract.Tests`: every contract test passes as it did. In `Architecture.Tests`, by the tests that are there: the code of `Core.Interest` keeps SK4 and CH2 R14 and R15, with the tax rule in it: a call of `Math.Round` in the namespace `Tax` fails.

### R28 to R30 The fixture, the check, and a year

In `Testing.Tests`:

- A product of the fixture that pays interest names a tax payable, a liability in its currency. A customer of the fixture has one tax data record, which is exempt. An account of it that holds money has, after the fixture closes the first of a month, an interest payment and a withholding of zero.
- **The check finds what is wrong.** On databases whose rows the test wrote itself, as the owner login: for each thing that R29 lists, one database that has it. Each fails the check, with a message that names the account, the customer, the date or the GL account.
- **The check allows what R17 allows.** A withholding of an interest payment off the cycle that names record 1, with a record 2 that holds from the business date of the payment and was set on it, passes. The same fails with a record 2 that was set on an earlier date, and for an interest payment on the cycle. Records that were not set in the order of their dates are held to which of them holds (R12), and not to their numbers.

In `Core.Interest.Tests`: the year and the two months of R30.

### R31, R32

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running:

1. `dotnet run --project src/AppHost -- --reset` starts the bank. The first business date `2026-11-01` is set in fast-forward. The chart of CL3 R29 and PE2 R39 and the two GL accounts of R31 are made, and the five products of PE1 R25, each of which pays interest and names its tax payable. `SNZD` with `2030-USD` as its tax payable is refused, `taxGlAccount`, `wrongCurrency`.
2. The four customers of the table "One interest payment and four customers, by hand" are opened, and three are given their tax data from `2026-11-01`. A rate of 28 for the first is refused: `taxDataNotAllowed`, `rateNotOffered`. The IRD number `136410133` is answered `400`. Each customer gets an account under `SNZD` that is credited 1,940.71. An organisation with the IRD number `10000009` and no chosen rate gets an account under `CNZD` and one under `CUSD`, each credited 10,000.00.
3. A close of `2026-12-01` is asked for. Each of the four accounts reads one interest payment of 5.82, with the tax and the balance of the table. The two corporate accounts read 15.00 with a tax of 4.20 and USD 6.00 with a tax of USD 1.68, each as two lines. `2030-NZD` reads 9.76, and `2030-USD` 1.68.
4. The tax report of `2026-12` in NZD reads an interest of 32.46, a tax withheld of 9.76, an exempt interest of 5.82, and `agree`. Its lines read five, the second with no tax number. The one in USD reads 6.00 and 1.68, and `agree`, in one line. The report of `2026-11` reads zeros.
5. On `2026-12-02` the second customer is given the IRD number `136410132` and the rate 10.5 from that date. An interest payment off the cycle pays its account 0.19 and withholds 0.02. The tax of `2026-12-01` still reads 2.62.
6. The first customer's account is asked to close, and is refused: `accruedInterest`. An interest payment off the cycle pays 0.19 and withholds 0.03, for 0.03325. It is debited 1,945.67 and closed.
7. A reversal of the posting of the tax of step 3 is refused: `notAMovement`.
8. The log of `bank-worker` and that of `bank-api` have no entry of level `Error`, and neither holds an IRD number.
9. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The tax payable of a product** (R1 for `0027`, R4, and R25 for the four changed routes of products). The fixture's product that pays interest gets its tax payable (R28), and the test of `Hosts.Tests` that opens the five products of PE1 R25 opens them as they now are (R31). Red, then green.
2. **The customer of an account, and the customers of a list** (R5). Red, then green.
3. **The posting kind `tax`** (R6). Red, then green.
4. **The lines of a GL account of one posting kind** (R7). Red, then green.
5. **The tables of tax, and their rights** (R1 for `0028`, R2, R3). The red commit has the script without its two `DENY` lines, the models, and the tests of the database, which fail because an update of a withholding succeeds. The green commit adds the two lines.
6. **A tax rule, and what is withheld** (R8, and the domain code of R15): the tax number, the tax rate, the treatment, the interface, the bounds, the reference of a tax, and the rule `flat` of the tests. Red, then green.
7. **RWT** (R9 to R11). Red, then green.
8. **Tax data: which record holds, setting it, and reading it** (R12 to R14, with R23 and R24 for it, and R25 for its two routes). The green commit also has `bank-api` compose the use case and the read, with the tax rule `nzRwt`. Red, then green.
9. **The fixture's customers, and the check of tax** (R28, R29). The red commit has the tests of `Testing.Tests`, of which those with rows that are wrong fail, because the check does not read the two tables. One thing of R29 waits: that an interest payment under a product that names a tax payable has a withholding. Nothing withholds yet, so the check learns it for an interest payment on the cycle with step 10, and for one off it with step 11. From here on a customer of the fixture is exempt, and no step lands code that the check does not follow.
10. **Withholding on the cycle** (R15, R16, R18). Both hosts compose the pay step with the tax rule and the read of the tax data of many customers. The check fails for an interest payment on the cycle that lacks its withholding (R29). The test of `Hosts.Tests` that runs a month gets its figures after tax (R32). Red, then green.
11. **Withholding off the cycle** (R17, and R25 for the answer of its route). The check fails for any interest payment that lacks its withholding (R29). Red, then green.
12. **The interest payments of an account, with their tax** (R20, R25). Red, then green.
13. **The tax report, and its lines** (R21, R22, R25). Red, then green.
14. **The hosts compose the reads** (R26, R27). The red commit has the tests of `Hosts.Tests`, which fail because nothing in `bank-api` answers the routes of the tax report.
15. **A year, and two months from a seed, with tax** (R30). The tests, which pass when they are written: they add no behaviour, and are held to the rules before them.
16. **Wiring: how to work** (R31, R32). The guides, and the nine steps shown by hand.

Packages used: none that the projects do not have.

PE4 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Tax rule", "Tax number", "Tax data", "Tax payable" and "Withholding". |
| With this spec | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | Section 7, rows 25 to 28: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0009-accrual-interest-payment-and-withholding-tax.md](../adr/0009-accrual-interest-payment-and-withholding-tax.md), Amendments | Points 36, 38 and 39, as this spec fixes them: the withholding, its posting and its reference; the four questions of the tax rule; the tax data that holds at the moment of an interest payment, and from which date a record may hold; and a product of PE2. Point 43: what the check holds of tax. |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | ADR 0004 points 24 and 30, and "What is left open": what was read of Inland Revenue's rule, that it names no rounding mode, and that RWT is rounded half away from zero. ADR 0008 points 10, 15 and 46: the posting kind `tax`, the reference of a tax, and the tax payable. |
| When this spec is accepted | [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md), [../roadmaps/README.md](../roadmaps/README.md), [../consumers/mywealth.md](../consumers/mywealth.md), [../README.md](../README.md) | Section 7, rows 25 to 28, as decided, and row 11 for the GL account of tax. The tracking table. The closing demo, steps 2 and 4: the corporate products pay interest. Section 7, question 5, of the map, and its item MG8: what the user decided of row 27, and that the legacy bank's corporate products pay none. Section 8 of the consumer document: two lines, and what MyWealth has to know first. "Current work". |
| Step 1 | [pe1-products.md](pe1-products.md), [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md), [lg2-reference-data.md](lg2-reference-data.md), [../operator-routes.md](../operator-routes.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | PE1 R4, R6 to R8, R13, R21, R23 and R25, and PE2 R8, R9 and R36: the tax payable, a product of PE2, and the corporate products, which pay interest. LG2 R7: how the new core's differ from the legacy bank's. The test lists of PE2 and PE6, where they name `CNZD` and mean a product that pays no interest. The changed text of the four routes. CL3 R29: the local bank's chart. |
| Step 2 | [pe1-products.md](pe1-products.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md); [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | PE1 R18: the customer of an account in the two reads. CL2 R5 and R8: that a rule now decides by the customer kind, what is kept beside a customer, and the customers of a list. ADR 0001 point 20: the read. |
| Step 3, step 4 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md); [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | CL3 R12 and R22: four posting kinds, and the lines of a GL account of one kind. ADR 0001 point 20: the read. |
| Step 5 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: two more tables that are written once. |
| Step 8 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The two routes of tax data, with their `curl` requests. CL1 R27: what `bank-api` composes. |
| Step 9 | [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md) | PE2 R36 and R37, and PE6 R31: the fixture's customers, and what the check holds since PE4. |
| Step 10 to step 12 | [pe2-accrual-and-interest-payment.md](pe2-accrual-and-interest-payment.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md), [../operator-routes.md](../operator-routes.md) | PE2 R17, R22, R23, R25, R29, R32 to R34, "What these rules do not see" and its test list: the reference of a tax, the withholding of an interest payment, the fourteen routes, and that tax is withheld. PE6, "What these rules do not see": what an operator does about tax that was taken back. The changed text of the two routes of interest payments. |
| Step 13, step 14 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [pe6-interest-after-a-back-dated-posting.md](pe6-interest-after-a-back-dated-posting.md) | The two routes of the tax report, with their `curl` requests. CL1 R27 and PE6 R28: what both hosts compose. |
| Step 16 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md), [lg2-reference-data.md](lg2-reference-data.md), [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md) | What R32 lists. LG2 R6: the rates of RWT, read and no longer from memory. LG6 R16 and R18: what the new core does where Fineract rounds a tax half to even and leaves the tax in the balance, for MG8 to cite. |
| When PE4 lands | [../glossary.md](../glossary.md) | The rows "RWT", "Customer kind", "Customer", "Product", "Reference data", "Bank posting", "Posting kind", "Interest payment", "Tax rule", "Tax number", "Tax data", "Tax payable" and "Withholding", as built. |
| When PE4 lands | [../README.md](../README.md), [../roadmaps/pe-products-and-eod.md](../roadmaps/pe-products-and-eod.md) | "Current work", and the tracking table. |
