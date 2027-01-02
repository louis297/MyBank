---
title: "CL2: Customers and accounts"
status: accepted
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/operator-routes.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/pe7-the-dcs-single-customer-view.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
---

# CL2: Customers and accounts

The third item of the [CL roadmap](../roadmaps/cl-core-ledger.md) in its order, after CL1 and CL3. It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 16 to 21 for the two core projects and the transaction that they share; on [ADR 0002](../adr/0002-database-and-schema-management.md) for schema scripts, keys, rights and locks; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 4 and 5 for the one currency of an account; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written and what makes a repeat harmless; on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 3, 4 and 30 for what an account is to the ledger; on [CL1](cl1-business-date-and-clock.md) for the business date, taking it and the module transaction; and on [CL3](cl3-the-gl-and-the-posting-engine.md) for the chart of accounts, `AccountId`, and the run of a use case that lost a key. From [LG2](lg2-reference-data.md) and [LG3](lg3-the-generator.md) it takes how the legacy bank numbers its accounts and its customers, because a migrated account keeps its account number.

The user accepted this spec on 2026-12-24, when CL3 had landed.

## Summary

CL2 gives the new core its customers and its accounts. After it the new core can open a customer, give that customer accounts, each in one currency and under one GL account, and read both. The core issues the customer number and the account number. An account is opened with no money, and nothing can be booked on it yet: a posting to an account is CL7's.

It adds:

- the third and the fourth schema script of the new core. One is `Core.Ledger`'s, with a key of a GL account for an account to point to. The other is the first of `Core.Accounts`, with three tables: the customers, the accounts, and the count of the serials that their numbers are made from. The module login can update and delete neither a customer nor an account;
- the first code of `Core.Accounts`: its `DbContext`; the customer number; the account number and the account number rule, with New Zealand's rule as the first; the use cases that open a customer and open an account; and the reads of a customer and of an account;
- four operator routes under `/operator/core/`, in a table of `Core.Accounts`' own;
- in both hosts: `Core.Accounts` composed, with New Zealand's rule, and in `bank-api` the two use cases that the routes call. No setting and no health check is added;
- under `tests/`: the test project `Core.Accounts.Tests`, and in `Testing` a customer, an account and a request id of a test's own.

When CL2 has landed, the repository has these new files and folders:

```
database/schema/
  0015_gl_account_number_key.sql
  0016_customers_and_accounts.sql
src/Core.Accounts/          its first code
tests/Core.Accounts.Tests/
```

It adds no project under `src/` and no package. `Core.Accounts` references `Core.Ledger`, `Primitives` and `Platform`, as ADR 0001 point 5 allows, and uses the ASP.NET Core framework for its logging and for what a host composes of it, as `Core.Ledger` does. `BankApi`, `BankWorker` and `Testing` reference `Core.Accounts`. `Core.Ledger` gets no code, and its `DbContext` maps no new table. Nothing of `Platform` changes: the module transaction, the run that is made once more after a lost key, and the operator frame have what CL2 needs.

It leaves these to later items:

- the update lock on an account, the line numbers, the kept balance, the balance and the available balance of an account, a posting to an account, and which GL accounts may be its other side: CL7. An account of CL2 has no record of money;
- a value date before the date on which an account was opened: CL4 (ADR 0008 point 30). CL2 records that date (R11);
- holds, account freezes, the states of an account, and closing one: CL5. An account of CL2 is open, and holds no word that says so;
- a change of a customer's name or kind, and a customer that ends: the first item that needs one. In CL nothing of a customer changes (R5);
- products, and how an account gets one: PE1. An account of CL names its GL account itself (R11);
- a customer's tax data: PE4. Customer due diligence, joint accounts and signatories are not planned (CL roadmap, section 6);
- one person who is a customer twice: [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) makes such customers in the legacy bank, and [MG2](mg2-data-profiling-and-the-mapping-spec.md) R36 brings both and names them (`CR11`);
- customers and accounts that a migration brings, with the numbers that they keep: [MG3](mg3-the-load-path-in-the-new-core.md), which has built how the core takes one on, and MG5. [MG2](mg2-data-profiling-and-the-mapping-spec.md) confirmed that the legacy bank has left the new core's serials free (R6, R10; MG2 R33);
- the account number on the backend port, and the way from it to an account of the new core: [MG1](mg1-the-new-core-as-the-second-backend.md) R8;
- a list of customers or of accounts, and a read over many accounts at once: the item that needs one (ADR 0001 point 20);
- a second account number rule, and a record that says which rule a core has: the item that gives the bank a second market, if one comes (R9).

### The choices the roadmap left

The CL roadmap left rows 16, 17 and 18 of its section 7 to this spec. ADR 0004 point 4 left it the currencies that the new core keeps accounts in, and LG2 R22 the account number rules of the new core.

| Choice | Decided | Rule |
|---|---|---|
| Where the account number's type and its check live (row 16) | In domain code of `Core.Accounts`, as suggested. The backend port keeps its spelling and the legacy tooling its own type, and the three share no code. MG1 maps one to the other. | R9, R10 |
| How the rule is replaceable (row 16) | An account number rule answers two questions: whether a text spells an account number of the bank, and which account number a serial gives. No other code of `Core.Accounts` takes an account number apart, and its column is wide enough for an IBAN. The tests have a second rule, with another form, and open and read accounts by it. | R9 |
| How the rule is chosen (row 16) | By what the hosts compose, and not by reference data, as was suggested: both hosts compose New Zealand's rule. A core has one rule. A record that named it would say the same at every request, and a setting could differ between two runs over one database. The item that brings a second market adds the record. | R9, R17 |
| The bank number and the branch number (LG2 R22) | `99` and `0001`, written once, in the code of `Core.Accounts`. They are in no table and no setting. | R10 |
| Which account numbers the core issues (row 16) | Those of the serials `050000` to `098999`, in order, each with the suffix `000`: 44,546 numbers. The legacy bank numbers from the serial `000000` up, one serial for a customer (LG3 R9), so the two do not meet while the legacy bank has at most 45,454 customers. Its default bank has 103 customers on its first business date, and at most two more on each later one (LG3 R7). [MG2](mg2-data-profiling-and-the-mapping-spec.md) confirmed it for the bank that is migrated: its highest serial is `000425`, and its highest customer number `C000388` (MG2 R33). | R10 |
| Whether the base stands for the customer, as in the legacy bank (LG3 R9) | No. Each account takes a serial of its own. A rule that numbered by customer would need to know one, and another market's rule has no place for a customer. | R10 |
| A serial that gives no account number | One serial in eleven gives none (LG2 R23). The core passes over it and takes the next. | R10, R12 |
| How the next number is taken | From a count that the core keeps for each of two series, customers and accounts, under an update lock on its row, in the transaction of the opening: the technique of ADR 0005 point 10. Not from `IDENTITY`. Nothing asks that the numbers have no gap, and they have none but the one of the row above. | R7, R12 |
| What a customer is (row 17) | A customer number, a kind and a name, as suggested, and no more. | R5 |
| The customer number (row 17) | `C` and six digits, the form of the legacy bank's. The core issues from `C100001` up. The legacy bank has 90,000 customers at most (LG3 R9), so its numbers end at `C090000`, and the two never meet. | R6 |
| The name of a person | One text of 1 to 140 characters. The core does not split it into a given name and a family name, as the legacy bank does (LG3 R7). | R5 |
| Whether a name may change (row 17) | Not in CL. Nothing of a customer changes, and the database refuses the module login an update. No item of CL needs a change, and how one is recorded is for the item that does. Suggestion: as a new record beside the customer, so that what a customer was called on a date can still be read. | R2, R5 |
| What stands where a product will be (row 18) | The GL account that the account stands under, which the request names, as suggested. An account holds nothing else of a product: no rate, and no word that says "current" or "savings", which is for a product to say. From [PE1](pe1-products.md) R16 on the product itself stands there, and gives the account its GL account. | R11 |
| Which currencies the core keeps accounts in (ADR 0004 point 4) | No record of its own. An account is opened in the currency of the GL account that it stands under. So the core keeps accounts in each ledger currency in which the chart has a GL account with a subledger. | R12 |
| What keeps an account to the currency of its GL account | The database, by one foreign key over the GL account number, the currency and the subledger. The ledger gives no id of a GL account to another project (CL3 R8), so an account names its GL account by its number, and the key that the foreign key points to is a new one, in a script of `Core.Ledger`. | R1, R3 |
| Whether a request names the currency, when the GL account has one | Yes. An operator who asks for an account in USD under `2010-NZD` is refused, and does not get an account in NZD. From [PE1](pe1-products.md) R17 on a request names a product, and neither a currency nor a GL account. | R12 |
| How an opening is made harmless to repeat | By a request id (ADR 0007 point 31). The core issues the number, so the request asks for an event, and twice would be two customers. The request id is a column of the row that the request made, as in `Payments` and `Channels` (CH5 R8). | R7, R12 |
| Whether a caller can tell a repeat from the first time | Yes: "already opened" in place of "opened", with the same number, as CL3 R15 tells "already posted". | R7, R12 |
| A repeat that arrives while the business date is not taking business | It is answered from what exists, as CL3 R15 answers the repeat of a posting. | R7, R12 |
| What an account is when it is opened | Open, with no money. From [CL7](cl7-postings-to-an-account.md) on its opening also writes its balance row, with a kept balance of zero (R12). Its row is written once and never changes. What changes of an account is kept beside it, by the items that bring it: CL7 and CL5. | R2, R11 |
| The id of an account | A whole number that the database gives, from `IDENTITY`: the `AccountId` of CL3 R18. It may have gaps, and nothing reads an order from it. | R11 |
| What the answer to a refusal looks like | As the ledger's does (CL3 R25): the result `refused`, with a reason. The reasons of CL2 are `Core.Accounts`' first reasons of the bank's business. | R7, R12, R16 |

