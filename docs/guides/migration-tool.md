---
title: The migration tool
status: note
language: en
created: 2026-12-30
updated: 2027-01-01
related:
  - docs/guides/build-and-test.md
  - docs/guides/host-configuration.md
  - docs/roadmaps/mg-migration.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg9-transform-and-package.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/mg5-load-and-the-migration-reconciliation.md
---

# The migration tool

How to run the migration tool, the command that moves a bank from the legacy core to the new core. So far it has three verbs. `extract` reads the legacy bank whole and writes what it read into a folder of files. `profile` reads such a folder and writes down what is in it. `package` reads such a folder and a control report, and writes what a load into the new core will be given. The later steps of a migration come with the later items of the [MG roadmap](../roadmaps/mg-migration.md).

It is a command that runs and exits, and no host. From the repository root:

```sh
dotnet run --project src/Migration -- extract <folder>
dotnet run --project src/Migration -- profile <extract> <file>
dotnet run --project src/Migration -- package <extract> <control report> <batch number> <package>
```

| Exit code | Means |
|---|---|
| `0` | The verb was carried out. |
| `1` | It was refused, or it failed. Standard error says why. No file was written, unless `extract` or `package` stopped while it was writing (see below). |
| `2` | The arguments or the settings are wrong. Nothing was asked of Fineract. |

## Before an extract

An extract is as at the close of one business date: the one that Fineract closed last. It is made of a Fineract that is **quiet**, and **whose last advance was asked for the interest**:

- **Quiet**: nothing has been booked since the last advance. Make the extract after an `advance` and before the next `book`.
- **The interest**: Fineract keeps each account's interest earned and not yet posted as at the date it last worked it out, which is another date for each account. `advance <business date> calculate-interest` has it worked out for every active account as at the date that the advance closes. It cannot be done afterwards: on the open date Fineract would count that date too.

A bank that `rebuild` built is both, and so is one that `restore` put back from a backup of such a bank. The last advance of `rebuild` asks for the interest. A bank that was built before 2026-12-30 is not: build it again. [`legacy/README.md`](../../legacy/README.md) says how the legacy bank is built, advanced, backed up and restored.

An extract only reads. It sends Fineract nothing but `GET` requests, and the legacy bank is afterwards what it was.

## The settings

Four environment variables, the same four that a host takes for its Fineract backend ([host-configuration.md](host-configuration.md)):

| Variable | Holds |
|---|---|
| `Fineract__BaseUrl` | The base address of Fineract's API: `http://127.0.0.1:14480/fineract-provider/api/v1`. |
| `Fineract__Tenant` | `default`. |
| `Fineract__User` | `mifos`. |
| `Fineract__Password` | The password of that user. The legacy tooling's first `start` made it, and [`legacy/README.md`](../../legacy/README.md) says how to read it. |

```sh
export Fineract__BaseUrl=http://127.0.0.1:14480/fineract-provider/api/v1 Fineract__Tenant=default Fineract__User=mifos
export Fineract__Password="$(jq -r .api "${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json")"
dotnet run --project src/Migration -- extract ~/mybank-extracts/2026-12-05
```

The password is in no file of an extract and in no line that the tool writes.

## The files of an extract

| File | A record is |
|---|---|
| `accounts.jsonl` | One savings account, in any state, with its balance, its amount on hold and its interest earned and not yet posted. |
| `customers.jsonl` | One customer. |
| `gl-accounts.jsonl` | One GL account, with its balance. |
| `identifiers.jsonl` | One identifier of one customer, such as a tax number, as it was typed. |
| `products.jsonl` | One savings product, with the GL accounts that it books to. |
| `taxes.jsonl` | One tax component of one tax group. |
| `transactions.jsonl` | One transaction of one account, a hold and a release too. |
| `extract.json` | The manifest: the form of the files, the business date, and the size and the SHA-256 of each of the seven. |

Each line of the seven is one JSON object, in Fineract's own words. An amount is a text with the digits that Fineract gave. Nothing is put right: a balance below zero, or a tax number that is a text, comes as it is. The members of each record are in the [MG4 spec](../features/mg4-the-extract.md).

