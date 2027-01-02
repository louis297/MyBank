---
title: "MG9: Transform and package"
status: accepted
language: en
created: 2026-12-31
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/mg-migration.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/lg5-control-reports.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe1-products.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/guides/migration-tool.md
  - docs/guides/build-and-test.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
  - docs/features/mg7-the-mock-run-by-one-command.md
---

# MG9: Transform and package

The sixth item of the [MG roadmap](../roadmaps/mg-migration.md), and the last on the legacy side of a package. It stands on [MG2](mg2-data-profiling-and-the-mapping-spec.md) R20 to R38 for the mapping spec and the cleansing rules, which it carries out, and on MG2 R2 for the one reader of an extract; on [MG4](mg4-the-extract.md) R24 to R28 for the files of an extract and for where anything of a migration is kept; on [MG3](mg3-the-load-path-in-the-new-core.md) R5, R9, R13, R14 and R24 for what the new core takes on, which a package has to be able to say; on [LG5](lg5-control-reports.md) R14 and R16 to R19 and [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R34 to R36 for the control report; on [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) points 1, 4, 7, 9, 24, 31 and 42 for what a package is to a migration; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) points 16 and 17 for an amount in a package; and on [ADR 0001](../adr/0001-modules-and-hosts.md) points 5, 9 and 48 for where the code is and what it may know.

This spec was written on 2026-12-31, when MG3 had landed, and was accepted on that day.

## Summary

Until now an extract is read by the data profile alone, which decides nothing. MG9 builds the step that decides: it reads an extract, carries out the mapping spec of MG2 with its eleven cleansing rules, and writes **a package**, which is everything that a load will be given. With it the legacy side of a migration is whole. Nothing after a package knows Fineract.

It adds:

- the verb `package <extract> <control report> <batch number> <package>`, on the legacy side of the migration tool. It reads an extract, a control report and nothing else, and writes a package;
- **the transform**: the mapping of MG2 R20 to R34 and the cleansing rules `CR1` to `CR11`, as code. A record that no row and no rule covers **stops** it, with a list of every such record, and no package is written;
- a package: a folder with four data files in the bank's words, the cleansing report, and the control file;
- **the cleansing report**: for each cleansing rule the number of records that it held for, each of them by its number, and the money that it moved;
- the legacy side's reader of a control report, which holds the text to its form, to the date of the extract, to its own sums and to two of its four checks;
- **the control totals** of a batch: which figures of the control report a batch takes, and how each is said in the bank's words;
- what a package of each of the two baselines holds, worked out by hand on 2026-12-31, for the build to be held to.

It builds nothing that reads a package: no load, no migration reconciliation, and nothing in the new core. It changes nothing under `legacy/`: the control report has every figure that a batch needs. It has no schema script, no route and no setting, and `Migration.Extract` still references no project.

It makes the choices the roadmap left to it (MG roadmap, section 7).

| Row | Choice | Rule |
|---|---|---|
| 23 | A package is a folder: four data files of text, one record on a line, each line a JSON object; the cleansing report; and the control file, `control.json`, which is written last. The same extract, the same control report and the same batch number give the same bytes. | R4, R9, R10 |
| 23 | **One record is one customer whole, or one account whole.** A customer's tax data is in its record, and so are the holds and the account freeze of an account. The new core takes an account on whole or not at all (MG3 R24), and a page of a load is then a run of lines of one file. The other way is a file for each kind of thing, as an extract has: a load would then put an account together again from three files. | R12, R13 |
| 23 | The control file names the form, the batch number, `D`, the extract by the SHA-256 of its manifest, the control report by the SHA-256 of its text, each of the five other files with its size and its SHA-256, and the control totals. The SHA-256 of the control file's own bytes names the whole package. What a load records of a batch, and whether by that figure, is MG5's. | R17 |
| 23 | The batch number is an argument of the verb. Nothing on the legacy side knows which numbers were loaded: the load refuses one that was (ADR 0010 point 42). | R1 |
| 24 | The verb is given the control report as a file, and copies figures out of its text, as suggested. It takes what a loaded core can be set against: the numbers of customers and of accounts with the SHA-256 of each, the customers of whom a tax number is held, the accounts in use by product, the blocks, the balances, the amounts on hold, the interest earned and not posted, the balance of each GL account, and the trial balance. It takes nothing of the transactions: a migration brings no history. | R22 |
| 24 | **The control totals are said in the bank's words.** The roadmap spoke of copying figures. The report names a state, a block, a product and a GL account as the legacy core names them, and a package holds no word of Fineract's (MG roadmap, principle 3). So a figure is copied digit for digit, and its name is given by the mapping: the accounts that the report calls `active` are the accounts in use, and `blockDebit` is a block on debits. A line of the report that the mapping has no row for is a refusal. | R22, R23 |
| 24 | **A report whose checks differ.** A report in which `trial-balance` or `running-balances` differs is refused: no cleansing rule changes a figure of the GL, so no rule could explain it. One in which `deposits` or `movements` differs is taken. Both compare the accounts' balances with something else, a cleansing rule may change a balance (`CR7`), and the migration reconciliation holds the difference to what the rules state. This is what MG6 R36 and LG5 R17 left to MG9. | R21 |
| 24 | **What shows that the report is the one the legacy tooling wrote.** Nothing signs it, and the legacy tooling does not change. The verb holds the report to its form, line for line, to the date of the extract, and to its own sums, and writes the SHA-256 of its text into the control file. The other way is a last line of the report with a SHA-256 of the lines before it, and form `3`. That shows a file that was cut short, which the form shows already, and shows nothing against a hand that changes both. | R19, R20, R25 |
| Item MG9 | **The verb sets nothing of the extract against the control report but the date.** That comparison is the migration reconciliation's (MG5). A package can be made from an extract and a report that do not agree, and it then fails where the second path is meant to show it (MG roadmap, closing demo, step 8). | R24 |
| Item MG9 | **One verb, and not two.** The transform writes no file of its own: what it gives is written as a package or not at all. A folder of transformed data with no control file would be a third form to keep, and nothing would read it. | R1, R5 |
| Item MG9 | The cleansing report is a file of the package, text in a fixed form like the data profile, with its SHA-256 in the control file. It holds no name and no tax number (MG2 R35). | R15, R16 |
| MG2 R34 | **A package says what it asks of the products that it names**: for each product code that an account names, its currency, and the rate that the product has to pay for those accounts to earn what they earned. It brings no product: reference data is not migrated (MG2 R31). The rate of `SNZD` is not the same in the two banks, so whoever makes the reference data of MG2 R32 has to be told it, and a load can hold a core to it. Whether a load does is still MG5's to decide. | R8, R14 |

Three of these go further than the roadmap asked. The user accepted them with this spec, on 2026-12-31: the control totals in the bank's words (R22), the file of the products that a package names (R14), and that the verb compares nothing with the control report (R24).

MG9 leaves these to later items:

- reading a package: the check of each file against the control file, the load, the record of a batch, and a batch number that comes twice (ADR 0010 points 42 to 44). [MG5](mg5-load-and-the-migration-reconciliation.md) has built them (R5 to R21). R17 gives the load the figure that names a package;
- the migration reconciliation: setting each control total against a loaded core, which [MG5](mg5-load-and-the-migration-reconciliation.md) (R25 to R34) has built (MG roadmap, section 7, row 25). The table of R22 says what each total can be set against, and MG2 R38 which rules stand between;
- what a load does with `products.jsonl`. It holds the products of the core to it, with their rates (MG5 R14; MG2 R34);
- how a mock run makes the control report, names the batch, makes the reference data, and where it puts the package. [MG7](mg7-the-mock-run-by-one-command.md) has built it: the report is made first, of the same quiet Fineract as the extract, the batch number is always `1`, and each run has a folder of its own (MG7 R7, R9 and R12);
- step 8 of the closing demo (MG7). An account that is taken out of an extract stops the transform before a package is written, because the accounts then no longer add up to the legacy bank's `2010-<CUR>` (MG2 R38). MG7 R17 shows the step in three ways, and its guide says what a hand changes for each;
- a legacy-bank check that goes from Fineract to a package (MG7 R19). It needs a control report, which only the legacy tooling makes, and no test under `tests/` runs the legacy tooling (R26);
- which accounts a parallel run leaves out by the names of `CR7`: none. [MG8](mg8-the-parallel-run.md) (R11) has the legacy bank put their balances right before it books;
- copying a package to another machine, and the check on arrival (CO5); the channel store's and the payments module's data in a package (CO2);
- a second batch, and a package of a part of a bank (CX4).

### What was found while this spec was written

No code was changed for this spec. The figures of R27 were worked out on 2026-12-31 by a script that is not in the repository, from an extract and a control report of each baseline. Neither bank was read, and nothing was written.

- **MG4 R4 says that the extract part reads no control report.** It was written for `extract`. The verb `package` is given one as a file (R19), and `extract` and `profile` still read none.
- **The control report speaks the legacy core's words.** `accounts SNZD NZD submitted.and.pending.approval 2`, `blocked blockCredit 6` and `customers entity active 3` are lines of the report of the migration bank. A control total that kept them would bring Fineract's words into a package (R22).
- **The report of the migration bank has four checks that differ**: `deposits` and `movements`, in each currency, by 18,100.715 in NZD and by 0.005 in USD. Those are the sums of `CR7`, to the digit (R27). So the roadmap's suggestion, that the packaging refuses a report whose own checks differ, would refuse the bank that MG migrates (MG6 R36).
- **The control report has every figure that a batch needs.** Nothing is added to it, and its form stays `2`.
- **The SHA-256 of the two reports are the figures that the live checks of LG5 R24 and MG6 R41 hold.** So for a baseline the figure that a control file gives for its report is one that the legacy tooling's own checks know (R25).
- **The command needs no change.** `Migration` reads a verb and hands the rest to the part that offers it (MG4 R1). A third verb of the legacy side is one more entry in the list that `Migration.Extract` offers.
- **In both banks every closed account is named by exactly one of `CR1` to `CR3`**, and every blocked account is active. Neither has to be so: a closed account may hold a balance and a figure of interest, and Fineract may hold a closed account that is blocked. "What these rules do not see" says what that means for a count.
- **Step 8 of the closing demo meets MG2 R38.** The roadmap has an account taken out of an extract by hand, and the mock run going on to a reconciliation that fails. The transform stops first. This spec keeps MG2 R38 as it is, and leaves the step to MG7.

## Rules

The words of MG4, MG2 and MG3 hold here: the migration tool, the legacy side, an extract, its manifest, a record, its key, a member, `D`, the open date, an amount as text, a figure of interest, active, closed, pending, a hold in place, what an account's transactions give, brought, taken on, left out, a batch number, the day as at, the first opening day, the day that an account brings, a page. The words of LG5 hold for what is said of the control report: a line, a check, `agrees`, `differs`. Words added below.

