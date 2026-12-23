---
title: Glossary
status: draft
language: en
created: 2026-12-16
updated: 2026-12-23
related:
  - docs/README.md
  - docs/consumers/mywealth.md
---

# Glossary

The terms every document, commit and identifier in this repository uses. One row per term: what it means, and what it is **not**.

- A term that is missing is added in the same change that first needs it.
- Many of these terms are fixed before the design that will fill them in. When an ADR or a spec sharpens a meaning, the row is updated in that change.
- Other systems have their own words. The bank does not adopt them. The mapping from MyWealth's words to these is in [consumers/mywealth.md](consumers/mywealth.md).

## The system and its parts

| Term | Meaning | Is not |
|---|---|---|
| Modular monolith | The shape of this system: modules divided by what each part of the bank does, with boundaries kept in code and in the database, composed into two hosts and deployed together. | Microservices: modules do not reach each other over a network. Not a layered monolith either: the first division is by module, not by technical layer. |
| Core | The system of record for customers, accounts and the ledger: products, postings, interest, EOD. | The channel layer or the payments module. Not a host either. |
| New core | The core built in this repository: one module, made of the core projects (`Core.*`). | Fineract. |
| Core project | One of the projects that make up the new core, for example `Core.Ledger` or `Core.Accounts`. Core projects share the `core` module schema and may share a database transaction. References between them go one way, with the ledger at the bottom. | A module. The module is the new core as a whole. Not a layer: core projects are divided by what the bank does. |
| Legacy core | The core being migrated away from. Here it is an Apache Fineract instance. | Old code in this repository. |
| Fineract | Apache Fineract, an open-source core banking system, run from its pinned official image as the legacy core. | Part of this system. It is someone else's: not forked, not patched, and its database is not written to. |
| Channel layer | The bank's outward API for corporate customers, with its own store. It is the long-lived integration layer. | A stateless gateway, and not part of the core. |
| Channel store | The channel layer's own storage, in the `channels` module schema: statement entries with their entry ids, sequence numbers and statement balances; for each feed its intake position, its serving limit and the results of its backend balance checks; corporate customers, the accounts each may use, and their credentials, each as a credential id and the hash of a secret. | A cache of the backend. It is the system of record for what has been served to clients. Not the payments module's store either, which keeps payment instructions, payment ids and idempotency records. It holds no secret. |
| Payments module | The module that takes payment instructions, keeps them idempotent, sends them through clearing and handles returns. | Part of the core. The core only keeps accounts and records postings. |
| Backend | A core as the channel layer and the payments module see it, behind the backend port. There are two: Fineract, through the Fineract adapter, and the new core, through the new-core adapter. | A database. |
| Backend port | The interfaces through which the channel layer and the payments module reach a core, in the bank's own terms. It has a project of its own (`Backends.Port`) and is the anti-corruption layer in front of a core. | Fineract's API, or the new core's public interface. Not owned by the channel layer or by a core. |
| Fineract adapter | The implementation of the backend port that talks to Fineract. Temporary: it is deleted after cutover. | The legacy tooling in `legacy/`. |
| New-core adapter | The implementation of the backend port that calls the new core in the same process (`Backends.NewCore`). | Part of the new core. The new core does not know the backend port exists. |
| Module | A part of the system, divided off by what it does, with a public interface and a boundary kept in code by project references: the new core, the channel layer, the payments module, an adapter. A module that keeps data has its own module schema. Most modules are one project; the new core is several. | A process. Several modules run in one host. Not a technical layer. |
| Module schema | The named schema in the bank's database that holds one module's tables: `core`, `channels`, `payments`. Only its module reads or writes it, connecting as its module login. | The database schema as a whole, which is the set of schema scripts. |
| Public interface | The public types of a module: what another module may call or listen to. Everything else in the module is internal. | The outward contract, and not the backend port. |
| Domain code | The types and the calculation in a project that hold business rules and need no I/O, kept in a namespace of that project named `Domain`, or below one. | A project. There is no domain project, and no application or infrastructure project. |
| Business code | The code of the projects that hold the bank's business: the nine projects above the hosts in the ADR on modules and hosts (`Primitives`, `Platform`, the core projects, the backend port and its adapters, `Payments`, `Channels`). Domain code is part of it. The architecture test checks that it reads no clock of the operating system. | The hosts, `ServiceDefaults`, `SchemaApplicator`, `AppHost` or `Migration`, which start, configure or prepare the bank. Not test code either. Not the same as domain code, which is only the part of it that needs no I/O. |
| Internal event | A fact one module publishes for modules that reference it, delivered inside the system through the outbox. | Part of the outward contract. Nothing is pushed to a consumer. |
| Outbox | The record of internal events a module writes in its own module schema, in the same transaction as the change each event reports, for delivery afterwards. Delivery is at least once. | A message broker, and not an idempotency record. |
| Host | A running process. There are two: `bank-api` and `bank-worker`. | A project or a module. |
| AppHost | The program (`AppHost`) that starts the local run: a SQL Server container, then the schema applicator, then the two hosts. A development tool. | A host, in spite of its name. It is never deployed, and a host needs no AppHost in order to start. |
| Local run | The bank on a developer's machine, started by the AppHost, with a SQL Server container and a database `MyBank` of its own. | A test run, which uses a test server. Not the VPS. |
| Operator route | A route of `bank-api` through which an operator looks at the bank or acts on it, such as the one that starts a feed. A spec adds one when it needs it. Its path begins with `/operator/`, it is served at the operator listener, and it needs an operator credential. It can do only what its module's rules allow any caller. | Part of the outward contract: the contract description does not have it, and no corporate customer may call it. Not a health check. Not a way round a rule of the bank. |
| Operator frame | The code in `Platform` that every request to an operator route passes through. It checks the operator credential first, finds the route, turns a fault into an error, and logs who asked. | The frame of the outward contract, which is in `Channels`. It knows no route and no module. |
| Operator | A person of the bank's own staff, or a tool that such a person runs. An operator calls operator routes, under a name that the bank records with what the operator did. | A corporate customer, and not a consumer. |
| Operator listener | The address at which `bank-api` serves operator routes, apart from the address at which it serves the outward contract. No other machine can reach it. | Where a consumer calls. `bank-worker` has none. |
| Operator credential | What an operator presents to an operator route: a secret, configured in `bank-api` under the operator's name. Each operator has one of their own. It stays configuration, also now that a corporate customer's credential is kept in the channel store. | A corporate customer's credential. Neither opens what the other opens. Never in git, in a log entry, in a response or in a record. |
| Request id | The id an operator makes up for a request that asks for an event, such as an inward payment, so that the same request sent twice is carried out once. | An instruction id, which a corporate customer gives a payment instruction. Not needed for a request that names a state, such as "this account has a feed". |
| Health check | A route of a host that says whether the host can do its work now: `/alive` for the process, `/health` for what the host depends on. | Part of the outward contract. Not the start-up check, which is made once, before the host listens. |
| Backend watch | The work, in each host that has a backend, that asks the backend port for the backend's business date at an interval and reports it: in the health check `channels:backend`, in the log and as a metric. With the date it reports when the backend last answered it, and since when it has not. It keeps all of it in memory only, and nothing decides by it. | A business date of the channel layer's own: the channel layer keeps none. Not intake, and not a check of whether a feed agrees with the backend. |
| Architecture test | The test that checks the references between projects against the allow-list in the ADR on modules and hosts, that domain code does no I/O, that no project maps, or names in SQL, a table the project does not own, that business code does not read the operating system's clock, that no SQL written in code reads the database server's, and that no code outside `Primitives` puts an amount through binary floating point or rounds one. It reads project files for the first of these and compiled assemblies for the rest. | A test of behaviour. |
| Legacy tooling | The tools in `legacy/` that run and fill Fineract: the compose file, reference data, the generator, the control reports. | Part of the bank. It references nothing under `src/`. |
| Legacy bank | The bank as it is before the migration: Fineract, with the reference data, customers, accounts and business that the legacy tooling put into it. The LG roadmap builds it. | The legacy core alone, which is the software. Not the new core, and not a second bank beside this one. |
| Reference data | What a core must hold before the first customer or account is opened: the currencies it keeps accounts in, its chart of accounts, its products, its tax settings, and the settings of the core itself. For the legacy bank the legacy tooling loads it into Fineract (LG2). | A customer, an account or a transaction. Not the configuration of a host. Not the table of currencies the system can represent, which is code (the ADR on money). |
| Generator | The part of the legacy tooling that makes the legacy bank's customers, accounts and daily business from a seed, and books them through Fineract's API. The same seed gives the same business. | The migration tool, and not a source of dirty data. It books only what an ordinary day holds. |
| Generator reference | The text by which the generator names one step of its plan, such as `GEN-20261101-00042`. A transaction the generator books carries it in Fineract, as its external id. | A booking reference, which the payments module issues. Not shown to a client. |
| Advance | What the legacy tooling does to end one business date in Fineract: the interest that is due and the one job of Fineract the bank uses, and then the move of Fineract's business date to the next calendar day. Only the legacy tooling moves that date, one day at a time and never back (LG4). | EOD, which is the new core's and closes a business date there. Not fast-forward, which is a calendar mode of the new core. Fineract keeps no state for it and takes writes while it runs. |
| Baseline | The legacy bank as one command of the legacy tooling builds it from an empty Fineract, for a given seed. It can be built again at any time and comes out the same. | A data set that is kept. Once anything but that command has written to Fineract, what is there is no longer the baseline. |
| Live check | A test of the legacy tooling that runs against a real Fineract, named by an environment variable. Without the variable it is skipped, and the test run says so. A live check of LG1 to LG5 only reads. | Part of CI: no automated run needs a Fineract. Not a test against canned responses, which is how the tooling's calls are tested everywhere else. |
| Behaviour check | A live check that writes: it makes Fineract do one thing, on a customer and an account it opens for itself, and compares what Fineract then holds with a rule of the LG6 spec. It runs only when a second environment variable allows it to write. | A live check that only reads. Not run against a bank that has to stay the baseline: after a behaviour check the bank is no longer the baseline. Not a test of the tooling's own logic. |
| Fineract stand-in | A library in the bank's tests (`FineractStandIn`): a small HTTP server that holds accounts, transactions and journal entries in memory and answers the routes the Fineract adapter calls, as the LG6 spec says Fineract does. From CH4 on it also takes the adapter's deposits and withdrawals. A test puts it into a state through hooks. The adapter's tests, the hosts' tests and the contract tests run against it. | Fineract, or a copy of it: it does only what a rule of LG says. Not the stand-in of the legacy tooling's tests, with which it shares nothing. Not the canned backend, which stands in for the backend port. |
| Legacy-bank check | A test of the bank, under `tests/`, that runs against a real legacy bank, named by environment variables of the bank's own. Without them it is skipped, and the test run says so. A legacy-bank check of CH9 only reads. One that writes, from CH4 on, needs a third variable. | A live check, which is a test of the legacy tooling. Not part of CI, and not a contract test: those run against the Fineract stand-in. |
| Migration tool | The command that extracts from the legacy core, transforms, packages and loads into the new core. It runs and exits. | A schema tool. See "Migration". |