`extract` ends with a line `extract` and the SHA-256 of the manifest. **Two extracts are the same when that one figure is.** The same bank gives the same extract, byte for byte: a second extract of a Fineract that nothing wrote to, and an extract after the bank was built again. To see where two extracts differ, `diff` their files: a line begins with the customer number, the account number, the `glCode` or the short name of the product that it is about.

**Keep an extract outside the repository, and hand it to no one.** It holds the name, the tax number and the balances of every customer. The verb takes no folder in a working tree of git, and makes the folder and its files for their owner alone. It is also the archive of the legacy bank's history: once `extract.json` is there, nothing writes into the folder again. To make another extract, name another folder.

## When an extract stops

| Standard error says | Do |
|---|---|
| `Fineract is not quiet`, with accounts, customers or dates | Something was booked after the last advance. Advance the open date with `calculate-interest` and extract again, or put back a backup from before. |
| `The interest of these active accounts is not as at <date>` | The last advance was made without `calculate-interest`. Book and advance one more date with the word, or `rebuild`. |
| `The latest journal entry of these GL accounts has no running balance yet` | The job of the advance has not run since something was booked. Advance the open date with `calculate-interest`. |
| `Fineract has closed no business date`, or `the one is not the day after the other` | This Fineract was not built and advanced by the legacy tooling. |
| `These cannot be named, or cannot be told apart` | A record has no `externalId`, `shortName` or `glCode`, or shares it with another. The line gives Fineract's ids. |
| `Fineract was written to while it was read` | Something else is writing: the legacy tooling, or a bank whose backend this Fineract is. Stop it, and extract again. |
| `Fineract refused the credential`, `is unreachable`, `refused`, or `gave an unexpected answer` or `response`, after a `GET` and its path | Look at the settings and at Fineract, and run the same command again. |
| `is not empty`, or `lies in a working tree of git` | Name another folder. |

An advance with `calculate-interest` makes Fineract work out every balance again. In the migration bank that puts right the impossible states that `corrupt` wrote, so there the way back is `restore` or `rebuild migration`, and not another advance.

In each of these cases no file was written. When the disk is full or the command is killed while it writes, the folder is left without `extract.json`: it is not an extract. Delete it.

## The data profile

`profile` reads the files of an extract, and nothing else: it needs no Fineract and no setting. It writes **the data profile**, a text that says what the extract holds:

```sh
mkdir -p ~/mybank-profiles
dotnet run --project src/Migration -- profile ~/mybank-extracts/2026-12-05 ~/mybank-profiles/2026-12-05.txt
```

The file must not exist yet, and its folder must. On standard output the verb writes the business date, the number of records, the number of `found` lines, and the SHA-256 of the file. **The same extract gives the same profile**, byte for byte, so two profiles are the same when that figure is.

Before it reads a record, the verb holds the seven files to the manifest. Then it holds each line to the form of its file, and the records to each other. It decides nothing: it leaves no record out, and exits with `0` whatever it found.

| Line | Says |
|---|---|
| `data-profile`, `extract`, `as-at` | The number of the form, the SHA-256 of the extract's manifest, and the business date. |
| `records <file> <number>` | How many records a file has. |
| `member <file> <member> <kind> empty <number>` | In how many records a member is empty. The lines below follow it, by its kind. |
| `keys` | For a key: how many different values, the lowest and the highest. |
| `value <file> <member> <number> <value>` | For a code: how many records have this value. |
| `dates` | For a date: the earliest and the latest. |
| `amounts` | For an amount: the lowest, the highest, how many are below zero, and the most decimal places. |
| `lengths`, `shape` | For a text: the shortest and the longest length, and how many records have each shape. A shape has `A` for a run of capital letters, `a` for one of other letters and `9` for one of digits: `49-091-850` is `9-9-9`. |
| `findings <word> <number>` | How many records a finding was found on. Each of the 25 findings has this line, also with `0`. |
| `found <word> <key> …` | One record that was found, by its customer number, account number or `glCode`. |

