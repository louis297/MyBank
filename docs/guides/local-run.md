---
title: Run the bank locally
status: note
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/guides/using-the-bank.md
  - docs/guides/host-configuration.md
  - docs/guides/pe-closing-demo.md
  - docs/operator-routes.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/guides/migration-tool.md
  - docs/features/mg7-the-mock-run-by-one-command.md
  - docs/features/co2-the-change-of-backend.md
---

# Run the bank locally

How to start the bank on one machine, alone or beside the legacy bank, and what it shows while it runs. What a client and an operator then do with it is in [using-the-bank.md](using-the-bank.md).

You need the .NET SDK and Docker. The AppHost (`src/AppHost`) is an Aspire AppHost: `dotnet run` hands it to the Aspire CLI, which brings the dashboard. An `aspire` on your `PATH` of the same Aspire release as the AppHost's packages is used; without one, the build fetches that release through `dnx`.

```sh
dotnet run --project src/AppHost               # start the bank
dotnet run --project src/AppHost -- --reset    # start it with the database dropped and built again
dotnet run --project src/AppHost -- --fineract # start it beside the legacy bank (see below)
dotnet run --project src/AppHost -- --newcore  # start it on its new core (see below)
```

The AppHost starts, in order: `sqlserver`, a SQL Server container with the volume `mybank-sqlserver-data`; `schema-provision` and `schema-apply`, the schema applicator; then `bank-api` and `bank-worker`, once the schema steps have exited with `0`. When a step fails, nothing after it starts. Stopping the AppHost (Ctrl+C) removes the container and keeps the volume.

The local run uses ports from the range `14400` to `14499`, and nothing else; a later item that needs a port takes it from this range and adds it here. The test server of `tests/test-server/` is outside the range, at `14330`. Everything the local run starts listens on the loopback interface, over plain HTTP where it speaks HTTP:

| Port | Who listens |
|---|---|
| `14400` | The Aspire dashboard |
| `14401` | The dashboard's OTLP endpoint, where the hosts send their telemetry |
| `14402` | The AppHost's resource service, which the dashboard reads |
| `14410` | `bank-api` |
| `14411` | `bank-worker` |
| `14412` | the operator listener of `bank-api`: operator routes only, never the outward contract |
| `14433` | The SQL Server of the local run |
| `14480` | Fineract's API, which the legacy tooling starts, not the AppHost (see below) |

## The dashboard

The dashboard is at <http://localhost:14400>. To sign in, open the link with a token that the AppHost prints when it starts (`aspire ps` prints it again). Each host answers `GET /alive` and `GET /health` at its port.

## One host by itself

While the rest of the bank runs, one of the hosts is stopped and started again by the buttons of its resource in the dashboard, or by these:

```sh
aspire resource bank-worker stop --apphost src/AppHost
aspire resource bank-worker start --apphost src/AppHost
```

With `bank-worker` stopped, no business date closes and no other scheduled work is done, and `bank-api` goes on answering. The stop is one that the host is asked for: a run of EOD that is under way ends after the page that it is at, and the next start takes it up ("The end of a business date" below). [pe-closing-demo.md](pe-closing-demo.md) shows that with an account's figures, and catch-up on the real calendar.

## Health

`GET /health` gives each check as `healthy`, `degraded` or `unhealthy`: the three database checks; `core:business-date`, which is `degraded` while the new core has a business date and takes no business on it (see "The new core's business date" below); `core:books`, which is `degraded` from a proof run that found that the new core's books differ until a later one finds that they agree (see "The proof of the new core's books" below); `core:eod`, which is `degraded` while a business date of the new core is closing (see "The end of a business date" below); `channels:feeds`, which is `degraded` for as long as a feed is stopped, or the bank is held at a business date (see "A business date that jumps" below), or a feed is in another backend than the host's (see "Change the backend" below); `channels:backend`, when the bank has a backend (see below); and `payments:waiting`, which is `degraded` while a payment instruction, a return instruction, a recall or a credit of clearing has waited longer than five minutes for the backend. None of them names an account; the operator routes that do are under "Operator routes" below. A stopped feed is the feed of one account whose activity the bank could not take in, or whose balance differs from the backend's; the host still does its work for every other account, so `degraded` answers `200`. Only `unhealthy` answers `503`. Why a feed stopped is in the host's log, at level `Error`, and in the counter `mybank.channels.feed.stops`.

