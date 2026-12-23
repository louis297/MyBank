# MyBank

A demo core banking system, built in the open to practise three things:

1. **The core banking domain**: a deposit-side, multi-currency double-entry ledger, the GL, products, interest and end-of-day (EOD) processing.
2. **Integration**: a long-lived channel layer that serves corporate customers a statement feed and accepts payment instructions, contract-first.
3. **Data migration**: moving from a legacy core that someone else designed ([Apache Fineract](https://fineract.apache.org/)) to a new core, and cutting over while a connected consumer keeps working.

> **Status: the channel layer (CH) is being built.** The solution skeleton and the legacy bank (LG) are done. The frame of the outward contract (CH1), the channel store, the backend port and intake (CH2), the reading side of the Fineract adapter (CH9), the statement feed (CH3), payment instructions (CH4), simulated clearing (CH5), the return of an inward payment and recalls (CH6), credentials (CH7) and the end-of-day statement (CH8) are built: an operator starts a feed for an account and gives the account to a corporate customer, `bank-worker` takes the account's activity in from Fineract, and the corporate customer's system pulls it, page by page, from `bank-api`, and sends it payment instructions. An accepted instruction is debited once in Fineract, and the debit comes back in the feed. Simulated clearing sends accepted payments on, brings in the money that an operator says other banks sent, and brings back a payment that an operator says was returned, each at a settlement window. When a business date has ended, its statement can be fetched as one camt.053 document. Fineract, the legacy core, runs locally through the legacy tooling. The design is in [`docs/`](docs/README.md).

## Build and test

You need the .NET SDK that [`global.json`](global.json) names (.NET 10; a later .NET 10 SDK is accepted), and Docker: tests that need a database run against SQL Server in a container. At the repository root:

```sh
dotnet build   # build every project; warnings are errors
dotnet test    # build, then run every test project
```

The contract tests, which check the files of [`docs/contracts/`](docs/contracts/README.md) and call the bank over HTTP, are a test project of their own:

```sh
dotnet test tests/Contract.Tests
```

One of them compares two descriptions of the contract: `docs/contracts/v1/openapi.yaml`, which a change to the contract edits, and `docs/contracts/v1/openapi.landed.yaml`, which describes what the bank serves now. It writes out every change that would break a client, such as a route or a field that is gone. Below `1.0.0` such a change only needs a new version; from `1.0.0` on it fails the test. The landed description is never edited by hand: the commit that moves "Landed" copies `openapi.yaml` over it.

They start `bank-api` and `bank-worker` as processes, on a test database, with a Fineract stand-in in the test's own process as their backend. They set the bank up through operator routes, and pull every feed with the reference consumer, a client that keeps the contract's rules to the letter.

Each end-of-day statement in the tests is held to the schema that ISO 20022 publishes for `camt.053.001.08`. The file is in [`tests/Testing/Iso20022/`](tests/Testing/Iso20022), unchanged. Only the tests read it: the bank writes its document by hand.

CI runs `dotnet test` on every pull request and every push to `master` (`.github/workflows/ci.yml`, job `build-and-test`), against one test server that `tests/test-server/start.sh` starts for the run, and then `dotnet test` in `legacy/` for the legacy tooling. Changes reach `master` only through a pull request whose `build-and-test` run has passed.

### The legacy-bank checks

No test needs a running Fineract: the Fineract adapter is tested against canned responses and a stand-in. The legacy-bank checks run it against a real one. Those that only read run when the first two of these are set, and those that write when all three are; otherwise each is reported as skipped, with a reason that names the variable that is missing:

| Variable | Holds |
|---|---|
| `MYBANK_TEST_FINERACT` | The base address of Fineract's API: `http://127.0.0.1:14480/fineract-provider/api/v1`. |
| `MYBANK_TEST_FINERACT_PASSWORD` | The password of Fineract's user `mifos`. [`legacy/README.md`](legacy/README.md) says how to read it. |
| `MYBANK_TEST_FINERACT_WRITES` | `yes`, for the checks that write to Fineract. |

They expect a baseline: a legacy bank that `rebuild` built, or that `restore` put back from a backup of one.

```sh
dotnet test --filter FullyQualifiedName~LegacyBankChecks
MYBANK_TEST_FINERACT_WRITES=yes dotnet test tests/Backends.Fineract.Tests --filter FullyQualifiedName~LegacyBankChecksThatWrite
```

The checks that write book small amounts on the account `99-0001-0000002-000`, and leave its balance as it was. Run them last, and with no bank running beside the legacy bank: a bank stops the feed of an account that has a booking it did not ask for. Afterwards the legacy bank is no longer the baseline, and the way back is `restore` or `rebuild` (see [`legacy/README.md`](legacy/README.md)).

CI sets none of the three variables.

### The reference consumer against a running bank

One contract test pulls the feeds of a bank that is already running, such as the local run below, asks for the end-of-day statement of each booking date in them, and holds both to the rules of the contract. It sends only `GET` requests. It runs when all three of these are set; otherwise it is reported as skipped, with a reason that names the variable that is missing:

| Variable | Holds |
|---|---|
| `MYBANK_TEST_BANK` | The address at which `bank-api` serves the outward contract: `http://localhost:14410` for the local run. |
| `MYBANK_TEST_BANK_CREDENTIAL` | The secret of a credential that an operator of that bank issued. |
| `MYBANK_TEST_BANK_ACCOUNTS` | The account numbers to pull, with commas between them. The credential's corporate customer must have been given each. |

```sh
export MYBANK_TEST_BANK=http://localhost:14410 MYBANK_TEST_BANK_ACCOUNTS=99-0001-0000002-000
export MYBANK_TEST_BANK_CREDENTIAL="$secret"   # the secret that the bank gave when the credential was issued (see "Credentials" below)
dotnet test tests/Contract.Tests --filter FullyQualifiedName~RunningBankTests --logger "console;verbosity=detailed"
```

It writes one line for each account: how many pages and entries, the last statement balance, when the bank last checked the feed, how many end-of-day statements it read, and for how many dates there is none yet. CI sets none of the three.

### The test server

Tests get SQL Server from the environment variable `MYBANK_TEST_SQLSERVER`, a connection string with an administrator's credential, to a server used only for tests. When it is not set, each test project that needs a database starts one SQL Server container of its own for its run, and removes it at the end: a full run then starts more than one container and waits for each to start.

To keep one test server running between runs instead:

```sh
export MYBANK_TEST_SQLSERVER="$(tests/test-server/start.sh)"   # make or start it; prints its connection string
dotnet test
tests/test-server/remove.sh                                      # remove it, and every database in it
```

`start.sh` makes the container `mybank-test-sqlserver` the first time, with a random administrator's password, and publishes it on `127.0.0.1` at port `14330`, or at `MYBANK_TEST_SQLSERVER_PORT` if that is set. It comes back after a reboot. Run `start.sh` again in a new shell to get the same connection string. A run that is killed leaves its `MyBankTest_` databases behind until the server is removed.

With `MYBANK_TEST_SQLSERVER_TMPFS=1` set when the container is made, `start.sh` builds an image of its own that keeps all of the server's files in memory, on a tmpfs of at most 8 GB, so that tests do not write their databases to the disk. Microsoft does not support this: it is for test data on a developer's machine only, and everything in it is lost when the container stops. CI never uses it.

The SQL Server image is named once, in [`database/sqlserver-image`](database/sqlserver-image). The schema scripts are in [`database/schema/`](database/schema).

## Run the bank locally

You need the .NET SDK and Docker. The AppHost (`src/AppHost`) is an Aspire AppHost: `dotnet run` hands it to the Aspire CLI, which brings the dashboard. An `aspire` on your `PATH` of the same Aspire release as the AppHost's packages is used; without one, the build fetches that release through `dnx`.

```sh
dotnet run --project src/AppHost               # start the bank
dotnet run --project src/AppHost -- --reset    # start it with the database dropped and built again
dotnet run --project src/AppHost -- --fineract # start it beside the legacy bank (see below)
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

**The dashboard** is at <http://localhost:14400>. To sign in, open the link with a token that the AppHost prints when it starts (`aspire ps` prints it again). Each host answers `GET /alive` and `GET /health` at its port.

**Health.** `GET /health` gives each check as `healthy`, `degraded` or `unhealthy`: the three database checks; `channels:feeds`, which is `degraded` for as long as a feed is stopped, or the bank is held at a business date (see "A business date that jumps" below); `channels:backend`, when the bank has a backend (see below); and `payments:waiting`, which is `degraded` while a payment instruction, a return instruction, a recall or a credit of clearing has waited longer than five minutes for the backend. None of them names an account; the operator routes that do are under "Operator routes" below. A stopped feed is the feed of one account whose activity the bank could not take in, or whose balance differs from the backend's; the host still does its work for every other account, so `degraded` answers `200`. Only `unhealthy` answers `503`. Why a feed stopped is in the host's log, at level `Error`, and in the counter `mybank.channels.feed.stops`.

| Check | Its fields |
|---|---|
| `channels:feeds` | `feeds`, `stopped` and `unchecked`: how many feeds there are, how many are stopped, and how many were never compared with the backend and found equal. A withdrawn feed is in none of the three. `oldestCheckedDateTime`: the earliest of the feeds' last checks that agreed. A feed that is far behind shows here before anything stops. `heldBusinessDate`: the business date at which the bank is held, while it is. |
| `channels:backend` | `businessDate` and `answeredDateTime`: what the backend last answered this host, and when. `unreachableSinceDateTime`: since when it has not answered, while it does not. |
| `payments:waiting` | `instructions`, `recalls` and `clearingBookings`: how many of each wait too long. `waitingSinceDateTime`: since when the oldest of them waits. |

**Gauges.** The dashboard shows them under the meter `MyBank.Channels`. Each host that has a backend reports `mybank.channels.backend.reachable`, which is 1 or 0, and `mybank.channels.backend.last_answer.age`, in seconds. `bank-worker` reports two for each feed, with the attribute `account`: `mybank.channels.feed.stopped`, which is 1 or 0, and `mybank.channels.feed.last_agreed_check.age`, in seconds.

**Intake.** `bank-worker` takes each feed's activity in from a backend, at every tick. Without `--fineract` the bank has no backend: `bank-worker` runs neither intake nor completion nor clearing, `bank-api` takes no payment instruction and no return instruction and recalls nothing, and each says so once in its log, at level `Warning`.

**Beside the legacy bank.** With `--fineract` both hosts have Fineract as their backend. The AppHost does not start Fineract and does not wait for it: the legacy tooling does (see below). It takes Fineract's address and password from two parameters, which you set once. Aspire keeps them in the same store as the local passwords:

```sh
aspire secret set Parameters:fineract-base-url http://127.0.0.1:14480/fineract-provider/api/v1 --apphost src/AppHost
aspire secret set Parameters:fineract-password \
  "$(jq -r .api "${XDG_CONFIG_HOME:-$HOME/.config}/mybank-legacy/passwords.json")" --apphost src/AppHost
dotnet run --project src/AppHost -- --fineract
```

While one of the two has no value, Aspire shows it as `ValueMissing`. The database and the schema steps run, and both hosts stay at `Waiting` and do not listen. Set it, and start the AppHost again.

Each host then has one more check in `/health`, `channels:backend`, with Fineract's business date in the field `businessDate`. A host asks for the date once a minute. The check is `healthy` when the last question was answered. It is `degraded`, with the last date the host was given, when it was not, and until the first one has ended. `/health` answers `200` either way: a Fineract that is stopped stops no feed, and intake goes on where it was once Fineract is back. The host's log says when the date moves and when Fineract stops answering, and the gauge `mybank.channels.backend.business_date` holds the date as a number, such as `20261206`.

**A business date that jumps.** Fineract's business date moves on by a day at a time, and each date that passes ends for good: its statements never change. So the bank does not follow a date that moves on by more than five days at once. It is held there: `/health` of both hosts shows `channels:feeds` as `degraded`, with the date in `heldBusinessDate`, and `bank-worker` logs one entry at level `Error`. Entries are still taken in and served, and no statement is made:

```json
{ "name": "channels:feeds", "status": "degraded", "feeds": "2", "stopped": "0", "unchecked": "0", "oldestCheckedDateTime": "2026-12-23T01:02:03Z", "heldBusinessDate": "2027-01-01" }
```

When the date is wrong, put it right in the backend, and the bank goes on by itself. When it is right, an operator confirms it, with a request under "Confirm a business date that jumped" in [`docs/operator-routes.md`](docs/operator-routes.md), and the statements of every date before it are made. In the local run this happens when `advance` was used six times or more since the bank last asked for the date, for example while it was stopped. The limit is the setting `Channels__Intake__BusinessDateJumpLimit` (below).

**One legacy bank, one database.** What the bank has stored of a feed names Fineract's own ids, and no two builds of the legacy bank have the same. After a `rebuild`, `restore` or `remove` of the legacy bank, start the AppHost with `--reset --fineract` before the bank runs beside it again. Nothing enforces this: without the reset, feeds stop.

**Once the bank has paid.** From the first payment instruction or return instruction it accepts, the first recall it books, or the first credit that a settlement window books, the bank has written to the legacy bank, which is then no longer the baseline: advance it, and never `book` it again. The two then belong together for good. `--reset` alone makes a bank that knows nothing of the bookings that Fineract holds, and it stops the feed of each account that has one. So put the legacy bank back first, with `restore` or `rebuild`, and then start the AppHost with `--reset --fineract`.

**The outward contract.** `bank-api` serves the outward contract under `/v1/`; it is described in [`docs/contracts/`](docs/contracts/README.md). Every request there needs a credential that the bank issued: its secret goes in the header `Authorization`, as `Authorization: Bearer <secret>`. Without a good one the answer is `401` `unauthenticated`, whatever is wrong with it. Every answer under `/v1/` carries `MyBank-Contract-Version`, and every error a `traceId`, under which the dashboard shows the request's trace.

**Credentials.** An operator lets a client use an account, to read its feed and to pay from it, in four steps, each a `curl` request in [`docs/operator-routes.md`](docs/operator-routes.md):

1. Make a corporate customer, under an id that the operator makes up, in lower case. For the local run it is `local`.
2. Start a feed for the account.
3. Give the account to the corporate customer. No other can have it at the same time.
4. Issue a credential to the corporate customer. The answer holds its `secret`, and is the only time that the bank gives it: the bank keeps a hash. The AppHost makes no credential, so the local run needs this step too, and needs it again after each `--reset`.

To replace a credential, issue a second one: a corporate customer may have two. Both are good, and are the same corporate customer, until the first is withdrawn. Nothing that the client holds changes: its cursors, and the answers to its instructions, are as good under the second. A withdrawn credential is refused from the next request on, for good. A secret that was lost cannot be read again: withdraw its credential, and issue another. The trace of a request names the corporate customer and the credential that was presented, by its id, which is no secret. The setting `Channels__StandInCredentials__<name>`, which held the secrets before the bank issued them, is gone: nothing reads it.

**Put right what was done wrongly.** Each is a `curl` request in [`docs/operator-routes.md`](docs/operator-routes.md), with a reason that the bank keeps:

- **A feed that was started wrongly**, in another currency than the account's or for an account that the backend does not have, stops at its first run. Withdraw it, start a feed for the account again, and give the account again. This works for as long as the feed has never agreed with the backend. After that it is for good.
- **An account of the wrong corporate customer**, or one that is to go to another: end the use, and give the account to the other one, which reads the whole feed from its start. The first is answered `404` `unknownAccount` from its next request on. When it gets the account back, its cursors and the answers to its instructions are good as before.

**The statement feed.** `GET /v1/accounts/{accountNumber}/entries` gives one page of an account's statement feed. Once `bank-worker` has taken the account's activity in, which it does once a minute:

```sh
secret='…'   # the secret from the answer that issued the credential
curl -i -H "Authorization: Bearer $secret" "http://localhost:14410/v1/accounts/99-0001-0000002-000/entries?limit=50"
```

A page holds `entries`, at most `limit` of them and never more than 100; `cursor`, to send with the next request as `?cursor=`; `hasMore`; `statementBalance`, the balance as at the cursor; and `checkedDateTime`, when the bank last compared the feed with its backend and found them equal. At the end of the feed a page is empty and has the same cursor. The feed is served from the bank's own store, so it goes on while the backend is stopped. An account that the credential may not use, or that has no feed, answers `404` `unknownAccount`, and does not say which. A stopped feed gives the entries it had, and `503` `feedStopped` at its end.

**End-of-day statements.** `GET /v1/accounts/{accountNumber}/statements/{statementDate}` gives the statement of an account for one business date, as one XML document: ISO 20022's `camt.053.001.08`.

```sh
curl -i -H "Authorization: Bearer $secret" "http://localhost:14410/v1/accounts/99-0001-0000002-000/statements/2026-12-05"
```

A statement holds the feed's entries that were booked on its date, in the feed's order and each with its `entryId`, and the balances before and after them. A date with no entry has a statement too, with two equal balances. An entry that the bank took in after a date had ended is in a later statement, with its own booking date.

A statement is there once the backend's business date is past the date, and `bank-worker` has taken in what the account did until then and found the balances equal: within two minutes in the local run. It never changes after that, and is served from the bank's own store, so it is given while the backend is stopped. The first check of a new feed makes the statements of every date since the account's first entry. For a date with no statement there are three answers:

| Answer | When |
|---|---|
| `503` `statementNotReady` | The date has not ended yet, or the bank has not checked the feed since it did. Ask again later. |
| `503` `feedStopped` | The same, and the feed is stopped. The statements that were made are still given. |
| `404` `unknownStatement` | The date is before the first statement of the feed. |

**Payment instructions.** `POST /v1/accounts/{accountNumber}/payment-instructions` takes one instruction to pay out of the account. The four steps above are all it needs, and a backend. The client draws the `instructionId` itself, 1 to 35 letters, digits and hyphens, a new one for each payment. The `reference` may be left out:

```sh
instruction="$(uuidgen | tr -d -)"
curl -i -X POST "http://localhost:14410/v1/accounts/99-0001-0000002-000/payment-instructions" \
  -H "Authorization: Bearer $secret" -H "Content-Type: application/json" \
  -d '{"instructionId": "'"$instruction"'", "amount": {"amount": "600.00", "currency": "NZD"},
       "payee": {"name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001"}, "reference": "Order 88"}'
```

There are two answers, both with the status `200`:

```json
{ "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "answer": "accepted" }
{ "paymentId": "c07e5a9134bd4f6282d1e9f0a3b56c48", "answer": "rejected", "rejectionReason": "AM04" }
```

`accepted` means that the account has been debited. Within a minute the feed has the debit, with the instruction id as `endToEndId`, the payee as `counterparty` and the `reference`. A rejection says why:

| `rejectionReason` | The account that was to pay |
|---|---|
| `AM04` | does not have the money. |
| `AC04` | is closed. |
| `AC06` | is blocked. |
| `AC01` | is not in the bank's books. |
| `AM03` | is kept in another currency. |

None of them is about the payee. The bank rejects such an instruction once, and does not answer `unavailable` for it. An answer is for good, also when the block is taken off or money comes in: a new instruction needs a new `instructionId`. The same request sent again gets the same answer, with the same payment id, and debits nothing more. The same `instructionId` with other content answers `409` `instructionIdReused`.

`503` `unavailable` is no answer. The instruction may have been recorded, and may have been debited: send the same request again until it is answered. If nobody does, `bank-worker` brings the instruction to its answer itself, a minute later or once Fineract is back. A `bank-api` with no backend answers `unavailable` to every instruction, and records none.

**Return instructions.** `POST /v1/accounts/{accountNumber}/return-instructions` sends an inward payment back to its payer. It names the credit entry of the inward payment, by its `entryId` in the feed, and nothing else: the bank knows who paid and how much. How an inward payment arrives is under "Simulated clearing" below.

```sh
entry=1678360789cf84139e88815b3e10fd19   # the entryId of the credit entry, from the feed
return_instruction="$(uuidgen | tr -d -)"
curl -i -X POST "http://localhost:14410/v1/accounts/99-0001-0000002-000/return-instructions" \
  -H "Authorization: Bearer $secret" -H "Content-Type: application/json" \
  -d '{"instructionId": "'"$return_instruction"'", "returnOf": "'"$entry"'"}'
```

It is answered as a payment instruction is, and is as safe to send again. `accepted` means that the account has been debited for the whole amount. Within a minute the feed has the debit, with the instruction id as `endToEndId`, the payer as `counterparty`, the credit entry in `returnOf`, and the `returnReason` `MS02`. An inward payment goes back in whole, and once. A rejection has one of the five reasons above, or one of two more: `AG09` when `returnOf` names no inward payment of this account, and `FF12` when the payment has gone back already. After one of the five the payment has not gone back, and a new return instruction may send it. The two kinds of instruction share their instruction ids: an id that was used for one kind answers `409` `instructionIdReused` for the other.

**Simulated clearing.** No other bank is behind this one, so an operator stands for them all. Money arrives when the operator injects an inward payment, and an outward payment comes back when the operator says so. Neither moves at once: both wait for a settlement window, which happens when the operator asks for one and at no other time. Nothing arrives before a window. `bank-worker` carries a window out within about ten seconds: it sends on every payment that was accepted by then, and books the credits that were waiting. Within a minute the credits are in the feed.

There are three requests, and a read. `$operator_secret` is the operator's secret, as under "Operator routes" below. Each request has a request id that the operator makes up, new for each thing that is asked for. The same request sent again gets the same answer, and does nothing twice:

```sh
# 1. Inject an inward payment.
curl -i -X POST http://127.0.0.1:14412/operator/payments/inward-payments \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "inward-1", "accountNumber": "99-0001-0000002-000",
       "amount": {"amount": "250.00", "currency": "NZD"},
       "payer": {"name": "Aroha Ngāta", "account": "12-3456-0123456-000"}, "reference": "INV 20417"}'

# 2. Say that an outward payment comes back, and why. Its paymentId is in the answer to the payment instruction.
curl -i -X POST http://127.0.0.1:14412/operator/payments/returned-outward-payments \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "return-1", "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "returnReason": "AC04"}'

# 3. Ask for a settlement window. The answer has its windowNumber.
curl -i -X POST http://127.0.0.1:14412/operator/payments/settlement-windows \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "window-1"}'

# Read the window.
curl -i http://127.0.0.1:14412/operator/payments/settlement-windows/1 -H "Authorization: Bearer $operator_secret"
```

A window is `requested`, then `settling`, and `settled` once every credit of its batch has ended, booked or refused. While Fineract is stopped a window stays `settling`, and `bank-worker` goes on with it once Fineract is back. A payment can come back once, and only after a window has sent it: before that the second request answers `notSent`. Its credit names the debit entry in `returnOf`, and has the `returnReason`.

**Refused credits.** Fineract may refuse a credit: the account is closed, blocked, unknown to it, or in another currency. Such a credit ends as refused, for good. No entry ever comes for it, the read of the window counts it in `bookingsRefused`, and `bank-worker` logs it at level `Error`. An operator reads the refused credits, with the reason of each, at `/operator/payments/refused-credits`. When one is the credit of an outward payment that came back, the bank still holds the customer's money, and the read gives the sum. The work that still waits for Fineract, with what Fineract last said of each booking, is at `/operator/payments/waiting-work`.

**Recalls.** The payer's bank may ask for an inward payment back. The operator stands for that bank too, and recalls the payment by the `inwardPaymentId` that its injection was answered with:

```sh
curl -i -X POST http://127.0.0.1:14412/operator/payments/recalls \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"requestId": "recall-1", "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a"}'
```

The bank does not ask its customer, only whether the account holds the money. `recalled` means that the account has been debited: within a minute the feed has the debit, with the credit entry in `returnOf`, the `returnReason` `FOCR`, and no `endToEndId`. `notCovered` means that the account does not hold the money, and `refused` that Fineract does not make the debit for another reason, which the answer gives; in both nothing was booked. Each of the three is for good, and the same request sent again is told the same. The other answers record nothing: `notArrived` before a window has booked the payment, `alreadyReturned` when the customer has sent it back, `alreadyRecalled` when another request recalled it, and `unknownInwardPayment`. `503` `unavailable` is no outcome: send the same request again, or leave it to `bank-worker`, which brings the recall to its outcome as it does an instruction.

Neither a return instruction nor a recall waits for a settlement window: each is a debit, and is booked when it is asked for.

A `bank-worker` with no backend carries no window out: a window that is asked for stays `requested` until a `bank-worker` with a backend runs. `bank-api` takes the three requests with or without a backend. A recall needs one.

**Operator routes.** What an operator can do, such as start a feed or read why one is stopped, is listed in [`docs/operator-routes.md`](docs/operator-routes.md), each with a `curl` request to copy. `bank-api` serves operator routes at its operator listener, `http://127.0.0.1:14412`, and nowhere else: at `14410` an operator path answers `404`, and at `14412` a path of the outward contract does. Every operator route needs an operator credential: the AppHost gives `bank-api` one, named `local`, whose secret it makes on the first start and keeps with the local passwords (below). It opens no route of the outward contract, and the credential of a corporate customer opens no operator route:

```sh
operator_secret="$(aspire secret get Parameters:operator-credential-local --apphost src/AppHost | tail -n 1)"
curl -i -X POST http://127.0.0.1:14412/operator/channels/feeds \
  -H "Authorization: Bearer $operator_secret" -H "Content-Type: application/json" \
  -d '{"accountNumber": "99-0001-0000045-000", "currency": "NZD"}'
```

**Reset.** `--reset` drops the database `MyBank` and builds it again from the schema scripts, and keeps the logins and their passwords. To throw everything away, stop the AppHost and remove the volume; the next start provisions an empty server:

```sh
docker volume rm mybank-sqlserver-data
```

**Local passwords.** The administrator's password and those of the four logins are made at random on the first start, and kept outside the repository in the secrets store that Aspire keeps for the AppHost: `~/.aspire/secrets/<UserSecretsId>/Development.json`, where the id is the one in `src/AppHost/MyBank.AppHost.csproj`. To read one:

```sh
aspire secret list --apphost src/AppHost
aspire secret get Parameters:mybank-core-password --apphost src/AppHost
```

The keys are `Parameters:sqlserver-sa-password` (the administrator, `sa`) and `Parameters:mybank-owner-password`, `-core-`, `-channels-` and `-payments-`. If the store is lost, the logins in the volume keep the old passwords and the schema steps or the hosts fail to sign in: remove the volume, and the next start provisions the server with new ones.

### A host without the AppHost

A host starts from its configuration alone: environment variables, command-line arguments, and the `appsettings.json` of its own build output. It needs:

| Variable | Holds |
|---|---|
| `ConnectionStrings__Core`, `ConnectionStrings__Channels`, `ConnectionStrings__Payments` | One connection string for each module login (`mybank_core`, `mybank_channels`, `mybank_payments`), each with its password, all three to the same database. |
| `ASPNETCORE_URLS` | Where to listen, over plain HTTP, for example `http://127.0.0.1:14410`. |
| `Operator__Url` (`bank-api` only, optional) | The address of the operator listener: one URL, `http://`, a host and a port, with nothing after it, for example `http://127.0.0.1:14412`. Its port is not one of `ASPNETCORE_URLS`. Only operator routes and the health checks are served there. Without it, `bank-api` serves no operator route, and says so once in its log. |
| `Operator__Credentials__<name>` (`bank-api` only) | The secret of the operator credential named `<name>`, which is the operator's name: 32 to 128 letters, digits, `-`, `.`, `_` or `~`. A name is 1 to 35 letters, digits or hyphens. With an operator listener and none, `bank-api` starts, logs a warning, and answers every operator route with `401`. |
| `Channels__Intake__Interval` (`bank-worker` only, optional) | The wait between two ticks of intake, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, one minute. |
| `Channels__Intake__MaxConcurrentRuns` (`bank-worker` only, optional) | How many runs of intake go on at once, a whole number from 1 to 32. Without it, 4. |
| `Channels__Intake__BusinessDateJumpLimit` (`bank-worker` only, optional) | By how many days the backend's business date may move on at once before the bank is held and an operator has to confirm the date, a whole number from 1 to 366. Without it, 5. |
| `Payments__Completion__Interval` (`bank-worker` only, optional) | The wait between two ticks of completion, which brings a payment instruction or a return instruction that has no answer yet to one, and a recall to its outcome, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Each is taken up no sooner than one such wait after it was recorded. Without it, one minute. |
| `Payments__Clearing__Interval` (`bank-worker` only, optional) | The wait between two ticks of clearing, which carries out the settlement windows that an operator asked for, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, 10 seconds. |
| `Payments__Waiting__Limit` (optional) | How long a payment instruction, a return instruction, a recall or a credit of clearing may wait for the backend before `payments:waiting` counts it, as `hh:mm:ss`, from `00:00:01` to `1.00:00:00`, which is one day. Without it, five minutes. |
| `Backend__Name` (optional) | The backend behind the bank: `fineract`, or empty for none. Give both hosts of one bank the same. Without it the host has no backend: `bank-worker` runs neither intake nor completion nor clearing, and `bank-api` answers every payment instruction, return instruction and recall with `503` `unavailable`. |
| `Fineract__BaseUrl` | The base address of Fineract's API, `http` or `https`, for example `http://127.0.0.1:14480/fineract-provider/api/v1`, with no user name, query or fragment. This and the next three are read only with the backend `fineract`, and then all four are needed. |
| `Fineract__Tenant`, `Fineract__User` | Fineract's tenant and user: 1 to 100 letters, digits, `-`, `.` or `_` each. |
| `Fineract__Password` | The password of that user, 1 to 200 characters. |
| `Channels__BackendWatch__Interval` (optional) | The wait between two questions for the backend's business date, as `hh:mm:ss`, from `00:00:01` to `01:00:00`. Without it, one minute. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` (optional) | Where to send telemetry over OTLP, with `OTEL_EXPORTER_OTLP_PROTOCOL` and `OTEL_EXPORTER_OTLP_HEADERS` if needed. Without it, the host sends none. |

A host never holds the owner's or the administrator's connection string (`ConnectionStrings__Owner`, `ConnectionStrings__Admin`). Before it listens, it checks that the schema journal names exactly the scripts its build carries. It exits with `2` when its configuration is wrong, a credential, the operator listener, the backend, or a setting of intake, of completion, of clearing, of waiting work or of the backend watch outside its form included, with `1` when the check refuses or it cannot start, and with `0` when it is asked to stop.

## Run the legacy bank (Fineract)

The legacy core, Apache Fineract, runs on the local machine from its pinned official image. It is started by the legacy tooling under [`legacy/`](legacy/README.md), which has its own solution and shares nothing with the bank:

```sh
dotnet run --project legacy/src/Tooling -- start     # bring Fineract up and wait until it is ready
dotnet run --project legacy/src/Tooling -- stop      # stop it, keeping its data
dotnet run --project legacy/src/Tooling -- remove    # remove it with its data
dotnet run --project legacy/src/Tooling -- rebuild   # build the baseline from nothing: about a quarter of an hour
dotnet run --project legacy/src/Tooling -- report    # write the control report of the last closed business date
```

Fineract's API is then at <http://127.0.0.1:14480/fineract-provider/api/v1>. `rebuild` removes the bank that is there and asks no question. The other verbs, the passwords, backups and tests are described in [`legacy/README.md`](legacy/README.md).

## How it fits together

```
 corporate customer (an outside system)
        │  HTTPS: pull statement feed, send payment instructions
        ▼
 ┌─ MyBank ──────────────────────────────────────────────────────┐
 │  Channel layer API  +  channel store                          │
 │  Payments module ──▶ simulated clearing                       │
 │      │                                                        │
 │  Backend port (anti-corruption layer)                         │
 │      ├──────────────────────┐                                 │
 │  Fineract adapter        New core: customers, accounts,       │
 │      │                   ledger, products, EOD                │
 └──────┼────────────────────────────────────────────────────────┘
        ▼
 Fineract (legacy core, someone else's system)
```

The migration follows the **strangler fig** pattern: build the channel layer on top of Fineract first, let a consumer connect to it, then swap the backend for the new core. The goal is that the consumer does not notice.

## Principles

- **The ledger only appends.** A posting is never updated or deleted; a correction is a new posting. Every posting balances per currency.
- **A served record never changes.** The channel layer owns its own store of statement entries, sequence numbers and idempotency records, so changing the backend changes no entry id and no cursor.
- **The outward contract comes first.** Routes and wire shapes are written and versioned in `docs/contracts/` before any handler, and the same contract tests run against every backend.
- **Business date, not system time.** Business code reads the date through a clock abstraction, so years of EOD can be fast-forwarded in tests.
- **Reconcile from independent paths.** Migration control totals come from the legacy core's own GL and reports, never from what the migration tool extracted.
- **Generic kernel, New Zealand at the edge.** Account number rules, calendar, day count and tax (RWT) are replaceable; New Zealand is implemented first.

## Scope

Deposit side only: customers and CASA accounts, the GL and posting engine, holds and account states, products, accrual and interest, EOD, internal and outward payments through simulated clearing, the corporate channel API, and migration from Fineract with cutover and coexistence.

Out of scope: foreign exchange, loans, cards, AML monitoring, open banking and a real clearing house.

## Technology

.NET with .NET Aspire for local orchestration, a schema kept as numbered SQL scripts (no EF migrations), OpenTelemetry over OTLP, and Apache Fineract run from its pinned official image as the legacy core. The remaining choices are settled in the foundation ADRs.

## Roadmaps

The work is planned as roadmaps, one open at a time, each closing with a demo:

| # | Roadmap | Closing demo |
|---|---|---|
| 1 | Legacy bank (LG) | One command rebuilds the same Fineract bank, with several days of business. |
| 2 | Channel layer (CH) | Inward, outward and returned payments through the channel layer, with Fineract behind it. |
| 3 | Core ledger (CL) | Post, reverse, back-date; the trial balance balances and the subledger agrees with the GL. |
| 4 | Products and EOD (PE) | Fast-forward a year: interest and tax match a hand calculation; EOD catches up after downtime. |
| 5 | Migration (MG) | A one-command local mock run passes every level of reconciliation and the parallel run. |
| 6 | Cutover (CO) | A consumer stays connected while the backend changes from Fineract to the new core. |
| 7 | Coexistence (CX) | Routing by account across both cores, migration in batches, a rehearsed network outage. |

See [`docs/roadmaps/README.md`](docs/roadmaps/README.md) for the full map.

## Documentation

Everything formal lives in [`docs/`](docs/README.md):

- [`docs/README.md`](docs/README.md): conventions and current work
- [`docs/overview.md`](docs/overview.md): what the system is and the directions already settled
- [`docs/glossary.md`](docs/glossary.md): the terms every other document uses
- [`docs/adr/`](docs/adr/README.md): architecture decisions
- [`docs/roadmaps/`](docs/roadmaps/README.md): the plan of work
- [`docs/consumers/`](docs/consumers/mywealth.md): what outside systems need from the bank

## Disclaimer

MyBank is a learning project. It is not a real bank, it holds no real money, and it is not meant for production use.