- **To package** is to make a package from an extract and a control report. **The transform** is the part of it that carries out the mapping spec (R5).
- The transform **stops** when a record is covered by no row of the mapping and by no cleansing rule (R7). A **stop** is one such record, named by a word.
- **A package** is the folder that the verb `package` writes: four data files, the cleansing report and the control file (R9).
- **The control file** is the file `control.json` of a package (R17). **The cleansing report** is its file `cleansing.txt` (R15).
- **A control total** is one figure of a control report, as a control file holds it (R22).
- **The mapping's currencies** are `NZD` and `USD`, each with two decimal places: the two for which the tables of MG2 R30 and R32 have rows. They are written once in the legacy side.
- **An amount in a package** is written as a decimal with the zeros at its end taken off, with no point when it is whole, and with `-` before one below zero: `7970.95`, `100`, `0.8`, `0`. In a data file it is a JSON string. A control total is the one exception (R22).

### The verb

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The verb `package`.** The migration tool gets a third verb: `dotnet run --project src/Migration -- package <extract> <control report> <batch number> <package>`. `Migration.Extract` offers it beside `extract` and `profile` (MG4 R2), and nothing of `Migration` changes. `<extract>` is the folder of an extract, `<control report>` a file that holds a control report, and `<package>` the folder that the verb makes (R3). `<batch number>` is a whole number from 1 to 999,999, written in digits with no sign and no zero before them (MG3 R5). The verb has no setting. It reads no environment variable, asks nothing of Fineract, sends no request, connects to no database and reads no clock. It exits with `0` when the package was written; with `1` when it was refused, was stopped or failed; and with `2` when the arguments are wrong, which is any number of them but four, or a batch number that is none. On standard output it writes one line `as-at` with `D`; one line `batch` with the batch number; one line for each of the four data files, in the order of the control file, with its name and the number of its records; one line `named` with the number of `named` lines of the cleansing report; and last one line `package` with the SHA-256 of the control file. On standard error it writes why it stopped. This adds to MG4 R5. | MG roadmap, item MG9; MG4 R1, R2 and R5; MG3 R5; ADR 0010 point 42 | Tests |
| R2 | **What the verb does, in this order.** (1) It looks at the folder of R3, and is refused there before it reads anything. (2) It reads the extract, by the one reader of the legacy side, which holds the files to their manifest, each line to its table and the records to each other (MG2 R2). An extract that the reader refuses refuses the verb, with the reader's message. (3) It reads the control report, and holds it to R19 to R21. (4) It runs the transform, which gives what is brought and the cleansing report, or the stops (R5 to R8). (5) It writes the package (R9 to R17). It writes no file before step 5. So a refusal and a stop leave no file and no folder that was not there. A failure while the files are written leaves a folder with no control file, which is not a package and is deleted by hand. The verb writes nothing into the folder of the extract (MG4 R28), and does not change the file of the control report. No line of either output holds a name of a customer, the key of an identifier, or the text of a line of a file. | MG4 R27 and R28; MG2 R2, R3 and R8 | Tests |
| R3 | **The folder of a package.** The verb writes into a folder that it makes. The folder must not exist yet, or must be empty. It must not lie in a working tree of git, by the rule of MG4 R27. It must not be the folder of an extract or lie in one, and not of another package: nothing writes there (MG4 R28; R9). Otherwise the verb is refused, with `1`. A package holds the name, the tax number and the balance of every customer that is brought. On a system that has such permissions, the folder is made for its owner alone, and so is each file. A package is kept as an extract is kept: outside the repository, and handed to no one (MG4 R28). | MG4 R27 and R28; MG2 R3 | Tests |
| R4 | **The same input gives the same package**, byte for byte: the same extract, the same control report and the same batch number. A package holds no time, no name of a machine or of a user, and no path. It names its extract and its control report each by one SHA-256 (R17). The same legacy bank gives the same extract (MG4 R26) and the same control report (LG5 R19), so a second mock run of one bank gives the same package. Two packages are the same when the SHA-256 of their control files is. The batch number is in the control file and in no other file: two packages of one bank with two batch numbers differ in that one file. | MG roadmap, principle 5 and closing demo, step 11; MG4 R26; LG5 R19 | Tests; by hand |

### The transform

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The transform carries out the mapping spec.** It is given an extract as the reader read it, and nothing else: not the control report, not the batch number, no file and no clock. It gives one of two things: what is brought, with the cleansing report; or the stops. What is brought is what MG2 R20 to R34 say, by their tables, for every record of the extract: the customers with their tax data (MG2 R22 and R23), the accounts that are taken on, each with its product, its first opening day, its balance, its opening accrued interest, the day that it brings, its account freeze and its holds (MG2 R24 to R29), and the balances of the GL accounts (MG2 R30). Nothing else decides what a package holds: the transform has a row of code for each row of those tables, and none that they do not have. This spec adds three things that the mapping left to it: the order of an account's holds (R8), the products that a package names (R8), and the words of the stops (R7). The transform is the last code of a migration that knows Fineract's words. | MG2 R20, R21 and R34; MG roadmap, item MG9 and principle 3; ADR 0010 point 9 | Tests |
| R6 | **The cleansing rules** are the eleven of MG2 R36, applied in the order of MG2 R35: `CR1` to `CR4` say which accounts are brought; then `CR5` to `CR7`, for the accounts that are taken on; then `CR8`, for the customers; then `CR9` to `CR11`, for the customers that are brought. The transform has no other way to leave a record out or to change a value. Each rule counts the records that it held for and names each (R15, R16). A record may be named by more than one rule. `CR3` gives the package a balance for `2040-<CUR>`: the sum of what it left out in the currency (MG2 R30). `CR7` changes the balance that an account is brought with, and `CR5` and `CR6` the product and the account freeze. `CR9` changes how a tax number is written, `CR8` and `CR10` leave a customer or its tax data out, and `CR11` changes nothing. | MG2 R35 and R36; MG roadmap, principle 6; ADR 0004 point 17; ADR 0010 point 24 | Tests |
| R7 | **What stops the transform.** The cases are those of the table "What stops the transform" of MG2 R37, and each has a word, by the table "The stops" below. The transform goes through every record before it gives anything, and gathers every stop: it does not end at the first. When there is one or more, the verb exits with `1` and writes no package. On standard error it writes one line with the number of stops, and then one line for each, `stopped <word> <key>`, with what the table names beside the key, in the ordinal order of the lines. The key is the customer number, the account number, the short name or the `glCode`, as the extract has it. A stop names no name of a customer and no key of an identifier (MG2 R8). The last case is the bank as a whole (MG2 R38): for each of the mapping's currencies, the balances of the accounts that are taken on under `2010-<CUR>`, with what `CR3` left out in that currency, are the `runningBalance` of the legacy bank's `2010-<CUR>`. It is looked for only when no account and no GL account has a stop of its own. None of the stops occurs in the two banks as they were seen (MG2 R37). | MG2 R37 and R38; MG roadmap, principle 6; ADR 0010 points 23 and 24 | Tests |
| R8 | **Amounts, holds, and the products that a package names.** An amount is a decimal that the reader read from text (MG2 R2). The transform adds and compares amounts exactly, and never rounds or cuts one: an amount that a package may not hold is changed by `CR7` or stops the transform (ADR 0004 point 17). An amount of money is in whole minor units of its currency, by the two decimal places of the mapping's currencies, and a product whose `decimalPlaces` is another number stops the transform (MG2 R25). The opening accrued interest is the figure as the extract has it (MG2 R28). **The holds** of an account are in the order of their lines in `transactions.jsonl`, which is the ordinal order of the text of those lines (MG4 R24): the order is part of what the new core holds a repeat to (MG3 R25). Each has the stated reason of MG2 R27. **The products that a package names** are the product codes of its accounts. For each, the transform gives the currency of the legacy product that the accounts came from, and the rate that the mapping asks of the product of the new core (MG2 R32): for a product code of the first table of MG2 R25, the `nominalAnnualInterestRate` of the legacy product; for one of the second table, the rate of its row; and none for `CNZD` and `CUSD`, of which the mapping asks no rate (MG roadmap, section 7, row 29). | ADR 0004 points 16 and 17; MG2 R25, R27, R28, R32 and R34; MG3 R24 and R25 | Tests |

The stops (R7). "The case" names the row of MG2's table "What stops the transform", and the words of that table say when the case holds.

| Word | The record that is named | The case | Beside the key |
|---|---|---|---|
| `customer-number-unread`, `customer-number-issued` | A customer that is brought. | Its number is no customer number, or is not free of the core's. | |
| `customer-not-active`, `customer-closed` | The same. | Its `status` is not active. It has a `closedOnDate`. | |
| `legal-form-unknown` | The same. | Its `legalForm` is neither of the two. | |
| `name-not-taken` | The same. | Its `displayName` is empty, longer than 140 characters, or holds a control character. | |
| `identifier-type-unknown`, `identifier-not-active` | A customer that is brought, for one of its identifiers. | The type is not `IRD number`. The `status` is not active. | |
| `two-tax-numbers` | A customer that is brought. | It has two identifiers of the type. | |
| `chosen-rate-unread` | A person with tax data. | The chosen rate cannot be read (MG2 R23). | |
| `withholding-mixed`, `withholding-of-organisation` | A customer that is brought. | It is a person, and of its accounts that are taken on some withhold and others do not. It is an organisation, and one of them withholds (MG2 R23). | |
| `state-unknown` | An account. | It is neither active, closed nor pending. | Its `status`, as the data profile writes it. |
| `closed-not-money`, `closed-interest-below-zero`, `closed-with-hold` | A closed account. | Its balance is below zero, has a fraction of a minor unit, or has more than 15 digits before the point. Its figure of interest is below zero. It has a hold in place. | The balance, or the figure. |
| `closed-currency-unknown` | A closed account with a balance or a figure of interest that is not zero. | Its `currency` is none of the mapping's, so `CR2` and `CR3` have no sum for it. | The `currency`. |
| `pending-not-empty` | A pending account. | It has a transaction, or a balance or a figure of interest that is not zero. | |
| `account-number-unread`, `account-number-issued` | An account that is taken on. | Its number is no account number, or is not free of the core's. | |
| `currency-not-products` | The same. | Its `currency` is not its product's. | |
| `product-unknown` | The same. | Its product, or its product and its rate, has no row (MG2 R25). | The short name and the rate. |
| `overdraft-allowed` | The same. | Its `allowOverdraft` is `true`. | |
| `opened-on-unread`, `last-use-unread` | The same. | It has no `activatedOnDate`, or one after `D`. It has no `lastActiveTransactionDate`, or one after `D`. | |
| `last-use-not-transactions` | The same. | Its `lastActiveTransactionDate` is not what its transactions give (MG2 R29). The word is that of the finding. | The date that it has, and the date that they give. |
| `block-unknown` | The same. | Its `subStatus` has no row (MG2 R27). | The `subStatus`, as the data profile writes it. |
| `balance-not-money` | The same. | What its transactions give is not at or above zero and in whole minor units, or has more than 15 digits before the point, whatever balance it shows (MG2 R26). | The balance, and what the transactions give. |
| `entry-type-unknown` | The same. | `CR7` holds for it, and one of its transactions that move money has an `entryType` that is neither `CREDIT` nor `DEBIT`. | |
| `interest-below-zero`, `interest-not-as-at`, `interest-not-taken` | The same. | Its figure of interest is below zero. It is not as at `D`. It has more than eight decimal places, or more than 15 digits before the point (MG2 R28). | The figure, or the date. |
| `holds-not-on-hold`, `holds-above-balance`, `hold-not-money` | The same. | The amounts of its holds in place are not its amount on hold. They are more than its balance as it is brought. One of them is not above zero, not in whole minor units, or has more than 15 digits before the point. | The two amounts, or the one. |
| `hold-reference-not-taken` | The same. | The reference of one of its holds in place holds a control character, and would be brought (MG2 R27). | |
| `product-not-as-mapped` | A product that an account is taken on from, by its short name. | It is not what MG2 R25 says of one, or it names another `glCode` than `2010-<CUR>` of its currency as its `savingsControlAccount`. | The member that differs. |
| `gl-account-unknown`, `gl-type-not-as-mapped`, `gl-balance-not-money` | A GL account, by its `glCode`. | It has a balance other than zero and no row (MG2 R30). Its `type` is not that of its row. Its balance has a fraction of a minor unit, or more than 15 digits before the point. | The balance, or the `type`. |
| `accounts-not-gl` | The legacy bank's `2010-<CUR>`, by its `glCode`. | The bank as a whole (R7). | The balances that are brought, what `CR3` left out, and the `runningBalance`. |