### What was found while this spec was written

No code was changed for this spec. The two scripts under "Tables" were run on the test server, SQL Server 2022, on 2026-12-24, after the scripts `0013` and `0014`, in a database made for the trial and dropped after it. The account numbers below were worked out by the weights of LG2 R21. The rest was read in the repository.

- **The scripts do what they are there for.** As a member of `core_module`, a customer and two accounts of that customer, in NZD and in USD, were inserted. An account in USD under a GL account in NZD was refused with error 547. So were an account under an asset, written with either answer about a subledger; an account under a GL account number that the chart does not have; an account of a customer number that no customer has; the customer kind `Person`; and a customer with an empty name. A second customer with one customer number or one request id, and a second account with one account number or one request id, were refused with error 2627. An `UPDATE` and a `DELETE` of a customer and of an account were refused with error 229. The count of a series was moved on. An `INSERT` into the series and a `DELETE` from them were refused with error 229, and a count below zero and another name for a series with error 547.
- **A login that may not update a row may still lock it for an update.** As that member, a `SELECT` with `UPDLOCK` of an account was granted, though `UPDATE` on the table is denied. So the denial of R2 does not decide where CL7 takes its lock on an account.
- **An id of `IDENTITY` has gaps.** After seven inserts that were refused, the second account had the id 9 after the id 1. Nothing reads an order from the id of an account (R11).
- **The ledger gives no id of a GL account.** Outside the ledger's tables a GL account is named by its number (CL3 R8), and `Core.Accounts` reads no table of the ledger (ADR 0001 point 20). So an account holds the GL account number. `core.GlAccount` has a key by the number alone, and one by the id, the currency and the subledger, which posting lines point to. It has none by the number, the currency and the subledger. R1 adds it, in a script that `Core.Ledger` owns, since a script touches only its owner's tables (SK2 R35).
- **No schema script has inserted a row yet.** ADR 0002 point 17 allows a script to insert what code needs in order to run. The two rows of the series are the first: they are what the code locks, and they hold no business data.
- **The legacy bank leaves no serial free by its rules.** With 90,000 customers it uses every serial from `000000` to `098999` that gives a number (LG3 R9). So no range of serials is free for certain, and the split at `050000` rests on the size of the bank that is migrated. For customer numbers there is such a range: everything above `C090000`.
- **The check does not see every digit.** The weights of the bank number, of the first digit of the base and of the suffix are zero (LG2 R21). So `99-0001-0500007-001` passes as `99-0001-0500007-000` does, and is a good account number that no account has. `99-0001-1500007-000` passes the weights too, and is refused because its base is not below `0990000`. A change of one digit of the branch number, or of one of the last six digits of the base, never passes: the weights there are from 1 to 10, and 11 is a prime.
- **The fifth serial of the new core gives no number.** The serials `050000` to `050003` give `99-0001-0500007-000`, `99-0001-0500015-000`, `99-0001-0500023-000` and `99-0001-0500031-000`. For `050004` the last digit of the base would have to be ten. `050005` gives `99-0001-0500058-000`. The last serial that gives a number is `098998`, with `99-0001-0989981-000`.
- **`Core.Accounts` is an empty project.** It has no reference, no code and no test project, and neither host and not `Testing` references it. CL2 is the first use of a module transaction by a second core project (CL1, "Summary"), and the runner is there: `Core.Ledger` gives it, over `ConnectionStrings:Core`, for every core project (CL1 R3).
- **`Core.Accounts` cannot use the request id of `Payments`.** The type is in the domain code of `Payments`, which no core project may reference (ADR 0001 point 7). `Core.Accounts` gets one of its own, in the same form.
- **The ledger's read of a GL account is on a connection of its own** (CL3 R10), and not in the module transaction of its caller. For an opening that is enough: nothing of a GL account ever changes, and the foreign key of R3 holds the row to what was read.

## Rules

The words of CL1 and CL3 hold here: the business date, taking the business date, taking business, a module transaction, a use case, "try again later", who asks, the chart, a ledger currency, a GL account that has a subledger. Words added below.

- **A series** is one of the two runs of numbers that the core issues: `customer` and `account`. **The count** of a series is how many of its serials have been taken (R3).
- **A serial** is a whole number from which one number is made. For a customer number it is the place of the customer among those that the core opened, from 1. For an account number it is what the account number rule is asked for (R9).
- **The rule** is the account number rule that the core is composed with (R9). In both hosts it is New Zealand's (R10).
- **Opening** is one of the two use cases that write: opening a customer (R7) and opening an account (R12).
- **A repeat** is a request under the request id of a customer, or of an account, that exists.
- **A refusal** is the answer of an opening for a reason of the bank's business. It records nothing.
- An account **stands under** a GL account (ADR 0008 point 3).

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The two scripts.** `database/schema/0015_gl_account_number_key.sql`, owned by `Core.Ledger`, adds one unique key to `core.GlAccount`, over the GL account number, the currency and the subledger. It says nothing new of a GL account: the number alone is unique already. It is there for the foreign key of an account to point to. `database/schema/0016_customers_and_accounts.sql`, owned by `Core.Accounts`, creates three tables in the module schema `core`: `core.NumberSeries`, `core.Customer` and `core.Account`. They are the first tables of `Core.Accounts`. It inserts the two rows of `core.NumberSeries`, each with the count 0, and no other row: no schema script opens a customer or an account. If another script has taken a number on `master` first, these two take the next free numbers, in this order (ADR 0002 point 14). | ADR 0002 points 14 to 17; ADR 0008 point 3; CL3 R5 and R8 | Script tests (SK2 R31 to R39; CH2 R12) |
| R2 | **Written once, by rights.** The second script denies `UPDATE` and `DELETE` on `core.Customer` and on `core.Account` to `core_module`. So the module login can open a customer and an account, and can never change or remove either. It denies `INSERT` and `DELETE` on `core.NumberSeries`: the module login can move a count on, and can add no series and remove none. | ADR 0002 point 13; CL roadmap, principle 1, as the pattern | The database; tests |
| R3 | **What the database keeps of customers and accounts**, beside the rights. There is one customer for a customer number, and one for a request id. A customer's kind is one of the two words. There is one account for an account id, one for an account number, and one for a request id. An account is of a customer that exists. It stands under a GL account that exists, that is in the account's currency, and that has a subledger: one foreign key over the three keeps it, with a check that the account says "has a subledger". An account that has a product is in the product's currency and stands under the product's GL account: one foreign key over the three keeps it ([PE1](pe1-products.md) R4). There are two series, `customer` and `account`, and no count is below zero. The database does not keep these: that a customer number has its form; that an account number is one that the rule reads; that a date of opening was the business date; that a count is the number of serials that were taken; that an account was opened no earlier than its customer; and that an account which is opened after PE1 has a product. Code keeps them (R6, R7, R9, R12). | ADR 0008 points 3 and 4; ADR 0004 point 5; ADR 0002 points 13 and 17 | The database; R6 to R12 |
| R4 | **The `DbContext` of `Core.Accounts`** is `AccountsDbContext`. It maps ten tables and no other: the three of R1, `core.AccountBalance` ([CL7](cl7-postings-to-an-account.md) R4), the five of holds, account freezes and changes of state ([CL5](cl5-holds-account-freezes-and-account-states.md) R4), and `core.ProofRun` ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R3). It maps the product code of an account ([PE1](pe1-products.md) R5). It maps no table of the ledger, and none of the products. It is made through `Platform` from `ConnectionStrings:Core`: alone, for a read that needs no transaction, or in a module transaction (CL1 R3). A currency, a business date and an instant are mapped as CH2 R7 says. The kind of a customer and the name of a series are written as the words under "Tables", matched exactly. | ADR 0002 points 10, 22 and 24; ADR 0001 point 20; CH2 R6, R7 and R13 | Script tests (CH2 R13); tests |