## Database

| Term | Meaning | Is not |
|---|---|---|
| Schema script | A numbered SQL file in `database/schema/`, owned by one project or by the database as a whole. The set of them is the truth about the database schema. Once on `master` it never changes. | An EF migration, and not a fix to business data. |
| Schema applicator | The command (`SchemaApplicator`) that provisions the bank's database and applies schema scripts in order, each one once, refusing a script that has changed since it was applied. | The migration tool. Not run by a host. |
| Schema journal | The table in which the schema applicator records each schema script it has applied, with a hash of its text. | The outbox, and not a record of business data. |
| Start-up check | The check a host, and the migration tool, makes before it starts: the schema journal names exactly the schema scripts its build carries, with the same hashes. A host that finds a difference does not start. | Applying. The check changes nothing. Not a health check either. |
| Provisioning | Creating the bank's database, with its settings, and the bank's logins on a SQL Server instance. The only step that needs an administrator of the instance. | Applying schema scripts. |
| Owner login | The login that owns the bank's database (`mybank_owner`). The schema applicator, backup and restore connect as it. | A login a host uses, or an administrator of the instance. |
| Module login | The login a module connects to the database as. It may read and write only in its own module schema, may read the schema journal, and may not change the schema. | The owner login, and not a credential of a corporate customer. |
| Reset | Dropping the bank's database on the local machine and building it again from the schema scripts. | A rollback. The database on the VPS is never reset. |
| Test server | The SQL Server that one run of a test project uses, holding nothing but test databases: the one named by `MYBANK_TEST_SQLSERVER`, or a container the run starts for itself. | The SQL Server of the local run, which the AppHost starts. Not the instance on the VPS. |
| Test database | A database on a test server, made for one test project's run or for one test, provisioned and built by the schema applicator, and dropped afterwards. Its name begins with `MyBankTest_`. | `MyBank`. It is never cleaned and used again. |