### The package

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **A package** is a folder with the six files of the table "The files of a package" below, and no other. It has four data files, the cleansing report, and the control file, which is written last. A folder with no control file is not a package. Once the control file is written, nothing writes to the folder: `package` takes no folder that holds anything, and neither `profile` nor a later verb of the migration tool writes into a package. A load reads a package and nothing else (ADR 0010 point 7): it needs neither the extract nor the control report. A package is kept with the extract that it was made from (MG4 R28), which its control file names. The form of a package has the number `2`: a change to a file, a member, a line of the cleansing report or a control total changes that number. It was `1` until [MG5](mg5-load-and-the-migration-reconciliation.md) R35 changed three kinds of `named` line. A load takes form `2` alone, so a package of form `1` is made anew. | MG roadmap, principle 4 and section 7, row 23; ADR 0010 points 4 and 7; MG4 R28 | Tests; review |
| R10 | **The form of a data file** is that of a data file of an extract (MG4 R24). It is text in UTF-8, with no byte order mark. Each line is one record, and ends with a line feed. A record is one JSON object, written with no space between its parts, with the members of its table in the order of its table, each of them always there. An object and an array inside a record are written in the same way, the members of an object in the order of the table. A character is escaped only where JSON asks for it. The lines of a file are in the ordinal order of their text: each record begins with its key, so the order is by customer number, by account number, by GL account number or by product code. A file with no record is an empty file, and is there. A date is written `yyyy-MM-dd`. An amount is a JSON string, in the form of an amount in a package. | MG4 R24; MG roadmap, section 7, row 23 | Tests |
| R11 | **In the bank's words.** A member of a package has the name that the glossary gives the thing, in the spelling of the tables below. A value that names a kind of thing is a word of the new core: the customer kind `person` or `organisation` (CL2 R5), what an account freeze blocks, `debits` or `allActivity` (CL5 R13), and the type of a GL account (CL3 R8). No file of a package holds a code, a member name or an id of Fineract's: not `savingsAccountStatusType.active`, not `externalId`, not `glCode`, and not the name of an identifier type. A package does not say where its bank was kept. A customer number, an account number, a product code and a GL account number are the bank's own. So is the reference of a hold in its stated reason (MG2 R27): the legacy bank gave it, and Fineract only kept it. A second legacy core then needs an extract and a transform of its own, and the same package (ADR 0010 point 9). | MG roadmap, principle 3; ADR 0010 point 9; ADR 0001 points 7 and 9 | Tests; review |
| R12 | **`customers.jsonl`** has one record for each customer that is brought: what the new core is given to take a customer on (MG3 R13), and the customer's tax data, or `null`. The tax data is what the use case of PE4 R13 is given, but for the request id, the name of who asks and the date from which it holds, which are the load's (MG2 R23). The members are in the table below. | MG2 R22 and R23; MG3 R13; PE4 R13 | Tests |
| R13 | **`accounts.jsonl`** has one record for each account that is taken on: what the new core is given for it (MG3 R14), whole. Its `currency` is the currency of every amount of the record, and is the currency of the legacy product that the account came from. The new core takes the currency of an account from its product (PE1 R16), and refuses an account whose money is in another (MG3 R24): so the member is how a package holds a product of the core to its currency (MG2 R34). `holds` is an array, empty for an account with none. `freeze` is `null` for an account with none. The members are in the table below. | MG2 R24 to R29 and R34; MG3 R14 and R24 | Tests |
| R14 | **`gl-balances.jsonl` and `products.jsonl`.** `gl-balances.jsonl` has one record for each balance that a GL account of the new core brings by an opening posting of its own (MG3 R9): each GL account of the table of MG2 R30 whose `runningBalance` is not zero and that no account stands under, and `2040-<CUR>` where `CR3` left money out in the currency. A balance is above zero on the side that raises a GL account of its type, and below zero on the other (MG2 R30). A GL account with a balance of zero has no record, and neither has `2010-<CUR>`, the migration transit account or the interest payable. `products.jsonl` has one record for each product code that an account of the package names: the code, the currency and the rate of R8, or `null` where the mapping asks none. It opens no product and changes none: it says what the products of a core have to be before this package is loaded into it (MG2 R32). A load refuses the package unless the core has each of these products, in its currency, and at its rate where the record has one ([MG5](mg5-load-and-the-migration-reconciliation.md) R14). | MG2 R30 to R32 and R34; MG3 R9; ADR 0010 points 22 and 24 | Tests |
| R15 | **The cleansing report** is the file `cleansing.txt`: text in UTF-8 with no byte order mark, each line ended by a line feed, its fields separated by one space, by the table "The lines of a cleansing report" below. It has one line `rule` for each of the eleven cleansing rules, in the order of their numbers, also for a rule that held for no record, with the number `0`. Under it is one line `named` for each record that the rule held for, in the ordinal order of the lines, and then, for the three rules that move money, one line `sum` for each of the mapping's currencies, always. An amount is written as an amount in a package, and a rate as one. A space, a control character and a backslash in a number of the legacy bank's are written as in a key of a data profile (MG2 R5), and the reader of a package takes them back. The report holds no name of a customer and no tax number (MG2 R35): `CR11` names the customers that have one tax number, and not the number. It is a file of the package, with its SHA-256 in the control file, because the migration reconciliation and the parallel run read it (MG5, MG8). Its form has the number `2` (MG5 R35). | MG2 R35; MG roadmap, item MG9 and closing demo, step 6; MG6 R29 | Tests |
| R16 | **What each rule names** is in the table "What a `named` line holds" below, which gives the form of what MG2's table "The cleansing rules" lists beside the number. The number of a `rule` line is the number of its `named` lines. The sums are those of MG2: for `CR2` the figures of interest that were not brought, for `CR3` the balances that went to `2040-<CUR>`, and for `CR7` the balance as it is brought less the balance as the legacy bank shows it. A sum of a currency in which the rule named nothing is `0`. | MG2 R35, R36 and R38 | Tests |
| R17 | **The control file** is the file `control.json`: one line that ends with a line feed, one JSON object with the members of the table "The control file" below, in that order. It is written when the five other files are, and holds the size in bytes and the SHA-256 of each as it was written, as 64 hexadecimal digits in lower case. `extract` is the SHA-256 of the bytes of the extract's manifest, which is the figure that names an extract (MG4 R25): this is how a package names the extract that it was made from, which MG4 R28 left to MG9. `controlReport` is the SHA-256 of the bytes of the control report as the verb was given it. `asAt` is `D`: every figure of the package is as at the close of that date (ADR 0010 point 1), and a load takes the package on as at it (MG3 R6). The control file holds no number of records: whoever reads a file counts its lines. The SHA-256 of the control file's own bytes names the whole package, and the verb writes it in its last line. | MG roadmap, section 7, row 23; MG4 R25 and R28; ADR 0010 points 1 and 42; glossary, "Control file" | Tests |

The files of a package (R9), in the ordinal order of their names, which is the order of the control file's `files`. The control file itself is not among those five.

| File | Holds | Rule |
|---|---|---|
| `accounts.jsonl` | One record for each account that is taken on. | R13 |
| `cleansing.txt` | The cleansing report. | R15, R16 |
| `control.json` | The control file. | R17 |
| `customers.jsonl` | One record for each customer that is brought. | R12 |
| `gl-balances.jsonl` | One record for each balance of a GL account. | R14 |
| `products.jsonl` | One record for each product code that an account names. | R14 |

`customers.jsonl` (R12). "By" names the rule of MG2 that gives the value.

| Member | Form | By |
|---|---|---|
| `customerNumber` | Text. The key. | MG2 R22 |
| `kind` | `person` or `organisation`. | MG2 R22 |
| `name` | Text. | MG2 R22 |
| `taxData` | `null`, or an object of the three members below. | MG2 R23, `CR10` |
| `taxData.taxNumber` | Text: the digits of the tax number, with no zero before them. | MG2 R23, `CR9` |
| `taxData.chosenRate` | An amount, such as `17.5`, or `null`. | MG2 R23 |
| `taxData.exempt` | `true` or `false`. The mapping of the legacy bank gives `false` for every customer. | MG2 R23 |

`accounts.jsonl` (R13):

| Member | Form | By |
|---|---|---|
| `accountNumber` | Text. The key. | MG2 R24 |
| `customerNumber` | Text. | MG2 R24 |
| `productCode` | Text. | MG2 R25, `CR5` |
| `currency` | Text. | R13 |
| `firstOpenedOn` | Date: the first opening day. | MG2 R24 |
| `unusedSince` | Date: the day that the account brings. | MG2 R29 |
| `balance` | An amount, at or above zero. | MG2 R26, `CR7` |
| `openingAccruedInterest` | An amount, at or above zero. | MG2 R28 |
| `freeze` | `null`, or an object of two members: `blocks`, which is `debits` or `allActivity`, and `statedReason`, a text. | MG2 R27, `CR6` |
| `holds` | An array of objects of two members: `amount`, an amount above zero, and `statedReason`, a text. In the order of R8. | MG2 R27 |