### Customers

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **A customer** holds a customer number (R6), a kind, a name, the business date on which it was opened, the name of who opened it, the system time, and the request id of its opening. The **customer kind** is `person` or `organisation`. In CL nothing decides by it. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R10 one rule does: which tax data a customer may have, and which rate of tax its interest gets. What is kept of the tax of a customer is not part of the customer: `Core.Interest` keeps it, by the customer number. The name is 1 to 140 characters, none of them a control character, kept as it was given, and counted as ADR 0006 point 58 counts a text. A person has one name too: the core does not split it. Nothing matches a name, and no two customers are held to be one because their names are the same. Nothing of a customer changes in CL, its name included, and a customer is never closed or removed. A customer that was kept elsewhere before is **taken on** ([MG3](mg3-the-load-path-in-the-new-core.md) R12): it is a customer like any other, whose opening date is the business date on which it was taken on, with a take-on record beside it that says which batch brought it. | CL roadmap, section 7, row 17; LG3 R5 to R7; ADR 0002 point 13 | The database; tests |
| R6 | **The customer number** is the letter `C` and six digits, matched exactly: `c100001` is none. The core issues the numbers `C100001` to `C999999`, in the order in which it opens customers: the customer with the serial `n` has `C` and the six digits of `100000 + n`. No number up to `C100000` is ever issued. The legacy bank's are among those: it has 90,000 customers at most (LG3 R9), and a customer that a migration brings keeps its number. So the type takes every `C` and six digits. It also says whether a number is in the range of the core ([MG3](mg3-the-load-path-in-the-new-core.md) R11): a customer is taken on only with one that is not. A customer number is never given to a second customer. The legacy side of the migration tool reads the same form, and knows the same range, by code of its own ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R9 and R10). The core is still the one that decides: it reads each number again when a load brings it. | CL roadmap, section 7, row 17; LG3 R5 and R9 | The database; tests |
| R7 | **Opening a customer.** `Core.Accounts` has a use case that is given a request id, a kind, a name and the name of who asks. A **request id** is 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly: the form of CH5 R8, in a type of `Core.Accounts`' own. The use case is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date (CL1 R13). (2) It reads the customer that holds the request id. When there is one with the same kind and the same name, the answer is **already opened**, with its customer number. When there is one with another kind or another name, the answer is **request id reused**, and one entry of level `Warning` is logged. Both are so whatever the state of the business date, and nothing is written. (3) When the core is not taking business, the answer is "try again later". (4) It reads the row of the series `customer` with an update lock, and works out the customer number of the next serial. When the last has been issued, it answers **refused**, `noCustomerNumberLeft`. (5) It moves the count on by one, and writes the customer, with the business date that step 1 took and the system time, read once from the `TimeProvider`. The answer is **opened**, with the customer number. Who asks is not content: a repeat under another operator's name is a repeat. Of two requests at once with one request id, one writes; the other is refused by the key of the request id, is run once more, and is answered at step 2. Two requests at once with two request ids are made one after the other, by the lock of step 4, and get two numbers. A refusal writes nothing and uses up no request id and no serial. This is the way in for a new customer. [MG3](mg3-the-load-path-in-the-new-core.md) R13 is the other one, for a customer that a load brings: it has a customer number, takes no lock on the series, and is asked for by no route. | ADR 0007 points 29, 31 and 32; ADR 0003 points 23 and 33; ADR 0002 points 39, 41 and 42; ADR 0005 point 10, as the pattern; CL1 R13; CL3 R1 and R15; CH5 R8 | The database; tests |
| R8 | **Reading a customer.** The public interface of `Core.Accounts` has a read that is given a customer number. It takes no lock and changes nothing, and is answered whatever the state of the business date. It gives the customer, with what R5 lists but the request id, and with the customer's accounts in the order of their account ids, each with its account number, its product code ([PE1](pe1-products.md) R18), its currency and the business date on which it was opened; or **unknown customer**. A customer with no account has an empty list. Since [MG3](mg3-the-load-path-in-the-new-core.md) R29 it also gives the batch number of a customer that was taken on, or none. Since [PE4](pe4-rwt-and-what-is-reported-to-inland-revenue.md) R5 there is a second read, of the customers of a list: given 1 to 1,000 customer numbers, it gives each customer that has one of them, in the ascending order of the numbers, with its number, its kind and its name, and nothing for a number that no customer has. It too takes no lock, changes nothing, and is answered whatever the state of the business date. Since [PE7](pe7-the-dcs-single-customer-view.md) R1 there is a third, of **the customers with their accounts**, which is given a picture of its caller. It has two forms: of one customer, by its number, and of the customers after a customer number, 1 to 100 of them. Of each it gives the number, the kind, the name and every account, closed ones too, with what the read of the accounts with their products gives ([PE1](pe1-products.md) R18). | ADR 0007 point 30; ADR 0001 point 20 | Tests |

### Account numbers

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **An account number, and its rule.** To every part of `Core.Accounts` but one, an account number is a text of 1 to 34 characters, each a capital letter `A` to `Z`, a digit or a hyphen, matched exactly: wide enough for an IBAN. Which of those texts are account numbers of the bank, and which the core gives a new account, is said by an **account number rule**, and by nothing else. A rule answers three questions. **Reading**: given a text, it gives the account number that the text spells, or none. **Issuing**: given a whole number `k` from 0, which is the count of the series `account`, it gives the account number of its `k`-th serial; or says that this serial gives none; or says that it has no serial left. **Its own**, since [MG3](mg3-the-load-path-in-the-new-core.md) R11: given an account number that it has read, it says whether the number is one of its serials'. An account is taken on only with a number that is not. A rule is domain code: it reads nothing and keeps nothing. What it issues, it reads, and calls its own. No use case, route, read or table of `Core.Accounts` knows the parts of an account number, its length, a bank, a branch or a check: each asks the rule, or holds the text. A core has one rule, which is the one that it is composed with (R17). An account number that the rule does not read never reaches a use case: a route refuses it with `invalidRequest` (R16). The tests have a second rule, of another form, and open and read accounts by it. | CL roadmap, item CL2 and section 7, row 16; [../overview.md](../overview.md), section 4.2; ADR 0001 points 14 and 15 | Tests |
| R10 | **New Zealand's rule.** An account number is sixteen digits in four parts: the bank number (two digits), the branch number (four), the base (seven) and the suffix (three). As text it is `BB-bbbb-AAAAAAA-SSS`: nineteen characters, with a hyphen after the second, the sixth and the thirteenth digit. The rule reads no other spelling. The bank number is `99` and the branch number is `0001`: a text with another is no account number of this bank. The base is below `0990000`. Each of the sixteen digits is multiplied by its weight, and the products are added up; the weights, in the order of the digits, are `0 0`, `6 3 7 9`, `0 10 5 8 4 2 1` and `0 0 0`; and the number passes when the sum divides by 11. The suffix is any three digits. So the rule reads every account number of the legacy bank (LG2 R20 to R22), and a migrated account keeps its number. **Issuing.** The rule is made with a first and a last serial, and its `k`-th serial is the first plus `k`. A serial is six digits. Its account number has the base of those six digits and the one digit that lets the number pass, and the suffix `000`. For one serial in eleven that digit would have to be ten, and the serial gives no number. The new core's rule has the serials `050000` to `098999`, which give 44,546 numbers, from `99-0001-0500007-000` to `99-0001-0989981-000`. The legacy bank numbers from the serial `000000` up, and no serial from `050000` up is its (CL roadmap, section 7, row 16). An account number is one of the rule's own serials' when the first six digits of its base are one of its serials, whatever its suffix ([MG3](mg3-the-load-path-in-the-new-core.md) R11). The bank number, the branch number and the two serials are written once, in the code of `Core.Accounts`, and a second branch is added by a change to this rule. The rule is `Core.Accounts`' own code. It shares none with the legacy tooling (ADR 0001 point 48) or with `Backends.Port`, whose `AccountNumber` is a spelling (CH2 R17): the new-core adapter gives the text of one to the rule ([MG1](mg1-the-new-core-as-the-second-backend.md) R8). Nor does it share any with the legacy side of the migration tool, which reads the same form by code of its own and issues nothing ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R9 and R11): this rule is still the one that decides, and reads each number again when a load brings it. | LG2 R20 to R23; LG3 R9; CL roadmap, section 7, row 16; ADR 0001 points 7, 14 and 48 | Tests; review, for "not a real bank" (LG2, "What these rules do not see") |