## Customers and accounts

| Term | Meaning | Is not |
|---|---|---|
| Customer | A person or organisation that holds accounts at the bank. | A user of some other system. The bank does not know whose money a corporate customer holds. |
| Customer number | The identifier a core gives a customer. In the legacy bank the generator makes it (`C000001`), and Fineract holds it as the customer's external id. | An account number: one customer can hold several accounts. Not Fineract's own id of the customer, which is not the same in two builds of the legacy bank. |
| Corporate customer | A customer that uses the channel layer's API, with its own credential. The channel layer keeps one record of it: its corporate customer id, the accounts it may use, and its credentials. | A tenant. The bank has no tenants. |
| Corporate customer id | The channel layer's id for a corporate customer: 1 to 35 small letters, digits and hyphens, given by the operator who makes the record. It never changes and is never given to another. It is the id the channel layer hands to the payments module with an instruction. | A customer number, which a core gives. Not shown to a client, and not a credential. |
| Credential | What a corporate customer presents to the channel layer: a secret that the bank issued, sent with each request in the header `Authorization` with the scheme `Bearer`. An operator issues it for one corporate customer and can withdraw it. The bank keeps a credential id and the hash of the secret, and never the secret. A corporate customer has one, and a second while the first is being replaced. It says which corporate customer is asking, and that corporate customer's record says which accounts it may use. | Shared between customers, or stored in git. Not an operator credential, which opens operator routes and nothing of the outward contract. Not a token that ends by itself: it is good until it is withdrawn. Nothing that a client holds belongs to it: a cursor and an instruction id are the corporate customer's. |
| Credential id | The channel layer's id for a credential: 32 hexadecimal digits, made when the credential is issued. It is the first part of the secret, and it names the credential to an operator, in a log entry and in a trace. | A secret: knowing it opens nothing. Not the corporate customer id, and not on any route of the outward contract. |
| Account | A current or savings account (CASA) held by a customer, in one currency. | A GL account, and not a loan. |
| Account number | The identifier of an account in the form the market uses. For New Zealand: `BB-bbbb-AAAAAAA-SSS`. | An internal key, and not an IBAN. |
| Product | The set of parameters an account runs under: interest rates and tiers, day count, tax treatment, fees. | An account. Many accounts share one product. |
| Balance | The sum of all postings to an account up to a given value date. | The available balance, and not the statement balance. |
| Available balance | The balance less holds, plus any overdraft limit. It is what a debit is checked against. | The balance. |
| Hold | An amount set aside on an account. It lowers the available balance. | A posting. A hold moves no money. |
| Account freeze | A restriction on one account that blocks debits, or all activity. | The freeze window of a cutover. |
| Dormant account | An account with no customer activity for the period its product sets. | A closed account. |
| Closed account | An account that accepts no more postings. | Deleted. Its history stays. |

## Ledger