| Check | Its fields |
|---|---|
| `core:business-date` | `state`: `none` while the new core has no first business date, and then there is no other field; otherwise `open` or `closing`. `businessDate` and `calendarMode`, which is `fastForward` or `realCalendar`. On the real calendar also `due`, which is `true` once the date can close, and `daysBehind`, how many days the business date is behind the New Zealand date. |
| `core:books` | `books`: what the last proof run found, `agree` or `differ`, however long ago it was. It is `notProved` while there is no proof run, and then there is no other field. `proofRunId` and `runDate`, the business date of that proof run. `unbalancedCurrencies`, `differingGlAccounts` and `differingAccounts`: how many of each did not hold. |
| `core:eod` | `run`: `none` while the new core has no first business date, `notUnderWay` while its business date is open, and `underWay` while it is closing. Only the last has other fields: `businessDate`; `closingSinceDateTime`; and, until every step has ended, `step`, the step at which the run stands, and `stepBegun`, which is `true` once that step has begun. A step that began and that this build does not have is named before any other. |
| `channels:feeds` | `feeds`, `stopped` and `unchecked`: how many feeds there are, how many are stopped, and how many were never compared with the backend and found equal. A withdrawn feed is in none of the three. `oldestCheckedDateTime`: the earliest of the feeds' last checks that agreed. A feed that is far behind shows here before anything stops. `heldBusinessDate`: the business date at which the bank is held, while it is. In a host that has a backend also `inAnotherBackend`: how many live feeds are in another backend than the host's. |
| `channels:backend` | `backend`: the name of the host's backend, `fineract` or `newcore`. `businessDate` and `answeredDateTime`: what the backend last answered this host, and when. `unreachableSinceDateTime`: since when it has not answered, while it does not. |
| `payments:waiting` | `instructions`, `recalls` and `clearingBookings`: how many of each wait too long. `waitingSinceDateTime`: since when the oldest of them waits. |

## Gauges

The dashboard shows them under the meter `MyBank.Channels`. Each host that has a backend reports `mybank.channels.backend.reachable`, which is 1 or 0, and `mybank.channels.backend.last_answer.age`, in seconds. `bank-worker` reports two for each feed, with the attribute `account`: `mybank.channels.feed.stopped`, which is 1 or 0, and `mybank.channels.feed.last_agreed_check.age`, in seconds.

The new core's are under the meter `MyBank.Core`, from `bank-worker` alone, once the core has a business date: `mybank.core.business_date`, the date as a number, such as `20261101`; `mybank.core.business_date.taking_business`, which is 1 or 0; and on the real calendar `mybank.core.business_date.days_behind`. The counter `mybank.core.business_dates.closed` goes up by 1 with each date that closes. The counters `mybank.core.eod.steps` and `mybank.core.eod.step_failures` go up by 1 with each step of EOD that ends and that fails, with the attribute `step`, its name. From either host, the counter `mybank.core.proof_runs` goes up by 1 with each proof run, with the attribute `books`, which is `agree` or `differ`.

## The new core's business date

The new core runs in both hosts, whichever backend the bank has. With `--newcore` it is the backend, and what it holds is what a client sees ("On the new core" below). With `--fineract`, or with no backend, it stands beside: nothing of the outward contract uses it. It has a business date of its own, which is not Fineract's. After a `--reset` it has none, and both hosts start and do all their other work. An operator sets the first business date once, with a request in [`docs/operator-routes.md`](../operator-routes.md), and with it the calendar mode:

- **`fastForward`**, for a local run: the business date closes when an operator asks, and at no other time.
- **`realCalendar`**: a business date closes when it is due, once the next day has begun in New Zealand. `bank-worker` looks every ten seconds, and closes each date that was missed while it was down, in order. A request to close a date that is not due is refused. Choose it to practise that catch-up, or when a real consumer is connected.

`fastForward` has to be named: a request with no `calendarMode` sets the real calendar. Neither the first business date nor the mode can be changed afterwards. The way from one mode to the other is a reset, which drops everything else that the bank has stored too (see "Reset" below).

In fast-forward an operator moves the date on in two requests, a close and a read of the business date. They are in [using-the-bank.md](using-the-bank.md). One request closes every business date up to the one that it names, which may be up to 366 days after the business date, so a month end or a year end is one request away. A `bank-worker` has to run: `bank-api` records what was asked for, and closes nothing itself.

## The end of a business date

`bank-worker` closes each business date by a run of EOD: the date starts closing, the steps of EOD work, one after the other, and the date is closed and the next one open. While a date is closing the new core takes no business, and an operator who asks for some is answered `503`. There are five steps: `payInterest`, which pays the accounts their interest when the date is the first of a month, and withholds the tax on it; `accrueInterest`, which writes down the interest of the day for each account that earns some; `adjustInterest`, which works out what the postings of the day with an earlier value date change of the interest of earlier days; `makeDormant`, which makes dormant the accounts that nobody has used for the dormancy period of their product; and `proveBooks`, which proves the books. A request for many dates makes one run for each, in order.

An operator reads the run of a date with a request in [using-the-bank.md](using-the-bank.md): whether it has begun, is under way or has ended, and when each step began and ended and what it counted. A date that was closed by a build that had no steps has a run that ended, with no step.

`core:eod` in `/health` of both hosts is `degraded` for as long as a date is closing, and names the step at which the run stands. That is a moment for each date, which a probe sees now and then while many dates are closed. When it stays at one date, the run has stopped:

- **`bank-worker` was stopped, or died.** Start it again ("One host by itself" above). The run goes on at the first step that has not ended, and no step that has ended works again.
- **A step fails.** The log of `bank-worker` has an entry of level `Error` that names the step and the date, with the reason. The date stays closing, and each tick, every ten seconds, takes the step up again. Put right what the entry says, and the run goes on by itself. No request passes over a step, and none takes a close back.
- **The step list is another one.** The log has an entry of level `Error` that says that the step list of this build does not go with the steps that began for the date, and names the step that is in the way. A build was put in place while the date was closing, and it lacks a step that began, or has a new step before one that began. No step is run and the date stays closing. Run a `bank-worker` whose list goes with the record: the build that began the step, with what made the step fail put right. Going back to a build from before the step does not close the date.
- **The store did not grant a lock.** The log has a warning, and the next tick tries again.

Two `bank-worker`s on one database do not disturb each other: one has the EOD lock and does the work, and a tick of the other does nothing.

## The new core's chart

After a `--reset` the new core has no ledger currency and no GL account either, and no start of the bank makes one. Once the first business date is set, an operator makes the chart by hand: the currencies NZD and USD, and for each of them a settlement account, customer deposits, capital, interest expense, interest payable and withholding tax payable. The requests are in [using-the-bank.md](using-the-bank.md), with a posting to try. Until then every posting is refused. With `--newcore` the payments of the bank are postings too, against `1010-NZD` and `1010-USD`, so a payment waits until the chart is there.

## The new core's products

After a `--reset` the new core has no product either. Once the chart is made, an operator opens the five products of the local bank by hand, with the requests in [using-the-bank.md](using-the-bank.md): `SNZD`, `SUSD`, `CNZD` and `CUSD`, which are the legacy bank's by their codes and names, and `TNZD`, which has tiers. The two savings products have the legacy bank's rates too. Its corporate products pay nothing, and `CNZD` and `CUSD` pay interest. Their rates can be changed from a business date that has not come, so a local bank in fast-forward shows a change by closing dates up to it.