### Accounts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **An account** holds an account id, an account number, its customer, the product that it runs under ([PE1](pe1-products.md) R16), its currency, the GL account that it stands under, the business date on which it was opened, the name of who opened it, the system time, and the request id of its opening. The **account id** is a whole number from 1, which the database gives: the `AccountId` by which the ledger knows the account, and by nothing else (CL3 R18). It may have gaps, and no rule reads an order of opening from it but R8, which lists by it. The locks on accounts are taken in the ascending order of their ids ([CL7](cl7-postings-to-an-account.md) R9), which is an order of locks and says nothing of when an account was opened. Outside the tables of the core an account is named by its account number. The product is the account's for its whole life, and gives it its currency and its GL account when it is opened. The account names its product by the product code, and its GL account by the GL account number. An account that was opened before PE1 has no product, and nothing gives it one: it is an account like any other to the rules of this spec. The row of an account holds no state, and no word that says whether it is a current or a savings account. An account is opened open, and with no money: nothing is posted. Nothing of an account changes, and an account is never removed. What changes of an account is not in its row: the kept balance and the last line number are in its balance row ([CL7](cl7-postings-to-an-account.md) R8), and so are its amount on hold, its account state and the account freeze that it has in place ([CL5](cl5-holds-account-freezes-and-account-states.md) R5). The opening date decides two things: no account posting has a value date before it, and the account has no balance on an earlier day ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R9 and R12). An account that was kept elsewhere before is **taken on** ([MG3](mg3-the-load-path-in-the-new-core.md) R15), and is an account like any other from then on. It has the account number that it had, its opening date is the business date on which it was taken on, and a take-on record beside it says which batch brought it, as at which day, and when it was first opened. It does come with money, by one opening posting (MG3 R16). | ADR 0008 points 3, 4, 30 and 36; ADR 0004 point 5; ADR 0001 points 18 and 19; CL3 R18; CL roadmap, section 7, row 18 | The database; tests |
| R12 | **Opening an account.** `Core.Accounts` has a use case that is given a request id (R7), a customer number, a product code and the name of who asks. It is given no currency and no GL account number: the product gives both. It is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date. (2) It reads the account that holds the request id. When there is one of the same customer and the same product, the answer is **already opened**, with its account number. When there is one that differs in either, the answer is **request id reused**, and one entry of level `Warning` is logged. An account that has no product differs from every request. Both are so whatever the state of the business date, and nothing is written. (3) When the core is not taking business, the answer is "try again later". (4) It answers **refused**, with the first of these reasons that holds. `unknownCustomer`: no customer has the customer number. `unknownProduct`: no product has the product code. The use case asks `Core.Products` for the product, by the read of [PE1](pe1-products.md) R8, and asks the ledger nothing: a product was held to its GL account when it was opened ([PE1](pe1-products.md) R7). (5) It reads the row of the series `account` with an update lock, and asks the rule for the account number of the count; while the rule says that a serial gives none, it asks for the next. When the rule has no serial left, it answers **refused**, `noAccountNumberLeft`. (6) It writes the count, which is now one past the serial that it took, the account, with the product code, the currency and the GL account number of the product, the business date of step 1 and the system time, and the balance row of the account, with a balance of zero and the last line number 0 ([CL7](cl7-postings-to-an-account.md) R8), nothing on hold, the state `open` and no account freeze ([CL5](cl5-holds-account-freezes-and-account-states.md) R5), and that business date as the date since which the account is unused ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5). The answer is **opened**, with the account number. Nothing is posted, and nothing of the ledger is written. Who asks is not content. Of two requests at once with one request id, one writes; the other is refused by the key, is run once more, and is answered at step 2. Two at once with two request ids are made one after the other, by the lock of step 5, and get two numbers. A refusal writes nothing, and uses up no request id and no serial. A customer may have any number of accounts, and more than one under one product. It can have one under any product, whether or not the product pays interest. The core keeps accounts in the currencies in which it has a product, and has no other record of them. This is the way in for a new account. [MG3](mg3-the-load-path-in-the-new-core.md) R19 and R24 are the other one, for an account that a load brings. | ADR 0001 points 19 to 21; ADR 0004 points 4 and 5; ADR 0008 point 3; ADR 0007 points 29, 31 and 32; ADR 0002 points 39, 41 and 42; ADR 0003 points 23 and 33; CL1 R13; CL3 R1, R10 and R15 | The database; tests |
| R13 | **Reading an account.** The public interface of `Core.Accounts` has a read that is given an account number, which the rule has read. It takes no lock and changes nothing, and is answered whatever the state of the business date. It gives the account, with what R11 lists but the request id, with its customer by the customer number and its product by the product code, or no product for an account that was opened before PE1; or **unknown account**. It also gives the account's balance, its available balance and its last line number, and its account state, its amount on hold its account freeze in place when it has one, and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R14) the date since which it is unused, all read by the same statement ([CL7](cl7-postings-to-an-account.md) R18; [CL5](cl5-holds-account-freezes-and-account-states.md) R18). Since [MG3](mg3-the-load-path-in-the-new-core.md) (R29) it also gives the take-on record of an account that was taken on, or none, by a statement of its own. | ADR 0007 point 30; ADR 0001 point 20 | Tests |
| R14 | **The locks of an opening, and their order.** An opening takes the business date lock first, in shared mode, by taking the business date. It takes no lock on an account: the account is not there yet, and nothing of a customer is locked, since nothing of one changes. Then it takes the update lock on one row of `core.NumberSeries`, which is "anything else" in the order of ADR 0002 point 41. It holds that lock to the end of its transaction, so openings of one series are made one after the other, and a number is never taken twice. A later use case that holds the lock on an account and then opens something takes the row of the series after it. A taking on ([MG3](mg3-the-load-path-in-the-new-core.md) R26) takes the business date lock and no other of these: it issues no number, and every row that it writes of an account is new. | ADR 0002 points 39 and 41; ADR 0003 point 22; CL roadmap, principle 6 | Tests |
| R15 | **What is logged.** One entry of level `Information` each, by the use case, after its transaction has committed: when a customer is opened, with the customer number, the kind, the request id and who asked; when an account is opened, with the account number, the customer number, the currency, the product code, the request id and who asked; and when an opening is refused, with the request id and the reason. A request id that is reused is logged at level `Warning` (R7, R12). No entry holds the name of a customer, and none holds a connection string. CL2 adds no metric. | CL3 R23, as the pattern; CH5 R8 | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The table of `Core.Accounts`, and its four routes.** `Core.Accounts` gives its operator routes in one public table of its own (CH2 R61; CL1 R25), each under `/operator/core/`. It holds the four routes of this rule, and from [CL7](cl7-postings-to-an-account.md) on the five of CL7 R21 beside them, and from [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) on the two reads of a balance on a value date, from [CL5](cl5-holds-account-freezes-and-account-states.md) on the six of CL5 R22, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on the two of CL6 R16: nineteen in all. What this rule says of a request id is said of these four. The four `POST` routes of CL7 are harmless to repeat by their posting reference. `bank-api` hands it to the operator frame beside the tables of `Core.Ledger`, `Channels` and `Payments`, and `bank-worker` hands the frame none. `Core.Accounts` maps no route itself. `POST /operator/core/customers` calls the use case of R7, and `GET /operator/core/customers/{customerNumber}` gives the read of R8. `POST /operator/core/accounts` calls the use case of R12, and `GET /operator/core/accounts/{accountNumber}` gives the read of R13. Each `POST` is given the operator's name by the frame, as who asks, has a request id, and is harmless to repeat by it: the same request id with the same content is told the number that the first was given, and nothing is opened. The same request id with other content is the error `requestIdReused`. A request that is refused records nothing. A value outside its form is refused with `invalidRequest` before anything is read: a request id, a customer kind, a name, a customer number, a product code, and an account number that the rule does not read. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R20) so is a request id of the two `POST` routes that begins with `TKO-`: it is one of a taking on, and no operator's to give. The route that opens an account has no field for a currency and none for a GL account ([PE1](pe1-products.md) R21). So an account number with a digit of its branch or of its base changed gets `invalidRequest`, and never the answer that no such account exists. Each route does nothing but call `Core.Accounts` and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the routes (CH2 R63). | ADR 0007 points 3, 7 to 9, 22 to 25, 28 to 32, 38, 41, 43 to 46 and 48; CL roadmap, section 7, row 5; CL1 R25 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **Composing.** Both hosts compose `Core.Accounts`, after `Core.Ledger`: its store over `ConnectionStrings:Core`; New Zealand's rule, with the bank number, the branch number and the serials of R10; the reads of R8 and R13; and the read of the accounts with their products ([PE1](pe1-products.md) R18). It uses the runner of module transactions and the taking of the business date that the ledger gives (CL1 R3, R13), and the read of a product that `Core.Products` gives ([PE1](pe1-products.md) R8, R22), after which `Core.Accounts` is composed. `bank-api` also composes the use cases of R7 and R12, and hands the operator frame the table of R16. `bank-worker` runs nothing new: nothing of CL2 is scheduled work. No setting is added, and no health check. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches an account of the new core. This adds to CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; CL roadmap, principle 13; CL1 R27 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **The fixture.** `Testing` gives a test a request id that no other test has. It gives a test a customer of its own, opened by the use case of R7, and an account of its own in a currency that the test names: it opens a product that pays no interest, under a liability with a subledger in that currency (CL3 R27) unless the test gives one ([PE1](pe1-products.md) R23), and opens the account under the product by the use case of R12, with New Zealand's rule as the hosts compose it. A test may give the product instead, which gives the account its currency. Each is done through the public interface of `Core.Accounts`, as the module login, under the name `test-fixture`. No fixture writes a row of the three tables past the use cases. On the shared test database the numbers that a test is given depend on what other tests opened, so a test there asserts no number: only that it has its form, and that two differ. A test that asserts a number, or that composes another rule or other serials, asks for a fresh test database, with a first business date and the ledger currencies that it needs. Three kinds of test write a row past the use cases, each into a fresh database: the tests of what the database refuses (R2, R3); a test that sets a count, to reach the end of a series; and a test of an account that has no product, which no use case opens any more ([PE1](pe1-products.md) R23). An account that holds money is given to a test by [CL7](cl7-postings-to-an-account.md) R23, which credits an account that is opened in this way. CL2 adds no check of its own to those of CL1 R31 and CL3 R28: it posts nothing. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R33) `Testing` also gives a test a customer and an account that were taken on, under numbers of the test's own, and a small bank that is taken on whole. | ADR 0002 points 27 to 29; ADR 0001 point 46; CL1 R30; CL3 R27 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R19 | **The local run.** The AppHost changes nothing. After a reset the new core has no customer and no account, and an operator opens them by hand, once the first business date is set and the chart of CL3 R29 is made. In that chart, accounts stand under `2010-NZD` and `2010-USD`. The first customer of a local bank is `C100001`, and its first account is `99-0001-0500007-000`. | CL roadmap, closing demo, step 3; CL3 R29; CL1 R34 | By hand |
| R20 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how a local bank gets its customers and accounts. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the four requests by hand. `docs/operator-routes.md` gets what R16 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A changed suffix.** The weights of the suffix are zero, so the same account number with another suffix is a good account number. The read then answers that no account has it, and not `invalidRequest`. The same holds for a text that spells an account number of the legacy bank.
- **A name that was typed wrongly** stays for good. So does a customer that was opened twice, under two request ids: they are two customers, and nothing joins them or ends one. A change of name and a customer that ends are for the item that needs them.
- **An account that was opened wrongly**, for the wrong customer or under the wrong product, stays, with no money. Nothing moves an account to another customer, another product or another GL account (ADR 0008 point 3). CL5 can close it.
- **Whether a customer is who the name says.** The core records what an operator typed. There is no customer due diligence (CL roadmap, section 6).
- **The kind is a word.** Nothing keeps an organisation from the name of a person. PE4 is the first item that decides by the kind.
- **The base does not stand for the customer.** In the legacy bank the accounts of one customer share a base, and the suffix counts them (LG3 R9). The new core gives each account a base of its own, so the accounts of one customer cannot be told by their numbers.
- **The serials that the legacy bank has used.** Nothing in the new core knows them. That it issues from `050000` up keeps the two apart only while the legacy bank is small enough. For each extract the data profile says whether that holds, by two findings, and a number that is not free stops the transform ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R13, R33 and R37). A number that a migration brought and that the rule then issues would be refused by the key of the account number, as a fault and not as a refusal.
- **The rule is composed, and not recorded.** A database whose accounts were numbered by one rule, under hosts that are composed with another, has accounts that no route can name. Nothing checks for it. There is one rule in the code of `src/`.
- **The bank number and the branch number are in the code.** A second branch, or a bank number of a real bank, is a change to R10. `99` is no real bank's number (LG2, "What these rules do not see").
- **Openings wait for each other.** Every opening of an account holds the row of its series to the end of its transaction. The transaction is short, and a bank opens few accounts at once.
- **A request id is of its route.** The same request id may open a customer and an account: the two are kept apart by their tables.
- **A request id that a person makes up.** Two operators who both choose `1` meet `requestIdReused` (ADR 0007, "What is left open").
- **A refusal is not remembered.** The same request may be refused today and opened tomorrow, under the same request id.
- **No list.** There is no read of every customer or of every account. An operator who lost a number sends the request again, and is told it.
- **Whether an account exists, as the ledger sees it.** The ledger still writes the account id that it is given (CL3 R18). From CL7 on only `Core.Accounts` gives it one, and until then no caller but a test does.
- **The date of opening and the past.** CL2 records the business date on which an account was opened. Nothing reads it before CL4.

