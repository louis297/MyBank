---
title: The migration tool
status: note
language: en
created: 2026-12-30
updated: 2027-01-03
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
  - docs/guides/using-the-bank.md
  - docs/guides/local-run.md
  - docs/guides/mg-closing-demo.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/mg8-the-parallel-run.md
---

# The migration tool

How to run the migration tool, the command that moves a bank from the legacy core to the new core. It has eight verbs. Four are of the legacy side. `extract` reads the legacy bank whole and writes what it read into a folder of files. `profile` reads such a folder and writes down what is in it. `package` reads such a folder and a control report, and writes what a load into the new core will be given. `figures` reads an extract that was made after a parallel run, and writes what the legacy bank did to each account in it. Four are of the bank's side. `load` has the new core take a package on. `reconcile` sets the loaded core against the control totals of the package, and writes a report. `forward` gives the loaded core the business of a parallel run, and `compare` sets what it did against what the legacy bank did. The plan of the work is the [MG roadmap](../roadmaps/mg-migration.md).

**Two commands, at the root of the repository, run the verbs in order**, with everything that has to happen before and between them. `./mock-run.sh <folder>` is a rehearsal of a migration on one machine, and it resets the local bank (see "The mock run" below). `./parallel-run.sh` goes on from it, and carries both banks on by a month (see "The parallel run" below). The rest of this guide is for a verb by itself, and for what a verb says when it stops.

It is a command that runs and exits, and no host. From the repository root:

```sh
dotnet run --project src/Migration -- extract <folder>
dotnet run --project src/Migration -- profile <extract> <file>
dotnet run --project src/Migration -- package <extract> <control report> <batch number> <package>
dotnet run --project src/Migration -- load <package>
dotnet run --project src/Migration -- reconcile <package> <file>
dotnet run --project src/Migration -- figures <extract> <since> <file>
dotnet run --project src/Migration -- forward <package> <plans>
dotnet run --project src/Migration -- compare <package> <plans> <legacy figures> <file>
```

| Exit code | Means |
|---|---|
| `0` | The verb was carried out. |
| `1` | It was refused, it stopped, or it failed. Standard error says why. No file was written, unless `extract` or `package` stopped while it was writing (see below). A `load` or a `forward` that stopped has booked what it had asked for until then. |
| `2` | The arguments or the settings are wrong. Nothing was asked of Fineract, no file was read, and nothing connected to a database. |
| `3` | Only `load`, `reconcile`, `forward` and `compare`. The verb was carried out, and what it found does not agree. `load`: a migration transit account is not at zero. `reconcile`: the report was written, and the reconciliation fails. `forward`: every date was booked and closed, and the core's own books did not agree after one of them. `compare`: the report was written, and a figure is different. |

## Before an extract

An extract is as at the close of one business date: the one that Fineract closed last. It is made of a Fineract that is **quiet**, and **whose last advance was asked for the interest**:

- **Quiet**: nothing has been booked since the last advance. Make the extract after an `advance` and before the next `book`.
- **The interest**: Fineract keeps each account's interest earned and not yet posted as at the date it last worked it out, which is another date for each account. `advance <business date> calculate-interest` has it worked out for every active account as at the date that the advance closes. It cannot be done afterwards: on the open date Fineract would count that date too.

A bank that `rebuild` built is both, and so is one that `restore` put back from a backup of such a bank. The last advance of `rebuild` asks for the interest. A bank that was built before 2026-12-30 is not: build it again. [`legacy/README.md`](../../legacy/README.md) says how the legacy bank is built, advanced, backed up and restored.

An extract only reads. It sends Fineract nothing but `GET` requests, and the legacy bank is afterwards what it was.

## The settings of an extract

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
| `is not empty`, `lies in a working tree of git`, or `lies in the folder of an extract` or `of a package` | Name another folder. |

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

**The batch number** is a whole number from 1 to 999999. The verb writes the one that it is given. A load refuses one that was loaded before.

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