The findings, and what stands beside the key:

| Word | Found on | Beside the key |
|---|---|---|
| `customer-number-unread`, `account-number-unread` | A customer or an account whose `externalId` is no number of the bank. | |
| `customer-number-issued`, `account-number-issued` | One whose number the new core would issue itself. | |
| `same-tax-number`, `same-name` | A customer who shares it with one of a lower number. The first is strong evidence of one person with two numbers, the second is weak. | The lowest customer number that shares it. |
| `no-tax-number`, `tax-number-spelled`, `tax-number-fails`, `tax-number-text` | A customer with no tax number, with one that is right once its hyphens are taken out, with eight or nine digits that fail the check, or with another text. | |
| `no-account-in-use` | A customer with no active account. | |
| `rate-not-products` | An account that earns another rate than its product says. | Its rate, and the product's. |
| `state-unknown` | An account that is neither active nor closed. | Its state. |
| `blocked` | An account that is blocked. | How. |
| `closed-with-balance`, `closed-with-interest` | A closed account that still shows money, or interest that was never posted. | The figure. |
| `balance-below-zero`, `balance-fraction` | An account with a balance below zero, or with a fraction of a cent. | The balance. |
| `balance-not-transactions` | An account whose transactions do not add up to its balance. | The balance, and what the transactions give. |
| `on-hold-not-holds` | An account whose amount on hold is not the sum of its holds in place. | The amount, and the sum. |
| `accounts-not-gl` | A GL account that the accounts under it do not add up to. | The sum of the accounts, and the balance of the GL account. |
| `unused-a-year` | An active account that was last used 365 days or more before the day after the extract. | The date of its last use. |
| `last-use-not-transactions` | An account whose date of last use is not what its transactions give. | The two dates, `none` for one that is not there. |
| `back-dated`, `undone` | An account with deposits or withdrawals that were booked after their date, or were undone. | How many. |

What becomes of each kind of record that is found is said by the mapping and its cleansing rules, in the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md). To see one finding alone: `grep '^found blocked ' <file>`.

**A data profile holds no name and no tax number. Keep it outside the repository all the same.** It holds balances beside account numbers. The verb takes no file in a working tree of git and none in the folder of an extract or of a package, and makes the file for its owner alone.

| Standard error says | Do |
|---|---|
| `exists`, or `the folder … does not exist` | Name a new file in a folder that is there. |
| `lies in a working tree of git`, or `lies in the folder of an extract` or `of a package` | Put the file somewhere else. |
| `extract.json: … is not an extract` | The first argument is not the folder of an extract, or `extract` stopped while it wrote it. Delete that folder and extract again. |
| `it is not of the form 1` | The extract was made by another version of the tool. Extract again. |
| `it has … bytes`, or `its SHA-256 is not the one that the manifest gives` | The file was changed after the extract was made. Extract again. |
| `<file>, line <number>: …` | The file agrees with the manifest, and the line is no record of its table, or names something that the extract does not have: someone changed both the file and the manifest. The message does not hold the text of the line. |

## The package

`package` reads an extract and a control report, and nothing else: it needs no Fineract and no setting. It carries out the mapping and the eleven cleansing rules of the [MG2 spec](../features/mg2-data-profiling-and-the-mapping-spec.md), and writes **a package**: everything that a load into the new core will be given, in the bank's words.

```sh
mkdir -p ~/mybank-reports ~/mybank-packages
dotnet run --project legacy/src/Tooling -- report > ~/mybank-reports/2026-12-05.txt
dotnet run --project src/Migration -- package ~/mybank-extracts/2026-12-05 ~/mybank-reports/2026-12-05.txt 1 ~/mybank-packages/2026-12-05
```

**The control report comes from the legacy tooling**, which makes it from Fineract's own GL and reports, by another path than the extract ([`legacy/README.md`](../../legacy/README.md)). Make both of the same quiet Fineract, after the same advance. `report` exits with `3` for a bank whose checks differ, as those of the migration bank do. Such a report is taken when it is `deposits` or `movements` that differs.