## Domain types

### In `Core.Accounts`

In the namespace `MyBank.Core.Accounts.Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). They use the public types of the ledger's domain code where the ledger has one: who asks, the GL account number and `AccountId`. They use the product code of `Core.Products`' domain code.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The customer number | A text | R6: `C` and six digits. |
| The customer number of a serial | A whole number from 1 | R6: `C` and the six digits of `100000` plus the serial, or none when that is above `999999`. |
| The customer kind | `Person` or `Organisation` | Written `person` and `organisation` (R5). |
| The name of a customer | A text | R5: 1 to 140 characters, none a control character. |
| The request id | A text | R7: 1 to 35 letters, digits and hyphens. |
| The account number | A text | R9: 1 to 34 capital letters, digits and hyphens. Whether it is an account number of the bank is for a rule to say, and a use case takes one only from the rule. |
| The account number rule | Its two questions | R9: reading, which gives an account number or none; and issuing, which gives an account number, "none for this serial" or "no serial left". |
| New Zealand's rule | A bank number, a branch number, a first serial and a last serial | R10: the form, the bank and the branch, the base below `0990000`, the check, and the account number of a serial. It is an account number rule. |
| The next account number | A rule and a count | R12: the first account number that the rule gives from that count on, with the count after it; or "no serial left". |
| The content of an opening | The kind and the name; or the customer number and the product code | R7, R12: whether a request has the content of the customer, or of the account, that holds its request id. |
| The reason of a refusal | `noCustomerNumberLeft`, `unknownCustomer`, `unknownProduct` or `noAccountNumberLeft` | Written as these words (R7, R12). |

The answers of the two openings and of the two reads are public types of `Core.Accounts`, and so are the types of this table that a caller gives or is given. The openings and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15). The account number rule is an interface because it has more than one implementation: New Zealand's, and the one of the tests.

## Tables

All text is matched exactly, in the binary collation, but the name of a customer, which nothing matches. No column has a default.

### `core.GlAccount`, changed

The table of CL3 gets a third unique key, `UQ_GlAccount_GlAccountNumber_Currency_HasSubledger`, over the GL account number, the currency and the subledger. No column changes, and the model of `LedgerDbContext` stays as it is.

### `core.NumberSeries`

One row for each of the two series, inserted by the script and never added to or removed (R2). An opening moves the count of its series on, under an update lock on the row.

| Column | Type | Null | Holds |
|---|---|---|---|
| `Series` | `nvarchar(8)` | No | `customer` or `account`. The primary key, `PK_NumberSeries`. |
| `Taken` | `int` | No | The count: how many serials of the series have been taken. Never below zero. For `customer` it is the number of customers that the core has opened. For `account` it also counts the serials that gave no number. |

### `core.Customer`

One row for each customer, written once by the use case of R7, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `CustomerNumber` | `nvarchar(7)` | No | The customer number (R6). The primary key, `PK_Customer`. |
| `CustomerKind` | `nvarchar(12)` | No | `person` or `organisation`. |
| `Name` | `nvarchar(280)` | No | The name: at most 140 characters. |
| `OpenedOn` | `date` | No | The business date on which the customer was opened. |
| `OpenedBy` | `nvarchar(35)` | No | The name of who opened it. |
| `OpenedAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `RequestId` | `nvarchar(35)` | No | The request id of the opening. Unique, by `UQ_Customer_RequestId`. |

### `core.Account`

One row for each account, written once by the use case of R12, and never changed or removed (R2).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint`, `IDENTITY` | No | The account id. The primary key, `PK_Account`. Posting lines hold it, with no foreign key (CL3, "Tables"). |
| `AccountNumber` | `nvarchar(34)` | No | The account number, as the rule spells it. Unique, by `UQ_Account_AccountNumber`. |
| `CustomerNumber` | `nvarchar(7)` | No | The customer: `FK_Account_Customer`. |
| `Currency` | `char(3)` | No | The currency of the account, which is the currency of its GL account. |
| `GlAccountNumber` | `nvarchar(20)` | No | The GL account that the account stands under. |
| `HasSubledger` | `bit` | No | Always 1: `CK_Account_HasSubledger`. It is there for the foreign key. |
| `ProductCode` | `nvarchar(20)` | Yes | The product that the account runs under. None for an account that was opened before PE1. Added by the script of [PE1](pe1-products.md) R2. |
| `OpenedOn` | `date` | No | The business date on which the account was opened. |
| `OpenedBy` | `nvarchar(35)` | No | The name of who opened it. |
| `OpenedAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `RequestId` | `nvarchar(35)` | No | The request id of the opening. Unique, by `UQ_Account_RequestId`. |

`FK_Account_GlAccount` points from `GlAccountNumber`, `Currency` and `HasSubledger` to the new key of `core.GlAccount`. So an account cannot stand under a GL account of another currency, or under one that has no subledger. It is the first foreign key from a table of `Core.Accounts` to a table of `Core.Ledger`, which is the direction that ADR 0002 point 17 allows. `IX_Account_CustomerNumber` is what the read of R8 finds a customer's accounts by.