**A package is made whatever the reconciliation will say.** The verb sets nothing of the extract against the control report but the date: an extract of one bank and a report of another make a package too. The migration reconciliation compares the two with the loaded core (see below).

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
| `withholding-mixed`, `withholding-of-organisation` | A person from some of whose accounts the legacy bank withheld and from others not, or an organisation from which it withheld. The new core withholds by the customer, and would tax them in another way. |
| `state-unknown`, `block-unknown` | An account in a state, or with a block, that the mapping does not have. It is named beside the key. |
| `closed-not-money`, `closed-interest-below-zero`, `closed-with-hold`, `closed-currency-unknown` | A closed account with a figure that no cleansing rule covers, or with a hold still in place. |
| `pending-not-empty` | An application that was never approved, with business on it. |
| `currency-not-products`, `overdraft-allowed`, `opened-on-unread`, `last-use-unread` | An active account that is not like its product, may be overdrawn, or has no day of its opening or its last use up to the business date. |
| `last-use-not-transactions` | An active account that shows another day of its last use than its deposits and withdrawals do. Both days stand beside it. |
| `product-unknown`, `product-not-as-mapped` | A product, or a rate, with no row in the mapping. Or a product that works in another way than the mapping was written for: the member is named. |
| `balance-not-money`, `entry-type-unknown` | An active account whose transactions do not add up to an amount of money, or hold one that is neither a credit nor a debit. |
| `interest-below-zero`, `interest-not-as-at`, `interest-not-taken` | An active account whose figure of interest is not as at the business date, is below zero, or has more digits than the new core holds. |
| `holds-not-on-hold`, `holds-above-balance`, `hold-not-money`, `hold-reference-not-taken` | An active account whose holds are not its amount on hold, or are more than its balance. Or one with a hold that is no amount of money, or whose reference holds a control character. |
| `gl-account-unknown`, `gl-type-not-as-mapped`, `gl-balance-not-money` | A GL account that holds a balance and has no row, is of another type, or holds a fraction of a cent. |
| `accounts-not-gl` | The accounts that are brought, with what `CR3` left out, are not the balance of `2010-<CUR>`. An account is missing, or the legacy bank's accounts and its GL have gone apart. The three figures are named. |

When the disk is full or the command is killed while it writes, the folder is left without `control.json`: it is not a package. Delete it.

## The load

`load` reads a package, looks at the core, and has the core take the package on: the customers with their tax data, then the accounts, then the balances of the GL accounts. It asks nothing of Fineract, and needs neither the extract nor the control report.

### What a core has to hold before a load

The load makes no reference data and closes no date. An operator does this first, in this order, by the requests of [using-the-bank.md](using-the-bank.md):

1. **The first business date**: the day after the day as at of the package. A package as at 2026-12-05 is loaded on 2026-12-06. Set it before anything else: a core takes no currency and no GL account without one.
2. **The two currencies and the chart of a core that a bank is loaded into**: `1010`, `2010`, `2020`, `2030`, `2040`, `5010` and `1090` for each currency ("The books of the new core").
3. **The products that the package names**, in `products.jsonl`: each with that code, in that currency, and with one tier from zero at that rate where the record has one ("The products of the new core, and their rates"). For the bank that the legacy tooling makes with `rebuild` these are the first four of the local bank. For the migration bank `SNZD` pays 4.38, and there is a fifth, `SNZD-OLD`, at 3.65.

### The settings of `load` and `reconcile`

Environment variables, with the names that a host has for the same things ([host-configuration.md](host-configuration.md)):

| Variable | Holds |
|---|---|
| `ConnectionStrings__Core` | The connection string of the module login `mybank_core`, with its password, to the bank's database. |
| `Bank__TimeZone` | `Pacific/Auckland`. It has no default. |
| `Core__Eod__StartTime` (optional) | The EOD start time, when the hosts have one. |
| `Migration__TransitAccounts__<currency>` | The migration transit account of the currency: `Migration__TransitAccounts__NZD` with `1090-NZD`, and `Migration__TransitAccounts__USD` with `1090-USD`. |

Give `reconcile` what the load was given. The tool refuses to run with `ConnectionStrings__Owner` or `ConnectionStrings__Admin` set: it holds neither. A wrong setting is named, and never with its value. Before it reads the package it makes the start-up check of a host: the database has exactly the scripts of this build.

```sh
export Bank__TimeZone=Pacific/Auckland Migration__TransitAccounts__NZD=1090-NZD Migration__TransitAccounts__USD=1090-USD
export ConnectionStrings__Core='<the connection string of mybank_core>'
dotnet run --project src/Migration -- load ~/mybank-packages/2026-12-05
```

### What it writes

One line each on standard output, in this order:

| Line | Says |
|---|---|
| `package`, `batch`, `as-at`, `business-date` | The name of the package, which is the SHA-256 of its control file; the batch number; the day as at; and the business date of the load. |
| `batch begun`, or `batch going-on` | Whether this load began the batch, or goes on with one that stopped. |
| `customers`, `tax-data`, `accounts`, `gl-balances` | Two numbers each: how many the core took on in this run, and how many it had already. |
| `batch ended` | The core has every record of the package. |
| `transit <currency> <GL account number> <balance>` | What each migration transit account holds. Zero says that the whole trial balance came. |

**A load that stopped is run again, with the same package.** That is the way on after a kill, a lost connection or a core that took no business for a while. It asks for every page from the first, the core says what it has already, and nothing is there twice. Two loads at once do no harm either. A batch that has ended is not loaded again. The way back from a load is a reset of the database, or a restore: nothing is taken back.

### When a load does not end

| Standard error says | Do |
|---|---|
| `Start-up check: …` | The database was made by another build. Start the bank of this build once, or apply its scripts. |
| `The package is refused. …`, with a file | The package was changed after it was made, is of form `1`, or holds something that the core would refuse. Make the package anew. |
| `business-date: the core has none`, or `that of the core is …`, with the two dates | Set the first business date to the one that is named. A core that is past it cannot take the package on: reset it. |
| `product …`, `gl-account …`, or `currency …` | What the core or the settings lack, one line for each. Nothing was written. A product and a GL account never change: when one is wrong, reset, and make the reference data anew. |
| `batch <number>: batchLoaded` | This batch was loaded, on the date that is named. The lines `transit` say whether it balances, and the exit status is `3` when it does not. Run `reconcile`, as long as that date is not closed. |
| `batch <number>: otherPackage` | The batch number was used for another package. Give the new package another number, or reset. |
| `customer <number>: customerNumberUsed`, or `account <number>: …`, or `tax-data …`, or `gl-account <number>: …` | The core holds that number for something else, or refuses the record. The core was not empty: reset it. |
| `notTheDayBefore` | The business date was closed while the load went on, or between two runs. The load cannot go on: reset. |
| `The core is taking no business, or did not grant a lock` | Run the load again. |
| `load failed: …` | The database did not answer, or the disk did not. Put that right, and run the load again. |

**The exit status `3`** says that the package was taken on whole, by this load or by one before it, and does not balance: something is missing from it, or is in it twice. Run `reconcile`: its layer `trial-balance` says by how much each GL account differs. No posting is made to bring a migration transit account to zero.

## The migration reconciliation

`reconcile` sets the loaded core against the control totals of the package, which are the legacy core's own figures, with what the cleansing rules state between the two. Run it after the load and **before the business date of the load is closed**: the first close accrues every account, and the books are then no longer those of the day as at. Nothing is booked in between either.

```sh
mkdir -p ~/mybank-reconciliations
dotnet run --project src/Migration -- reconcile ~/mybank-packages/2026-12-05 ~/mybank-reconciliations/2026-12-05.txt
```

On standard output it writes whether each of the five layers passes, whether the core's own books agree, and last `reconciliation passes` or `reconciliation fails`. There is no tolerance: one cent fails. The file is **the reconciliation report**, which has every figure. The same package and the same core give the same report, byte for byte.

| Layer | Sets against the core |
|---|---|
| `counts` | How many customers, tax numbers, accounts, blocks and accounts on hold the legacy bank had, and by their SHA-256 that the customers and the accounts are the same ones. |
| `totals` | The balances and what is on hold, for each currency. |
| `records` | Every customer and every account of the package, one by one. It shows that the load is right, and not that the extract is. |
| `trial-balance` | The legacy bank's trial balance, GL account for GL account, and that the migration transit accounts hold zero. |
| `accrued-interest` | What each account had earned and was not paid, and the sum. |

The lines of the report:

| Line | Says |
|---|---|
| `reconciliation 1` | The number of the form. |
| `batch`, `as-at`, `business-date`, `package`, `extract`, `control-report` | What was reconciled. The last three are SHA-256: of the control file, of the extract's manifest and of the control report. |
| `layer <name> <first side> core <passes or fails> <number>` | A layer, and how many of its figures and records differ. The lines below follow it. |
| `numbers <customers or accounts> <SHA-256> <SHA-256> <agrees or differs>` | Whether they are the same ones: the control total, and the core with those that a rule left out. |
| `compared <what> <in the package> <in the core> <number>` | How many were set against each other one by one, and how many differ. |
| `differs <customer or account> <number> <word>` | One thing that differs, such as `balance`, with the figure of the package and that of the core after it. A name, a tax number and a stated reason are never written. |
| `figure <name> <keys> <first side> <stated> <core> <agrees or differs> <difference>` | One count or sum: what the legacy bank had, what is stated between, and what the core has. |
| `stated <name> <keys> <by> <change>` | What states the change of the figure above: a cleansing rule, or `opening-accrued-interest`, which the legacy bank's books do not hold. |
| `core subledger`, `core interest` | What the core says of its own books. |
| `result <passes or fails>` | The whole. |

The first side of a figure of `counts`, `totals` and `trial-balance` is a control total, with two exceptions. That of `transit` is zero. That of `left-out` is the sum of `CR3`, which the cleansing report gives, and the figure `deposits` above it holds the same money to a control total.

To see what is wrong: `grep -E ' differs|^differs' <file>`.

**The exit status `3`** says that the report was written and something differs. A figure of `counts` or `totals` that differs beside a layer `records` that passes: the load is right, and the extract or the control report is not of this bank, or a cleansing rule is wrong. A layer `records` that lists something: the core does not hold what the package says, because something was booked after the load, or the load is wrong.

**Keep a report outside the repository, with its package.** It holds account numbers and balances, and no name. The verb takes no file that exists, none in a working tree of git and none in the folder of an extract or of a package, and makes the file for its owner alone.

| Standard error says | Do |
|---|---|
| `exists`, `does not exist`, or `lies in …` | Name another file. |
| `batch <number>: it was never begun`, or `it was begun and has not ended` | Load the package, to its end. |
| `batch <number>: it was begun with another package` | Name the package that was loaded. |
| `business-date: the core has closed …`, or `is closing …` | It is too late for this core. Reset it, load again, and reconcile before the close. |

## The mock run

`mock-run.sh` takes the legacy bank as the local Fineract holds it and the local bank as it runs, and leaves a loaded core, a folder with the files of every part, and an exit status that says whether the migration reconciliation passed:

```sh
./mock-run.sh ~/mybank-mock-runs/first
```

**It drops everything that the local bank holds, and asks no question.** It only reads the legacy bank, and closes no business date. The bank that it reads and the bank that it resets and loads are the local ones: no argument and no variable names another, and a `Fineract__` variable of your shell is not looked at.

### What it needs

- `dotnet`, `aspire`, `curl`, `jq` and `sha256sum` on the `PATH`.
- The legacy bank, up, quiet, and with a last advance that was asked for the interest ("Before an extract" above). To migrate another one, `rebuild` or `restore` it first: the mock run never does.
- The local bank, running: `dotnet run --project src/AppHost -- --newcore`. Start it with `--reset --newcore` when it had another backend before. The mock run stops both hosts for the reset and starts them again.
- A folder that does not exist yet, or is empty, outside every working tree of git. Each run has a folder of its own. The script deletes nothing and writes over nothing: delete old folders by hand.

It looks for all of this before its first part. When something is missing it writes one line for each lack, exits with `1`, and has changed nothing. It reads the secrets of the local run from the store of the AppHost, and the password of Fineract's user from the store of the legacy tooling, and writes none of them anywhere. The four variables of an extract may be set ("The settings of an extract" above), and then they are used. No other setting is taken from the environment.

### The parts

Both solutions are built first. Then the parts run, one after the other:

| Part | What it does | Writes into the folder |
|---|---|---|
| `report` | The legacy tooling writes the control report. | `control-report.txt` |
| `extract` | The verb `extract`. | `extract/` |
| `profile` | The verb `profile`. | `profile.txt` |
| `package` | The verb `package`, with the batch number `1`. | `package/` |
| `reset` | Stops both hosts, drops the local bank's database and builds it again, and starts both hosts. | |
| `reference-data` | Sets the first business date, the day after that of the package, in fast-forward, and makes the two currencies, the chart, and the products that the package names, each at its rate. | |
| `load` | The verb `load`. | |
| `reconcile` | The verb `reconcile`. | `reconciliation.txt` |

`mock-run.log` in the folder has everything that the parts said, but the control report. After each part comes a line `part <name> <exit status> <seconds>`, and last one of `mock-run passes`, `mock-run fails` and `mock-run stopped <part>`, with the seconds of the whole.