**The batch number** is a whole number from 1 to 999999. The verb writes the one that it is given. A load will refuse one that was loaded before.

The folder must not exist yet, or must be empty. On standard output the verb writes the business date, the batch number, the number of records of each data file, the number of `named` lines of the cleansing report, and last `package` with the SHA-256 of the control file. **Two packages are the same when that one figure is.** The same extract, control report and batch number give the same package, byte for byte. Another batch number changes `control.json` and no other file.

| File | Holds |
|---|---|
| `accounts.jsonl` | One account that is taken on, on each line, whole: its customer, its product, the two days that it brings, its balance, its opening accrued interest, its account freeze and its holds. |
| `customers.jsonl` | One customer on each line, with the tax data or `null`. |
| `gl-balances.jsonl` | One balance of a GL account that no account stands under. `2040-<CUR>` is what closed accounts still held. |
| `products.jsonl` | One product code that the accounts name, with the currency and the rate that the product of the new core has to have. |
| `cleansing.txt` | The cleansing report: what each cleansing rule did. |
| `control.json` | The control file, written last: the batch number, the business date, the SHA-256 of the extract's manifest and of the control report, the size and the SHA-256 of each other file, and the control totals, which are figures of the control report digit for digit. |

The members of each record and the control totals are in the [MG9 spec](../features/mg9-transform-and-package.md).

The cleansing report has these lines:

| Line | Says |
|---|---|
| `cleansing-report 2` | The number of the form. A package of form `1` was made before 2027-01-01: make it anew. |
| `rule <id> <number>` | How many records a rule held for. Each of the eleven has this line, also with `0`. |
| `named <id> <key> …` | One record that the rule held for, by its account number or its customer number, with what the rule names beside it. |
| `sum <id> <currency> <amount>` | For `CR2`, `CR3` and `CR7`: what the rule moved. |

| Rule | Named are | Beside the key |
|---|---|---|
| `CR1`, `CR4` | Closed accounts that hold nothing, and applications that were never approved. Both are left out. | The currency of the account. |
| `CR2` | Closed accounts with interest that was never posted. The interest is not brought. | The currency, the figure and its date. |
| `CR3` | Closed accounts that still hold money. The bank owes it to the customer, and it goes to `2040-<CUR>`. | The customer number, the currency and the balance. |
| `CR5` | Accounts that earn another rate than their product says. | The account's rate, the product's, the product code that the legacy product became, and the one that the account gets. |
| `CR6` | Accounts that were blocked for credits alone, and are now frozen for all activity. | |
| `CR7` | Accounts whose balance was not what their transactions give. It is taken from the transactions. | The currency, the balance that was shown, the one that is brought, and the difference. |
| `CR8` | Customers with no account that is taken on. They are left out. | `held` or `none`: whether the legacy bank held a tax number. |
| `CR9` | Customers whose tax number was spelled with hyphens. | |
| `CR10` | Customers who get no tax data. | `none`, `fails` or `text`: what the legacy bank held. |
| `CR11` | Customers who share a tax number. All are brought. | The others. |

To see what one rule did: `grep ' CR7 ' cleansing.txt`.

**A package is made whatever the reconciliation will say.** The verb sets nothing of the extract against the control report but the date: an extract of one bank and a report of another make a package too. The migration reconciliation compares the two with the loaded core, and is still to be built.

**Keep a package outside the repository, with the extract that it was made from, and hand it to no one.** It holds the name, the tax number and the balance of every customer that is brought. The verb takes no folder in a working tree of git, none in an extract and none in another package, and makes the folder and its files for their owner alone. Once `control.json` is there, nothing writes into the folder again.

### When a package is not made

The verb exits with `1`, and no file was written.