| Term | Meaning | Is not |
|---|---|---|
| Ledger | The append-only record of every posting: the GL and the subledger together. | A table of balances. Balances are derived from postings. |
| Posting | One balanced set of posting lines, recorded as a whole. Debits equal credits for each currency. It is never updated or deleted. | A statement entry, a payment instruction, or a Fineract transaction. |
| Posting line | One debit or one credit of an amount in one currency, against one GL account and, where it applies, one account. | A posting. A line does not balance alone. |
| GL | The general ledger: the bank's own books, by GL account. | The subledger. |
| GL account | An account in the bank's chart of accounts, for example customer deposits or interest expense. | A customer's account. |
| Subledger | The per-account detail behind a GL account. The sum of the accounts' balances must equal that GL account's balance. | A second set of books that can drift from the GL. |
| Trial balance | The list of every GL account's balance on a date. Total debits equal total credits, for each currency. | Proof that each posting was right, only that the books balance. |
| Reversal | A new posting that cancels an earlier one. | An update or a delete. |
| Back-dated posting | A posting whose value date is before the business date it is booked on. | A change to history. It is appended like any other posting. |
| Value date | The business date from which a posting counts for balance and interest. On a statement entry it is a bank business date, with no time-zone conversion. | The booking date, and not a UTC date. |
| Booking date | The business date on which a posting was recorded. The ledger sets it; no caller passes it in. | The value date, and not the system time. |
| Settlement account | A GL account that holds money on its way through clearing. In the legacy bank it is the GL account `Settlement`, against which Fineract books every deposit and every withdrawal. | A customer's account. Not something a settlement window books on: the bank asks a backend for no booking between GL accounts. |
| Migration transit account | A GL account that opening postings are booked against during a migration. Its balance is zero when the migration is complete. | A place for differences to stay. |

## Money

| Term | Meaning | Is not |
|---|---|---|
| Currency | A currency the system can represent, named by its ISO 4217 code (`NZD`, `USD`) and carrying the decimal places of its minor unit. Every amount is in exactly one. | Something the bank converts. There is no exchange rate, no base currency and no total across currencies. |
| Minor unit | The smallest amount of a currency that can be posted or paid: one cent for NZD and USD. Its number of decimal places comes from ISO 4217. | The same for every currency. The yen has no decimal places. |
| Money | An amount in one currency, in whole minor units. Every posting line, balance, hold, statement entry and payment instruction holds money. | An unrounded amount, and never a bare number without its currency. |
| Unrounded amount | An amount in one currency kept to eight decimal places: the result of a calculation, such as a day's interest or an account's accrued interest. | Money. It is never posted, paid or shown to a consumer, and it becomes money only by rounding. |
| Rounding | Turning an unrounded amount into money: to the nearest minor unit, with a half going away from zero. Only the code that calculated an amount rounds it, once, as late as possible. | Something done to an amount the bank was given. Such an amount is taken as it is or refused. |
| Rounding difference | What a rounding leaves out: the unrounded amount less the money it became, at most half a minor unit either way. It is dropped before anything is posted. | A posting. The bank has no GL account for rounding differences. |

## Time

| Term | Meaning | Is not |
|---|---|---|
| Business date | A core's current day of business: a calendar date with no time of day and no time zone. Every calendar day is one, weekends and public holidays included. It is open, or closing while EOD runs on it, and it moves only when EOD finishes. Each core keeps its own; the bank's business date is that of the backend in use. On the real calendar it follows the New Zealand date and is never ahead of it. | The system time. The two differ after midnight, during an outage, and under fast-forward. Not a working day either. |
| System time | The instant on the clock, in UTC. Used for timestamps, time-outs and schedules. | The business date. No booking date or value date is worked out from it, and it never decides the order of records. |
| Clock | The two things through which business code reads time: .NET's `TimeProvider`, handed in by the host, for the system time; and the core that keeps it, for the business date (the ledger inside the new core, the backend port outside it). | One interface. Not the operating system's clock either: business code never reads that directly. |
| Bank's time zone | The time zone in which the bank's calendar days begin and end: `Pacific/Auckland`. One configured value. | The time zone of a server or of a consumer. System time is in UTC. |
| Working day | A business date on which a given activity takes place, by a calendar that the activity's spec names. No activity has such a calendar yet: a settlement window happens when it is asked for, whatever the day. | A business date. Every calendar day is a business date. |
| EOD | End of day: the batch that closes one business date and opens the next. One run closes exactly one business date. On the real calendar `bank-worker` starts it when the business date is due. | A job tied to midnight, or one started from outside the bank. |
| Business date lock | The application lock that guards the new core's business date. Every change to the new core takes it in shared mode, so changes do not wait for each other. A change of the business date's state (EOD starting on a date, EOD closing it) takes it in exclusive mode, for that change only. It is released when its transaction ends. | A lock held for the length of EOD. While a date is closing, its state keeps business out, not the lock. |
| Closing | The state of a business date from the moment EOD starts on it until EOD has finished. The new core takes no change from outside EOD while its business date is closing. | Closed. A closed business date is in the past and is never opened again. |
| Calendar mode | Whether a core's database is on the real calendar or in fast-forward. It is chosen when the core's first business date is set, and never changes. | A setting of a host. It belongs to the database. |
| Real calendar | The calendar mode in which a business date can close only when it is due. The VPS is always on it. | Fast-forward. |
| Due | Said of a business date, on the real calendar, once the system time has reached the EOD start time on the calendar day after it, in the bank's time zone. A business date that is due takes no new business, and EOD runs for it. | Closing. A date can be due before EOD has started on it. |
| EOD start time | The time of day, in the bank's time zone, at which the business date of the day before becomes due. Configuration, `00:00` by default. | A promise that EOD runs at that time. EOD runs once the date is due and `bank-worker` is up. |
| Catch-up | Running the EODs that were missed during an outage, one per business date, in order. The new core takes no new business until it is done. | One combined run, or a skip to today. |
| Fast-forward | The calendar mode in which a business date closes when a test or an operator asks, without waiting for the calendar. Used in tests and local runs. | A change to the system time, which stays real. Not possible on the VPS, and not allowed while a real consumer is connected. |