| Exit code | Means |
|---|---|
| `0` | Every part was carried out, and the migration reconciliation passes. |
| `1` | The run was refused before its first part, or a part stopped it, or you did, with Ctrl+C. |
| `2` | The arguments are wrong. Nothing was called. |
| `3` | Every part was carried out, and the migration reconciliation fails. The report says where. |

A control report whose checks differ, and a load that ends with a migration transit account away from zero, do not stop a run: `package` and `reconcile` say what each is worth.

**The same legacy bank gives the same files**, byte for byte, but for the log. `cmp` and `diff -r` show it.

**Keep the folder outside the repository, and hand it to no one.** It holds the name, the tax number and the balance of every customer.

### To begin at a later part

```sh
./mock-run.sh <folder> from=<part>
```

The run begins at that part, with the files of the folder as they lie. The folder has to hold what the parts read, and nothing that they write, but for the log. `from=load` and `from=reconcile` reset nothing and make no reference data: they meet the core as it is. So:

- **to go on with a load that stopped**: `from=load`, with the same folder;
- **to load a package again into a new core**: copy `package/` into a new folder, and `from=reset`;
- **to package an extract again**, after a change to the mapping or to the files: copy `extract/` and `control-report.txt` into a new folder, and `from=package`.

### When a part stops

| Stopped at | Do |
|---|---|
| No part: a list of lacks | Put each right, and run it again. |
| No part: the build | Put the build right. The folder now holds the log: delete it, or name another. |
| `report`, `extract`, `profile`, `package` | The tables above, and [`legacy/README.md`](../../legacy/README.md) for the report. The local bank is as it was. Then begin again in a new folder. |
| `reset` | Both hosts may be stopped, also after Ctrl+C, and the script says so. Put right what the message says, and start the AppHost again. When the message is of a host that did not become healthy, look at its log in the dashboard: after a schema script was added, the hosts that run are of an older build. Then `from=reset`, with the same folder. |
| `reference-data` | The line on standard error has the path of the request and the answer. `setOtherwise` or `openOtherwise` says that the core was not new: `from=reset`. A product that the script does not know needs a row in its table and in the mapping of the MG2 spec. |
| `load` | "When a load does not end" above. Most ways on are `from=load` with the same folder, or `from=reset`. |
| `reconcile` | The table under "The migration reconciliation" above. |

## The parallel run

A reconciliation proves that the bank was transferred. `parallel-run.sh` shows that the new core then pays what the legacy core would have paid. It gives both cores the same business for the same business dates, across one interest payment date, closes each date in both, and compares each account: its state, what is on hold, the interest and the tax of the payment, and its balance.

```sh
./mock-run.sh ~/mybank-mock-runs/first
./parallel-run.sh ~/mybank-mock-runs/first ~/mybank-parallel-runs/first 2027-01-04
```

Its arguments are the folder of the mock run that loaded the local bank, a folder for this run, and the last business date. For the migration bank the word `migration` comes last, as for the legacy tooling:

```sh
./parallel-run.sh ~/mybank-mock-runs/first ~/mybank-parallel-runs/first 2027-01-04 migration
```

**It writes to both banks, and asks no question.** Afterwards the legacy bank holds a month more and is no baseline, and the local bank holds the same month, with the last date closed. The way back is a `restore` or a `rebuild` of the legacy bank ([`legacy/README.md`](../../legacy/README.md)), and then a mock run.

### What it needs

- `dotnet`, `aspire`, `curl`, `jq` and a `date` that takes `-d` on the `PATH`.
- A mock run that passed, **and both banks as it left them**: nothing booked in either since, and no date closed.
- The local bank, running, with the new core as its backend, as for a mock run.
- A last date with which the run has exactly one first day of a month: for a package as at 2026-12-05, any date from 2027-01-01 to 2027-01-31.
- A folder that does not exist yet, or is empty, outside every working tree of git.

It looks for this before its first part, writes one line for each lack, and exits with `1`. It does not ask Fineract anything then. The part `legacy` is refused by a Fineract that is not up or holds another bank, and the part `forward` by a core that holds another batch or another date.

### The parts of a parallel run