`gl-balances.jsonl` (R14):

| Member | Form | By |
|---|---|---|
| `glAccountNumber` | Text. The key. | MG2 R30 |
| `type` | `asset`, `liability` or `expense`. The form has the five types of CL3 R8, and the mapping of the legacy bank gives these three. | MG2 R30 |
| `currency` | Text. | MG2 R30 |
| `balance` | An amount other than zero. | MG2 R30, `CR3` |

`products.jsonl` (R14):

| Member | Form | By |
|---|---|---|
| `productCode` | Text. The key. | MG2 R25 |
| `currency` | Text. | R8 |
| `rate` | An amount, such as `4.38`, or `null`. | R8; MG2 R32 |

The lines of a cleansing report (R15), in their order:

| Line | Form | How many |
|---|---|---|
| `cleansing-report` | `cleansing-report 2` | One, the first. |
| `rule` | `rule <id> <number>` | Eleven, `CR1` to `CR11`. The lines of the next two kinds follow the `rule` line that they belong to. |
| `named` | `named <id> <key>`, and what the next table names beside the key | One for each record that the rule held for. |
| `sum` | `sum <id> <currency> <amount>` | For `CR2`, `CR3` and `CR7`: one for each of the mapping's currencies, `NZD` and then `USD`. |

What a `named` line holds (R16):

| Rule | The key | Beside the key |
|---|---|---|
| `CR1`, `CR4` | The account number. | The currency of the account, as the extract has it. The control totals count the accounts of each currency in any state (MG5 R28 and R35). |
| `CR2` | The account number. | The currency, the figure of interest, and the date that it is as at, or `none`. |
| `CR3` | The account number. | The customer number, the currency and the balance. |
| `CR5` | The account number. | The account's rate, the rate of the legacy product, the product code that the control total `accountsInUse` counts the account under (R23), and the product code that it is taken on under. |
| `CR6` | The account number. | |
| `CR7` | The account number. | The currency, the balance as the legacy bank shows it, the balance as it is brought, and the second less the first. |
| `CR8` | The customer number. | `held` when the legacy bank held a text as the customer's tax number, whatever the text, and `none` when it held none. |
| `CR9` | The customer number. | |
| `CR10` | The customer number. | `none`, `fails` or `text`. |
| `CR11` | The customer number. | The other customer numbers that have the tax number, in their ordinal order. |

The control file (R17):

| Member | Form | Holds |
|---|---|---|
| `form` | A whole number. | `2`. |
| `batchNumber` | A whole number. | The batch number that the verb was given. |
| `asAt` | Date. | `D`. |
| `extract` | Text. | The SHA-256 of the extract's manifest. |
| `controlReport` | Text. | The SHA-256 of the control report's text. |
| `files` | An array of five objects, in the ordinal order of the names. | For each file but the control file: `name`, `bytes` and `sha256`. |
| `controlTotals` | An object. | The control totals, by the table of R22. |

One record of each data file, as a package of the baseline of the default bank would hold it:

```json
{"accountNumber":"99-0001-0000002-000","customerNumber":"C000001","productCode":"CNZD","currency":"NZD","firstOpenedOn":"2026-11-01","unusedSince":"2026-12-05","balance":"390609.25","openingAccruedInterest":"0","freeze":null,"holds":[{"amount":"9962.45","statedReason":"Taken on: hold of 2026-12-01, reference GEN-20261201-00006"}]}
{"customerNumber":"C000006","kind":"person","name":"David White","taxData":{"taxNumber":"81492026","chosenRate":"17.5","exempt":false}}
{"glAccountNumber":"1010-NZD","type":"asset","currency":"NZD","balance":"2420695.73"}
{"productCode":"SNZD","currency":"NZD","rate":"3.65"}
```

Lines of the cleansing report of the migration bank, as R15 and R16 give them from what was seen (R27). Lines that are left out are marked `…`.

```
cleansing-report 2
rule CR1 39
…
rule CR2 3
named CR2 99-0001-0000491-001 USD 0.79 2026-11-18
named CR2 99-0001-0000774-001 USD 0.37 2026-11-23
named CR2 99-0001-0003510-000 NZD 1.53 2026-11-26
sum CR2 NZD 1.53
sum CR2 USD 1.16
rule CR3 4
named CR3 99-0001-0000141-000 C000014 NZD 0.87
…
sum CR3 NZD 15.12
sum CR3 USD 0
…
rule CR7 9
named CR7 99-0001-0000424-000 NZD -344.54 8508.83 8853.37
named CR7 99-0001-0001152-000 NZD 8451.811 8451.81 -0.001
…
sum CR7 NZD 18100.715
sum CR7 USD -0.005
…
rule CR11 4
named CR11 C000128 C000330
named CR11 C000228 C000358
named CR11 C000330 C000128
named CR11 C000358 C000228
```

The control file of that package of the default bank, with the batch number 1. It is one line: it is shown here on several, and each SHA-256 but the two that this spec knows is cut short.

```json
{"form":2,"batchNumber":1,"asAt":"2026-12-05",
"extract":"3cd71f88c187b9e34481c8b9bb169e14ac5834dc4eac1a6a50fe6edc31503ea1",
"controlReport":"42d8c1122d279709a22f9d8e58dfb1685212cb4d3f50a82f20d8e20bc8c2cf60",
"files":[{"name":"accounts.jsonl","bytes":38194,"sha256":"ebf2…"},{"name":"cleansing.txt","bytes":796,"sha256":"22b3…"},
{"name":"customers.jsonl","bytes":17891,"sha256":"f3e3…"},{"name":"gl-balances.jsonl","bytes":512,"sha256":"073a…"},
{"name":"products.jsonl","bytes":213,"sha256":"5b99…"}],
"controlTotals":{
"customers":{"count":137,"sha256":"683f6cca4bec5021e89dfe135772bc40e42d46059612b1657f300b8420332134"},
"taxNumbersHeld":137,
"accounts":{"count":170,"sha256":"cd5b84c5331a8f50ce9da2b0ff8d599932d76c78c402781fd527fc0c0cc85eea"},
"accountsInUse":[{"productCode":"CNZD","currency":"NZD","count":3},{"productCode":"CUSD","currency":"USD","count":3},
{"productCode":"SNZD","currency":"NZD","count":125},{"productCode":"SUSD","currency":"USD","count":27}],
"blocks":[],
"balances":[{"currency":"NZD","accounts":137,"amount":"2421927.74"},{"currency":"USD","accounts":33,"amount":"1755910.50"}],
"onHold":[{"currency":"NZD","accounts":5,"amount":"11533.19"},{"currency":"USD","accounts":2,"amount":"6099.33"}],
"interestNotPosted":[{"currency":"NZD","amount":"439.74"},{"currency":"USD","amount":"37.75"}],
"glBalances":[{"glAccountNumber":"1010-NZD","side":"debit","amount":"2420695.73"},{"glAccountNumber":"1010-USD","side":"debit","amount":"1755827.78"},
{"glAccountNumber":"2010-NZD","side":"credit","amount":"2421927.74"},{"glAccountNumber":"2010-USD","side":"credit","amount":"1755910.50"},
{"glAccountNumber":"2030-NZD","side":"credit","amount":"261.35"},{"glAccountNumber":"2030-USD","side":"credit","amount":"17.51"},
{"glAccountNumber":"5010-NZD","side":"debit","amount":"1493.36"},{"glAccountNumber":"5010-USD","side":"debit","amount":"100.23"}],
"trialBalance":[{"currency":"NZD","debits":"2422189.09","credits":"2422189.09"},{"currency":"USD","debits":"1755928.01","credits":"1755928.01"}]}}
```

