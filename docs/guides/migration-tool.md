---
title: The migration tool
status: note
language: en
created: 2026-12-30
updated: 2026-12-31
related:
  - docs/guides/build-and-test.md
  - docs/guides/host-configuration.md
  - docs/roadmaps/mg-migration.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
---

# The migration tool

How to run the migration tool, the command that moves a bank from the legacy core to the new core. So far it has two verbs. `extract` reads the legacy bank whole and writes what it read into a folder of files. `profile` reads such a folder and writes down what is in it. The later steps of a migration come with the later items of the [MG roadmap](../roadmaps/mg-migration.md).

It is a command that runs and exits, and no host. From the repository root:

```sh
dotnet run --project src/Migration -- extract <folder>
dotnet run --project src/Migration -- profile <extract> <file>
```

| Exit code | Means |
|---|---|
| `0` | The verb was carried out. |
| `1` | It was refused, or it failed. Standard error says why. No file was written, unless `extract` stopped while it was writing (see below). |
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

**A data profile holds no name and no tax number. Keep it outside the repository all the same.** It holds balances beside account numbers. The verb takes no file in a working tree of git and none in the folder of an extract, and makes the file for its owner alone.

| Standard error says | Do |
|---|---|
| `exists`, or `the folder … does not exist` | Name a new file in a folder that is there. |
| `lies in a working tree of git`, or `lies in the folder of an extract` | Put the file somewhere else. |
| `extract.json: … is not an extract` | The first argument is not the folder of an extract, or `extract` stopped while it wrote it. Delete that folder and extract again. |
| `it is not of the form 1` | The extract was made by another version of the tool. Extract again. |
| `it has … bytes`, or `its SHA-256 is not the one that the manifest gives` | The file was changed after the extract was made. Extract again. |
| `<file>, line <number>: …` | The file agrees with the manifest, and the line is no record of its table, or names something that the extract does not have: someone changed both the file and the manifest. The message does not hold the text of the line. |

## How long it takes

On the machine MG2 was built on, a data profile takes about half a second: 5,600 records for the migration bank, and 2,192 for the default bank.

An extract, on the machine MG4 was built on, one request after another: 52 seconds for the default bank, with 137 customers and 170 accounts, and 2 minutes 9 seconds for the migration bank, with 388 customers and 473 accounts.