`SNZD`, `SUSD` and `TNZD` set a dormancy period of 365 days: an account under one of them that nobody uses for so many business dates is made dormant by EOD, and an operator makes it open again. `CNZD` and `CUSD` set none, so no account under them becomes dormant by itself. One request that closes a year of dates shows it, by the requests in [using-the-bank.md](using-the-bank.md).

**A local bank from before dormancy periods has to be reset.** Its next start gives it the new columns. But its products set no period, and a product never changes, so none of its accounts becomes dormant by itself. The start also cannot tell when an account was last used: it takes the date from the opening of the account and its changes of state alone. For an account that was used since, the comparison of the subledger with the GL says `unusedSince`, and `core:books` is `degraded` from the next proof run on. A `--reset`, and then the requests of the guide, gives a bank whose products set their periods and whose books agree.

## The new core's interest

A local bank pays interest once it has the GL accounts `5010`, `2020` and `2030` of a currency, a product that names them, and an account under that product with money on it. From then on each close of a business date accrues a day's interest, and the close of the first day of a month pays it. No setting turns it on. Close a month with one request and read the interest payments of the account, by the requests in [using-the-bank.md](using-the-bank.md).

**A local bank from before interest has to be reset.** Its next start gives it the new tables and changes nothing that it holds. But its products that pay interest were opened without the two GL accounts, and a product never changes: their accounts earn nothing, also in later months. A `--reset`, and then the chart, the products, the customers and the accounts by the requests of the guide, gives a bank that pays interest. To keep the old one, open products under other codes that name the GL accounts, and accounts under them.

## The tax on the new core's interest

A local bank withholds tax from each interest payment under a product that names `2030` of its currency as its GL account of tax. No setting turns it on. What is withheld depends on the customer: one with no tax data is taxed at 45%, and an operator sets its tax data with a request of [using-the-bank.md](using-the-bank.md), from the business date or a later one.

**A local bank from before this tax has to be reset too.** Its next start gives it the new tables and changes nothing that it holds. But its products were opened without `2030`, and a product never changes: their accounts are paid their interest in full, for good. A `--reset`, and then the requests of the guide, gives a bank that withholds. To keep the old one, open products under other codes that name `2030`, and accounts under them.

The counters `mybank.core.interest.accruals` and `mybank.core.interest.payments` go up with each accrual and each interest payment, the second with the attribute `occasion`, which is `cycle` or `offCycle`. A step of interest that fails shows in `core:eod`, as any step does.

## The new core's customers and accounts

After a `--reset` the new core has no customer and no account, and no start of the bank makes one. They are not the legacy bank's: those stay in Fineract until a migration brings them. Once the products are made, an operator opens customers and accounts by hand, with the requests in [using-the-bank.md](using-the-bank.md). An account is opened under a product, and stands under the GL account of the product, `2010-NZD` or `2010-USD`. An account of a local bank that was started before there were products has none, and nothing gives it one: it goes on as before, and earns no interest. For accounts with products, reset the bank or open new ones. The new core issues the numbers itself: the first customer is `C100001`, and the first account is `99-0001-0500007-000`. With `--newcore` such an account can have a feed, and be paid from. With another backend nothing of the outward contract reaches it.

An account is opened with a balance of zero. It gets money by a credit from the settlement account of its currency, `1010-NZD` or `1010-USD`, and money leaves it by a debit against the same. Those requests, a transfer between two accounts and the reversal of a posting are in [using-the-bank.md](using-the-bank.md) too. A local bank that was started before accounts had a balance needs no reset for that: the next start gives each of its accounts a balance of zero.

A posting can count from a day that has passed, when the bank has such a day. A local bank in fast-forward gets a past by closing business dates: open the accounts, close three dates, and there are three earlier days to post into. An account has no day before the one on which it was opened, so one that is opened after the closes cannot be posted to on those days.