| Standard error says | Do |
|---|---|
| `is not empty`, `lies in a working tree of git`, or `lies in the folder of an extract` or `of a package` | Name another folder. |
| `extract.json: …`, or `<file>, line <number>: …` | The extract is refused, as by `profile` (see above). |
| `The control report, line <number>: …` | The line is not of form `2`, or not in its place: the file was cut short or changed, or was written by another version of the legacy tooling. Make the report again. |
| `it is as at <date>, and the extract as at <date>` | The two were not made after the same advance. Make both again of one Fineract. |
| `The control report, lines <numbers>: …` | Figures of the report do not agree with each other, which no report of the legacy tooling does. The file was changed. Make it again. |
| `the check trial-balance differs`, or `running-balances` | The legacy bank's own GL is not in order. Look into the legacy bank: no cleansing rule can explain it. |
| `the mapping has no row for …`, or `holds a figure, and the mapping gives it no GL account` | The report names a product, a block or a GL account that the mapping does not have. The mapping needs a row first, by a change to the MG2 spec. |
| `The transform stopped …`, and lines `stopped <word> <key>` | Records that no row of the mapping and no cleansing rule covers. Every one is listed. |

What the words of a stop mean. The verb guesses nothing and leaves nothing out silently: each of these is put right in the legacy bank, or gets a row or a rule in the MG2 spec, and the extract and the package are made again.

| Word | Look at |
|---|---|
| `customer-number-unread`, `account-number-unread` | A number that is none of the bank's. |
| `customer-number-issued`, `account-number-issued` | A number that the new core would issue itself. It can be brought only under another. |
| `customer-not-active`, `customer-closed` | A customer that is not in use and has an active account. |
| `legal-form-unknown`, `name-not-taken` | A customer that is neither a person nor an entity, or with a name that is empty, longer than 140 characters or holds a control character. |
| `identifier-type-unknown`, `identifier-not-active`, `two-tax-numbers` | A customer's identifiers: the mapping knows one active `IRD number` for each. |
| `chosen-rate-unread` | A person with a tax number from whom the legacy bank did not withhold at 17.5%. |
| `state-unknown`, `block-unknown` | An account in a state, or with a block, that the mapping does not have. It is named beside the key. |
| `closed-not-money`, `closed-interest-below-zero`, `closed-with-hold`, `closed-currency-unknown` | A closed account with a figure that no cleansing rule covers, or with a hold still in place. |
| `pending-not-empty` | An application that was never approved, with business on it. |
| `currency-not-products`, `overdraft-allowed`, `opened-on-unread`, `last-use-unread` | An active account that is not like its product, may be overdrawn, or has no day of its opening or its last use up to the business date. |
| `product-unknown`, `product-not-as-mapped` | A product, or a rate, with no row in the mapping. Or a product that works in another way than the mapping was written for: the member is named. |
| `balance-not-money`, `entry-type-unknown` | An active account whose transactions do not add up to an amount of money, or hold one that is neither a credit nor a debit. |
| `interest-below-zero`, `interest-not-as-at` | An active account whose figure of interest is not as at the business date, or is below zero. |
| `holds-not-on-hold`, `holds-above-balance`, `hold-not-money` | An active account whose holds are not its amount on hold, or are more than its balance. |
| `gl-account-unknown`, `gl-type-not-as-mapped`, `gl-balance-fraction` | A GL account that holds a balance and has no row, is of another type, or holds a fraction of a cent. |
| `accounts-not-gl` | The accounts that are brought, with what `CR3` left out, are not the balance of `2010-<CUR>`. An account is missing, or the legacy bank's accounts and its GL have gone apart. The three figures are named. |

When the disk is full or the command is killed while it writes, the folder is left without `control.json`: it is not a package. Delete it.

## How long it takes

On the machine MG9 was built on, a package takes about half a second for the migration bank, with about 800 records, and less for the default bank.

On the machine MG2 was built on, a data profile takes about half a second: 5,600 records for the migration bank, and 2,192 for the default bank.

An extract, on the machine MG4 was built on, one request after another: 52 seconds for the default bank, with 137 customers and 170 accounts, and 2 minutes 9 seconds for the migration bank, with 388 customers and 473 accounts.