The script of [CL7](cl7-postings-to-an-account.md) R2 adds a third unique key, `UQ_Account_AccountId_Currency`, over the account id and the currency. The foreign key of `core.AccountBalance` points to it, which keeps the balance row of an account in the currency of the account. The table is described there.

The script of [PE1](pe1-products.md) R2 adds the product code, with `FK_Account_Product`, which points from `ProductCode`, `Currency` and `GlAccountNumber` to `core.Product`. It keeps an account that has a product in the product's currency and under the product's GL account. It says nothing of an account that has none.

### The scripts

`0015_gl_account_number_key.sql`:

```sql
-- owner: Core.Ledger
-- A second key of a GL account by its number, with its currency and whether accounts stand under it,
-- for the foreign key of an account to point to (CL2).

ALTER TABLE core.GlAccount ADD CONSTRAINT UQ_GlAccount_GlAccountNumber_Currency_HasSubledger
    UNIQUE (GlAccountNumber, Currency, HasSubledger);
```

`0016_customers_and_accounts.sql`:

```sql
-- owner: Core.Accounts
-- The new core's customers and accounts, and the count of the serials that their numbers are made from (CL2).
-- A customer and an account are never updated or deleted.

CREATE TABLE core.NumberSeries
(
    Series nvarchar(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Taken int NOT NULL,
    CONSTRAINT PK_NumberSeries PRIMARY KEY (Series),
    CONSTRAINT CK_NumberSeries_Series CHECK (Series IN (N'customer', N'account')),
    CONSTRAINT CK_NumberSeries_Taken CHECK (Taken >= 0)
);

INSERT INTO core.NumberSeries (Series, Taken) VALUES (N'customer', 0), (N'account', 0);

CREATE TABLE core.Customer
(
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CustomerKind nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Name nvarchar(280) NOT NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_Customer PRIMARY KEY (CustomerNumber),
    CONSTRAINT UQ_Customer_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_Customer_CustomerKind CHECK (CustomerKind IN (N'person', N'organisation')),
    CONSTRAINT CK_Customer_Texts CHECK (
        DATALENGTH(CustomerNumber) > 0 AND DATALENGTH(Name) > 0 AND DATALENGTH(OpenedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE TABLE core.Account
(
    AccountId bigint IDENTITY(1,1) NOT NULL,
    AccountNumber nvarchar(34) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    GlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_Account PRIMARY KEY (AccountId),
    CONSTRAINT UQ_Account_AccountNumber UNIQUE (AccountNumber),
    CONSTRAINT UQ_Account_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_Account_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT FK_Account_GlAccount FOREIGN KEY (GlAccountNumber, Currency, HasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Account_HasSubledger CHECK (HasSubledger = 1),
    CONSTRAINT CK_Account_Texts CHECK (
        DATALENGTH(AccountNumber) > 0 AND DATALENGTH(OpenedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_Account_CustomerNumber ON core.Account (CustomerNumber, AccountId);

DENY UPDATE, DELETE ON core.Customer TO core_module;
DENY UPDATE, DELETE ON core.Account TO core_module;
DENY INSERT, DELETE ON core.NumberSeries TO core_module;
```

## Routes and wire shapes

CL2 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" each of the two `POST` routes answers `503`, `unavailable`. That is the answer while the new core has no business date, while its business date is closing, and on the real calendar while it is due, to every request but a repeat, which is told what exists (R7, R12).

A date is `yyyy-MM-dd`, and an instant is written as ADR 0006 point 54 writes one. An account id is a string of digits, as CL3 writes it on a posting line.

**Opening a customer.**

```
POST /operator/core/customers
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-24-customer-1", "customerKind": "person", "name": "Aroha Ngata" }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: 1 to 35 letters, digits and hyphens. The operator makes it up, new for each customer. |
| `customerKind` | A string that must be there: `person` or `organisation`. |
| `name` | A string that must be there: 1 to 140 characters, none a control character. |

| The use case answers | The route answers |
|---|---|
| Opened | `200`, `{ "outcome": "opened", "customerNumber": "C100001" }` |
| Already opened | `200`, `{ "outcome": "alreadyOpened", "customerNumber": "C100001" }`. A repeat gets this, on any later day. |
| Refused | `200`, `{ "outcome": "refused", "reason": "noCustomerNumberLeft" }` |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading a customer.**

```
GET /operator/core/customers/C100001
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "customerNumber": "C100001",
  "customerKind": "person",
  "name": "Aroha Ngata",
  "openedDate": "2026-11-01",
  "openedBy": "local",
  "openedDateTime": "2026-12-24T01:02:03Z",
  "accounts": [
    { "accountNumber": "99-0001-0500007-000", "productCode": "SNZD", "currency": "NZD", "openedDate": "2026-11-01" },
    { "accountNumber": "99-0001-0500015-000", "productCode": "SUSD", "currency": "USD", "openedDate": "2026-11-01" }
  ]
}
```

| Field | Holds |
|---|---|
| `accounts` | Always there, and empty for a customer with no account. In the order of the account ids, which is the order in which the accounts were opened. An account that was opened before PE1 has no `productCode`. |
| `takenOnBatchNumber` | A whole number, for a customer that was taken on ([MG3](mg3-the-load-path-in-the-new-core.md) R30), and left out for one that the core opened, as above. |

| The read answers | The route answers |
|---|---|
| The customer | `200`, as above |
| Unknown customer | `200`, `{ "outcome": "unknownCustomer" }` |
| A value in the path that is no customer number | `400`, `invalidRequest`, with a `detail` that names it |

**Opening an account.**

```
POST /operator/core/accounts
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-12-24-account-1",
    "customerNumber": "C100001",
    "productCode": "SNZD"
  }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: 1 to 35 letters, digits and hyphens. The operator makes it up, new for each account. |
| `customerNumber` | A string that must be there: `C` and six digits. |
| `productCode` | A string that must be there: 1 to 20 capital letters, digits and hyphens ([PE1](pe1-products.md) R6). The account runs under this product, in its currency and under its GL account. |

The route has no field for an account number, a date, a balance, a currency or a GL account.

| The use case answers | The route answers |
|---|---|
| Opened | `200`, `{ "outcome": "opened", "accountNumber": "99-0001-0500007-000" }` |
| Already opened | `200`, `{ "outcome": "alreadyOpened", "accountNumber": "99-0001-0500007-000" }`. A repeat gets this, on any later day. |
| Refused | `200`, `{ "outcome": "refused", "reason": "unknownProduct" }`. The reasons are `unknownCustomer`, `unknownProduct` and `noAccountNumberLeft`, each with no field beside it. |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading an account.**

```
GET /operator/core/accounts/99-0001-0500007-000
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0500007-000",
  "accountId": "1",
  "customerNumber": "C100001",
  "productCode": "SNZD",
  "currency": "NZD",
  "glAccountNumber": "2010-NZD",
  "openedDate": "2026-11-01",
  "openedBy": "local",
  "openedDateTime": "2026-12-24T01:02:10Z",
  "accountState": "open",
  "unusedSinceDate": "2026-11-01",
  "balance": { "amount": "0.00", "currency": "NZD" },
  "amountOnHold": { "amount": "0.00", "currency": "NZD" },
  "availableBalance": { "amount": "0.00", "currency": "NZD" },
  "lastLineNumber": 0
}
```

| Field | Holds |
|---|---|
| `accountId` | The account id, by which a posting line names the account (CL3 R21). |
| `productCode` | The product that the account runs under. Left out for an account that was opened before PE1. |
| `balance`, `availableBalance`, `lastLineNumber` | What [CL7](cl7-postings-to-an-account.md), "Routes and wire shapes", says. |
| `accountState`, `amountOnHold`, `accountFreeze` | What [CL5](cl5-holds-account-freezes-and-account-states.md), "Routes and wire shapes", says. `accountFreeze` is there only when the account has one in place. |
| `takenOn` | An object, for an account that was taken on, and left out for one that the core opened, as above: `batchNumber`, `asAtDate`, `firstOpenedDate` and `unusedSinceDate` ([MG3](mg3-the-load-path-in-the-new-core.md) R30). Nothing of it ever changes. |
| `unusedSinceDate` | What [PE5](pe5-dormancy-and-other-end-of-day-rules.md), "Routes and wire shapes", says. |

| The read answers | The route answers |
|---|---|
| The account | `200`, as above |
| Unknown account | `200`, `{ "outcome": "unknownAccount" }`. The text is a good account number, and no account has it. |
| A value in the path that the rule does not read | `400`, `invalidRequest`, with a `detail` that names it |

## Test list

Tests are in these projects.