## Interest and tax

| Term | Meaning | Is not |
|---|---|---|
| Accrual | Interest earned for a day and recorded, not yet paid to the account. It is an unrounded amount, and so is an account's accrued interest, the sum of its accruals since the last interest payment. | Money the customer can spend. |
| Interest payment | The posting that pays accrued interest into the account: the accrued interest, rounded to money. | The accrual. |
| Day count | The convention for turning an annual rate into a day's interest, for example actual/365. | A count of business dates. |
| RWT | Resident withholding tax: New Zealand tax withheld from interest at the customer's rate and reported to Inland Revenue. | A fee. Not the legacy bank's withholding tax, which has one rate for every customer and stands in for RWT there (LG2). |
| DCS | The New Zealand Depositor Compensation Scheme. It needs a single view of each customer's deposits. | Part of the generic kernel. It is a New Zealand edge feature. |

## Statements

| Term | Meaning | Is not |
|---|---|---|
| Statement feed | The incremental JSON API from which a corporate customer pulls the statement entries after a cursor. An account's feed is its statement entries in the order of their sequence numbers. It is answered from the channel store alone. | The end-of-day statement, and not a push. |
| Statement entry | One line of an account's feed, kept in the channel store. Intake makes it from one piece of a backend's activity. It never changes and is never deleted once it is in the store, served or not. | A posting. An entry is the channel layer's record; a posting is the core's. |
| Entry id | The id the channel layer gives a statement entry when it appends it. Unique among all entries of all accounts, for ever, and never changed, across any change of backend. It carries no meaning. | The sequence number, and not the backend's id for the same event. |
| Sequence number | The position of a statement entry in its account's feed. The first is 1. It only grows, per account, and has no gaps. | Shown to clients as a number. Clients see a cursor. |
| Cursor | The opaque string a client gets with each page and sends back to get the next. It stands for a place in one feed, just after one entry or at the start, and it never expires. It is at most 200 characters, each one that needs no escaping in a URL. | Something a client may parse or build. Not a right to read a feed: that comes from the credential. Not the intake position. |
| Statement balance | The balance of an account's feed as at one sequence number: the feed's starting balance, plus the credits and less the debits of its entries up to there. The channel layer adds it up in its own order and stores it with the entry. | The backend's running balance, and not the available balance. |
| Source reference | What a statement entry came from: the backend, and that backend's own id for the activity. After a change of backend new entries name the new backend; no entry id changes. | Shown to clients. Not the booking reference, which the bank issues. |
| Intake | The work, done in `bank-worker`, in which the channel layer reads a backend's new activity for one feed and appends statement entries. Each piece of activity becomes exactly one entry, and none is skipped. | A pass-through. Intake never rewrites an entry already stored. |
| Activity | What a backend has recorded for one account, as the backend port gives it: a list that only grows, of items in the order in which the backend recorded them. Each item is a movement or an undoing. | Fineract's transactions or the new core's postings. An adapter turns those into activity. A hold is not activity. |
| Movement | An item of activity: money that came into an account or left it, with a direction, an amount, a booking date, a value date and a kind. Intake makes one statement entry from it. | A posting, or a payment. Not a statement entry: that is the channel layer's record of it. |
| Undoing | An item of activity that takes back one earlier movement, which it names by its source reference. Intake makes one statement entry from it, in the other direction, whose return of is the entry of that movement. | A change to an entry. Not a return of a payment, which is a new movement that the payments module asked for. Not a reversal, which is the ledger's word. |
| Intake run | One pass of intake over one feed: it reads the backend's activity from the feed's intake position to its end, takes it in page by page, and ends with the backend balance check. A feed has one at a time. | A tick, which is the moment `bank-worker` starts a run for each feed. Not EOD. |
| Intake position | How far intake has read in a backend's activity for one feed. The backend's adapter makes it; the channel store keeps it and does not read it. | A cursor, which is a client's place in a feed. Not a sequence number. |
| Backend balance check | The comparison, at the end of each intake run, of the feed's last statement balance with the backend's balance for the account. The serving limit moves only when the two are equal. On a difference the feed is stopped and an alert is raised. | A reconciliation done by the customer. It has no tolerance. |
| Serving limit | The highest sequence number of a feed that may be served: the feed's last sequence number at the last backend balance check that agreed. Entries after it are in the channel store and are not served yet. | The feed's last sequence number. |
| Stopped feed | A feed whose intake found a difference in the backend balance check, or met activity it could not take in. Entries up to the serving limit are still served; a request for what comes after gets an error. It starts again when a check agrees. | A feed that is only behind, because intake has not run yet or the backend cannot be reached. That is not an error. Never shown as an empty page. |
| Alert | What the bank does when a feed stops: a log entry of level `Error`, a metric, and a health check that is degraded for as long as the feed is stopped. | A message sent to a person. Nothing is sent to anyone. Not what the bank reports of a feed that is only behind, or of waiting work: those change no feed and stop nothing. |
| Correcting entry | A statement entry that puts right a fault of the channel store itself. An operator appends it, to a stopped feed, with the reason. It is the only entry with no activity of a backend behind it. None has been built. | An entry made from an undoing, which a backend's change of history brings. Never a change to an earlier entry. |
| End-of-day statement | The formal statement for one business date, as a camt.053 XML document. | The statement feed. |

## Payments

