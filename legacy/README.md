# The legacy tooling

The legacy tooling runs and fills the legacy core, [Apache Fineract](https://fineract.apache.org/), on a developer's machine. Fineract is someone else's system: it runs from its pinned official image and is not forked or patched. The tooling reaches it from outside, through its API.

The tooling is not part of the bank. It has its own solution (`MyBank.Legacy.slnx`), its own build files and its own tests, and it shares nothing with the projects under `src/` and `tests/`: no reference leads into this folder or out of it. After cutover this folder is deleted, and nothing else changes.

Its design is in [`docs/roadmaps/lg-legacy-bank.md`](../docs/roadmaps/lg-legacy-bank.md) and, for what is here now, [`docs/features/lg1-fineract-running-locally.md`](../docs/features/lg1-fineract-running-locally.md) and [`docs/features/lg2-reference-data.md`](../docs/features/lg2-reference-data.md), [`docs/features/lg3-the-generator.md`](../docs/features/lg3-the-generator.md), [`docs/features/lg4-advancing-the-business-date.md`](../docs/features/lg4-advancing-the-business-date.md), [`docs/features/lg5-control-reports.md`](../docs/features/lg5-control-reports.md), [`docs/features/lg6-verifying-fineracts-behaviour.md`](../docs/features/lg6-verifying-fineracts-behaviour.md), [`docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md`](../docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md) and, for the word `calculate-interest`, [`docs/features/mg4-the-extract.md`](../docs/features/mg4-the-extract.md).

## What the machine needs

- The .NET SDK that the root [`global.json`](../global.json) names.
- Docker with Compose (`docker compose`).
- Memory: on an empty Fineract, Fineract was seen to use about 1.2 GB and its PostgreSQL about 0.1 GB. Their containers are limited to 2 GiB and 1 GiB.

## The command

Run from the repository root:

```sh
dotnet run --project legacy/src/Tooling -- start
dotnet run --project legacy/src/Tooling -- stop
dotnet run --project legacy/src/Tooling -- remove
dotnet run --project legacy/src/Tooling -- load
dotnet run --project legacy/src/Tooling -- plan <business date> [words]
dotnet run --project legacy/src/Tooling -- dirt <business date> [words]
dotnet run --project legacy/src/Tooling -- book [words]
dotnet run --project legacy/src/Tooling -- open [words]
dotnet run --project legacy/src/Tooling -- advance <business date> [calculate-interest]
dotnet run --project legacy/src/Tooling -- rebuild [words]
dotnet run --project legacy/src/Tooling -- extend last=<business date> [words]
dotnet run --project legacy/src/Tooling -- corrupt [words]
dotnet run --project legacy/src/Tooling -- report
dotnet run --project legacy/src/Tooling -- backup <folder>
dotnet run --project legacy/src/Tooling -- restore <folder>
```

| Verb | What it does |
|---|---|
| `start` | Makes the local passwords if there are none, starts the database server and creates Fineract's two databases if they are missing, starts Fineract and waits until it is ready, and replaces the passwords Fineract's image starts with. Its last line is the address of the API. Run on a Fineract that is already up, it changes nothing and says so. |
| `stop` | Stops both containers. The data and the passwords stay. The containers stay stopped, also after a restart of Docker, until the next `start`. |
| `remove` | Removes both containers, their network and the volume `mybank-fineract-db-data`: the legacy bank is gone. It asks no question. The passwords stay, so the next `start` builds an empty Fineract with the same ones. |
| `load` | Loads the reference data into the Fineract that `start` brought up (see below). Run on a Fineract that has it, it changes nothing and says so. |
| `plan <business date>` | Writes the plan of that business date (`yyyy-MM-dd`), one line for each step. It asks nothing of Docker or Fineract (see below). |
| `dirt <business date>` | Writes the dirty data list as at that business date: what was made, kind by kind. It asks nothing of Docker or Fineract (see "The migration bank" below). |
| `book` | Carries out the plan of the business date Fineract has, after `open`. Run again, it books nothing twice, and says that nothing was changed (see below). |
| `open` | Switches off every job of Fineract that is on, and sets the first business date of the bank, 2026-11-01, on a Fineract that has none, after `load`. Run again, it changes nothing and says so (see below). |
| `advance <business date>` | Ends that business date (`yyyy-MM-dd`), which must be the one Fineract has: posts the interest that is due, runs the job `ACC_RBAL`, and moves Fineract's business date on by one day. With the word `calculate-interest` it also has Fineract work out the interest of every active account (see below). |
| `rebuild` | Builds the baseline from nothing: `remove`, `start`, `load`, `open`, and then `book` and `advance` for each business date from 2026-11-01 to 2026-12-05, and for a bank with dirty data `corrupt`. It asks no question before it removes the bank that is there, whichever bank that is (see below). |
| `extend last=<business date>` | Carries the bank on, from the business date that Fineract has to the one it is told: `book` and `advance` for each, the last with `calculate-interest`. For a bank with dirty data it first has Fineract put the impossible states right. **It ends a baseline** (see "Carrying a bank on" below). |
| `corrupt` | Writes the impossible states of a bank with dirty data into Fineract's database. It is the last write to a bank (see "The migration bank" below). |
| `report` | Writes the control report of the business date Fineract closed last to standard output, and writes nothing to Fineract (see below). |
| `backup <folder>` | Dumps both of Fineract's databases into a new or empty folder outside the repository, with a manifest. Fineract keeps running. |
| `restore <folder>` | Checks a backup, then puts both databases back from it, in place of what they hold, and starts Fineract again. |

The command exits with `0` when it did what was asked, `1` when it failed or was refused, and `2` when the arguments are wrong. `report` alone exits with `3`: the report was made, and one of its checks differs. The command writes a line for each thing it did, and why it stopped. `plan`, `dirt` and `report` write their text and nothing else.

**Input words** say which bank a verb plans, books, opens, rebuilds, carries on or corrupts. With no word that is the **default bank**. The word `migration` names the **migration bank** (see below). Any other bank is named by its values, in any order, and a value that is not named is the default bank's:

| Word | What it gives | Default bank | Migration bank |
|---|---|---|---|
| `seed=<n>` | The seed that everything is drawn from. | `1` | `1` |
| `first=<yyyy-MM-dd>` | The first business date. | `2026-11-01` | `2026-11-01` |
| `customers=<n>` | The ordinary customers on the first business date. | `100` | `300` |
| `dirty=yes` or `dirty=no` | Whether the bank has dirty data. | `no` | `yes` |

`rebuild` takes `last=<yyyy-MM-dd>` besides: the last business date it books, the 34th day after the first when it is not given. `extend` needs the same word. `advance` and `report` take no word: they work with whatever bank Fineract holds. Fineract does not say which words a bank was built with, so give every verb the same ones: `book` and `corrupt` refuse a Fineract that holds another bank.

A first `start` takes about two minutes, most of it Fineract building its tables. A `start` after `stop` takes about 80 seconds. A `start` on a Fineract that is already up takes a few seconds.

Let the first `start` finish, until its last line is the address of the API. If Fineract is stopped while it builds its tables (by `stop`, a restart of Docker or of the machine), it is left with half its tables and a lock it never releases, and it does not become ready again: its log (`docker logs mybank-fineract`) repeats `Waiting for changelog lock`. Run `remove` and then `start`.

While both containers run, Docker brings them back after a restart of Docker or of the machine, without the tooling. `start` is also the command that waits until Fineract is ready again.

The compose file, [`compose.yaml`](compose.yaml), is started by the tooling and by nothing else. Started by hand, Compose refuses: it needs two values that only the tooling hands it.

## Beside the bank

The bank can run with this Fineract as its backend: `dotnet run --project src/AppHost -- --fineract`, which [`docs/guides/local-run.md`](../docs/guides/local-run.md) describes. For as long as no client sends the bank a payment instruction, the bank only reads it, and a baseline stays the baseline. From the first accepted instruction on the bank has written to it, and that legacy bank is no longer the baseline. Nothing in the tooling enforces this table:

| Verb | While the bank only reads | Once the bank has written |
|---|---|---|
| `start`, `stop` | As ever. While Fineract is stopped the bank takes nothing in, and no feed stops for it. | The same. |
| `advance` | As ever. The bank reports the new business date. | The same. It is the one way the business dates of that legacy bank end. |
| `book` | As ever. The bank takes the generator's business in like any other. | Never. The generator plans a withdrawal against the balance its own plan gives, and the bank has moved money the plan does not know. |
| `report`, and the live checks | As ever. The report of a baseline is the baseline's. | They are not the baseline's any more. |
| The behaviour checks | They write, and leave a bank that is not the baseline. | The same. |
| `rebuild`, `restore`, `remove` | Reset the bank's database afterwards, by starting the AppHost with `--reset`: it holds ids of the Fineract that is gone. | The same. |
| `backup` | As ever. | As ever. It is a backup of that bank, and not of the baseline. |

A booking of the bank is a withdrawal or a deposit whose external id begins with `MB-`. The generator's begin with `GEN-`. Fineract's search shows them, here the newest transactions of one account first:

```sh
curl -s -u "mifos:$(jq -r .api "${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json")" \
  -H 'Fineract-Platform-TenantId: default' \
  'http://127.0.0.1:14480/fineract-provider/api/v1/savingsaccounts/external-id/99-0001-0000002-000/transactions/search?offset=0&limit=20&orderBy=id&sortOrder=DESC' \
  | jq '.content[] | {id, type: .transactionType.value, amount, date, externalId, reversed}'
```

The bank's own legacy-bank checks write too when `MYBANK_TEST_FINERACT_WRITES` holds `yes`: they book on `99-0001-0000002-000`, under references of their own that no bank knows, and leave the account's balance as it was. Run them with no bank running beside this Fineract. After them, as after a bank that has paid, the legacy bank is not the baseline. The way back is `restore` from a backup of the baseline, or `rebuild`, and then a reset of the bank's database, by starting the AppHost with `--reset`.

## Fineract

| What | Address |
|---|---|
| The API | <http://127.0.0.1:14480/fineract-provider/api/v1> |
| Its description | <http://127.0.0.1:14480/fineract-provider/fineract.json> |
| The Swagger UI | <http://127.0.0.1:14480/fineract-provider/swagger-ui/index.html> |
| The health route | <http://127.0.0.1:14480/fineract-provider/actuator/health> |

Port `14480` is on the loopback interface only, over plain HTTP. A request to the API carries the header `Fineract-Platform-TenantId: default` and HTTP basic authentication as the user `mifos`:

```sh
curl -u "mifos:$(jq -r .api "${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json")" \
  -H 'Fineract-Platform-TenantId: default' \
  http://127.0.0.1:14480/fineract-provider/api/v1/offices
```

The tenant's time zone is `Pacific/Auckland`. Fineract's database server publishes no port.

## Reference data

`load` comes after `start`. It reads what Fineract holds first, and then creates only what is missing, one request for each piece: it switches on the setting `enable-business-date` (it sets no business date), selects the currencies NZD and USD, and creates the chart of accounts, withholding tax and the four products. Last it adds the type `IRD number` to Fineract's types of client identifier. On an empty Fineract it writes 27 lines, one for each piece, in a few seconds. It never changes a piece that exists: when Fineract holds one that differs from the rules, or a setting the bank relies on is not as the image brings it, `load` writes nothing, reports every difference, and exits with `1`. The way on is `remove`, `start` and `load`. If `load` stops half way, run it again: it finds what it made and goes on with the rest.

The reference data is written once, in [`src/Tooling/ReferenceData/ReferenceData.cs`](src/Tooling/ReferenceData/ReferenceData.cs):

- Four products, all with cash accounting, two decimal places, interest worked out on the daily balance over 365 days and posted monthly, and no fee, overdraft or minimum balance: `SNZD` and `SUSD`, the savings accounts of ordinary customers, at 3.65% and 1.825% a year, which withhold tax at 17.5%; `CNZD` and `CUSD`, the corporate accounts, which pay no interest and withhold no tax.
- The chart of accounts: Settlement (1010), Customer deposits (2010), Withholding tax payable (2030) and Interest expense (5010), with a "Not used" account of each type (1900, 2900, 4900, 5900) for the mappings Fineract asks for and the bank does not use. Each currency has its own eight, as `2010-NZD` and `2010-USD`: a GL account in Fineract has no currency of its own, and one that took entries in two currencies would have a balance that means nothing.

## Account numbers

An account number of the legacy bank is written `99-0001-AAAAAAA-SSS`: the bank number `99`, the one branch `0001`, a base of seven digits whose last is a check digit, and a suffix of three. `AccountNumber`, in [`src/Tooling/Accounts/AccountNumber.cs`](src/Tooling/Accounts/AccountNumber.cs), reads and makes them. In Fineract the account number is the savings account's external id, and an account is found by it: `GET /savingsaccounts/external-id/99-0001-0000002-000`. Fineract's own `accountNo` is not used.

## The generator

The generator gives the legacy bank its customers, its accounts and its daily business. It makes them from an input, a seed, a first business date, a number of customers and whether the bank has dirty data, as a plan for each business date, without Fineract; `book` then carries out a plan through Fineract's API. The same input gives the same text for the plan of every business date, on every machine: so Fineract holds the same customer numbers, account numbers, references and amounts after every build. Fineract's own ids are not the same from one build to the next. Everything the plan uses is drawn from the seed by SHA-256; no clock and no random number generator is read.

With no input word the command plans and books the **default bank**: the seed `1`, the first business date `2026-11-01`, 100 ordinary customers on it, and no dirty data. It and the migration bank are each written once, in [`src/Tooling/Generator/BankInput.cs`](src/Tooling/Generator/BankInput.cs).

- **Customers.** Each has a customer number, `C000001` on, which is its external id in Fineract: `GET /clients/external-id/C000004`. An ordinary customer is a person, on the savings products; one in five has a USD account beside the NZD one; one account in ten is never used, and is closed 7 to 27 business dates after it is opened. From 0 to 2 customers are opened on each later business date.
- **Tax numbers.** Every customer has one: an IRD number that passes Inland Revenue's check, drawn for the customer. Fineract holds it as a client identifier of the type `IRD number`: `GET /clients/{Fineract's id}/identifiers`. The numbers are made up, but have the form of real ones.
- **Corporate customers.** Every bank has the same three, opened on the first business date, each with an account on `CNZD` and one on `CUSD`, whose numbers never change:

  | Customer | Name | NZD, on `CNZD` | USD, on `CUSD` |
  |---|---|---|---|
  | `C000001` | `Demo Corporate 1 Limited` | `99-0001-0000002-000` | `99-0001-0000002-001` |
  | `C000002` | `Demo Corporate 2 Limited` | `99-0001-0000010-000` | `99-0001-0000010-001` |
  | `C000003` | `Demo Corporate 3 Limited` | `99-0001-0000029-000` | `99-0001-0000029-001` |

- **Business.** Deposits, withdrawals, holds and the releases of holds, and the closing of unused accounts, all dated the business date. No transfer, no fee, no reversal, and nothing back-dated. No withdrawal or hold is greater than what the plan has put on the account.
- **References.** Each step has a generator reference, `GEN-<yyyyMMdd>-<nnnnn>`, its number in the plan of its date. A transaction carries it into Fineract as its external id, and is found by it.

`plan 2026-11-01` writes the plan of the first business date, 431 lines: 103 customers, 108 accounts and their business, and 103 tax numbers. A later business date has from 23 to 63 steps, about 45 on average over six weeks.

`book` comes after `open`, and books the business date Fineract has: it never sets or moves one. `open` sets the first, and `advance` moves it on (see "The business date" below).

Before it sends anything for a step, `book` looks whether Fineract holds it, and sends nothing for a step it holds; its requests go one at a time, in the order of the plan. It writes the line of each step it carried out.

- **It refuses, and writes nothing,** when Fineract has no business date, when the business date is before 2026-11-01, when a product or the type of a tax number is missing (`load` comes first), when the payment type `Money Transfer` that the image brings is missing, and when the business date before was not booked: business dates are booked one after the other.
- **It stops** at the first request Fineract refuses or does not answer, and names the step. What it booked stays: run `book` again, and it goes on from there.
- **It refuses a Fineract that holds something other than the plan,** at the first step that differs, and names the step, the field, what the plan gives and what Fineract holds. It never changes, undoes or reverses what Fineract holds. The bank is rebuilt, not kept: `remove`, `start`, `load`, and the business dates again.

On the machine LG3 was built on, every request to Fineract's API took 110 to 190 milliseconds (its health route, which needs no credential, 12), so `book` took 2 minutes 14 seconds for the first business date, and 8 to 12 seconds for a later one of 23 to 34 steps. A second `book` of the first business date, which only reads, took 46 seconds.

## The business date

Fineract's business date is moved by the tooling and by nothing else, one day at a time and never back. Nothing moves it by itself: a Fineract that is left alone stays on its business date.

The order is `start`, `load`, `open`, and then, for each business date, `book` and `advance <that date>`. `rebuild` does all of it in that order.

**`open`** comes after `load`, and once. It switches off every job of Fineract that is on, whatever its name: on a new Fineract, 31 of its 41 jobs. Then, on a Fineract that has no business date, it sets the first one, 2026-11-01. It never changes a business date Fineract has. It refuses, and writes nothing, when the setting `enable-business-date` is off (`load` comes first), when Fineract's business date is before 2026-11-01, and when Fineract has no business date but holds a customer. If it stops half way, run it again: it goes on with the rest.

**Every job is off, and the scheduler is left running.** Fineract's scheduler starts the jobs that are on at midnight by the system time. Stopping the scheduler does not last: Fineract starts it again when its container starts, and Docker starts the container without the tooling after a restart. A job that is off stays off through a restart, and a scheduler with no job on starts nothing. Until `open` has run, the jobs are on. An advance refuses a Fineract in which a job was switched on again.

**`advance <business date>`** ends the business date Fineract has, and names it, so that an advance run twice never ends a second date:

1. It reads Fineract's business date and its jobs. When the business date is the day after the one named, the date was advanced already: it changes nothing and says so. It refuses, and writes nothing, when Fineract has no business date (`open` comes first), when its business date is not the one named, when a job is on, and when `ACC_RBAL` is missing or running.
2. On the first day of a month, it asks Fineract to post interest (`postInterest`) on every account that is active and was activated before that date. Fineract works out the interest of the month before, dates it that day, and withholds the tax. On any other date no interest is due, and none is posted.
3. With the word `calculate-interest` after the date, it asks Fineract to work out the interest earned so far (`calculateInterest`) of every active account. Fineract then holds that figure as at the date being ended, for each. Nothing is posted and no balance changes. Without the word this part is left out.
4. It starts the one job the bank uses, `ACC_RBAL` ("Update Accounting Running Balances"), which gives each journal entry the balance of its GL account after it, and waits until its run has ended, for at most two minutes. A run that did not end as a success stops the advance.
5. Last, it moves Fineract's business date to the next day. Fineract moves its close-of-business date with it.

An advance does not read the plan and does not look whether the date was booked: `book` that date first. An advance that stopped, for any reason, is run again with the same date. Every part of it is safe to send again: a second `postInterest` posts nothing, a second `calculateInterest` leaves the figure as it is, a second run of the job finds nothing to work out, and once the date has moved, the advance finds that out and changes nothing.

**Before a migration reads the bank**, its last advance has to be one with `calculate-interest`. The extract of [the migration tool](../docs/guides/migration-tool.md) takes each account's interest earned and not yet posted as Fineract holds it, and is refused when the figure of an active account is not as at the date that was closed last. It cannot be asked for afterwards: once the date has moved, Fineract would count the open date too. The last advance of `rebuild` is made with the word, so a baseline can be extracted. A bank that goes on after its baseline needs it again: `advance <business date> calculate-interest` for the last date before the extract. So does a bank that was built before `rebuild` did this, on 2026-12-30: rebuild it.

**Closed.** Fineract has closed a business date when an advance of it has ended, which shows as a later business date. `GET /businessdate` gives the latest closed date as its `COB_DATE`. On a closed date, the interest that was due is posted, every journal entry has its running balance, and the tooling books nothing more. Fineract itself has no closing and takes writes on a closed date. "Closed" is a promise of the tooling, not a lock of Fineract.

**`rebuild`** removes the legacy bank that is there, without asking, and builds the **baseline**: the 35 business dates of the stretch, from 2026-11-01 to 2026-12-05, booked and closed. The stretch crosses one month end, so the advance of 2026-12-01 posts the interest of November. The advance of the last date is made with `calculate-interest`, and the others without. The baseline ends with Fineract's business date at 2026-12-06, with nothing booked on it. Its last line names the first and the last business date of the stretch and the business date Fineract then has. When an operation fails, `rebuild` stops there and names it and, for `book` or `advance`, the date. What it built is not the baseline: run `rebuild` again, which starts from nothing.

Two rebuilds give the same bank: the same customer numbers, account numbers, references and amounts, and the same interest and tax on each account, with the same dates. Fineract's own ids differ, and so do the times Fineract keeps of a job's run.

On the machine LG4 was built on, a `rebuild` took 13 minutes 32 seconds:

| Part | Time |
|---|---|
| `remove`, and a first `start` | 2 minutes 14 seconds |
| `load` | 8 seconds |
| `open`, which switched off 31 jobs | 7 seconds |
| Booking the first business date, 328 steps | 2 minutes 11 seconds |
| Booking a later business date, 23 to 59 steps | 8 to 19 seconds, 14 on average over 34 dates |
| An advance with no interest due | under a second |
| The advance of 2026-11-01, which reads the accounts and posts nothing | 2 seconds |
| The advance of 2026-12-01, with the interest of 152 accounts | 30 seconds |

Since every customer has a tax number, the first business date has 431 steps and took 2 minutes 41 seconds, and a whole `rebuild` 14 minutes 36 seconds. Two other Fineracts were at work on the machine then. Since the last advance asks for the interest of every active account, that advance takes 30 seconds, and a whole `rebuild` took 15 minutes 16 seconds.

## The migration bank

`migration` names the bank that a mock run migrates: 300 ordinary customers on the first business date, and **dirty data**, records that the new core would not have produced. `rebuild migration` builds it. It removes the bank that is there first, the default bank's baseline too, so back that up if you want it back.

Thirteen of the fifteen kinds are booked through Fineract's API, like any business. The last two, the **impossible states**, are balances that Fineract's API never makes:

| Kind | What it is | As at 2026-12-05 |
|---|---|---|
| `rate-changed` | An account on `SNZD` opened before 2026-11-16, when the product's rate went from 3.65% to 4.38%. It keeps the old rate for all its days. | 335 |
| `long-unused` | An account opened, with its customer and its one deposit, 300 to 600 days before the first business date, and never used since. | 7 |
| `closed-with-interest` | An account paid out and closed with interest that was never posted. | 3 |
| `closed-with-balance` | An account paid out and closed, and posted its interest afterwards: closed, with money on it that nobody can take out. | 4 |
| `blocked` | An account that Fineract blocks for all, for debits or for credits. | 14 |
| `never-activated` | An account that was applied for and never approved. | 2 |
| `undone` | An account with a deposit or a withdrawal that was undone. | 17 |
| `back-dated` | An account with a transaction booked on a later business date than its own. | 22 |
| `same-person` | A customer number of a person who has another: the same names, with the same tax number spelled otherwise, or the names in capital letters and no tax number. | 7 |
| `no-tax-number` | A customer with no tax number. | 28 |
| `tax-number-fails` | A customer whose tax number fails Inland Revenue's check. | 15 |
| `tax-number-spelled` | A customer whose tax number is spelled with hyphens: `49-091-850`. | 27 |
| `tax-number-text` | A customer whose tax number is a text: `applied for C000123`. | 14 |
| `below-zero` | An impossible state: a balance below zero, on a product with no overdraft. | 2 |
| `fraction` | An impossible state: a balance with a fraction of a cent, such as 4919.204. | 7 |

**`dirt 2026-12-05 migration`** lists every record, one line each: the kind, the customer number or the account number, and what else says it, such as the date of a closing. It is worked out from the input and is for the tooling's own checks and for you, when you look for an account of one kind. The migration tool is never given it: it has to find the dirty data in what Fineract holds.

**`corrupt migration`** writes the two impossible states into Fineract's database, with `psql` in the database's container: one column, `account_balance_derived`, of one table. It is the one thing in the repository that writes to that database. `rebuild migration` does it last. Run again, it writes only what is no longer there, and says so when nothing was changed.

**It is the last write to a bank.** Fineract serves a written balance as it is, and an advance with no interest due leaves it. But Fineract works an account's balance out again from its transactions whenever it books money on the account or works out its interest: a deposit, a withdrawal, `postInterest` and `calculateInterest` each put a written balance right, without a word. So does an advance of the first day of a month, and one with `calculate-interest`: `rebuild` makes its last advance before `corrupt`, and to extract the migration bank with its impossible states, extract it as `rebuild` or `restore` left it.

A bank with dirty data shows in three places of the tooling. `load` refuses it once the rate of `SNZD` has changed, which its plan does on 2026-11-16. `report` exits with `3`, because `deposits` and `movements` differ by what `corrupt` wrote. And the live checks are told by a variable which bank they meet (see "Tests").

On the machine LG4 was built on, a `rebuild migration` took 31 minutes 18 seconds, with other work on the machine:

| Part | Time |
|---|---|
| `remove`, and a first `start` | 2 minutes 20 seconds |
| Booking the first business date, 1,196 steps | 7 minutes 21 seconds |
| Booking a later business date, 73 to 132 steps | 25 to 46 seconds, 34 on average over 34 dates |
| The advance of 2026-12-01, with the interest of 410 accounts | 1 minute 1 second |
| The advance of 2026-12-05, which asks for the interest of 425 active accounts, since 2026-12-30 | 1 minute 17 seconds |
| `corrupt`, which reads one account for each impossible state and writes nine | 5 seconds |

A whole `rebuild migration` with that last advance took 33 minutes 9 seconds, with other work on the machine. A control report of it took about 2 minutes, for 388 customers and 473 accounts.

## Carrying a bank on

`extend` is `rebuild` without its beginning, for a bank that exists. It is how the legacy bank gets the business of a [parallel run](../docs/guides/migration-tool.md):

```sh
dotnet run --project legacy/src/Tooling -- extend last=2027-01-04 migration
```

It reads the business date that Fineract has, and books and advances each date from there to the last one. The last advance asks for the interest of every active account, so that an extract can be made as at that date. Give it the same input words as the verb that built the bank.

For a bank with dirty data it first sends `calculateInterest` to each account whose balance `corrupt` may have written. Fineract then works the balance out again from the account's transactions. It has to: Fineract refuses a hold on a balance below zero, and a booking stops at a refusal.

When an operation fails or is refused, `extend` stops, and says which one it was and of which business date. What it booked and advanced stays. Put the reason right and run the same command again: it books nothing twice, and goes on.

On the machine MG8 was built on, thirty dates, from 2026-12-06 to 2027-01-04, took 27 minutes 36 seconds with the migration bank and 12 minutes 30 seconds with the default bank.

**Afterwards the bank is no baseline.** It holds the business of the dates, its impossible states are gone, and its control report is another. The way back is `restore` from a backup of the baseline, or `rebuild`.

## The control report

The control report counts the legacy bank from its own books. `report` reads Fineract through its API, with nothing but `GET`s, and writes one text in a fixed form to standard output: what Fineract holds as at the business date it closed last, as counts, sums and a trial balance, with four checks that these agree with each other. It writes nothing to Fineract, starts nothing and makes no password: `start` comes first. The shell keeps the text as a file:

```sh
dotnet run --project legacy/src/Tooling -- report > ~/mybank-reports/baseline.txt
```

It is what "the same bank" means for two builds: the same text, byte for byte. Keep a report outside the repository, as a backup is kept.

**It is made of a quiet Fineract**: after an advance, and before anything is booked on the next business date. Fineract says most of what it holds of an account (its state, its balance, its amount on hold) as it stands now, and not as at a date. So `report` refuses a Fineract that holds anything dated after the close-of-business date: a journal entry, a customer or an account with a later date in its timeline, or a transaction. It names what it found, exits with `1`, and writes nothing to standard output. It refuses a Fineract that has closed no business date too: `open` comes first. After `open`, and before the first advance, it is the report of an empty bank, as at 2026-10-31.

The lines come in this order, and the lines of one kind in the ordinal order of their text. A date is `yyyy-MM-dd`, and an amount has two decimal places, a point and no sign for thousands. An amount that Fineract holds with more decimal places is written with them: `4919.204`.

| Line | Fields | When |
|---|---|---|
| `control-report` | The number of the form, `2`. | Always. |
| `as-at` | The business date Fineract closed last. | Always. |
| `customers` | Legal form (`person`, `entity` or `none`), state, count. | For each that occurs. |
| `customer-numbers` | Count, SHA-256 of the customer numbers. | Always. |
| `tax-numbers` | Count of the customers that have a tax number, whatever its text. | Always. |
| `accounts` | Product, currency, state, count. | For each that occurs. |
| `blocked` | What is blocked (`block`, `blockDebit`, `blockCredit`), count of accounts. | For each that occurs. |
| `account-numbers` | Count, SHA-256 of the account numbers. | Always. |
| `transactions` | Business date, kind, count of the transactions that are not reversed. | For each that occurs. |
| `reversed` | Business date, kind, count of the reversed ones. | For each that occurs. |
| `sum` | Currency, kind, count, amount. | For each that occurs. |
| `balances` | Currency, count of accounts, sum of their balances. | Always, each currency. |
| `on-hold` | Currency, count of accounts with an amount on hold, sum of those amounts. | Always, each currency. |
| `interest-not-posted` | Currency, sum of the interest earned and not yet posted. | Always, each currency. |
| `interest-as-at` | Currency, a date or `none`, count of accounts, amount. | For each that occurs. |
| `gl` | `glCode`, `debit` or `credit`, the figure of Fineract's report `Trial Balance Table`. | Always, the sixteen GL accounts. |
| `trial-balance` | Currency, sum of the debit figures, sum of the credit figures. | Always, each currency. |
| `check` | Currency, name, `agrees` or `differs`; and after `differs` the two figures, or for `running-balances` the GL accounts. | Always, four for each currency. |

A kind is Fineract's name for a transaction: `deposit`, `withdrawal`, `onHold` and `release` (a hold and its release, which move no money), `interestPosting` and `withholdTax`. The SHA-256 of the numbers is that of the external ids, each followed by a line feed, in ordinal order: two reports with the same line compare the number of every customer or every account. The report holds no id of Fineract's, no name, and no time.

**The four checks**, for each currency:

| Check | Agrees when |
|---|---|
| `trial-balance` | The debit figures of the currency's eight GL accounts add up to their credit figures. |
| `deposits` | The accounts' balances add up to the figure of `2010-<CUR>`, Customer deposits: the subledger agrees with the GL. |
| `running-balances` | The running balance that `ACC_RBAL` gave the latest journal entry of each GL account, by date, equals its figure, or the account has no entry and the figure zero. |
| `movements` | The credits less the debits of the transactions that move money add up to the accounts' balances. |

A check that differs does not stop the report: the whole text is written, with `differs` and what was compared in the line of that check, standard error gets one line for each, and `report` exits with `3`. Look into the bank before anything is taken from such a report: `running-balances` usually means that the last date was not advanced, and the others that Fineract does not agree with itself. In the migration bank `deposits` and `movements` differ on purpose.

**Interest earned and not yet posted** is not one figure as at one date. Fineract works it out for an account when money moves on it (a deposit, a withdrawal or a posting of interest), up to that business date, and keeps it with that date; not when a business date ends, and not for a hold or a release. So the figures of two accounts are as at two dates, and their sum is as at none. `interest-not-posted` gives what Fineract holds, and the lines `interest-as-at` say as at which dates: for each, the accounts and the sum of their figures, and `none` for those that have no date. The report works out no interest itself. Right after an advance that posted interest, and before the next booking, every account with a balance is as at that one date. So is every active account that has earned after an advance with `calculate-interest`, as in a baseline: there the only other dates are those of closed accounts, which keep the date that they had.

**Two reports are compared** as two files: `cmp` says whether they are the same, and `diff` which lines are not. Two rebuilds give the same report, and so does a `restore` of a backup of the baseline.

On the machine LG5 was built on, a report of the baseline took 31 seconds, one request for each of its 170 accounts and 23 others. Its time grows with the number of accounts.

## The local passwords

The password store is `~/.config/mybank-legacy/passwords.json` (`$XDG_CONFIG_HOME/mybank-legacy/passwords.json` when that is set), outside the repository, and only its owner can read it. It holds two passwords, made at random by the first `start`:

- `database`: the password of the database role `fineract`;
- `api`: the password of Fineract's user `mifos`.

To read one: `jq -r .api "${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json"`.

Fineract's image starts with passwords that everyone knows. The first `start` gives `mifos` the store's `api` password, and every other user a password made at random and kept nowhere.

If the store is lost, Fineract's data no longer fit it. `start` then makes a new store, and Fineract cannot sign in to its database with the new password: it does not become ready, and `start` fails after 600 seconds and points to `docker logs mybank-fineract`. Run `remove` and then `start`: that builds an empty Fineract with a new store.

## Backups

A backup is a folder with one dump of each of Fineract's databases (`fineract_tenants.dump`, `fineract_default.dump`) and a manifest, `backup.json`, which holds the images it was made with and the size and SHA-256 of each dump. A folder with no manifest is not a backup.

A backup holds every row of the legacy bank, the hashes of Fineract's users' passwords, and the database password in the form in which Fineract keeps it. Keep it as you keep a password: outside the repository (`backup` refuses a folder inside it), and handed to no one. It is restored on the same two images, and with the same password store, that it was made with.

`restore` checks the folder whole before it changes anything, and reports every problem it finds. If a load fails half way, the databases are not a bank: run `restore` again, or `remove`.

## Tests

```sh
cd legacy
dotnet test
```

No test needs Docker or Fineract: the client and the command are tested against canned responses and a stand-in for Docker. CI runs these in the job `build-and-test`.

The live checks run against a real Fineract, and only when `MYBANK_LEGACY_TEST_FINERACT` names the address it listens at. Without it they are reported as skipped. They write nothing to Fineract. They are of the default bank, but for those of LG1, which hold for every bank. For the migration bank, see below. Those of the reference data expect a Fineract that `load` has loaded, and those of the business date one that `rebuild` built. Those of the generator expect one in which `book` has booked every business date up to the one Fineract has. The baseline leaves its business date unbooked, so they pass only after a `book`. Those of the control report expect a quiet Fineract, such as the baseline, and so they do not pass after that `book`. When Fineract is the baseline, one of them compares the SHA-256 of its report with the one it holds. So the live checks are run twice, from the repository root:

```sh
dotnet run --project legacy/src/Tooling -- rebuild
MYBANK_LEGACY_TEST_FINERACT=http://127.0.0.1:14480 dotnet test legacy --filter 'FullyQualifiedName!~GeneratorLiveChecks'
dotnet run --project legacy/src/Tooling -- book
MYBANK_LEGACY_TEST_FINERACT=http://127.0.0.1:14480 dotnet test legacy --filter 'FullyQualifiedName!~ReportLiveChecks'
```

Every behaviour check (see below) is skipped in these runs: they leave the baseline as it is.

The migration bank has live checks of its own. A second variable, `MYBANK_LEGACY_TEST_BANK`, says which bank Fineract holds: `migration`, or `default`, which it also is when it is not set. The checks of the other bank are skipped, and any other value fails them all:

```sh
dotnet run --project legacy/src/Tooling -- rebuild migration
MYBANK_LEGACY_TEST_FINERACT=http://127.0.0.1:14480 MYBANK_LEGACY_TEST_BANK=migration dotnet test legacy --filter 'FullyQualifiedName~LiveChecks'
```

## Behaviour checks

The behaviour checks verify what Fineract does, one rule of [LG6](../docs/features/lg6-verifying-fineracts-behaviour.md) each. A behaviour check is a live check that **writes**: it opens a customer and an account for itself, makes Fineract do one thing (a deposit, an undo, a `postInterest`, a repeat with an `Idempotency-Key`, and so on), and compares what Fineract then holds with the rule. Its customers, accounts, transactions and keys have external ids that begin with `CHK-`. It never moves the business date and never writes to a customer or an account of the generator. Two checks start a job, `SA_PINT` and `ACC_RBAL`, and three products are created for the checks if they are missing, `K5NZ`, `KMNZ` and `KRNZ`, whose rate one check changes.

A behaviour check runs only when a second variable, `MYBANK_LEGACY_TEST_FINERACT_WRITES`, holds `yes`, beside `MYBANK_LEGACY_TEST_FINERACT`. Without it, each is skipped with a reason that names it. The checks are run against a baseline: one that `rebuild` built, or that `restore` put back from a backup of one. Each check first reads the business date, and fails, without writing, when it is not from 2026-12-04 to 2026-12-31. The baseline's is 2026-12-06.

**After the checks the bank is not the baseline.** It holds their customers and accounts, perhaps the three products, and transactions and journal entries dated the business date. `report` refuses it as not quiet, and the live checks of the control report do not pass on it. The way back is `restore` from a backup of the baseline, or `rebuild`. A second run of the checks on the same Fineract passes. So back the baseline up first, and run the checks last:

```sh
dotnet run --project legacy/src/Tooling -- backup ~/mybank-backups/baseline
MYBANK_LEGACY_TEST_FINERACT=http://127.0.0.1:14480 MYBANK_LEGACY_TEST_FINERACT_WRITES=yes dotnet test legacy --filter 'FullyQualifiedName~BehaviourChecks'
dotnet run --project legacy/src/Tooling -- restore ~/mybank-backups/baseline
```

A failing check says that a rule of LG6 is wrong or that Fineract has changed: the rule is corrected, and every spec that cites it is read again. When the pinned images change, run `rebuild`, the live checks, and then the behaviour checks, before anything else is built on the new Fineract.

On the machine LG6 was built on, the first 68 behaviour checks, which open about 70 accounts, took about two and a half minutes on a baseline, and 2 minutes 19 seconds for a second run on the same Fineract. Later runs took 2 minutes 37 seconds for 72 checks, 2 minutes 42 seconds for 73, 2 minutes 55 seconds for 78, 3 minutes 22 seconds for 90 on a baseline, 3 minutes 48 seconds for 93, on a baseline too, and 3 minutes 40 seconds for the 96 there are now. The others were on a Fineract that earlier runs had written to. Most checks take one to three seconds.