An operator can restrain an account of a local bank by a hold on some of its money, by an account freeze, and by its state, which is open, dormant or closed. The requests are in [using-the-bank.md](using-the-bank.md) as well. No close of a business date ends any of them: a hold is in place until it is released, and a freeze until it is lifted. A closed account is not opened again, so open another one to go on, or reset the bank. A local bank that was started before accounts could be restrained needs no reset for that: from the next start each of its accounts is open, with nothing on hold and no freeze.

## The proof of the new core's books

An operator proves the books of the new core with one request, which is in [using-the-bank.md](using-the-bank.md). EOD proves them too, as the last step of each business date that it closes, under a request id of its own that begins with `EOD-PROOF-`. No start of the bank proves them. A proof run compares the figures that the bank keeps by two ways, and records whether they agree. From then on `core:books` in `/health` of both hosts says what it found, also after the bank has been stopped and started. So `agree` is as old as its `runDate`: prove the books again to know how they are now.

Books that differ stop nothing: the bank goes on, `core:books` is `degraded`, and the log of the host that proved them, which is `bank-worker` at a close, has an entry of level `Error` that says what differs. The business date closes all the same. A difference means a defect in the bank's code, or a row that something other than the bank wrote. No operator route puts it right. On a local bank a reset does, once the reason is known.

A local bank that was started before there were proof runs needs no reset: `core:books` says `notProved` until the first. Nor does one whose business dates closed before EOD proved the books: those dates have no proof run of EOD's, and get none.

## Intake

`bank-worker` takes each feed's activity in from a backend, at every tick. Without `--fineract` and without `--newcore` the bank has no backend: `bank-worker` runs neither intake nor completion nor clearing, `bank-api` takes no payment instruction and no return instruction and recalls nothing, and each says so once in its log, at level `Warning`.

## On the new core

With `--newcore` both hosts have the bank's own new core as their backend. It needs no legacy bank and no parameter:

```sh
dotnet run --project src/AppHost -- --reset --newcore   # the first time, and to begin anew
dotnet run --project src/AppHost -- --newcore           # from then on
```

After a reset the new core is empty, and both hosts start all the same. `channels:backend` in `/health` is `degraded` until the core has a business date, and then has that date. Before the first feed can start an operator makes, in this order: the first business date, the chart, the products, a customer, and an account for it. The hosts are told by the AppHost that `1010-NZD` and `1010-USD` are the settlement accounts, so the chart has to have these two. The requests are in [using-the-bank.md](using-the-bank.md), and so is what comes after them, under "The bank on its new core": a feed, payments, and a month end with interest and tax.

- **While a business date is closing** a client's payment instruction is answered `503` `unavailable`, and has its answer once the date has closed. The feed and the statements are served meanwhile.
- **Many dates in one request.** The bank does not follow a business date that moves on by more than five days at once ("A business date that jumps" below), and a request that closes a month moves it by thirty. The entries come, and no statement is made until an operator confirms the date.
- **A booking that waits for ever.** When a payment gets no answer and no date is closing, look for an entry of level `Error` in the log of the hosts: it names a settlement account that the chart does not have, or that no payment can be booked against.

**Another backend on the same database.** A feed knows the backend that it was filled from. Started with `--newcore` and without `--reset` on a database whose feeds are in Fineract, the bank is between backends: what it has is served, nothing new is taken in, and a payment instruction gets `503`, until an operator carries the feeds over or the bank is started with `--fineract` again. So whoever changes the backend of a local bank either starts it with `--reset`, and loses what it has, or changes it as "Change the backend" below says. With `--fineract` and `--newcore` together the AppHost ends with an error, before it starts anything.

## Beside the legacy bank

With `--fineract` both hosts have Fineract as their backend. The AppHost does not start Fineract and does not wait for it: the legacy tooling does (see below). It takes Fineract's address and password from two parameters, which you set once. Aspire keeps them in the same store as the local passwords:

```sh
aspire secret set Parameters:fineract-base-url http://127.0.0.1:14480/fineract-provider/api/v1 --apphost src/AppHost
aspire secret set Parameters:fineract-password \
  "$(jq -r .api "${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json")" --apphost src/AppHost
dotnet run --project src/AppHost -- --fineract
```