### The control report, and the control totals

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **Two paths, and one file between them.** A control total is a figure of the control report, which the legacy tooling makes from Fineract's own GL and reports (LG5 R1). The migration tool works none out from what it extracted (MG roadmap, principle 1). What passes from the legacy tooling to the migration tool is the text of a report, in a file, and the two share no code (ADR 0001 point 48): the legacy side has a reader of that text of its own, written from the table of lines of LG5 R18, as the legacy tooling's writer is. The reader is given the text and `D`, and nothing else of an extract. This changes MG4 R4, which said that the extract part reads no control report: the verb `package` reads one, and `extract` and `profile` still read none. | MG roadmap, principle 1 and section 7, row 24; ADR 0001 point 48; LG5 R1 and R18; MG4 R4 | Tests; review |
| R19 | **A control report as it is read.** `<control report>` is a file. The verb reads its bytes, takes their SHA-256, and reads them as text in UTF-8 with no byte order mark. It holds the text to form `2`, line for line (LG5 R18; MG6 R34): the first line is `control-report 2`; every line ends with a line feed, is of a kind of the table of LG5 R18, and has the fields of its kind, each in its form; the kinds come in the order of that table, and the lines of a kind in the ordinal order of their text; and every line that the table marks "always" is there, once. The lines that are there for each currency are there for each of the mapping's currencies and for no other, and the `gl` lines name each `glCode` of the table of MG2 R30 once and no other. A text that fails any of these is refused: the verb exits with `1`, and says which line, by its number, and what is wrong. So a report of another form, a file that was cut short and a file that is no report are refused before a figure is taken. An amount is read as a decimal from its text, in the form of LG5 R7. | LG5 R7 and R18; MG6 R34 and R35; MG roadmap, section 7, row 24 | Tests |
| R20 | **Held to `D`, and to itself.** The report is refused when its `as-at` is not `D` of the extract: a batch has one `D` (ADR 0010 point 1). This is the one thing that the verb sets against the extract (R24). The report is then held to its own sums, by the table "A control report, held to itself" below, and is refused when one does not hold, with the lines that it compared. A report that the legacy tooling wrote passes all of them, whatever bank it is of. A hand that changed one figure and not the figures that it is added up in is refused here. The reader adds up to compare, and writes no sum of its own into a package (R24). | ADR 0010 point 1; LG5 R8, R9, R12 to R14 and R16; MG roadmap, section 7, row 24 | Tests |
| R21 | **Checks that differ.** The report has four checks for each currency (LG5 R16). A report in which `trial-balance` or `running-balances` differs, in any currency, is refused. The first says that the legacy bank's GL does not balance: no opening posting could then bring the migration transit account to zero (ADR 0010 point 23). The second says that Fineract's two ways of adding up its GL give two results, or that `D` was not closed by an advance (LG5 R16). No cleansing rule changes a figure of the GL, so neither can be explained by one. A report in which `deposits` or `movements` differs is taken. Both set the balances of the accounts against something else: the GL, and the transactions. Both of those figures are control totals of the batch (R22), and a cleansing rule may change a balance: `CR7` takes it from the transactions (MG2 R26). So the difference is one that the rules can state, and the migration reconciliation passes only when they state all of it (MG roadmap, principle 7; MG2 R38). In the migration bank they do (R27). The verb does not ask whether they do: that is MG5's. The control file does not hold the checks: it holds the figures that they compared. This is what LG5 R17 and MG6 R36 left to MG9. | LG5 R16 and R17; MG6 R36; MG roadmap, section 7, row 24 and principle 7; ADR 0010 point 23 | Tests |
| R22 | **Which figures a batch takes.** The control totals are those of the table "The control totals" below, and no other. Each is a figure that a loaded core can be set against, by itself or with what the cleansing rules state. A batch takes nothing of the lines `transactions`, `reversed`, `sum` and `interest-as-at`: they count the legacy bank's history, which a migration does not bring (ADR 0010 point 2). It takes nothing of the lines `customers`, by legal form and state, but that they add up (R20). **A figure is copied, and its name is the bank's.** A count is written as a JSON number. An amount is written as a JSON string with the digits of the report, unchanged: `"2421927.74"`, `"0.00"`, `"3942377.215"`. This is the one place where a package holds an amount in another form than its own, and it is so that a control total is the report's text and nothing that the migration tool made of it. A SHA-256 is copied as it is. Where a line names something in the legacy core's words, the mapping gives the word of the bank (R23). The arrays of the control totals are in the order of the report's lines. | MG roadmap, section 7, row 24 and principle 1; ADR 0010 point 2; LG5 R8 to R14; MG6 R34 | Tests |
| R23 | **The words of a control total.** A line `accounts` whose state is `active` is a count of **accounts in use**, under the product code that the first table of MG2 R25 gives for its short name. An account whose rate is not its product's is counted there too: `CR5` says how many of them went to another product. A line `accounts` in any other state is in no control total of its own: the number of all accounts is, and the cleansing rules name each account that is left out. A line `blocked` is a count of **blocks**, by what was blocked: `debits` for `blockDebit`, `allActivity` for `block`, and `credits` for `blockCredit`, which is no account freeze of the new core and is the word of what `CR6` changes. A line `gl` gives the balance of the GL account of the new core that the table of MG2 R30 names for its `glCode`. A `glCode` that the table gives no GL account has no control total, and its line says `0.00`. The report is refused when a line `accounts` of the state `active` names a short name that the first table of MG2 R25 does not have, when a line `blocked` names a sub-status that the table of MG2 R27 does not have, and when a line `gl` of a `glCode` with no GL account of the new core holds another figure than zero: the mapping has no row for it (MG2 R20). | MG2 R20, R25, R27 and R30; MG roadmap, principle 3; MG6 R34 | Tests |
| R24 | **Nothing is worked out, and nothing is compared.** No control total is a figure that the migration tool counted or added up. The code that reads the report is given no record of the extract, and the transform is given no line of the report (R5): the two meet in the control file and nowhere before. The verb sets no figure of the extract or of the transform against a control total: not a number of records, not a sum, and not the SHA-256 of the numbers. Setting them against each other is the migration reconciliation's, with a loaded core as the third thing ([MG5](mg5-load-and-the-migration-reconciliation.md) R25 to R32). So an extract that lacks an account, and a report of another bank that was closed on the same date, each make a package, and each fails a layer of the reconciliation, which says by how much. A package says nothing of whether it will pass. | MG roadmap, principles 1 and 7, and closing demo, step 8; MG4 R29; MG2 R38 | Tests; review |
| R25 | **Whose report it is.** Nothing in a control report says who wrote it, and the legacy tooling adds nothing for this spec. Three things stand in for that. The form and the report's own sums (R19, R20), which a file that was cut or changed in one place does not pass. The SHA-256 of the text in the control file (R17): whoever made the report takes `sha256sum` of the file, and a mock run does, and the reconciliation report says which text its totals are from, in its line `control-report` (MG5 R34). And for a baseline, the legacy tooling's own live checks, which hold the SHA-256 of the report of each of the two banks (LG5 R24; MG6 R41): a control file of a baseline has one of those two figures as its `controlReport`. None of the three shows anything against a hand that writes a whole report whose sums hold. What shows that is the reconciliation, which then differs from the core. | MG roadmap, section 7, row 24, and "Left to MG4": "a control report that nobody has changed on its way"; LG5 R19 and R24; MG6 R41 | Review; by hand |

A control report, held to itself (R20). Each row holds for every report that the legacy tooling writes.

| What is compared | With |
|---|---|
| The counts of the lines `customers`, added up. | The count of `customer-numbers`. A report in which they differ is of a bank with a customer that has no number. |
| The counts of the lines `accounts`, added up. | The count of `account-numbers`. |
| The counts of the lines `accounts` of one currency, added up. | The count of accounts in the line `balances` of that currency. |
| The amounts of the lines `interest-as-at` of one currency, added up. | The amount of `interest-not-posted` of that currency. |
| The figures of the `gl` lines of one currency, those on `debit` added up and those on `credit` added up. A `glCode` is of the currency that its row of MG2 R30 gives. | The two figures of the line `trial-balance` of that currency. |
| Whether the two figures of `trial-balance` of a currency are equal. | Whether `check <currency> trial-balance` says `agrees`. |
| Whether the amount of `balances` of a currency is the figure of `gl 2010-<CUR>`. | Whether `check <currency> deposits` says `agrees`. When it says `differs`, the two figures after it are those two, in that order. |
| The amount of `balances` of a currency. | The second figure of `check <currency> movements`, when it says `differs`. |
| The side of a `gl` line. | `debit` for the `glCode` of an asset or an expense, which are `1010`, `1900`, `5010` and `5900` in each currency, and `credit` for any other. MG2 R30 gives the four that hold no entry no type, and the report gives a side to each. |

The control totals (R22, R23). "Set against" says what of a loaded core the figure is for, and which cleansing rules stand between (MG2 R38). It is no rule of this spec: the migration reconciliation is MG5's, and MG5 R28 to R32 say in which layer each is set against the core.

| Member of `controlTotals` | From the line | Holds | Set against |
|---|---|---|---|
| `customers` | `customer-numbers` | `count`, and `sha256`: the SHA-256 of the customer numbers of the legacy bank (LG5 R18). | The customers that the batch brought, with those that `CR8` names: their number, and the SHA-256 of their numbers. |
| `taxNumbersHeld` | `tax-numbers` | The number of customers of whom the legacy bank holds a text as a tax number. | The customers with tax data, with those that `CR8` names with `held` and those that `CR10` names with `fails` or `text`. |
| `accounts` | `account-numbers` | `count` and `sha256`, as for the customers. | The accounts that were taken on, with those that `CR1` to `CR4` name, each once. |
| `accountsInUse` | `accounts`, of the state `active` | For each line: `productCode`, `currency` and `count`. | The accounts under each product, with what `CR5` names moved from the one product to the other. |
| `blocks` | `blocked` | For each line: `blocks`, which is `debits`, `allActivity` or `credits`, and `count`. An empty array where the report has no such line. | The account freezes of each kind, with those that `CR6` names counted under `allActivity`. |
| `balances` | `balances` | For each currency: `currency`, `accounts`, which counts accounts in any state, and `amount`. | The balances that were brought, less the sum of `CR7` and with the sum of `CR3`. The accounts that were taken on in the currency, with those of that currency that `CR1` to `CR4` name. |
| `onHold` | `on-hold` | For each currency: `currency`, `accounts` and `amount`. | The holds that were brought. No rule changes them. |
| `interestNotPosted` | `interest-not-posted` | For each currency: `currency` and `amount`. | The opening accrued interest that the core holds for the accounts of the batch, with the sum of `CR2`. |
| `glBalances` | `gl`, of a `glCode` that the table of MG2 R30 gives a GL account | For each line: `glAccountNumber`, `side`, which is `debit` or `credit`, and `amount`. | The trial balance of the new core, GL account for GL account, with `2010-<CUR>` and `2040-<CUR>` together against `2010-<CUR>`, and with the opening accrued interest as the one stated difference (MG2 R38). |
| `trialBalance` | `trial-balance` | For each currency: `currency`, `debits` and `credits`. | The two sums of the trial balance of the new core, each less the opening accrued interest. |

### Tests, what was seen, time and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **Tests from files.** The verb, the transform and the reader of a control report are tested from extracts and control reports that the tests write. The helper of `Migration.Extract.Tests` that writes an extract (MG2 R39) is used as it is, and a second helper writes a control report of form `2` from the figures that a test names, by the table of LG5 R18. It is the tests' own writer: it shares no code with the legacy tooling and reads no file of `legacy/`. No test of MG9 needs a Fineract or the Fineract stand-in, but one, which makes its extract by the verb `extract` from the stand-in, to show that `package` reads what `extract` writes. No test runs the legacy tooling, so no test packages a report that the tooling wrote: R27 does that by hand, and MG7 has a check for it. A test reads a package as text and as JSON, by code of the tests: the reader of a package that a load uses is MG5's. The transform is tested as domain code where a case needs no file. | MG roadmap, principle 11; MG2 R39; SK1 R9; ADR 0001 point 48 | Tests |
| R27 | **What a package of each baseline holds is written here, and held.** The section "What a package of the two banks holds" says what `package` gives from an extract and a control report of each baseline. It was worked out on 2026-12-31, before the verb exists, from the files of two extracts and two reports. When the verb is built, its package of each baseline is set against that section, figure for figure. Where one differs, either the verb or the section is wrong: the section, and every rule of this spec that was written from the figure, is corrected in the same change, and the user is told. The default bank is packaged first: it is the clean baseline, in which nine of the eleven rules have nothing to do (MG2 R36). | MG2 R19, as the pattern; MG roadmap, section 7, row 4 | By hand |
| R28 | **How long.** A package of the migration bank is expected to take less than two seconds: the extract is read once, as for a data profile (MG2 R41), a report of 270 lines is read, and about 800 records are written. The figure is expected, not tested. It was seen to take about half a second, by hand, and the guide says so. | MG roadmap, closing demo, step 4; MG2 R41 | By hand |
| R29 | **Documents.** [../guides/migration-tool.md](../guides/migration-tool.md) gets the verb `package`: how it is run, where the control report comes from, the files of a package in one table, the lines of the cleansing report, the stops in one table with what to do about each, what each refusal of a control report means, and that a package is kept outside the repository with its extract. [../guides/build-and-test.md](../guides/build-and-test.md) changes only if the tests need something that it does not say. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

### What a package of the two banks holds

