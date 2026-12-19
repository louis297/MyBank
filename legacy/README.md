# The legacy tooling

The legacy tooling runs and fills the legacy core, [Apache Fineract](https://fineract.apache.org/), on a developer's machine. Fineract is someone else's system: it runs from its pinned official image and is not forked or patched. The tooling reaches it from outside, through its API.

The tooling is not part of the bank. It has its own solution (`MyBank.Legacy.slnx`), its own build files and its own tests, and it shares nothing with the projects under `src/` and `tests/`: no reference leads into this folder or out of it. After cutover this folder is deleted, and nothing else changes.

Its design is in [`docs/roadmaps/lg-legacy-bank.md`](../docs/roadmaps/lg-legacy-bank.md) and, for what is here now, [`docs/features/lg1-fineract-running-locally.md`](../docs/features/lg1-fineract-running-locally.md) and [`docs/features/lg2-reference-data.md`](../docs/features/lg2-reference-data.md) and [`docs/features/lg3-the-generator.md`](../docs/features/lg3-the-generator.md).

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
dotnet run --project legacy/src/Tooling -- plan <business date>
dotnet run --project legacy/src/Tooling -- book
dotnet run --project legacy/src/Tooling -- backup <folder>
dotnet run --project legacy/src/Tooling -- restore <folder>
```

| Verb | What it does |
|---|---|
| `start` | Makes the local passwords if there are none, starts the database server and creates Fineract's two databases if they are missing, starts Fineract and waits until it is ready, and replaces the passwords Fineract's image starts with. Its last line is the address of the API. Run on a Fineract that is already up, it changes nothing and says so. |
| `stop` | Stops both containers. The data and the passwords stay. The containers stay stopped, also after a restart of Docker, until the next `start`. |
| `remove` | Removes both containers, their network and the volume `mybank-fineract-db-data`: the legacy bank is gone. It asks no question. The passwords stay, so the next `start` builds an empty Fineract with the same ones. |
| `load` | Loads the reference data into the Fineract that `start` brought up (see below). Run on a Fineract that has it, it changes nothing and says so. |
| `plan <business date>` | Writes the plan of that business date (`yyyy-MM-dd`) of the default bank, one line for each step. It asks nothing of Docker or Fineract (see below). |
| `book` | Carries out the plan of the business date Fineract has, after `load`. Run again, it books nothing twice, and says that nothing was changed (see below). |
| `backup <folder>` | Dumps both of Fineract's databases into a new or empty folder outside the repository, with a manifest. Fineract keeps running. |
| `restore <folder>` | Checks a backup, then puts both databases back from it, in place of what they hold, and starts Fineract again. |

The command exits with `0` when it did what was asked, `1` when it failed or was refused, and `2` when the arguments are wrong. It writes a line for each thing it did, and why it stopped.

A first `start` takes about two and a half minutes, most of it Fineract building its tables. A `start` after `stop` takes about a minute and a half. A `start` on a Fineract that is already up takes a few seconds.

Let the first `start` finish, until its last line is the address of the API. If Fineract is stopped while it builds its tables (by `stop`, a restart of Docker or of the machine), it is left with half its tables and a lock it never releases, and it does not become ready again: its log (`docker logs mybank-fineract`) repeats `Waiting for changelog lock`. Run `remove` and then `start`.

While both containers run, Docker brings them back after a restart of Docker or of the machine, without the tooling. `start` is also the command that waits until Fineract is ready again.

The compose file, [`compose.yaml`](compose.yaml), is started by the tooling and by nothing else. Started by hand, Compose refuses: it needs two values that only the tooling hands it.

## Fineract

| What | Address |
|---|---|
| The API | <http://127.0.0.1:14480/fineract-provider/api/v1> |
| Its description | <http://127.0.0.1:14480/fineract-provider/fineract.json> |
| The Swagger UI | <http://127.0.0.1:14480/fineract-provider/swagger-ui/index.html> |
| The health route | <http://127.0.0.1:14480/fineract-provider/actuator/health> |

Port `14480` is on the loopback interface only, over plain HTTP. A request to the API carries the header `Fineract-Platform-TenantId: default` and HTTP basic authentication as the user `mifos`:

```sh
curl -u "mifos:$(jq -r .api ~/.config/mybank-legacy/passwords.json)" \
  -H 'Fineract-Platform-TenantId: default' \
  http://127.0.0.1:14480/fineract-provider/api/v1/offices
```

The tenant's time zone is `Pacific/Auckland`. Fineract's database server publishes no port.

## Reference data

`load` comes after `start`. It reads what Fineract holds first, and then creates only what is missing, one request for each piece: it switches on the setting `enable-business-date` (it sets no business date), selects the currencies NZD and USD, and creates the chart of accounts, withholding tax and the four products. On an empty Fineract it writes 26 lines, one for each piece, in a few seconds. It never changes a piece that exists: when Fineract holds one that differs from the rules, or a setting the bank relies on is not as the image brings it, `load` writes nothing, reports every difference, and exits with `1`. The way on is `remove`, `start` and `load`. If `load` stops half way, run it again: it finds what it made and goes on with the rest.

The reference data is written once, in [`src/Tooling/ReferenceData/ReferenceData.cs`](src/Tooling/ReferenceData/ReferenceData.cs):

- Four products, all with cash accounting, two decimal places, interest worked out on the daily balance over 365 days and posted monthly, and no fee, overdraft or minimum balance: `SNZD` and `SUSD`, the savings accounts of ordinary customers, at 3.65% and 1.825% a year, which withhold tax at 17.5%; `CNZD` and `CUSD`, the corporate accounts, which pay no interest and withhold no tax.
- The chart of accounts: Settlement (1010), Customer deposits (2010), Withholding tax payable (2030) and Interest expense (5010), with a "Not used" account of each type (1900, 2900, 4900, 5900) for the mappings Fineract asks for and the bank does not use. Each currency has its own eight, as `2010-NZD` and `2010-USD`: a GL account in Fineract has no currency of its own, and one that took entries in two currencies would have a balance that means nothing.

## Account numbers

An account number of the legacy bank is written `99-0001-AAAAAAA-SSS`: the bank number `99`, the one branch `0001`, a base of seven digits whose last is a check digit, and a suffix of three. `AccountNumber`, in [`src/Tooling/Accounts/AccountNumber.cs`](src/Tooling/Accounts/AccountNumber.cs), reads and makes them. In Fineract the account number is the savings account's external id, and an account is found by it: `GET /savingsaccounts/external-id/99-0001-0000002-000`. Fineract's own `accountNo` is not used.

## The generator

The generator gives the legacy bank its customers, its accounts and its daily business. It makes them from an input, a seed, a first business date and a number of customers, as a plan for each business date, without Fineract; `book` then carries out a plan through Fineract's API. The same input gives the same text for the plan of every business date, on every machine: so Fineract holds the same customer numbers, account numbers, references and amounts after every build. Fineract's own ids are not the same from one build to the next. Everything the plan uses is drawn from the seed by SHA-256; no clock and no random number generator is read.

The command plans and books the **default bank** and no other: the seed `1`, the first business date `2026-11-01`, and 100 ordinary customers on it. It is written once, in [`src/Tooling/Generator/BankInput.cs`](src/Tooling/Generator/BankInput.cs).

- **Customers.** Each has a customer number, `C000001` on, which is its external id in Fineract: `GET /clients/external-id/C000004`. An ordinary customer is a person, on the savings products; one in five has a USD account beside the NZD one; one account in ten is never used, and is closed 7 to 27 business dates after it is opened. From 0 to 2 customers are opened on each later business date.
- **Corporate customers.** Every bank has the same three, opened on the first business date, each with an account on `CNZD` and one on `CUSD`, whose numbers never change:

  | Customer | Name | NZD, on `CNZD` | USD, on `CUSD` |
  |---|---|---|---|
  | `C000001` | `Demo Corporate 1 Limited` | `99-0001-0000002-000` | `99-0001-0000002-001` |
  | `C000002` | `Demo Corporate 2 Limited` | `99-0001-0000010-000` | `99-0001-0000010-001` |
  | `C000003` | `Demo Corporate 3 Limited` | `99-0001-0000029-000` | `99-0001-0000029-001` |

- **Business.** Deposits, withdrawals, holds and the releases of holds, and the closing of unused accounts, all dated the business date. No transfer, no fee, no reversal, and nothing back-dated. No withdrawal or hold is greater than what the plan has put on the account.
- **References.** Each step has a generator reference, `GEN-<yyyyMMdd>-<nnnnn>`, its number in the plan of its date. A transaction carries it into Fineract as its external id, and is found by it.

`plan 2026-11-01` writes the plan of the first business date, 328 lines: 103 customers, 108 accounts and their business. A later business date has from 23 to 61 steps, about 44 on average over six weeks.

`book` comes after `load`, and books the business date Fineract has: it never sets or moves one. Until LG4 builds that, the business date is set by hand:

```sh
curl -u "mifos:$(jq -r .api ~/.config/mybank-legacy/passwords.json)" \
  -H 'Fineract-Platform-TenantId: default' -H 'Content-Type: application/json' \
  -X POST http://127.0.0.1:14480/fineract-provider/api/v1/businessdate \
  -d '{"type":"BUSINESS_DATE","date":"2026-11-01","dateFormat":"yyyy-MM-dd","locale":"en"}'
```

Before it sends anything for a step, `book` looks whether Fineract holds it, and sends nothing for a step it holds; its requests go one at a time, in the order of the plan. It writes the line of each step it carried out.

- **It refuses, and writes nothing,** when Fineract has no business date, when the business date is before 2026-11-01, when a product is missing (`load` comes first), and when the business date before was not booked: business dates are booked one after the other.
- **It stops** at the first request Fineract refuses or does not answer, and names the step. What it booked stays: run `book` again, and it goes on from there.
- **It refuses a Fineract that holds something other than the plan,** at the first step that differs, and names the step, the field, what the plan gives and what Fineract holds. It never changes, undoes or reverses what Fineract holds. The bank is rebuilt, not kept: `remove`, `start`, `load`, and the business dates again.

On the machine LG3 was built on, every request to Fineract's API took 110 to 190 milliseconds (its health route, which needs no credential, 12), so `book` took 2 minutes 14 seconds for the first business date, and 8 to 12 seconds for a later one of 23 to 34 steps. A second `book` of the first business date, which only reads, took 46 seconds.

## The local passwords

The password store is `~/.config/mybank-legacy/passwords.json` (`$XDG_CONFIG_HOME/mybank-legacy/passwords.json` when that is set), outside the repository, and only its owner can read it. It holds two passwords, made at random by the first `start`:

- `database`: the password of the database role `fineract`;
- `api`: the password of Fineract's user `mifos`.

To read one: `jq -r .api ~/.config/mybank-legacy/passwords.json`.

Fineract's image starts with passwords that everyone knows. The first `start` gives `mifos` the store's `api` password, and every other user a password made at random and kept nowhere.

If the store is lost, Fineract's data no longer fit it, and `start` says so. Run `remove` and then `start`: that builds an empty Fineract with a new store.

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

The live checks run against a real Fineract, and only when `MYBANK_LEGACY_TEST_FINERACT` names the address it listens at. Without it they are reported as skipped. They write nothing to Fineract. Those of the reference data expect a Fineract that `load` has loaded, and those of the generator one in which `book` has booked every business date up to the one Fineract has.

```sh
dotnet run --project legacy/src/Tooling -- start
dotnet run --project legacy/src/Tooling -- load
dotnet run --project legacy/src/Tooling -- book
cd legacy
MYBANK_LEGACY_TEST_FINERACT=http://127.0.0.1:14480 dotnet test
```