| Term | Meaning | Is not |
|---|---|---|
| Payment instruction | A corporate customer's request to pay money out of its account. It lives in the payments module. | A posting, and not proof that the money has left. |
| Payee | Who a payment instruction pays: a name and an account, as the customer gave them. The bank keeps both unchanged and does not check them. On the debit entry the payee is the counterparty. | The payer, who is the counterparty of a credit entry. Not a customer of the bank, unless it happens to be one. |
| Instruction id | The id the customer gives a payment instruction or a return instruction, unique for that corporate customer among both. It is the idempotency key and is echoed as the end-to-end id. An answer, accepted or rejected, uses it up. | The payment id. |
| Idempotency record | The instruction id of a payment instruction or of a return instruction, its content as received and its first answer, kept by the payments module so that the same instruction id with the same content always gets the first answer. It is written before the bank acts on the instruction and is never deleted. | A cache that may expire while the customer can still retry. Not a stored copy of a response, and not kept by the channel layer. |
| Completion | The work, done in `bank-worker`, that takes up a payment instruction or a return instruction left without an answer, and a recall left without an outcome, and asks the backend for its booking again, with the same booking reference, until it has one. | Clearing: completion brings an instruction to accepted or rejected and no further. Not a second payment. |
| Waiting work | An instruction with no answer, a recall with no outcome, or a clearing booking that the backend has not made. The health check `payments:waiting` says how much of it has waited longer than a limit, and since when. | A clearing booking that waits for a settlement window: an operator asks for the window. Never given up, and never ended by the check. |
| Payment id | The id the payments module gives a payment instruction or a return instruction when it first records it. Every answer carries it, a rejection too. | The instruction id, and not a booking reference. |
| Booking reference | The id the payments module gives each booking it asks a backend to make, recorded before the call: the text `MB-` and 32 hexadecimal digits. The backend makes the booking once however often it is asked, and gives the reference back with the activity. That is how intake finds the payment behind a statement entry. In Fineract it is the external id of the savings transaction. | The payment id: one payment instruction can have several bookings. Not the source reference, not a generator reference, and never shown to a client. |
| Booking | One debit or one credit of one account that the payments module asks a backend to make, under a booking reference. The backend dates it with its own business date. The port answers booked, refused with a reason, or try again later. | A posting, which is the new core's record, or a statement entry. Not a transfer between two accounts. |
| End-to-end id | The customer's own reference for a payment, carried unchanged to the statement entry the payment produces. | Created or changed by the bank. |
| Accepted | The bank's answer that it has taken a payment instruction. It is given once the debit is booked in the backend, and it never changes. Every accepted instruction ends in at least one statement entry. | Paid. Whether the money left is told by the statement feed. |
| Rejected | The bank's answer that it will not carry out a payment instruction, with a rejection reason. Nothing is posted. The answer is kept: the same instruction id gets it again, whatever has changed since. | A failed call. A failed call has no answer, and the customer retries it. |
| Rejection reason | Why an instruction was rejected: a code of ISO 20022's external code set for status reasons, such as `AM04` when the account does not hold the money, or `AG09` when a return instruction names no inward payment of the account. | A return reason, which says why a payment came back or went back. Not the text of an error. |
| Outward payment | Money leaving an account to an account elsewhere. It shows as a debit entry. | An internal transfer between two accounts of the bank. |
| Inward payment | Money arriving in an account from elsewhere, through clearing. The payments module keeps it, with its payer, from the moment simulated clearing is told of it. Its credit is booked at the next settlement window, and it then shows as a credit entry whose counterparty is the payer. It goes back to its payer at most once, in whole: by a return instruction, or by a recall. | A credit that a core books for itself, such as interest or a deposit of the generator: that has no payer. Not a payment instruction: nobody at this bank asked for it. |
| Inward payment id | The id the payments module gives an inward payment when it records it. An operator is told it. | A payment id, which a payment instruction has. Not an entry id, and never shown to a client. |
| Payer | Who an inward payment comes from: a name and an account, in full, as clearing gave them. In simulated clearing that is as the operator who injected the payment gave them. The bank keeps both unchanged and does not check them. On the credit entry the payer is the counterparty, and so on the debit entry by which the payment goes back. | The payee, who is the counterparty of the debit entry of a payment instruction. Not a customer of the bank, unless it happens to be one. |
| Return | A statement entry that sends back an earlier entry. It carries a return of, and a return reason when it sends a payment back, to this bank or from it: an entry made from an undoing has none. | A reversal. A return is a new movement of money; a reversal cancels a posting. |
| Return of | On a statement entry, the entry id of the entry it returns. | The end-to-end id. |
| Returned outward payment | An outward payment that came back, for example because the receiving bank refused it. It shows as a credit entry whose return of is the payment's debit entry, with a return reason and with the end-to-end id, the counterparty and the reference of that entry. A payment comes back in whole, at most once, and only after a settlement window has sent it. | A rejected instruction. A rejection happens before anything is posted. Not an undoing, which a backend's change of history brings. |
| Return reason | Why a payment came back or went back: a code of ISO 20022's external code set for return reasons, such as `AC04` on an outward payment that came back because the payee's account is closed, `MS02` on an inward payment that the customer sent back, and `FOCR` on one that was recalled. The payments module keeps or gives it, and the entry that sends the payment back carries it. | A rejection reason, which says why an instruction was not taken. An entry made from an undoing has none. |
| Sent | Said of an accepted payment that a settlement window has taken: it has left the bank through clearing, and from then on it can come back. It is a state that the payments module keeps. An accepted return instruction is sent in the same way, and never comes back. | Paid: the bank does not know whether the payee has the money. Not an answer, and not shown to a client: the outward contract has no state of a payment. |
| Return of an inward payment | An operation by which a corporate customer sends an inward payment back to its payer, in whole, naming the credit entry in a return instruction. The bank finds the payer. It shows as a debit entry whose return of is the credit entry, with the instruction id as its end-to-end id and the return reason `MS02`. | An ordinary payment instruction. It has no payee. Not a recall. |
| Return instruction | The instruction by which a corporate customer asks for the return of an inward payment: an instruction id, and the entry id of the inward payment's credit entry. It lives in the payments module beside payment instructions: it shares their instruction ids, has a payment id, and gets one answer, accepted or rejected. | A payment instruction: it has no payee and no amount. Not the record that an outward payment comes back. |
| Recall | A debit that takes back an inward payment, in whole, at the request of the payer's bank. In simulated clearing an operator asks for it, once for an inward payment. The bank books it at once when the account holds the money and the customer has not sent the payment back. Its return of is the original credit entry, it has no end-to-end id, and its return reason is `FOCR`. | Started by the customer. Not booked when the account cannot cover it: the operator is then told so. |
| Return debit | A booking that would send an inward payment back: the debit of a return instruction, or the debit of a recall. The payments module keeps its state: asking, booked or refused. An inward payment has at most one that is asking or booked, so it goes back once, and one that the backend refused keeps nobody from asking later. | A clearing booking: it is asked for at once and waits for no settlement window. Not the debit of a payment instruction. |
| Simulated clearing | The bank's stand-in for interbank clearing, in the payments module. An operator stands for the other banks: the operator injects inward payments, says which outward payment comes back, recalls an inward payment, and asks for settlement windows. | A real clearing house, and not any simulator another system uses. It does nothing by itself: it reads no payee's account, and delivers no payment between two accounts of this bank unless an operator injects it. |
| Settlement window | A moment at which simulated clearing settles a batch. It has a window number. An operator asks for one, and `bank-worker` carries it out. | Real-time payment. Not at a fixed time of day yet: that waits for a backend whose business date follows the real calendar. It belongs to no business date: each booking it makes has the date the backend gives it. |
| Batch | What one settlement window settles: the accepted payments that were waiting at its cut-off, which it sends, and the clearing bookings that were waiting, which it asks the backend to make. | A migration batch, which is a package. Not a page of intake. |
| Clearing booking | A booking that waits for a settlement window: the credit of an inward payment, or the credit that sends an outward payment back. The window that takes it asks the backend for it, again and again until it is made. | The debit of a payment instruction, which is booked in the request that brings the instruction. Not a booking between GL accounts. |