Worked out on 2026-12-31 (R27), from the files of an extract of each baseline, as at 2026-12-05, and from the control report that the legacy tooling wrote of each on 2026-12-30. The four are kept outside the repository. The extract of the migration bank has the SHA-256 `49481a9f93ef8d3d7cdac3e25697438a90607104d91f8660529f9f17e7e1ff08` as the figure of its manifest, and that of the default bank `3cd71f88c187b9e34481c8b9bb169e14ac5834dc4eac1a6a50fe6edc31503ea1`: they are the extracts of MG2. The text of the report of the migration bank has the SHA-256 `63b201f3a84edc4488f12491c806477b534e58374fd83181cf3e7d53b4e2f248`, and that of the default bank `42d8c1122d279709a22f9d8e58dfb1685212cb4d3f50a82f20d8e20bc8c2cf60`: they are the figures that the live checks of MG6 R41 and LG5 R24 hold. The figures of the extract agree with MG2's table "What the rules change". The verb confirmed every figure of this section when it was built, on the same day, from those four. With the batch number 1 the package of the migration bank has the SHA-256 `03ccf3b15bdeb1b2033f65ae09d3e375f911085d2d4b1bb3ec1a75730fd708df`, and that of the default bank `37210c13efe04805b9009c000dbd967b1ac89af2ad497c3e064a077c2bac8f8f`, in form `1`. In form `2` they have `38b389fdbdb73ca6db43d259f92f041e4b2b841d8c675090d68f2003a67b814b` and `1889d0d1f2685f9a5f13324b5c7deaa60a2c671989b18ba921bd03827ee293e3`, seen on 2027-01-01: the four data files of each were the same byte for byte, and `cleansing.txt` and `control.json` alone had changed (MG5 R35). What was corrected is the example of a control file above: the sizes and the first digits of each SHA-256 were made up, and are now those of the default bank's files.

What the data files hold:

| | The migration bank | The default bank |
|---|---|---|
| `customers.jsonl` | 361 records: 358 persons and 3 organisations | 130: 127 and 3 |
| Customers with tax data | 308: 305 persons, each with the chosen rate 17.5, and 3 organisations with none | 130: 127 and 3 |
| `accounts.jsonl` | 425 records | 158 |
| Accounts by product code | `CNZD` 3, `CUSD` 3, `SNZD` 48, `SNZD-OLD` 301, `SUSD` 70 | `CNZD` 3, `CUSD` 3, `SNZD` 125, `SUSD` 27 |
| Balances, added up | NZD 3,960,462.81 and USD 2,050,182.05 | NZD 2,421,927.74 and USD 1,755,910.50 |
| Opening accrued interest, added up | NZD 1,184.94 and USD 110.85 | NZD 439.74 and USD 37.75 |
| Holds | 30, on 30 accounts: NZD 16,614.44 on 26 and USD 6,567.93 on 4 | 7, on 7 accounts: NZD 11,533.19 on 5 and USD 6,099.33 on 2 |
| Account freezes | 6 on `debits` and 8 on `allActivity` | None |
| `gl-balances.jsonl` | 7 records: `1010-NZD` 3,956,440.83, `1010-USD` 2,049,917.29, `2030-NZD` 856.43, `2030-USD` 56.13, `2040-NZD` 15.12, `5010-NZD` 4,893.53, `5010-USD` 320.89 | 6: `1010-NZD` 2,420,695.73, `1010-USD` 1,755,827.78, `2030-NZD` 261.35, `2030-USD` 17.51, `5010-NZD` 1,493.36, `5010-USD` 100.23 |
| `products.jsonl` | 5 records: `CNZD` and `CUSD` with no rate, `SNZD` 4.38, `SNZD-OLD` 3.65, `SUSD` 1.825 | 4: `CNZD` and `CUSD` with no rate, `SNZD` 3.65, `SUSD` 1.825 |

What the cleansing report holds:

| | The migration bank | The default bank |
|---|---|---|
| `rule CR1` to `rule CR4` | 39, 3, 4, 2 | 12, 0, 0, 0 |
| `rule CR5` to `rule CR7` | 301, 6, 9 | 0, 0, 0 |
| `rule CR8` | 27: 26 with `held` and 1 with `none` | 7, each with `held` |
| `rule CR9` to `rule CR11` | 26; 53, which are 27 `none`, 14 `fails` and 12 `text`; 4 | 0, 0, 0 |
| `named` lines | 474 | 19 |
| `sum CR2` | NZD 1.53, USD 1.16 | 0, 0 |
| `sum CR3` | NZD 15.12, USD 0 | 0, 0 |
| `sum CR7` | NZD 18100.715, over 8 accounts, and USD -0.005, over 1 | 0, 0 |

What follows from those figures, worked out by hand. It is no rule of this spec: the load and the migration reconciliation are MG5's.

- **The migration transit account would come to zero.** In the migration bank the opening postings would debit it by the balances of the accounts and of the liabilities, and credit it by those of the assets and the expenses. In NZD that is 3,960,462.81, 856.43 and 15.12 against 3,956,440.83 and 4,893.53: 3,961,334.36 on each side, which is the figure of the report's line `trial-balance NZD`. In USD it is 2,050,182.05 and 56.13 against 2,049,917.29 and 320.89: 2,050,238.18 on each side. In the default bank the two sides are 2,422,189.09 in NZD and 1,755,928.01 in USD.
- **The checks that differ are stated by `CR7`.** The report of the migration bank says `check NZD deposits differs 3942377.215 3960477.93` and `check USD deposits differs 2050182.055 2050182.05`. The second less the first is 18,100.715 and -0.005: the two sums of `CR7`.
- **Each count is the control total, changed by the rules.** Customers: 388 less the 27 of `CR8` is 361. Tax data: 360 less the 26 that `CR8` names with `held`, less the 26 that `CR10` names with `fails` or `text`, is 308. Accounts: 473 less 39, 3, 4 and 2 is 425, and the report counts 425 accounts as `active`. Account freezes: 6 on debits, and 2 with the 6 of `CR6` on all activity. Balances in NZD: 3,942,377.215, with 18,100.715 and less 15.12, is 3,960,462.81. Interest in NZD: 1,186.47 less 1.53 is 1,184.94.
- **The numbers.** The customer numbers of `customers.jsonl` with those of the 27 `named CR8` lines, each followed by a line feed, in ordinal order, have the SHA-256 that the report gives in `customer-numbers`: they are the 388 of the extract. The same holds for the 425 account numbers with the 48 of `CR1` to `CR4`.

What these rules do not see:

- **A report that a hand wrote whole**, with sums that hold (R25), and a report of another bank that was closed on the same date. Each makes a package, and the reconciliation differs.
- **An extract that a hand changed with its manifest** (MG4, "What these rules do not see"). The transform takes it as it is read. It stops when the accounts no longer add up to the GL (R7), and otherwise makes a package that the reconciliation finds wrong.
- **A package that a hand changed with its control file.** The control file shows a file that was changed after it was written, when the control file was not. What a load holds a package to beyond that is MG5's.
- **An account that two rules leave out.** A closed account with a balance and with a figure of interest is named by `CR2` and by `CR3`. The accounts that are left out are then fewer than the `named` lines of `CR1` to `CR4`, which is why the table of R22 says "each once". Neither bank has such an account.
- **A blocked account that is left out.** The report counts the blocked accounts in every state, and the cleansing report does not say how an account that is left out was blocked. In a bank that holds a closed account with a block, the control total `blocks` is higher than the account freezes of the core by that account, and no rule says so. Neither bank has one. A bank that has gets a word beside the key of `CR1` to `CR4`, by a change to this spec and to MG2.
- **Customers by kind.** The control totals hold the number of customers, and not how many are persons. A person that was brought as an organisation is found by no count.
- **Whether a product of the core pays the rate that the package asks.** `products.jsonl` says the rate, and nothing in MG9 reads a core (MG5).
- **An account with more holds than a page carries.** The new core takes 5,000 holds in a page at most (MG3 R24). The transform writes such an account, and the load cannot bring it. The legacy bank has one hold in place on an account at most.
- **Who may read a package.** It holds the name, the tax number and the balance of every customer. The cleansing report alone holds none of the first two, and it lies in the same folder.
- **A batch number that was used.** The verb writes the number that it is given. The load refuses one that was loaded (MG5).
- **A larger bank.** Every record is held in memory, as for an extract and for a data profile.
- **A second legacy core.** The form of a package is written for the bank's words, and the control totals for what the control report of this legacy bank says. Another core's report gives other lines, and its transform says which of them are which total (CX4).

## Domain types

In `Migration.Extract`, all its own, and none of them public: the one public type of the project is still the one that offers its verbs (MG4 R2). Each but the last three is given values and gives values back, and reaches no file and no clock.

| Type | What it is | What it keeps |
|---|---|---|
| A batch number, as the legacy side reads it | A whole number from 1 to 999,999, read from the digits of an argument (R1). | It is made only from digits with no sign and no zero before them. |
| The mapping's currencies | `NZD` and `USD`, each with two decimal places, and whether an amount is in whole minor units of one (R8). | Written once. Nothing else on the legacy side knows a number of decimal places. |
| The tables of the mapping | The rows of the tables of MG2 R22 to R30, as code: the customer kinds, the products of the two tables of R25, the blocks, the GL accounts with their types, and the chosen rate. | A value with no row gives a stop, and never a guess. The same rows give the names of the control totals (R23). |
| A customer that is brought | A customer number, a kind, a name, and tax data or none (R12). | The number is free of the core's. The tax number is one that the legacy side's type has read (MG2 R12). |
| An account that is taken on | What R13 lists. | A balance and an opening accrued interest at or above zero, holds above zero that add up to no more than the balance, one account freeze at most, and two days that are not after `D`. |
| A balance of a GL account | A GL account number, a type, a currency and an amount other than zero (R14). | In whole minor units. |
| A product that a package names | A product code, a currency, and a rate or none (R8, R14). | One for each product code of the accounts, and no other. |
| What a cleansing rule did | The id of the rule, the records that it held for, each with what R16 names, and its sums (R6, R15). | The eleven rules, in their order. A sum is the sum of its `named` lines. No name and no tax number. |
| A stop | A word of the table of R7, a key, and what the table names beside it. | Its text holds no name and no key of an identifier. |
| What the transform gives | What is brought, with what each cleansing rule did; or the stops (R5). | Exactly one of the two. The second has one stop or more. |
| A control report as read | `D`, and the lines of form `2`, each by its kind (R19). | It exists only when the text was held to its form, to its own sums (R20) and to the two checks of R21. An amount keeps the digits of its text. |
| The control totals | The figures of the table of R22, each under the bank's word (R23). | Each figure is a figure of the report. None is added up. |
| A package | The four data files, the cleansing report and the control file, as bytes (R9 to R17). | The lines of a data file in ordinal order. The control file holds the size and the SHA-256 of each file as it is written. The same input gives the same bytes. |
| The folder of a package | The path that the verb was given (R3). | It is made only where R3 allows, for its owner alone. |
| What `package` found | Written, with the SHA-256 of the control file; or refused, with the reason; or stopped, with the stops; or failed. | Exactly one of the four. Only the first has written a file. |

## Test list