While one of the two has no value, Aspire shows it as `ValueMissing`. The database and the schema steps run, and both hosts stay at `Waiting` and do not listen. Set it, and start the AppHost again.

Each host then has one more check in `/health`, `channels:backend`, with Fineract's business date in the field `businessDate`. A host asks for the date once a minute. The check is `healthy` when the last question was answered. It is `degraded`, with the last date the host was given, when it was not, and until the first one has ended. `/health` answers `200` either way: a Fineract that is stopped stops no feed, and intake goes on where it was once Fineract is back. The host's log says when the date moves and when Fineract stops answering, and the gauge `mybank.channels.backend.business_date` holds the date as a number, such as `20261206`.

## A business date that jumps

The backend's business date moves on by a day at a time, and each date that passes ends for good: its statements never change. So the bank does not follow a date that moves on by more than five days at once. It is held there: `/health` of both hosts shows `channels:feeds` as `degraded`, with the date in `heldBusinessDate`, and `bank-worker` logs one entry at level `Error`. Entries are still taken in and served, and no statement is made:

```json
{ "name": "channels:feeds", "status": "degraded", "feeds": "2", "stopped": "0", "unchecked": "0", "oldestCheckedDateTime": "2026-12-23T01:02:03Z", "heldBusinessDate": "2027-01-01", "inAnotherBackend": "0" }
```

When the date is wrong, put it right in the backend, and the bank goes on by itself. When it is right, an operator confirms it, with a request under "Confirm a business date that jumped" in [`docs/operator-routes.md`](../operator-routes.md), and the statements of every date before it are made. In the local run beside the legacy bank this happens when `advance` was used six times or more since the bank last asked for the date, for example while it was stopped. On the new core it happens when six business dates or more are closed within a minute, which one request can ask for. The limit is the setting `Channels__Intake__BusinessDateJumpLimit` ([host-configuration.md](host-configuration.md)).

## One legacy bank, one database

What the bank has stored of a feed names Fineract's own ids, and no two builds of the legacy bank have the same. After a `rebuild`, `restore` or `remove` of the legacy bank, start the AppHost with `--reset --fineract` before the bank runs beside it again. Nothing enforces this: without the reset, feeds stop.

The new core is the one other backend that a database can go on with. That is a carry-over, by the steps below; every other change of backend is a reset.

## Change the backend

A bank that ran beside the legacy bank can go on in its new core with everything that its clients hold: their cursors, the entry ids, the statements and the payment ids ([CO2](../features/co2-the-change-of-backend.md)). No step resets the database. The requests are in [using-the-bank.md](using-the-bank.md), under "Change the backend of the bank".

1. Send nothing more to the bank, and let the legacy bank close its date, with `advance <business date> calculate-interest` ([`legacy/README.md`](../../legacy/README.md)): without the second word no extract can be made of it. Within a minute `channels:backend` has the next date.
2. Check the carry-over, while the bank still runs on Fineract. It has to be `ready`, with `arrivingSideChecked` as `false`.
3. Make the package of the legacy bank in a new folder: the `report` of the legacy tooling, and then `extract`, `profile` and `package` of the migration tool ([migration-tool.md](migration-tool.md), "The mock run", has the four). Step 5 looks for the package under the name `package` in that folder.
4. Stop the AppHost, and start it on the same database with the new core:

   ```sh
   dotnet run --project src/AppHost -- --newcore   # no --reset
   ```

   `channels:feeds` is `degraded`, with every feed in `inAnotherBackend`. That is right at this step.
5. Load the new core, from the part that follows the reset: `./mock-run.sh <folder> from=reference-data`. Without the `from`, the command resets the database, and everything that the bank served is gone.
6. Check the carry-over again. It has to be `ready`, with `arrivingSideChecked` as `true`. Then carry the feeds over: `channels:feeds` is `healthy` at once, and within a minute each feed has been compared with the new core.