- `Core.Accounts.Tests`, which is new: the domain code, with no database; the two openings and the two reads, each against a database; and the operator routes, with the table of `Core.Accounts` in the operator frame.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the scripts and the model; the references.
- `Testing.Tests`: the fixture.
- `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise, it runs on the shared test database, whose business date is 2030-01-01, in fast-forward, and whose ledger currencies are NZD, USD, JPY and KWD (CL3 R27). It opens GL accounts and customers of its own and makes request ids of its own, so it meets no other test, and it asserts no number that the core issued, only its form (R18). A test that asserts a count, that begins two openings together, or that holds the row of a series runs on a core in fast-forward: on the shared test database other tests move the counts, and wait for the rows. In a test, **deposits** is a liability with a subledger and **cash** is an asset, each in NZD and each opened for that test; "deposits in USD" is the same in another currency. "A core in fast-forward" is a fresh test database whose first business date is 2027-03-01, with the ledger currency NZD and deposits. "A start alone" is what it is in the test list of CL1. The rule is New Zealand's, with the serials of R10, unless the test names another.

### R1 to R4 The scripts, the rights and the model

In `SchemaApplicator.Tests`, by the tests that are there: both scripts keep SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; the model of `AccountsDbContext` agrees with the database, and its project owns its tables, which are three in CL2 and ten from CL6 on (R4; CH2 R13); and the model of `LedgerDbContext` agrees with the database as it did.

In `Core.Accounts.Tests`, as `mybank_core`, on a fresh test database, with rows that the test writes itself:

- The series are two rows, `account` and `customer`, each with the count 0. A count is moved on.
- A customer is inserted, and two accounts of that customer: one in NZD under deposits, one in USD under deposits in USD.
- An `UPDATE` and a `DELETE` of a customer and of an account are refused with SQL Server's error 229. So are an `INSERT` into the series and a `DELETE` from them.
- **A customer.** These are refused: a second customer with one customer number; a second with one request id; the kind `Person`; an empty name.
- **An account.** These are refused: a second account with one account number; a second with one request id; an account of a customer number that no customer has; an account in USD under deposits in NZD; an account under cash, written with either answer about a subledger; an account under a GL account number that the chart does not have.
- **A series.** These are refused: a count of -1; a series with another name.
- As `mybank_channels`: a `SELECT` from `core.Customer` is refused.

### R5, R6 What a customer holds

With no database:

- **The number.** `C100001`, `C000004` and `C999999` make a customer number. The empty text, `c100001`, `C10001`, `C1000001`, `D100001`, `C10000A` and `C100001` with a space after it make none.
- **The number of a serial.** The serial 1 gives `C100001`, and 899,999 gives `C999999`. The serial 900,000 gives none.
- **The kind.** `person` and `organisation` make a kind. `Person`, `company` and the empty text make none.
- **The name.** A name of 140 characters is taken, and one of 140 characters that are each outside the basic plane. The empty text, 141 characters, and a name with a line feed make none.
- **The request id.** `2026-12-24-customer-1`, `a` and an id of 35 characters make one. The empty text, 36 characters, and `a b` make none. `abc` and `ABC` are two.

### R7 Opening a customer

- **Opened.** On a core in fast-forward, a person is opened: the answer is opened, with `C100001`. The row holds the number, the kind, the name, the business date 2027-03-01, the name of who asked, the test's instant and the request id. The count of `customer` is 1. A second customer, an organisation, is `C100002`.
- **A repeat.** The same request again answers already opened, with the same number, also under another name of who asks. There is one row, and the count is as it was.
- **Request id reused.** The request id of a customer with another name, and with the other kind, each answer request id reused. Nothing is written, and one entry of level `Warning` is logged.
- **Two at once.** Two requests with one request id, begun together: one answers opened, the other already opened, with one number, and there is one row. Two with two request ids, begun together: both answer opened, with two numbers.
- **Not taking business.** After a start alone, an opening gives "try again later": there is no row, and the count is as it was. The repeat of a customer that was opened before the start answers already opened. On a fresh database with no first business date an opening gives "try again later".
- **The last number.** On a core in fast-forward whose count of `customer` the test set to 899,998, as the owner login: a customer is opened, with `C999999`. The next is refused, `noCustomerNumberLeft`: no row is written, and the count stays 899,999. The same request again is refused again, and is not answered as a repeat.
- On the shared test database, two customers that a test opens have two numbers, each `C` and six digits.

### R9, R10 The rule

With no database, with New Zealand's rule over the serials `050000` to `098999`:

- **Read.** `99-0001-0500007-000`, `99-0001-0989981-000`, `99-0001-0000037-000`, which is an account number of the legacy bank, and `99-0001-0500007-001` are each read.
- **Not read.** `99-0001-0500008-000` and `99-0001-0500070-000`, which fail the check; `98-0001-0500007-000` and `99-0002-0500009-000`, which pass the weights with another bank number and another branch number; `99-0001-1500007-000`, whose base is not below `0990000`; `9900010500007000`; `99-0001-0500007-00`; `99 0001 0500007 000`; the account number with a space after it; and the empty text.
- **One digit.** For `99-0001-0500007-000`, each of the last six digits of the base, changed to each other digit, gives a text that is not read. So does each change of a digit of the branch number.
- **Issued.** The counts 0 to 3 give `99-0001-0500007-000`, `99-0001-0500015-000`, `99-0001-0500023-000` and `99-0001-0500031-000`. The count 4 gives "none for this serial". The count 5 gives `99-0001-0500058-000`. The count 48,998 gives `99-0001-0989981-000`, the count 48,999 "none for this serial", and the count 49,000 "no serial left".
- Over all of its serials the rule issues 44,546 account numbers. It reads each of them, and each has the suffix `000`.
- **The next account number.** From the count 4 it is `99-0001-0500058-000`, with the count 6 after it. From the count 48,999 there is no serial left.
- With the serials `000000` to `049999` the rule issues `99-0001-0000037-000` for the count 3 and "none for this serial" for the count 7: what the legacy bank has (LG3 R9).

### R11, R12, R14 Opening an account

- **Opened.** With a customer and a product under deposits, each of the test's own, an account in NZD is opened. The row holds an account number that the rule reads, with the suffix `000`; the customer; the product code; NZD; the GL account number of deposits; the business date; the name of who asked; the test's instant; and the request id. Its account id is 1 or above.
- A second account of the same customer, under another product of the same GL account, has another account number and a higher account id. A third, under a product in USD, is opened in USD.
- **Nothing is booked.** After the three, deposits has no posting line, and its balance is zero (CL3 R22).
- **A repeat.** The same request again answers already opened, with the same account number, also under another name of who asks. There is one row for the request id.
- **Request id reused.** The request id of an account with another customer, with another product of the same currency and the same GL account, and with a product in USD each answer request id reused. Nothing is written.
- **Refused**, each with its reason, and each leaving no row and the count as it was: a customer number that no customer has, `unknownCustomer`; a product code that no product has, `unknownProduct`. A request with an unknown customer and an unknown product is refused `unknownCustomer`. A request that was refused is opened under the same request id once what was wrong is put right.
- **The numbers.** On a core in fast-forward, the first four accounts are `99-0001-0500007-000`, `99-0001-0500015-000`, `99-0001-0500023-000` and `99-0001-0500031-000`, with the count 4. The fifth is `99-0001-0500058-000`, with the count 6.
- **Two at once.** Two requests with one request id, begun together: one answers opened, the other already opened, with one account number, and there is one row. Two with two request ids, begun together: both answer opened, with two account numbers.
- **One after the other.** The test holds the row of the series `account` with an update lock, in a transaction of its own, as the module login. An opening that is begun then waits, and `sys.dm_tran_locks` shows a request that waits (CL1 R32, as the way to see one). When the test ends its transaction, the opening ends, and answers opened. An opening of a customer does not wait for that row.
- **Not taking business.** After a start alone, an opening gives "try again later", with no row. The repeat of an account that was opened before the start answers already opened.
- **No serial left.** On a core in fast-forward, with New Zealand's rule over the serials `050003` to `050004`: the first account is `99-0001-0500031-000`. The second is refused, `noAccountNumberLeft`: no row is written, and the count stays 1.
- **Another rule.** On a core in fast-forward, with a rule of the test's own: an account number is `T` and eight digits, the count `k` gives `T` and the eight digits of `k + 1`, and the count 1 gives "none for this serial". Two accounts are opened, `T00000001` and `T00000003`, with the count 3. Each is read by its number. `99-0001-0500007-000` is no account number to this rule.

### R8, R13 Reading

- The read of a customer gives what the opening wrote, with an empty list, and after three openings its three accounts in the order of their account ids, each with its account number, its product code, its currency and its date. It gives no request id.
- The read of an account gives its account id, its account number, its customer number, its product code, its currency, its GL account number, its date, who opened it and when.
- A customer number that no customer has answers unknown customer. An account number that the rule reads and no account has answers unknown account: the number of a test's account with the suffix `001`.
- After a start alone both reads answer as before.

### R15 What is logged

- An opening of a customer logs one entry of level `Information`, with the customer number, the kind, the request id and who asked, and without the name. An opening of an account logs one, with the account number, the customer number, the currency, the product code, the request id and who asked.
- A refusal logs one entry of level `Information`, with the request id and the reason. A repeat logs none.
- **Run once more.** The test holds a table so that it is read and not written, and lets it go when the second run is about to write: the table of the customers for an opening of a customer, and that of the balance rows, which is written last, for one of an account. With a lock time-out of 200 milliseconds the first run loses the lock, and the second opens the customer or the account, with the first number of the series: there is one row, the count is 1, and one entry is logged.

### R16 The operator routes

In `Core.Accounts.Tests`, with the table of `Core.Accounts` in the operator frame, on the shared test database unless the test needs a core of its own: one with no business date, or one in fast-forward.

- `POST /operator/core/customers` answers `opened` with `customerNumber`, then `alreadyOpened` with the same, and `409`, `requestIdReused`, for the request id with another name.
- It answers `400`, and writes nothing, for: no `requestId`; a request id of 36 characters; the kind `Person`; no `name`; an empty name; a name of 141 characters; a name that is a number; and a body with a field `customerNumber`.
- `GET /operator/core/customers/{customerNumber}` gives `found` with the fields of "Routes and wire shapes", with `accounts` empty and then with two accounts in order; and `unknownCustomer`. It answers `400` for `C10001` and for `c100001`.
- `POST /operator/core/accounts` answers `opened` with `accountNumber`, then `alreadyOpened` with the same, `409` for the request id with another customer and with another product, and `refused` with each of `unknownCustomer` and `unknownProduct`.
- It answers `400`, and writes nothing, for: no `requestId`; a customer number `C10001`; no `productCode`; a product code in small letters; and a body with a field `currency`, with a field `glAccountNumber` and with a field `accountNumber`.
- `GET /operator/core/accounts/{accountNumber}` gives `found` with the fields of "Routes and wire shapes", `accountId` as a string of digits; and `unknownAccount` for the number of the test's account with the suffix `001`. It answers `400` for that number with the last digit of its base changed, for a number with the bank number `98`, and for `abc`.
- On a core in fast-forward the first customer is `C100001`, and its first account `99-0001-0500007-000`.
- Each `POST` leaves the operator's name in the row that it wrote.
- On a database with no first business date each `POST` answers `503`, `unavailable`, and each `GET` its result.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`.