## Outward contract

| Term | Meaning | Is not |
|---|---|---|
| Outward contract | The routes and wire shapes the channel layer offers, kept in `docs/contracts/` with a version. Every one of its routes has a path that begins with `/v<major>/`. | The backend port, which is internal. Not an operator route or a health check. |
| Contract description | The OpenAPI document that describes one major version of the outward contract, in `docs/contracts/v<major>/openapi.yaml`. It is written by hand, before the code, and says what each field means as well as its type. | Generated from code, and no code is generated from it. Not a spec: it has no `status`. |
| Contract example | A file beside the contract description that holds one request body or one response body, valid under the description. A consumer may copy it for its own tests. | A test. The contract tests check the examples. |
| Contract version | The version of the outward contract, `MAJOR.MINOR.PATCH`. It is described when it is in the contract description, and has landed when the spec that brought it has landed. | The version of a build, and not a document `status`. |
| Major version | The first number of the contract version, and the first part of every route's path (`/v1/`). It moves only for a breaking change. What a client holds (entry ids, cursors, payment ids, idempotency records) is good under every major version. | A copy of the bank. Two major versions read the same stores. |
| Breaking change | A change to the outward contract that a client built for an earlier version, and keeping the rules for clients, could notice: something removed or renamed, a meaning changed, a request refused that was accepted, a promise about a response made weaker. It needs a new major version. | A compatible change: a new route, a new field, a new value of an open enumeration, a new error kind. |
| Result | A response with status `200`: the bank did all of what the route is for, and the body is its whole answer. A rejection and an empty page are results. | An error. |
| Error | A response with a `4xx` or `5xx` status and a problem details body: the bank did not answer. It carries nothing of a result, and it does not say that nothing happened. | A rejection, which is an answer. Never an empty page. |
| Error kind | The fixed word in an error that says which case it is (`unknownCursor`, `unavailable`). With the status, it is all a client decides by. | The text of an error, which is for a person and may change. |
| Failure | What a client holds when it has neither a result nor an error: no response, a time-out, a response it cannot read. It treats a failure as an error, stores nothing and comes again. | A result. Never read as an empty page. |
| Open enumeration | An enumeration in a response that may gain a value in a minor version. The contract description says what a client does with a value it does not know. A closed enumeration gains a value only with a new major version. | An enumeration in a request. There the bank refuses a value it does not know. |
| Stand-in credential | The credential that the outward contract takes until CH7 lands: a secret that a client sends in the header `Authorization` with the scheme `Bearer`. Each has a name and a secret, and both are configuration of `bank-api` (`Channels:StandInCredentials:<name>`). It belongs to the corporate customer whose corporate customer id is its name. CH7 puts the credential in its place, and then nothing reads it. | The credential, which the bank issues and keeps as a hash. Never in git, in a log entry or in a response. |
| Contract test | A test that checks the channel layer against the outward contract, over HTTP. It reads and writes JSON by the contract description, not through the channel layer's own types. The same tests run against every backend that exists. | A test of one backend's internals. |
| Consumer | An outside system that uses the outward contract as a corporate customer. | Part of this repository. |
| Reference consumer | A small client in the contract tests that behaves as a careful consumer does: it pulls by cursor and never parses one, stores a page's entries and its cursor together, stores nothing after an error, and refuses a page in which an entry id repeats or a statement balance does not add up. From CH4 on it also sends payment instructions, sends the same one again after an error, and refuses a second answer that differs from the first. From CH5 on it knows an inward payment and a payment that came back, and refuses an entry that breaks the rules of either. From CH6 on it also sends return instructions, and knows an inward payment that went back. Every contract test that pulls a feed or sends an instruction does so through it, and one test runs it against a bank that is already running. The CH3 spec builds it. | MyWealth, or a copy of it. Not a consumer: it is part of this repository. |
| Test backend | What a contract test asks of the backend behind the bank under test, in the bank's words: an account, a movement, an undoing, a business date, how many movements the bank asked for, and the hooks that make a balance differ, take the backend out of reach, or lose the answer of a booking. Each backend has one implementation, in `Contract.Tests`. For Fineract it holds the Fineract stand-in. | The canned backend, which is an implementation of the backend port in the tests of `Channels`. Not a backend. |