| Part | What it does | Writes into the folder |
|---|---|---|
| `plans` | The legacy tooling writes the plan of each date, which is the business of that date. | `plans/` |
| `legacy` | The legacy tooling's `extend` books each date in Fineract and advances it. | |
| `extract` | The verb `extract`, as at the last date. | `extract/` |
| `figures` | The verb `figures` takes from that extract what the legacy bank did to each account. | `legacy-figures.jsonl` |
| `forward` | The verb `forward` books the same plans in the new core, and has `bank-worker` close each date. | |
| `compare` | The verb `compare` sets the two against each other. | `parallel-run.txt` |

`parallel-run.log` has what the parts said, and the lines `part <name> <exit status> <seconds>`, as the log of a mock run.

| Exit code | Means |
|---|---|
| `0` | Every figure of every account is equal, or is explained by an allowed difference rule, and the new core's own books agreed after every close. |
| `1` | The run was refused before its first part, or a part stopped it, or you did, with Ctrl+C. |
| `2` | The arguments are wrong. Nothing was called. |
| `3` | The report was written and a figure is different, or a comparison of the new core's own differed after a close. |

**Keep the folder outside the repository, and hand it to no one.** Its extract holds the name and the tax number of every customer.

### The report

```sh
run=~/mybank-parallel-runs/first
grep -E '^(accounts|steps|rule|figure|result) ' "$run/parallel-run.txt"
grep '^left-out ' "$run/parallel-run.txt"       # each account that is not compared, from which step on
grep '^different ' "$run/parallel-run.txt"      # nothing, when the run passes
```

`accounts` has four counts: taken on, compared, left out, and those that the legacy bank opened during the run, which the new core does not get. `steps` counts the steps of the plans that the new core was asked, and those that it was not. `figure` has, for each of the five figures, how many accounts are equal, explained and different. `rule` has, for each rule, how many accounts it covers, how many of them differ and are explained by it, and the largest amount among those.

The two cores do not pay the same to the cent, and are not meant to. The [MG8 spec](../features/mg8-the-parallel-run.md) has the reason and the margin of each rule:

| Rule | About | Allows |
|---|---|---|
| `AD1` | An account whose history is written anew, by a step behind an interest payment or before the migration. | It is not compared, from that step on. |
| `AD2` | An account that is paid out and closed in the run. | It is not compared after that step. |
| `AD3` | A corporate account, which only the new core pays interest. | What its balance earns at the rate of its product, and the customer's rate of tax on that, each to half a cent. The legacy bank has none of either. |
| `AD4` | A customer with no tax data, whom only the new core taxes at 45%. | 45% of the new core's interest, to half a cent, whatever the legacy bank withheld. |
| `AD5` | Tax that was withheld before the migration, on which Fineract goes on paying interest. | The interest on that tax, for the days of the run. |
| `AD6` | The rounding of interest, on which Fineract goes on paying interest too. | 1.5001 cents about what `AD5` gives, and at most 0.04 of a cent more for an account with two years of postings. |
| `AD7` | The rounding of tax. | One cent about the rate of the difference of interest. |
| `AD8` | An account that nobody used for the dormancy period of its product, which only the new core makes dormant. | That state, and no other. |

**A balance has no rule.** It has to differ by exactly what the interest and the tax differ by.

A line `different` has the account, the figure, the date, the new core's amount, the legacy bank's, the difference that the rules expect, and the margin about it. For a state it has the word that was expected. Such a line is a rule that is missing or a defect. Look for the one rule of each core that gives the difference before you change anything: no margin is widened to make a run pass.

### To go on with a parallel run that stopped

```sh
./parallel-run.sh <mock run> <folder> <last date> from=<part> [migration]
```

The word comes right after the last date. The folder has to hold what the parts read, and nothing that they write, but for the log.

| Stopped at | Do |
|---|---|
| No part: a list of lacks, or the build | Put each right. A build that failed leaves the log in the folder: delete it, or name another folder. |
| `plans` | Most often a wrong input word. Begin again in a new folder. |
| `legacy` | [`legacy/README.md`](../../legacy/README.md), "Carrying a bank on". Then `from=legacy`, with the same folder: it books nothing twice. |
| `extract`, `figures` | "When an extract stops" above. Move what the part left out of the folder, then `from=` that part. |
| `forward` | The table below. Then `from=forward`, with the same folder: it goes on from the core's business date, and books nothing twice. It says first what the core said of its own books after the close before that, and ends with `3` when something differed there. |
| `compare` | "The three verbs of a parallel run" below. Then `from=compare`, with the same folder. |