The tests are in `tests/Migration.Extract.Tests`, and those of the command in `tests/Migration.Tests`. **The small extract** is MG2's: one that a test writes, as at 2026-12-05, with nothing to find. **The small report** is a control report of form `2` that a test writes to agree with the small extract: three customers, four accounts in use on two products, no block, the balances and the amounts on hold of the two currencies, and a trial balance that balances, with eight checks that agree. Each test below changes the one or the other for its case. A test that runs the verb writes into a folder of its own under the system's folder for temporary files. The R of each heading is the rule that the tests hold.

### R1 to R4 The verb, the folder, and the same package

- `package` with no argument, with three, and with five: each exits with `2`, standard error names the verbs, and no folder was made. So do the batch numbers `0`, `1000000`, `-1`, `01`, `1.0` and `one`.
- `package <extract> <report> 1 <folder>` on the small extract and the small report exits with `0`. Standard output has the lines of R1 in their order: `as-at 2026-12-05`, `batch 1`, four lines with a file and its number of records, `named 0`, and `package` with the SHA-256 of `control.json`.
- With no environment variable set at all, the verb is carried out.
- `extract` and `profile` with wrong arguments still exit with `2`, and their usage now names `package` too.
- **The folder.** A folder that does not exist is made. An empty one is taken. One that holds a file; one inside a folder that holds an entry `.git`; a path that is a file; the folder of the extract, and a folder in it: each is refused, with `1`, and nothing was read. Where the system has such permissions, the folder and each of its six files are for their owner alone.
- **Nothing is left.** An extract with a byte changed, a control report that is refused, and an extract that stops the transform: each exits with `1`, and a folder that was not there is not there, and one that was empty is empty.
- After a package was written, and after each refusal, the folder of the extract holds the files that it held, with the same bytes, and so does the file of the control report.
- **The same package.** Two packages of one extract and one report with one batch number are the same, byte for byte. So are two that were made from two folders that hold the same extract. With the batch numbers `1` and `2`, `control.json` differs and the five other files are the same.
- No file of the package and neither output holds one of the three paths.
- A second `package` into the folder of the first is refused, and so is one into a folder in it, and a `profile` into a file there.

### R5, R6 The transform, and the cleansing rules

Each test names the rule of MG2 that it carries out. The package of the small extract has three customers, each with tax data, four accounts, one hold, and a cleansing report of eleven `rule` lines with `0`.

- **Customers** (MG2 R22). A person and an entity become `person` and `organisation`. A name `DAVID WHITE` stays in capital letters, and `Zoë O'Neil` is written with those characters. A name with a space at its end keeps it.
- **Tax data** (MG2 R23). A person with `49091850` gets that number and the chosen rate `17.5`. An entity with `139708407` gets the number and `"chosenRate":null`. `049091850` is brought as `49091850`.
- **`CR9`, `CR10`.** `49-091-850` is brought as `49091850`, and the customer is named by `CR9`. A customer with no identifier, one with `136410133` and one with `applied for C000007` each have `"taxData":null` and are named by `CR10`, with `none`, `fails` and `text`. No file of the package holds `136410133` or `applied`.
- **`CR11`.** Two customers that are brought with `49091850` and `49-091-850`: both keep the number, and each is named by `CR11` with the other. With a third, each is named with the other two. A customer that `CR8` leaves out is in no line of `CR11`.
- **Which accounts are brought** (MG2 R21). An active account is taken on. A closed account with nothing, one with a figure of interest of `1.530000`, one with a balance of `0.870000`, and a pending account are left out, and are named by `CR1`, `CR2`, `CR3` and `CR4`. A closed account with both a balance and a figure is named by `CR2` and by `CR3`, and by no other.
- **`CR2`.** Its line holds the currency, `1.53` and the account's `lastInterestCalculationDate`, and `none` for an account that has no such date. `sum CR2` has the figure in its currency and `0` in the other.
- **`CR3`.** Two closed accounts in NZD with 0.87 and 9.98: `gl-balances.jsonl` has `2040-NZD` as a liability with `10.85`, and no `2040-USD`. Each line names the customer. `sum CR3 NZD 10.85`.
- **`CR8`.** A customer whose one account is closed, and one with no account, are not in `customers.jsonl`. The first is named with `held`, and one that had no identifier with `none`. A customer with one closed and one active account is brought.
- **The product** (MG2 R25). An account at `4.380000` on `SNZD` at `4.380000` has the product code `SNZD`. One at `3.650000` on that product has `SNZD-OLD`, and is named by `CR5` with `3.65 4.38 SNZD SNZD-OLD`. Accounts on `SUSD`, `CNZD` and `CUSD` keep those codes.
- **The balance** (MG2 R26). `7970.950000` is brought as `7970.95`, `250000.000000` as `250000`, and `0.000000` as `0`.
- **`CR7`.** An account with `-37.500000` whose transactions give 7,970.95 is brought with `7970.95`, and its line holds `-37.5 7970.95 8008.45`. One with `4919.204000` whose transactions give 4,919.20 is brought with `4919.2`, with `-0.004`. `sum CR7` holds the two differences, each in its currency. The GL of the test's extract holds what the transactions give.
- **Interest, and the two days** (MG2 R28 and R29). `0.800000` is brought as `0.8`, and an account with no date and a figure of zero as `0`. `firstOpenedOn` is the `activatedOnDate`, and `unusedSince` the `lastActiveTransactionDate`, a day of 2025 among them.
- **Blocks** (MG2 R27). `blockDebit` gives a freeze on `debits`, and `block` one on `allActivity`, each with its stated reason of MG2's table. `blockCredit` gives one on `allActivity`, with its reason, and the account is named by `CR6`. An account with a freeze keeps its balance, its hold and its interest.
- **Holds** (MG2 R27; R8). A hold in place of 20.00 dated 2026-12-01 with the external id `GEN-20261201-00006` is brought as `"amount":"20"` with the stated reason `Taken on: hold of 2026-12-01, reference GEN-20261201-00006`. One with no external id, and one whose text would have 141 characters, have `Taken on: hold of 2026-12-01`. A hold that was released and one that is reversed are not brought. An account with three holds in place has them in the order of their lines in `transactions.jsonl`, whatever order the test wrote them in.
- **The GL** (MG2 R30). `1010-NZD`, `2030-NZD` and `5010-NZD` are brought as an asset, a liability and an expense, each with its `runningBalance`. `2010-NZD` has no record. A GL account whose `runningBalance` is `null` or `0.000000` has none. An asset with `-12.500000` is brought with `-12.5`.
- **The products that a package names** (R8). With accounts on `SNZD` at the product's 4.38, on `SNZD` at 3.65 and on `CNZD`: three records, `SNZD` with `4.38`, `SNZD-OLD` with `3.65`, and `CNZD` with `null`, each with `NZD`. A product of the extract that no account is taken on from has no record.
- **The order of the rules** (R6). An account that is closed and at 3.65 on a product at 4.38 is named by `CR1` and not by `CR5`. A customer with a spelled tax number whose one account is closed is named by `CR8` and not by `CR9`.

### R7, R8 What stops the transform

Each case below, alone in the small extract, exits with `1`, writes no package, and gives one line `stopped` with the word and the key that are named. The tests are grouped as the table "The stops" is.

- **Customers**: a customer `C100001`; one `X1`; one whose `status` is `clientStatusType.closed`; one with the `legalForm` `null`; one whose `displayName` is empty, one of 141 characters, and one that holds a tab; one with a `closedOnDate`. A customer that is left out with the same fault stops nothing.
- **Identifiers**: one of the type `Passport`; one that is not active; two of the type `IRD number` for one customer.
- **The chosen rate**: a person with tax data whose account's tax group has a component at `10.500000`; one with two accounts on two groups at two percentages; one none of whose accounts withholds. A person with no tax data, none of whose accounts withholds, stops nothing, and neither does an organisation.
- **What was withheld**: a person with two accounts of which one withholds: `withholding-mixed`, with tax data and with none. With the other account closed it stops nothing. An organisation with an account that withholds: `withholding-of-organisation`.
- **States**: an account with the status `savingsAccountStatusType.rejected`, with `rejected` beside it. A closed account with `-1.000000`, one with `0.005000`, one with a figure of `-0.010000`, and one with a hold in place. One in `AUD` with a balance, and one with a figure of interest: `closed-currency-unknown` with `AUD`; one in `AUD` that holds nothing is named by `CR1`. A pending account with a deposit, and one with a balance.
- **An account that is taken on**: each of the cases of the table, one test for each word, with what the table names beside the key. `balance-not-money` for an account with `-37.500000` whose transactions give `-10`, and for one with `5.000000` whose transactions give `-10`. `entry-type-unknown` for an account of `CR7` with a deposit whose `entryType` is `null`. `balance-not-money` for one whose transactions give 1,000,000,000,000,000.00. `interest-not-as-at` for an active account with a figure as at 2026-12-01, and for one with no date and a figure of `0.010000`. `interest-not-taken` for a figure of `0.123456789`, and for one of `1000000000000000`. `hold-reference-not-taken` for a hold whose reference holds a tab. `last-use-not-transactions` for an account that shows 2026-11-03 and whose one deposit is of 2026-11-02, also beside a withdrawal of 2026-11-03 that was undone. `holds-above-balance` for an account of `CR7` whose holds fit the balance that it shows and not the one that it is brought with.
- **Products**: a product with `decimalPlaces` 3; one that compounds daily; one whose `accountingRule` is not cash; one that allows an overdraft; one that names `2020-NZD` as its `savingsControlAccount`; `SNZD` at 4.38005, at 100.01 and at -1. A corporate product at such a rate stops nothing. A product with such a fault that no account is taken on from stops nothing.
- **The GL**: `1900-NZD` with a balance; `2030-NZD` with the type `accountType.asset`; `1010-NZD` with `100.005000`.
- **The bank as a whole**: the small extract with one active account taken out, and the manifest made anew: `stopped accounts-not-gl 2010-NZD` with the three figures. With a closed account that holds 0.87 and a `2010-NZD` that holds it too, nothing stops. With that account and a `2010-NZD` that does not, it stops.
- **Every stop is listed.** An extract with five of the cases above gives five lines, in ordinal order, after one line with the number 5. With an account that has two faults, both are listed.
- **No name, no tax number.** With a customer `Zoë O'Neil` whose name is followed by a tab, and whose key is `applied for C000123`: neither output holds `Zoë`, `Neil` or `applied`.
- **Amounts**, as domain code: an amount is money when it has two decimal places or fewer, zeros at the end aside, and at most 15 digits before the point. `0.10`, `7970.950000` and `0` are. `4919.204` and `1000000000000000` are not. The form of an amount in a package: the examples of the words above, and `-0.005`.

### R9 to R17 The package