## Migration and cutover

| Term | Meaning | Is not |
|---|---|---|
| Migration | Moving customers, accounts, balances and history from the legacy core to the new core. | A schema change. Schema changes are schema scripts. |
| Extract | Reading a consistent snapshot from the legacy core, taken after it has closed a business date. Fineract has no closing of its own: it has closed a business date when the legacy tooling's advance of that date has ended, and it shows that date as its close-of-business date (LG4). | A read while the legacy core is still posting. |
| Transform | Turning extracted data into the new core's shape, by the mapping spec and the cleansing rules. | |
| Load | Bringing a package into the new core through postings against the migration transit account. A batch loads once. | Writing rows straight into ledger tables. |
| Mapping spec | The document that says, field by field, how legacy data becomes new-core data. | |
| Data profiling | Measuring what the legacy data really contains before the mapping is written. | |
| Cleansing rule | A stated rule for what to do with one kind of dirty data. | A silent fix. |
| Dirty data | Legacy data the new core would not have produced: duplicates, missing fields, impossible states, rules that differ. Put there on purpose, to practise. | A bug in the generator. |
| Package | What one migration batch delivers: data files and a control file. | A database connection. Nothing writes to the target's tables from outside. |
| Control file | The file in a package with the batch number, each data file's hash, and the control totals. | |
| Control totals | Counts and sums for a batch, taken from the legacy core's own GL and reports by a path independent of the migration tool. | Computed from the extracted data. That would only prove the transfer. |
| Control report | The text in which the legacy tooling says what Fineract holds as at the business date it last closed: counts, sums and the trial balance, each read from Fineract itself, with checks that they agree with each other (LG5). The source of control totals. | Part of the migration tool. Not made from what the generator planned. Not one of Fineract's own reports, though it reads one. |
| Migration reconciliation | The layered comparison after a load: counts, totals, balance per account, trial balance, accrued interest. | The backend balance check. |
| Mock run | A full migration rehearsal, run locally with one command, as many times as needed. | The real migration. |
| Parallel run | Running the legacy core and the new core forward from the same migrated state for several business dates and comparing interest, tax and balances per account. | A comparison of balances on migration day only. |
| Cutover | The switch of the channel layer's backend from the legacy core to the new core. | The load. Data can be loaded and checked before the switch. |
| Freeze window | The time during a cutover in which the legacy core takes no new business. | An account freeze. |
| Delta | The changes in the legacy core between the extract and the cutover. | |
| Go/no-go checkpoint | A point in the runbook where stated checks must all pass before the next step. | A judgement call. |
| Point of no return | The moment after which a cutover cannot be rolled back: a consumer has pulled entries served from the new core. From then on problems are fixed forward. | |
| Rollback | Restoring the bank's own database to the backup taken before the migration. | A reset of any other system's data. |
| Big bang | A migration of all accounts in one batch and one freeze window. | |
| Coexistence | A period in which some accounts are on the new core and the rest on the legacy core, with the channel layer routing by account. | |

## How work is organised

| Term | Meaning | Is not |
|---|---|---|
| Roadmap | One piece of work that ends in a closing demo. One is open at a time. | A phase. That word is not used. |
| Item | One unit of a roadmap, with a prefix id such as `LG1`. One item becomes one spec. | A task list entry of any size. |
| Spec | The document for one item, in `docs/features/`. When `accepted` it is the build contract. | A roadmap, or an ADR. |
| ADR | A recorded decision on a direction or rule that holds across roadmaps. | The place for tables, columns or routes. |
| Rule | One numbered row (`R1`) in a spec's rules table. | |
| Behaviour | One unit of test-first work from a spec: its happy path and its refusals together. It becomes a red commit and a green commit. | A single test. |
| Closing demo | The demonstration that ends a roadmap. | Optional. |
| Solution skeleton | What exists before any business behaviour: the solution and its projects, the architecture test, the schema applicator, a database for tests, two hosts that start, and CI. The SK roadmap builds it. | A module, or anything with a business rule. It holds no domain type, no table of business data and no route of the outward contract. |
| Landed | Said of a spec whose behaviour commits are all in and whose tests pass. | A document status. |