### R17 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. NZD and USD are kept, and a liability with a subledger, and a product under it, are opened in each. Two customers are opened. The first gets an account in NZD and one in USD, the second an account in NZD: `99-0001-0500007-000`, `99-0001-0500015-000` and `99-0001-0500023-000`. Each customer and each account is read. The date is closed by a close request, with `Core__Eod__Interval` of `00:00:01`, and an account that is opened afterwards has the date 2027-03-02.
- **The hosts stop and start.** In a run of its own, with the two customers and the first three accounts of the run above, both hosts are stopped and started on the same database: the customers and the accounts are as they were, and the next account is `99-0001-0500031-000`.
- `/health` of both hosts is what it was before CL2. A later item adds to it: CL6 the check `core:books` ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R14).
- At the contract's address each of the four paths answers `404` with no body, and `bank-worker` serves none of them.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Accounts` and its references keep the allow-list (SK1 R7), its domain code keeps SK4, and its code names no table of another project (CH2 R14 and R15).

### R18 The fixture

In `Testing.Tests`:

- Two request ids that the fixture makes differ.
- A customer that the fixture opens is read, with the name of `test-fixture` as who opened it.
- An account that the fixture opens in USD is read. It stands under a liability with a subledger, in USD, that the chart has. Given a GL account of the test's own, the account stands under that one.
- On a database with no first business date the fixture throws.

### R19, R20

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running. The requests are those of "Routes and wire shapes".

1. `dotnet run --project src/AppHost -- --reset` starts the bank. Opening a customer answers `503`, `unavailable`: the new core has no business date. The read of `C100001` answers `unknownCustomer`.
2. The first business date `2026-11-01` is set, in fast-forward (CL1), and the chart of CL3 R29 is made.
3. A person, `Aroha Ngata`, is opened: `opened`, `C100001`. The same request again answers `alreadyOpened`, `C100001`. The same request id with another name answers `409`. An organisation, `Kauri Timber Limited`, is `C100002`.
4. `C100001` is given an account in NZD under `2010-NZD`, and one in USD under `2010-USD`: `99-0001-0500007-000` and `99-0001-0500015-000`. `C100002` is given an account in NZD: `99-0001-0500023-000`. One of the three requests again answers `alreadyOpened`.
5. Each of these answers `refused` with its reason: an account of `C100009`; one under `9999-NZD`; one under `1010-NZD`; and one in USD under `2010-NZD`. The next account that is opened is `99-0001-0500031-000`: no refusal took a serial. The one after it is `99-0001-0500058-000`.
6. The read of `C100001` gives its accounts in the order in which they were opened. The read of `99-0001-0500007-000` gives `found`, with `accountId`. `99-0001-0500008-000` and `98-0001-0500007-000` answer `400`, and `99-0001-0500007-001` answers `unknownAccount`.
7. The balance of `2010-NZD` is zero, and a GL posting that credits it is still refused, `missingAccount` (CL3): no account holds money yet.
8. The business date is closed (CL1), and reads `2026-11-02`. An account that is opened now has the date `2026-11-02`.
9. The AppHost is stopped and started without `--reset`. The customers and the accounts are as they were.
10. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **The tables of customers and accounts, and their rights** (R1 to R4). The red commit has the two scripts, the second without its three `DENY` lines; the references of `Core.Accounts`; `AccountsDbContext`; the test project `Core.Accounts.Tests`; and the tests of the database, which fail because an update of a customer succeeds. The green commit adds the three lines.
2. **What a customer holds, and opening one** (R5 to R7, and R15 for it). Red, then green.
3. **New Zealand's account number rule** (R9, R10). Red, then green.
4. **Opening an account** (R11, R12, R14, and R15 for it). The test with another rule is among its tests. Red, then green.
5. **Reading a customer and an account** (R8, R13). Red, then green.
6. **The fixture's customers and accounts** (R18). `Testing` references `Core.Accounts`. Red, then green.
7. **The operator routes of customers and accounts** (R16). The table, and `docs/operator-routes.md`. Red, then green.
8. **The hosts compose customers and accounts** (R17). The red commit has the tests of `Hosts.Tests`, which fail because the routes of step 7 find nothing to call in `bank-api`.
9. **Wiring: how to work** (R19, R20). The guides, and the ten steps shown by hand.

Packages used: none that the projects do not have.

CL2 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Customer kind", "Account id", "Account number rule" and "Serial". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, rows 16 to 18: what this spec proposes. Section 8, and the tracking table. Section 9: the ADRs that this spec amends. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 4: the new core keeps accounts in each ledger currency in which its chart has a GL account with a subledger, and has no other record of them (R12). Point 5: a foreign key keeps an account to the currency of its GL account (R3). |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Point 3: an account names its GL account by the GL account number, and the database keeps that the GL account is in the account's currency and has a subledger (R3, R11). Point 30: the date on which an account was opened is the business date of its opening (R11). Point 36: the row of an account is written once, and what changes of an account is kept beside it (R2, R11). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 21, as first used by a second core project: an opening takes the business date from the ledger in its own module transaction (R7, R12). Point 20: `Core.Accounts` asks the ledger for a GL account through its read, and holds the GL account number and no id of the ledger's (R11, R12). |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: a customer and an account are written once (R2). Point 17: the first foreign key from a table of `Core.Accounts` to a table of `Core.Ledger`, and the first rows that a schema script inserts (R1, R3). Points 39 and 41: the update lock on a row of the series, and its place in the order of locks (R14). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31, as first used by the new core with a request id: the two openings, whose request id is a column of the row that the request made, and whose repeat is told "already opened" (R7, R12, R16). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, rows 16 to 18, as decided. The tracking table. "Current work". |
| Step 1 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | R5 and "Tables": the third unique key of `core.GlAccount`, and what points to it (R1). |
| Step 6 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | CL1 R30 and CL3 R27: what `Testing` gives a test of customers and accounts (R18). |
| Step 7 | [../operator-routes.md](../operator-routes.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The four routes of R16, each with its `curl` request. CL1 R25: `Core.Accounts` gives a table of its own, with four routes. |
| Step 8 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R27: what the hosts compose of `Core.Accounts` (R17). |
| Step 9 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R20 lists. |
| When CL2 lands | [../glossary.md](../glossary.md) | The rows "Customer", "Customer number", "Account", "Account number", "Request id" and "Reference data", as built. |
| When CL2 lands | [lg2-reference-data.md](lg2-reference-data.md), [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | LG2 R22: where the new core has the same bank number and branch number (R10). CH2 R17: the account number of the new core is checked in `Core.Accounts`, and MG1 maps the port's spelling to it. |
| When CL2 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. |