There is no way to carry the feeds back. The way back is to restore the legacy bank and to start the AppHost with `--reset --fineract`, which loses what the bank has served.

This was gone through by hand on 2027-01-03 with the migration bank. The extract took 2 minutes and the load 1.

## Once the bank has paid

From the first payment instruction or return instruction it accepts, the first recall it books, or the first credit that a settlement window books, the bank has written to the legacy bank, which is then no longer the baseline: advance it, and never `book` it again. The two then belong together for good. `--reset` alone makes a bank that knows nothing of the bookings that Fineract holds, and it stops the feed of each account that has one. So put the legacy bank back first, with `restore` or `rebuild`, and then start the AppHost with `--reset --fineract`.

## Operator routes

What an operator can do, such as start a feed or read why one is stopped, is listed in [`docs/operator-routes.md`](../operator-routes.md), each with a `curl` request to copy. `bank-api` serves operator routes at its operator listener, `http://127.0.0.1:14412`, and nowhere else: at `14410` an operator path answers `404`, and at `14412` a path of the outward contract does. Every operator route needs an operator credential: the AppHost gives `bank-api` one, named `local`, whose secret it makes on the first start and keeps with the local passwords (below). It opens no route of the outward contract, and the credential of a corporate customer opens no operator route:

```sh
operator_secret="$(aspire secret get Parameters:operator-credential-local --apphost src/AppHost | tail -n 1)"
curl -i -X POST http://127.0.0.1:14412/operator/channels/feeds \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000", "currency": "NZD"}'
```

## Reset

`--reset` drops the database `MyBank` and builds it again from the schema scripts, and keeps the logins and their passwords.

**A mock run resets the local bank too**, while the AppHost runs, and asks no question: `./mock-run.sh` stops `bank-worker` and `bank-api`, drops the database and builds it again, starts both hosts, and then loads the legacy bank into the new core ([migration-tool.md](migration-tool.md), "The mock run"). Whatever the bank held is gone, its feeds and payments too. When it stops in the middle of its part `reset`, the hosts may be left stopped: start them as under "One host by itself" above, or start the AppHost again.

To throw everything away, stop the AppHost and remove the volume; the next start provisions an empty server:

```sh
docker volume rm mybank-sqlserver-data
```

## Local passwords

The administrator's password and those of the four logins are made at random on the first start, and kept outside the repository in the secrets store that Aspire keeps for the AppHost: `~/.aspire/secrets/<UserSecretsId>/Development.json`, where the id is the one in `src/AppHost/MyBank.AppHost.csproj`. To read one:

```sh
aspire secret list --apphost src/AppHost
aspire secret get Parameters:mybank-core-password --apphost src/AppHost
```

The keys are `Parameters:sqlserver-sa-password` (the administrator, `sa`) and `Parameters:mybank-owner-password`, `-core-`, `-channels-` and `-payments-`. If the store is lost, the logins in the volume keep the old passwords and the schema steps or the hosts fail to sign in: remove the volume, and the next start provisions the server with new ones.

## The legacy bank (Fineract)

The legacy core, Apache Fineract, runs on the local machine from its pinned official image. It is started by the legacy tooling under [`legacy/`](../../legacy/README.md), which has its own solution and shares nothing with the bank:

```sh
dotnet run --project legacy/src/Tooling -- start     # bring Fineract up and wait until it is ready
dotnet run --project legacy/src/Tooling -- stop      # stop it, keeping its data
dotnet run --project legacy/src/Tooling -- remove    # remove it with its data
dotnet run --project legacy/src/Tooling -- rebuild   # build the baseline from nothing: about a quarter of an hour
dotnet run --project legacy/src/Tooling -- report    # write the control report of the last closed business date
```

Fineract's API is then at <http://127.0.0.1:14480/fineract-provider/api/v1>. `rebuild` removes the bank that is there and asks no question. The other verbs, the passwords, backups and tests are described in [`legacy/README.md`](../../legacy/README.md).