- The package of the small extract has six files, with the names of R9. Each data file is UTF-8 with no byte order mark, each line ends with a line feed and parses as one JSON object, and the members of each line, and of each object inside it, are those of its table, in its order.
- The lines of each data file are in ordinal order. An extract in which nothing has a balance on a GL account that brings one gives an empty `gl-balances.jsonl`, which is there.
- **In the bank's words.** No file of the package of an extract with every cleansing rule at work holds `Type.`, `Enum.`, `externalId`, `glCode`, `shortName`, `IRD number` or `fineract`, in any letter case.
- **The cleansing report.** Its first line is `cleansing-report 2`. It has eleven `rule` lines, `CR1` to `CR11` in that order, and six `sum` lines, two under each of `CR2`, `CR3` and `CR7`, `NZD` before `USD`. The number of each `rule` line is the number of `named` lines under it. The `named` lines of a rule are in ordinal order.
- With a customer named `Zoë O'Neil` whose key is `49-091-850`, and who shares the number with another: `cleansing.txt` holds neither the name nor `091`.
- **The control file** is one line. `form` is `2` (MG5 R35), `batchNumber` the number that was given, `asAt` `2026-12-05`. `extract` is the SHA-256 of the bytes of the extract's `extract.json`, and `controlReport` that of the bytes of the report's file. `files` are the five, in ordinal order, and the size and the SHA-256 of each are those of the file on the disk. The last line of standard output holds the SHA-256 of the control file's bytes.
- The control file holds no member beside those of its table, and none that counts records.
- An extract that `extract` wrote from the Fineract stand-in that holds MG4's small bank, without the passport of its one customer who has one, with a report that the test writes for it, is packaged: the verb exits with `0`. With the passport it would stop: the mapping has no row for that identifier type.

### R18 to R25 The control report, and the control totals

The first group is the reader as domain code, given a text and a date. The second runs the verb.

- **The small report is read**, and gives the control totals of the table of R22, each with the figure of its line.
- **The form.** Each of these is refused, and the message names the line by its number: a first line `control-report 1`; an empty file; a text with a byte order mark; a last line with no line feed; a line `colour blue`; a line `balances NZD 137` with a field missing; a count `1.5`; an amount `1,000.00`; the line `tax-numbers` left out; the line `account-numbers` before the lines `accounts`; two lines of `accounts` in another order than the ordinal; a report with no line `balances USD`; one with a line `balances AUD`; one with fifteen `gl` lines; one with a `gl` line of `3010-NZD`; a report that ends after its `gl` lines.
- A report with no `customers` line and no `accounts` line, which is that of an empty bank, is read: it has 37 lines (MG6 R34).
- **`D`.** A report whose `as-at` is `2026-12-04` is refused, with both dates.
- **Its own sums.** Each row of the table "A control report, held to itself" has one test that changes one figure of the small report and is refused with the lines that were compared: a `customers` count; an `accounts` count; the count of a `balances` line; an `interest-as-at` amount; a `gl` figure; a `check` of `trial-balance` that says `agrees` beside two figures that differ; a `check` of `deposits` that says `differs` beside figures that are not those of `balances` and of `gl 2010-NZD`; a `check` of `movements` whose second figure is not the `balances` amount; `gl 1010-NZD credit`.
- **Checks that differ.** `check NZD trial-balance differs`, with its lines changed to agree with it, is refused, and so is `check USD running-balances differs 1010-USD`. A report with `check NZD deposits differs 3942377.215 3960477.93` and `check NZD movements differs 3960477.93 3942377.215`, with `balances NZD 388 3942377.215` and `gl 2010-NZD credit 3960477.93`, is read, and its control totals hold those two amounts with those digits.
- **The words.** `accounts SNZD NZD active 349` gives `{"productCode":"SNZD","currency":"NZD","count":349}`. `accounts SNZD NZD closed 34` and `accounts SNZD NZD submitted.and.pending.approval 2` give no control total, and `accounts.count` holds the number of `account-numbers`. `blocked block 2`, `blocked blockCredit 6` and `blocked blockDebit 6` give `allActivity`, `credits` and `debits`, in that order. `gl 1900-NZD debit 0.00` gives no control total, and `gl 2010-NZD credit 2421927.74` gives `2010-NZD`, `credit` and `"2421927.74"`.
- **No row.** `accounts XNZD NZD active 1`, `blocked dormant 1` and `gl 1900-NZD debit 5.00`, each with the sums of the report changed to agree, are refused. `accounts XNZD NZD closed 1` is not.
- **Digit for digit.** The amounts `0.00`, `2421927.74` and `3942377.215` are written into the control file as those texts. The two SHA-256 of the numbers are those of the report.
- **Nothing is compared** (R24). The small extract with a report that says five customers, ten accounts and other balances, whose own sums hold: the verb exits with `0`, and the control totals are the report's. The small extract with one closed account taken out and the small report unchanged: the same.
- No output and no file of the package holds a line of the control report as text.
- For review (R18, R24): the code that reads a control report is given no record of an extract, the transform is given no line of a report, and neither adds up a figure that the control file holds.

### R26 to R29

R26 is the form of the tests above. R29 is for review. R27 and R28 have no automated test: they are shown by hand, in the last step of the build, with the extracts and the control reports of the two baselines that are kept outside the repository, or with new ones of a legacy bank that `restore` put back.

1. The default bank. `report > <file>`, by the legacy tooling, exits with `0`, and `sha256sum` of the file gives the figure of "What a package of the two banks holds". `extract` into a folder: its last line gives the figure of that section.
2. `package <extract> <file> 1 <folder>`, into a folder outside the repository. It exits with `0`. The numbers of records, each `rule` line and each `sum` line are set against the two tables of that section, and `control.json` against the example of this spec. The time is noted (R28).
3. `package` again, into a second folder: the last line is the same, and the two folders are the same, byte for byte. With the batch number `2`, into a third: `control.json` differs, and nothing else.
4. The four sums of "What follows from those figures" are worked out from the files, with `jq` and by hand, and set against that list.
5. The migration bank: the same four steps. `report` exits with `3`, as MG6 R36 says, and `package` takes its report. The nine accounts of `CR7` are those that `dirt 2026-12-05 migration` names under `below-zero` and `fraction`, set by hand: the migration tool is not given that list.
6. `package` with the extract of the one bank and the report of the other exits with `0` (R24). Its control totals are the report's.
7. One byte of the report's file is changed in a copy, in a figure of a `gl` line: `package` exits with `1`, and names the lines that it compared. The last line of a copy is taken off: it exits with `1`.
8. One account is taken out of a copy of an extract, with its line of the manifest made anew: `package` exits with `1`, with `stopped accounts-not-gl`. This is what MG7 has to know for step 8 of the closing demo.
9. A figure that differs is corrected as R27 says.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root. Until step 9 the verb writes a folder that has no control file, which is not a package (R9): the tests of steps 4 to 8 read the files that are there. Until step 8 there is no cleansing report: the tests of steps 4 to 7 assert what a cleansing rule counted and named on what the transform gives, as domain code, and the tests of step 8 assert the file.

1. **A control report as it is read** (R18 to R21, and the checks that differ): the reader as domain code, the form, `D`, its own sums. MG4 R4 changes in the green commit. Red, then green.
2. **The control totals, in the bank's words** (R22, R23). Red, then green.
3. **The verb, what it reads, and its folder** (R1 to R3): the arguments, the batch number, the folder, the extract and the control report read, and their refusals. The verb writes no file yet: its tests assert the exit codes, the refusals and that nothing was written. MG4 R5 changes in the green commit. Red, then green.
4. **Customers and tax data, and the form of a data file** (R5 to R7, R10 to R12; `CR8` to `CR11`): which customers are brought, by the state of their accounts alone, `customers.jsonl`, the stops of customers and identifiers, and the lines of a stop. Red, then green.
5. **Accounts** (R8, R13; `CR1` to `CR5`, `CR7`): which are brought, the product, the balance, the interest and the two days, with their stops. Red, then green.
6. **Holds and account freezes** (R8, R13; `CR6`), with their stops. Red, then green.
7. **The GL, the products that a package names, and the bank as a whole** (R7, R8, R14; `CR3`). Red, then green.
8. **The cleansing report** (R15, R16): the file, with what each rule counted, named and added up in steps 4 to 7. Red, then green.
9. **The control file, and the same package** (R4, R9, R17, R24): the control file with the control totals of step 2, the lines of standard output, and the same bytes from the same input. Red, then green.
10. **Wiring: how to work** (R27 to R29). The guide, and the nine steps shown by hand, with the figures set against this spec.

`Migration.Extract` still declares no package and references no project, and has one public type.

MG9 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 23 and 24, which this spec decides. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The term "Cleansing report". |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Step 1 | [mg4-the-extract.md](mg4-the-extract.md), [lg5-control-reports.md](lg5-control-reports.md), [mg6-the-bank-that-is-migrated-and-its-dirty-data.md](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) | MG4 R4: that the verb `package` reads a control report as a file, and `extract` and `profile` none. LG5 R17 and MG6 R36: which checks may differ in a report that a batch takes its control totals from. LG5 R18: that the migration tool reads the form by a reader of its own, so a change of the form is a change of both. |
| Step 3 | [mg4-the-extract.md](mg4-the-extract.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md) | MG4 R1, R2 and R5: the third verb. MG4 R28 and MG2 R3: that `package` writes into no folder of an extract. MG2 R2: the transform, as the second user of the one reader. |
| Step 4 | [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md) | R37: the words of the stops, and that every stop is listed. |
| Step 8 | [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md) | R35: the form of the file in which a package says what each cleansing rule did. |
| Step 9 | [mg4-the-extract.md](mg4-the-extract.md), [mg3-the-load-path-in-the-new-core.md](mg3-the-load-path-in-the-new-core.md), [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md) | MG4 R25 and R28: how a package names its extract. MG2 R3: that `profile` writes into no folder of a package. MG3, "It leaves these to later items": the files of a package and the names of their members, as built. |
| Step 10 | [../guides/migration-tool.md](../guides/migration-tool.md), [../README.md](../README.md) | The verb `package`, and the time seen. |
| When MG9 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | "Transform", "Package", "Control file" and "Control totals", as built, and "Migration tool", with its third verb. Sections 4.6 and 4.7: that the transform and the package are built, and that a package of MG carries the core's data alone. |
| When MG9 lands | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 17: the cleansing rule for an amount, as built, and the form of an amount in a package. |
| When MG9 lands | [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), Amendments | Point 4: that a package names its extract by the SHA-256 of the manifest. Point 42: that the batch number is given when a package is made, and is in its control file. |
| When MG9 lands | [mg2-data-profiling-and-the-mapping-spec.md](mg2-data-profiling-and-the-mapping-spec.md) | "What was found in the two banks" and "What the rules change": what the package of each baseline confirmed. R34: what a package says of the products that it names. |
| When MG9 lands | [../README.md](../README.md), [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | "Current work", the tracking table, and rows 23 and 24, with what was confirmed. |