| Standard error of `forward` says | Do |
|---|---|
| `batch <number>: …` | The core does not hold the package of this mock run, whole. Name the right one, or make a mock run. |
| `business-date: that of the core is …` | The core is not at a date of this run. Make a mock run. |
| `currency …`, `gl-account …` | The settlement account of a currency is not named, or the chart has it otherwise. |
| `<reference> <kind> on <account>: the core refuses it: …` | The two cores do not hold the same account. Something was booked in one of them alone, before the run or during it: begin with both banks anew. If nothing was, it is a defect. |
| `… the core is taking no business, or not at the moment` | A date is closing, or something else holds the account. Run it again. |
| `The close of <date> was asked for, and the date is not closed …` | `bank-worker` closes it. Look at its log in the dashboard. |
| `<date> is closed, and the core has no proof run of that date` | Look at what closed the date, and at `/health` of `bank-worker`. |

To compare again, with the same core and the files of an earlier run, copy `plans/` and `legacy-figures.jsonl` into a new folder and run `from=forward`. Every date is closed, so it books nothing, and the report is the same, byte for byte.

### The three verbs of a parallel run

The script is how they are meant to be run. By hand:

| Verb | Needs | Writes |
|---|---|---|
| `figures <extract> <since> <file>` | No setting. `<since>` is the day that the package is as at, and the extract is as at a later day. It refuses a balance that no money can be, such as one that `corrupt` wrote. | The legacy figures: one line for each account, with its state, its balance, what is on hold, the tax that was withheld up to `<since>`, and the interest and the tax of each date after it. It has no name and no tax number. |
| `forward <package> <plans>` | `ConnectionStrings__Core` and `Bank__TimeZone`, as `load`, and the settlement account of each currency: `Migration__SettlementAccounts__NZD=1010-NZD`, `Migration__SettlementAccounts__USD=1010-USD`. The local bank has to run, in fast-forward. | Nothing but to the core. For each date it says `booked <date> <carried out> <found there> <left out>` and `closed <date> …`, with what the core says of its books, its interest and its tax. |
| `compare <package> <plans> <legacy figures> <file>` | `ConnectionStrings__Core` and `Bank__TimeZone`. Every date of the plans closed in the core, and no more. | The parallel run report. |

## How long it takes

A whole mock run, on the machine MG7 was built on, in seconds. The default bank was run five times, and the migration bank twice:

| | The default bank | The migration bank |
|---|---|---|
| The build, when nothing had changed | 12 to 18 | 22 |
| `report` | 46 to 52 | 127 and 130 |
| `extract` | 43 to 52 | 127 and 128 |
| `profile`, `package` | 1 to 2 each | 1 to 2 each |
| `reset` | 17 to 19 | 17 and 18 |
| `reference-data` | 2 to 3 | 3 |
| `load` | 17 to 18 | 34 and 35 |
| `reconcile` | 6 to 7 | 7 and 8 |
| The whole run | 155 to 165 | 331 and 347 |

Before the build the script looks for what it needs, which takes some ten seconds more: `aspire` is asked for six secrets, one after the other.

A whole parallel run from 2026-12-06 to 2027-01-04, on the machine MG8 was built on, in seconds. Each bank was run once. The machine had other work in the run of the default bank:

| | The default bank | The migration bank |
|---|---|---|
| The build, when nothing had changed | 21 | 13 |
| `plans` | 41 | 48 |
| `legacy` | 750 | 1,656 |
| `extract` | 73 | 173 |
| `figures` | 2 | 2 |
| `forward` | 392 | 375 |
| `compare` | 12 | 18 |
| The whole run | 1,291 | 2,285 |

On the machine MG5 was built on, a load of the migration bank, with 361 customers and 425 accounts, takes 23 to 31 seconds, and its reconciliation 5 to 6. A load takes longer in step with the bank: 8 minutes for 10,000 accounts of 5,000 customers. What larger banks cost is in row 31 of section 7 of the [MG roadmap](../roadmaps/mg-migration.md).

On the machine MG9 was built on, a package takes about half a second for the migration bank, with about 800 records, and less for the default bank.

On the machine MG2 was built on, a data profile takes about half a second: 5,600 records for the migration bank, and 2,192 for the default bank.

An extract, on the machine MG4 was built on, one request after another: 52 seconds for the default bank, with 137 customers and 170 accounts, and 2 minutes 9 seconds for the migration bank, with 388 customers and 473 accounts.
