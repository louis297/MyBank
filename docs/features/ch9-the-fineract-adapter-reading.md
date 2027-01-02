---
title: "CH9: The Fineract adapter: reading"
status: accepted
language: en
created: 2026-12-22
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg4-the-extract.md
  - docs/features/co2-the-change-of-backend.md
---

# CH9: The Fineract adapter: reading

The third item of the [CH roadmap](../roadmaps/ch-channel-layer.md) in the order of building. It relies on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) for the reading side of the backend port, on [LG6](lg6-verifying-fineracts-behaviour.md) for what Fineract does, on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for what every adapter owes intake, and on [ADR 0003](../adr/0003-clock-and-business-date.md) for the business date.

## Summary

CH9 gives the bank its first backend: the reading side of the Fineract adapter. With it the bank meets a real Fineract for the first time, and only reads from it.

It adds:

- the configuration that names a backend, and Fineract's base address, tenant and credential, in both hosts;
- in `Backends.Fineract`, the adapter's own client for Fineract's API, and the reading side of the backend port: an account's activity, read from Fineract's journal, with the balance as one picture; and Fineract's business date;
- in `Channels`, the backend watch: each host reads the backend's business date at an interval and reports it, in the health check `channels:backend`, in its log and as a metric;
- under `tests/`, the canned responses, the Fineract stand-in, and the legacy-bank checks, which run against a real legacy bank when two environment variables say so;
- the AppHost's argument `--fineract`, which starts the local run beside the legacy bank;
- two rules for LG6, each with a behaviour check, for what the adapter needs of Fineract and LG6 did not say. They were added to LG6 on 2026-12-22, before this spec was accepted, and their checks passed against a baseline (R43).

When CH9 has landed, the repository has these new projects, and `Backends.Fineract` has its first code:

```
tests/
  Backends.Fineract.Tests/MyBank.Backends.Fineract.Tests.csproj
  FineractStandIn/MyBank.FineractStandIn.csproj
  FineractStandIn.Tests/MyBank.FineractStandIn.Tests.csproj
```

CH9 adds no table and makes no contract change. The contract stays at `0.1.0`, and `bank-api` serves no route of the outward contract yet. The adapter sends Fineract no request that writes.

It leaves these to later items:

- the booking side of the port, the booking reference on a movement, and how the adapter tells the bank's own external ids from the rest: CH4. What a journal entry says of its transaction has no external id (R15), so CH4 says where the adapter reads one;
- the stand-in's bookings and refusals: CH4. The contract tests that use the stand-in, and the hooks that put it into a state for them: CH3, which finds the hooks of R33 there;
- since when the backend is out of reach, when it last answered, and what the bank reports for each feed: CH7;
- a user of Fineract with fewer rights than the tooling's: not in CH (CH roadmap, section 7, row 17);
- where Fineract is on the VPS, and TLS: CO1;
- the new-core adapter: [MG1](mg1-the-new-core-as-the-second-backend.md). The state of a business date is not on the port ([MG1](mg1-the-new-core-as-the-second-backend.md) R21);
- reading Fineract for an extract: MG4. The adapter shares no code with it.

### The choices the roadmap left

The CH roadmap left these to this spec (section 7, rows 14 to 17 and 29).

| Choice | Decided | Rule |
|---|---|---|
| Where the adapter reads history | From the journal: the journal entries that name the account, on the GL account that mirrors its balance, in the order of their ids. The adapter never reads the list of an account's transactions. | R14 |
| How an undoing is found | It is a journal entry like any other: Fineract adds one with a new id, on the other side (LG6 R34). Nothing is read again to find it. | R15, R17 |
| A posting made anew | Nothing of its own: Fineract's undo of the old posting is two undoings, and the new posting is two new movements (LG6 R35). | R17 |
| What is not activity | A hold, a release and an interest posting of zero have no journal entry, so nothing has to be left out by its kind. A journal entry of zero is no item. | R18 |
| What the intake position is | A place in the account's journal and the id of the entry at that place: `1:65:2994`. | R20 |
| What keeps the position safe | Every read begins at the entry the position names. When that entry is no longer at its place, the adapter reads the account's journal again from its start, and intake passes over what the feed has. No belief about the order in which Fineract's ids become visible is needed. | R21, R22 |
| One picture of activity and balance | The balance is read between two looks at the end of the account's journal. The page is the last, and has the balance, only when the second look finds the end where the first did. | R23 |
| The stand-in for Fineract's API | A library under `tests/`, `FineractStandIn`: a small HTTP server that holds accounts, transactions and journal entries in memory. Each thing it does is tied to a rule of LG6, and its own tests hold it to the canned responses. | R31 to R34 |
| Runs against a real Fineract | Two variables of the bank's own: `MYBANK_TEST_FINERACT`, the base address, and `MYBANK_TEST_FINERACT_PASSWORD`. In CH9 a legacy-bank check only reads; from CH4 on, one that writes needs a third (R37). | R36 to R38 |
| The contract tests against a real Fineract | Not built. They need a known start and the hooks of the stand-in, and they write. | R39 |
| How a local run is given the address and the credential | The AppHost's argument `--fineract`, and two parameters that a person sets once: `fineract-base-url` and `fineract-password`. Without the argument the bank starts with no backend, as before. | R40 |
| The legacy tooling beside the bank | While the bank only reads, which is all of CH9, the tooling does what it did. Once the bank has written to a legacy bank, from CH4 on, that legacy bank is advanced and never booked. Nothing in the tooling enforces it. | R42 |
| The time limit of a request | 30 seconds. | R9 |
| A response the adapter cannot read | The answer "unreachable", with a reason. A journal entry it cannot read is another thing: an unreadable item, which stops the feed. | R8, R19, R24 |
| How often the business date is read | Every minute, unless the configuration says otherwise. | R27 |

### What was found while this spec was written

Fineract was read on 2026-12-22, through its API, on a baseline whose business date was 2026-12-06. Only `GET` requests were sent. Fineract's own description of its API (`/fineract-provider/fineract.json`) was read for the parameters of one route.

- **The journal can be asked for one account.** `GET /journalentries` takes `savingsId` and `glAccountId` together, and `orderBy=id`, `offset` and `limit`. For the account `99-0001-0000002-000` on `2010-NZD` it gave 65 entries: one for each of its 35 deposits and 30 withdrawals, and none for its 6 holds and 5 releases. Their credits less their debits were 390,609.25, the account's `accountBalance`, while 9,962.45 was on hold. LG6 did not say this. It is LG6 R67 now (R43).
- **A journal entry can name its transaction's kind.** With `transactionDetails=true` an entry carries the id of its savings transaction and that transaction's type. Deposits, withdrawals, an interest posting and a tax were seen so. It is LG6 R68 now (R43).
- **What a read could not show: the entries of an undo.** The baseline holds no undone transaction (LG3 R15), and a read cannot make one. LG6 R34 says that an undo adds two entries under the same `transactionId`. R15 and R17 are built on those entries carrying the same `transactionDetails` as the first two. The behaviour check of LG6 R68 made the case on 2026-12-22, before this spec was accepted: the undo of a withdrawal added a credit on `2010-NZD` under the withdrawal's `transactionId`, with the type of a withdrawal, and of the entries of one transaction the one with the lowest id was on the side of its kind. R15 and R17 stand as they were written.
- **Fineract's journal route has no "after this id".** Its parameters, as Fineract's description lists them, are `officeId`, `glAccountId`, `manualEntriesOnly`, `fromDate`, `toDate`, `submittedOnDateFrom`, `submittedOnDateTo`, `transactionId`, `entityType`, `offset`, `limit`, `orderBy`, `sortOrder`, `locale`, `dateFormat`, `loanId`, `savingsId`, `runningBalance` and `transactionDetails`. So a position is a place, counted from the start, and R21 checks on every read that the place still holds the entry it held.
- **ADR 0005 named two ways to find an undoing**: reading history again, or intake telling the adapter what the feed holds ("What is left open"). The journal needs neither. Reading again is kept for one case only: a position that no longer holds (R22).
- **ADR 0006 point 67 says the stand-in "answers with recorded responses".** A stand-in that only plays back cannot show a second run of intake, or a payment that becomes an entry (CH roadmap, section 7, row 15). R31 builds one that holds state.
- **ADR 0003 point 41 asks for the business date "and its state".** Fineract keeps no such state (LG4 R15), and the port gives none (CH2 R24). With Fineract behind it the bank reports the date alone (R26).
- **A backend that is out of reach makes a host `degraded`, not `unhealthy`.** The feed is served from the channel store all the same (ADR 0005 point 35), so `/health` goes on answering `200` (R28).
- **Reading Fineract's numbers needs nothing new in `Primitives`.** The adapter reads the text of a JSON number as a `decimal` and makes a `Money` from it, which CH2 R2 already refuses when it has too many decimal places (R10). Reading an amount of the outward contract from text is still CH4's.
- **In the journal the interest came before its tax.** For the account `99-0001-0000045-000` the interest posting of 2026-12-01 is transaction 1279 and its tax transaction 1278, and their journal entries are 2232 and 2234. Seen once, and nothing is built on it: a statement balance may dip (CH2 R31).

One check is added that the roadmap does not list: no project above the hosts but `Backends.Fineract` holds Fineract's name (R6). Until now there was no Fineract code under `src/` to keep apart.

## Rules

The words of CH2 hold here: activity, an item, a movement, an undoing, a page, the last page, a run, a tick, the canned backend, a problem, the projects above the hosts. The words of LG1 hold for what Fineract sends: a refusal, an error code, an entry of an error. Words added below.

- **The adapter** is the Fineract adapter: the code of `Backends.Fineract`.
- A **read** is one `GET` request that the adapter sends to Fineract. A **call** is one call of an operation of the port. A call makes several reads.
- A **journal entry**, or here an **entry**, is one row of Fineract's journal, as `GET /journalentries` gives it. It is Fineract's word, and not the glossary's posting line.
- The **control account** of an account is the GL account that its product names as `savingsControlAccount`. In the legacy bank it is `Customer deposits` of the account's currency (LG2 R9).
- An account's **journal** is the entries that name the account, on its control account, in the order of their ids. An entry's **place** is its number in that order, counted from 1.
- The **anchor** of a read is the entry that the intake position names.
- The **Fineract stand-in**, or here the **stand-in**, is the library of R31.
- A **canned response** is the body of one response that a real Fineract sent, kept as a file (R30).
- A **legacy-bank check** is a test of the bank that runs against a real legacy bank (R36). It is not a live check, which is a test of the legacy tooling.
- The **backend watch** is the work of R27.

### Configuration and composing

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Which backend.** `Backend:Name`, in the configuration of both hosts, names the backend behind the port. With no value, or an empty one, the host has no backend: it starts, and CH2 R49 holds as before. With `fineract` the host composes the Fineract adapter, and with `newcore` the new-core adapter ([MG1](mg1-the-new-core-as-the-second-backend.md) R4). Any other value is a problem that names `Backend__Name` and lists both names. The value is matched exactly, and it is the name the adapter gives in every source reference (CH2 R19). It is read once, when the host composes, and both hosts of one bank are given the same value. | ADR 0001 points 24 and 28 | Tests |
| R2 | **Fineract's settings** are four, in the configuration of both hosts: `Fineract:BaseUrl`, `Fineract:Tenant`, `Fineract:User` and `Fineract:Password`. The base address is one absolute URL with the scheme `http` or `https`, a host, and no query, fragment or user name. It may have a path, and a `/` at its end counts for nothing. The tenant and the user are 1 to 100 characters, each a letter, a digit, `-`, `.` or `_`. The password is 1 to 200 characters, none of them a control character. When the backend is `fineract`, a setting that is missing or outside its form is a problem that names its variable and never holds the password. With a problem of R1 or R2 the host does not start: it logs each, connects to nothing and exits with `2` (SK3 R13). When the backend is not `fineract`, the four are not read. | ADR 0001 point 43; SK3 R11 and R13 | Tests |
| R3 | **Where the password may be.** In the host's configuration, and in the `Authorization` header of a request to Fineract. Nowhere else: not in a file of the repository, a log entry, a reason of the port, the message of an exception, a health check or a record. The base address is not a secret and may be logged. | ADR 0001 point 43; LG1 R14, as a habit | Tests; review |
| R4 | **Composing.** `BankApi` and `BankWorker` reference `Backends.Fineract`, which is a change to SK3 R10. A host that has a backend makes one adapter when it composes, from the four settings and the host's `TimeProvider`, and logs one entry of level `Information` with the backend's name and the base address. `bank-worker` gives the adapter to intake (CH2 R48) and to the backend watch. `bank-api` gives it to the backend watch, and has no other use for it before CH4. Since [MG1](mg1-the-new-core-as-the-second-backend.md) the new-core adapter is given to the same places when the configuration names it: a host composes one backend or none, and whoever uses it asks for an interface of the port. A host asks nothing of Fineract before it listens, and a Fineract that is out of reach does not keep a host from starting. No host calls the adapter itself. | ADR 0001 points 9, 24 and 32 | Tests; architecture test (SK1 R7) |
| R5 | **The project.** `Backends.Fineract` references `Backends.Port` and `Primitives`, and no other project. It declares no package and does not use the ASP.NET Core framework: the base class library has the HTTP client and the JSON reader it needs. It is handed a function that reads a setting by its name, and knows the four names of R2 itself. It keeps no file and no table, and it remembers nothing from one call to the next: whatever it knows of Fineract, it reads again. What it has to say to a person it hands to a function that the host gives it, which writes to the host's log. Its public types are the two of "Types". It shares no code with the legacy tooling. | ADR 0001 points 5, 9 and 48 | Architecture test (SK1 R7 and R9); review |
| R6 | **Fineract's name stays in the adapter**, and in the extract part of the migration tool. In each of the projects above the hosts but `Backends.Fineract`, and in `Migration`, no literal holds `fineract`, in any letter case, and no type has it in its full name. The check is in `Architecture.Tests` and reads the assemblies, as SK4 does. The failure names ADR 0001 point 9. The hosts and the AppHost are not checked: they compose and configure (ADR 0001 point 12). `Migration.Extract` is not looked into: it is the second place where the name may stand ([MG4](mg4-the-extract.md) R3). | ADR 0001 points 9, 12 and 31; CH roadmap, principle 2 | Architecture test |

### The client

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **A request.** Every request of CH9 is a `GET` to a path below the base address. The two writes of a booking, which [CH4](ch4-payment-instructions.md) adds, are sent the same way, with a JSON body (CH4 R38). It carries the header `Fineract-Platform-TenantId` with the tenant, the user and the password as HTTP basic authentication, and `Accept: application/json`. It carries no `Idempotency-Key`. Inside one call the adapter sends one request at a time. The requests are under "Routes and wire shapes". | LG1 R15, as seen; LG6 R28 | Tests |
| R8 | **Reading a response.** The adapter reads every response in this order, and the first case that fits holds. (1) No response, or none within the limit of R9: **no answer**. (2) A status from `200` to `299` with a body that is JSON: an answer. With any other body: **unusable**. (3) The status `401`: **credential refused**. (4) A status from `400` to `499` with a body that is a JSON object holding a text `userMessageGlobalisationCode`: a refusal, of which the adapter keeps the status, that error code and the error codes of its entries. (5) Any other response: **unusable**. An answer that lacks a member the adapter reads of it, or has it in another form, is unusable too. Apart from cases 2 and 3 the status decides nothing (LG6 R9). The adapter keeps no text of Fineract's. | LG1 R16, as seen; LG6 R9 | Tests |
| R9 | **A time limit, and no second try.** A request that has no response within 30 seconds is "no answer". The adapter measures the limit through the `TimeProvider` it was given, and a test may give another limit. It sends a request once. It does not send one again after "no answer", "unusable" or a refusal: the next tick is the second try. The looks of R23 are new reads, not second tries. | CH2 R32 and R40; LG1 R18, as a habit | Tests |
| R10 | **Numbers and dates.** A number in Fineract's JSON is read as a `decimal` from its text, exactly: an optional minus sign, digits, and an optional point with digits. Fineract writes `250000.000000` and `0` (LG6 R13). A number in another form, with an exponent for one, and a JSON string in place of a number, are not read. A date is an array of three whole numbers that make a calendar date: `[2026,12,1]`. The adapter makes a `Money` from an amount and the currency code beside it, and `Money` refuses what its currency cannot hold (CH2 R2). `Primitives` gets no new member. | ADR 0004 points 16 and 38; LG6 R13 | Tests; architecture test (SK4 R7 and R8) |
| R11 | **Reading, and two writes.** Neither of the two reading sides of the port sends a `POST`, a `PUT` or a `DELETE`: after any number of their calls Fineract holds what it held. The one call that writes is a booking, from CH4 on. It sends two requests that write, a deposit and a withdrawal (CH4 R38), and the adapter sends no other. It opens no customer and no account, moves no business date, starts no job, undoes nothing and sends no other command, `calculateInterest` included. | CH roadmap, principle 12; ADR 0003 point 18 | Tests; by hand |

### The account

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R12 | **An account is found by its account number**, which Fineract holds as the external id of the savings account: `GET /savingsaccounts/external-id/{account number}`. The refusal with the error code `error.msg.resource.not.found` is the answer **unknown account**. Of the account the adapter reads Fineract's `id`, `savingsProductId`, `currency.code` and `summary.accountBalance`. An account in any state is an account: one that is closed has its history and a balance. The adapter never uses Fineract's `accountNo`. | LG2 R24 and R25; CH2 R17 and R25 | Tests |
| R13 | **The control account.** The adapter reads the account's product, `GET /savingsproducts/{id}`, and takes `accountingMappings.savingsControlAccount.id`. It holds no `glCode` and no name of a GL account of the legacy bank: whichever GL account the product names is the one. A product that names none makes the call unusable (R24). | LG2 R9; ADR 0001 point 31 | Tests |

### Activity

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **Where history is read.** An account's activity is its journal: `GET /journalentries` with the account's `savingsId`, the control account's `glAccountId`, `orderBy=id`, `sortOrder=ASC`, an `offset`, a `limit` and `transactionDetails=true`. The order of the port is the order of the entries' ids. The journal only grows, shows an undoing as a new entry, holds nothing for a hold, and adds up to the account's balance (LG6 R34, R41 and R42). The adapter does not take history from the account's transactions, in which an undo changes a row in place and adds none (LG6 R33 and R62). From CH4 on it reads the transaction of each deposit and of each withdrawal of a page by its id, for its external id alone (CH4 R40). | ADR 0005 points 18 and 22; LG6 R34, R62 and R67 | Tests |
| R15 | **What an entry becomes** is decided by two things: the type of its transaction, which is `transactionDetails.transactionType.code`, and its side, which is `entryType.value`. The table "An entry becomes" below gives the eight cases. A transaction's first entry on the control account is the movement. An entry on the other side is its undoing. So the adapter never looks back for an earlier entry. | ADR 0005 point 22; LG6 R34, R41 and R68 | Tests |
| R16 | **A movement.** Its source reference is the name `fineract` and the entry's `transactionId` as Fineract writes it, the letter `S` and the id of the savings transaction: `S1765`. Its amount is the entry's `amount` in the entry's `currency.code`. Its value date is the entry's `transactionDate`, which is the date the transaction was sent with. Its booking date is the entry's `submittedOnDate`, which is the business date Fineract had when it booked the transaction. Its direction and kind are the table's. From CH4 on, the movement of a deposit or of a withdrawal carries the booking reference that its transaction has as its external id, or none (CH4 R40). | CH2 R19 and R20; ADR 0003 point 17; LG6 R11 and R41 | Tests |
| R17 | **An undoing.** Its own source reference is the name `fineract` and the letter `J` with the id of the entry: `J3527`. It undoes the movement whose reference is the entry's `transactionId`. Its booking date is the entry's `submittedOnDate`, the business date of the undoing, and its value date is the entry's `transactionDate`, the date of the transaction undone. Its amount is not passed on: intake takes the movement's (CH2 R37). An interest posting that Fineract makes anew is, in the journal, the undoing of the old posting and of its tax, and two new movements with ids of their own (LG6 R35). The adapter does nothing of its own for it. | CH2 R21; ADR 0005 points 22 and 23; LG6 R34 and R35 | Tests |
| R18 | **What is not activity.** A hold, a release and an interest posting of zero have no journal entry (LG6 R40 and R41), so the adapter leaves nothing out by its kind. The transaction that Fineract's `reverse` adds has none either (LG6 R39): the journal shows a `reverse` as an undo, which is what it did to the money. An entry whose amount is zero is no item. It still has its place in the journal (R20). | ADR 0005 point 27; CH2 R26; LG6 R39 to R41 | Tests |
| R19 | **An unreadable item.** An entry becomes one when: it has no `transactionDetails`, or a transaction type the table lacks; its `entryType.value` is neither `CREDIT` nor `DEBIT`; its `transactionId` is not `S` and 1 to 18 digits, or is not the id in `transactionDetails`; its amount is not a number of R10, is below zero, or is refused by `Money`; its currency is not one of CH2 R1; or one of its two dates is no date. The item carries the reference `fineract` and `J` with the entry's id, and a reason that names what was wrong. The adapter does not repair such an entry and does not leave it out: intake stops the feed there (CH2 R39). | CH2 R22; ADR 0004 point 17; ADR 0005 point 21 | Tests |
| R20 | **The intake position** is text in three parts with `:` between them: the number of its form, which is `1`; a place in the account's journal; and the id of the entry at that place. `1:65:2994` says that intake has been given the first 65 entries, and that the 65th has the id 2994. An account whose journal is empty has no position. Only the adapter reads one. A position it cannot read is not Fineract's answer: the call throws (CH2 R25). A later form gets another number, and the adapter then reads both. | ADR 0005 point 18; CH2 R18 | Tests |
| R21 | **A page.** Asked with no position, the adapter reads `offset=0` and `limit=200`. Asked after the position of place `n`, it reads `offset=n-1` and `limit=201`: the anchor and up to 200 entries after it. The first entry must be the anchor: the id the position names. Every entry must name the account (`entityId`) and the control account (`glAccountId`), and the ids must rise. Otherwise the read is unusable. The entries after the anchor become the page's items, in their order, and the position after the page is the place and the id of the last of them. With 200 such entries the page is not the last. With fewer, the read has reached the end of the journal, and R23 says whether the page is the last. | ADR 0005 point 18; CH2 R18; LG6 R67 | Tests |
| R22 | **A position that no longer holds.** When the place the position names is empty, or holds another entry than the anchor, the journal below the position is not what it was. An entry that Fineract numbered early has become visible late (LG6 R52), or Fineract's data are not those the feed was filled from. The adapter then answers as if it had been asked with no position: the first page of the account's journal. It hands the host one line for the log, at level `Warning`, with the account number and what it found. Intake passes over every item the feed has with the same content, and appends what the feed lacks (CH2 R38). An item the feed has with other content stops the feed (CH2 R39). When the account's journal is empty there is no first page to give: a page after a position has a position (CH2 R18 and R40). The answer is then unreachable, with a reason that says so, and the feed is behind, not stopped. The adapter keeps no note of this: the next call is given an ordinary position. | ADR 0005, "What is left open"; CH2 R26 and R38; LG6 R52 | Tests |
| R23 | **One picture.** When a read of R21 has reached the end of the journal, the adapter reads the account again and takes `summary.accountBalance`. It never takes `availableBalance` or a `runningBalance` (LG6 R61). Then it looks at the end of the journal once more: `offset=m-1` and `limit=2`, where `m` is the place that the position after the page names, or `offset=0` and `limit=1` when the journal is empty. The picture is one when this look gives the entry of place `m` and no entry after it. The page is then the last, with that balance in the account's currency. When the look gives one entry more, the journal grew while the adapter read. A page that has an entry is then given as not the last, with no balance, and intake asks again. A page that has none is read again from R21, and then has the new entry. As a guard, the adapter reads so at most three times in one call, and then answers unreachable. When the look does not give the entry of place `m`, R22 holds. | ADR 0005 point 28; CH2 R23 and R25; LG6 R42, R51, R61 and R64 | Tests |
| R24 | **The answers.** A call for activity answers a page; or **unknown account** (R12); or **unreachable**, when a read was "no answer", "credential refused" or unusable, when a read was refused with any error code but the one of R12, or when the picture did not hold still (R23). The reason says which, with the method and the path of the read, the status and the error codes. It holds no query, no header and no text of Fineract's. The adapter throws only for a position it cannot read (R20). | CH2 R25 and R40 | Tests |
| R25 | **What the adapter keeps of CH2 R26 and of LG6.** The two tables "What every adapter keeps" and "LG6 R54 to R64" below say how. | CH2 R26; CH roadmap, section 7, row 5 | Tests; review |

An entry becomes (R15):

| The transaction's type | The entry's side | The item |
|---|---|---|
| `savingsAccountTransactionType.deposit` | `CREDIT` | A movement: a credit, `ordinary` |
| `savingsAccountTransactionType.deposit` | `DEBIT` | An undoing of that deposit |
| `savingsAccountTransactionType.withdrawal` | `DEBIT` | A movement: a debit, `ordinary` |
| `savingsAccountTransactionType.withdrawal` | `CREDIT` | An undoing of that withdrawal |
| `savingsAccountTransactionType.interestPosting` | `CREDIT` | A movement: a credit, `interest` |
| `savingsAccountTransactionType.interestPosting` | `DEBIT` | An undoing of that posting |
| `savingsAccountTransactionType.withholdTax` | `DEBIT` | A movement: a debit, `tax` |
| `savingsAccountTransactionType.withholdTax` | `CREDIT` | An undoing of that tax |
| Any other type, or none | Either | An unreadable item (R19) |

The sides are those of LG6 R41, seen from the control account: a deposit and an interest posting credit it, a withdrawal and a tax debit it.

What every adapter keeps (CH2 R26), and how this one does:

| Duty | How |
|---|---|
| An item that was once given is given again the same, at the same place in the order | An item is made from one journal entry and from nothing else. Fineract adds journal entries and marks none (LG6 R34), and the order is that of their ids. |
| No two pieces of one account's activity have one source reference | A movement has its transaction's id, and a transaction has one first entry on the control account. An undoing has its entry's id. `S` and `J` keep the two apart. |
| An undoing comes after the movement it undoes | The entries of an undo have higher ids than the entries they undo (LG6 R34). |
| A hold is not activity | It has no journal entry (LG6 R40). |
| The balance is one picture with its page | R23. |
| A business date never moves back, and an item's booking date is the business date at which the backend recorded it ([CH8](ch8-the-end-of-day-statement-as-camt-053.md) R18) | A transaction and an undoing carry the business date at which Fineract recorded them (R16, R17; LG6 R11 and R34), and the legacy tooling moves that date on by one day and never back (LG4 R13). Fineract itself would take an earlier date (LG6 R46), and may show a journal entry late (R22). The adapter has no code for either: the entry is then in the statement of the first date that had not ended when it came. |

LG6 R54 to R64, for a reader. R54 to R60 are for a writer, and CH4 answers them.

| Rule of LG6 | What the adapter does |
|---|---|
| R61: a running balance is not a balance | The balance is `summary.accountBalance` (R23). |
| R62: history changes behind a reader | It reads the journal, where a change is a new entry (R14). |
| R63: the order of ids is not the order of dates | It gives the order of recording, which is what a feed's order is (ADR 0005 point 15), and passes both dates on. It never sorts by a date. |
| R64: a read may not agree with itself | The balance and the journal come from three reads, which R23 holds together. |

### The business date

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **The business date on the port** is read with `GET /businessdate`: the `date` of the entry whose `type` is `BUSINESS_DATE`. The adapter never takes the `COB_DATE`, and never a date of the calendar. A Fineract that has no such entry gives the answer unreachable, with a reason that says Fineract has no business date. Every other answer follows R24. Fineract keeps no state of a business date (LG4 R15), so the port gives none, and the bank reports the date alone. | ADR 0003 points 16 to 18 and 41; CH2 R24; LG4 R12 and R15 | Tests |
| R27 | **The backend watch** is code of `Channels`, and runs in each host that has a backend. It asks the port for the business date when the host has started, and again one interval after the answer before. The interval is `Channels:BackendWatch:Interval`, a time span from 1 second to 1 hour, and one minute when the configuration gives none. A value outside that form is a problem that names the variable, in both hosts, whether or not a backend is named (CH2 R50). Every wait goes through the `TimeProvider`. The watch keeps four things, in memory: the last business date it was given, whether its last question was answered, the system time at which its last answered question was answered, and the system time at which the first question of the present run of unanswered questions ended ([CH7](ch7-credentials-and-what-the-bank-reports.md) R25). It writes nothing to the database, and nothing in the bank decides by what it holds: the channel layer keeps no business date (ADR 0003 point 17). An exception from the port is logged at level `Error` and counts as a question that was not answered. That goes for one that the port throws once the host was asked to stop too, unless it is the cancellation itself: it is logged, and the watch ends as a stop ends it, with no fault of its own. | ADR 0003 points 17 and 41; ADR 0001 point 23 | Tests |
| R28 | **The health check `channels:backend`.** A host that has a backend has one more check in `/health`, after `channels:feeds`. It is `healthy` when the watch's last question was answered, and `degraded` when it was not, and until the first one has ended. It is never `unhealthy`: the feed is served without the backend, so `/health` still answers `200`. The check asks nothing of the backend itself. It carries three fields of its own. `businessDate`, as `yyyy-MM-dd`, is the last business date the watch was given, and is left out until there is one. `answeredDateTime` is when the backend last answered, and is left out until it has. `unreachableSinceDateTime` is since when it has not, and is there only while the check is `degraded` and a question has ended ([CH7](ch7-credentials-and-what-the-bank-reports.md) R26). A fourth field, `backend`, is the name of the host's backend, and is always there ([CO2](co2-the-change-of-backend.md) R20). A host with no backend has no such check. A check that carries a field of its own is a change to SK3 R7 and to its wire shape. | ADR 0003 point 41; ADR 0005 point 35; CH2 R47 | Tests |
| R29 | **Telemetry.** The watch logs one entry of level `Information` when it is first given a business date, and one each time the date is another than the last, with both dates. A date earlier than the last is logged at level `Warning`: Fineract moves its date wherever it is told (LG6 R46). It logs one entry of level `Warning`, with the port's reason, when a question is not answered after one that was, or at the first; and one of level `Information` when a question is answered again, which says since when the backend had given no answer ([CH7](ch7-credentials-and-what-the-bank-reports.md) R27). It logs nothing for a question that changed nothing. The meter `MyBank.Channels` gets the gauge `mybank.channels.backend.business_date`: the last business date as a whole number, `yyyyMMdd`, such as `20261206`, and no value until there is a date. Two more gauges say whether the last question was answered, `mybank.channels.backend.reachable`, and how many seconds ago the last answer came, `mybank.channels.backend.last_answer.age` ([CH7](ch7-credentials-and-what-the-bank-reports.md) R27). | ADR 0003 point 41; CH2 R46 | Tests |

### The canned responses and the stand-in

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **Canned responses** are files in `Backends.Fineract.Tests`, each the body of one response of Fineract 1.16.1, byte for byte, with the request it answered in the file's name. Those of the baseline were sent on 2026-12-22. Those of an undo, of a back-dated transaction and of a posting made anew are taken by hand in step 1, from a Fineract that the behaviour checks of LG6 have just been run against: the checks of LG6 R67 and R68 leave check accounts that hold each of the three. That Fineract is then put back as `legacy/README.md` says. No file holds a password. The tests of R8, R10, R12, R13, R15 to R19 and R26 give the adapter these bodies through a message handler of their own, with no socket. | CH roadmap, principle 7; ADR 0006 point 67 | Review |
| R31 | **The Fineract stand-in** is `tests/FineractStandIn/MyBank.FineractStandIn.csproj`, a library, as `Testing` is. It references no project under `src/`, so a mistake of the adapter is not made twice. It shares nothing with the legacy tooling's tests. A test starts one: it listens on a port of the loopback interface that it picks, and serves the four routes of R7 below `/fineract-provider/api/v1`, from CH4 on the routes of a booking (CH4 R49), and from MG4 on the routes that an extract reads ([MG4](mg4-the-extract.md) R16 and R30). It refuses a request without the tenant header or with another credential than the test gave it, in the shapes LG1 gives. Every other path, and every other method, answers `404` in the framework's shape. It holds in memory a business date, products, accounts, transactions and journal entries, and numbers the last two each in one series. A test puts things into it through the library, in process, and not over HTTP. | CH roadmap, section 7, row 15; ADR 0006 point 67; ADR 0001 point 48 | Tests |
| R32 | **What the stand-in does** is the table "The stand-in" below, and nothing else: its first part is what the adapter reads, and its second what an extract reads. Each row names the rule of LG that says Fineract does so. The stand-in works out no interest and no tax: a test gives the amounts. | CH roadmap, section 7, row 15 and principle 6 | Tests; review |
| R33 | **Test hooks.** A test can make the stand-in: give no response to the next requests, or to all; answer after a wait; answer the next request with a status and a body the test gives; hold a transaction back, so that it and its journal entry have their ids and neither is listed, nor counted in the balance, until the test lets it go; run a function of the test just before it answers a request the test names, so that a write lands between two reads; and give an account a balance that its journal does not add up to. It keeps every request it was sent, with its method, path, query and body, for a test to read. CH4 adds three hooks for a write (CH4 R49). | ADR 0006 point 67; LG6 R51 and R52 | Tests |
| R34 | **The stand-in is held to the canned responses.** For each canned response, `FineractStandIn.Tests` puts the stand-in into the state the response was taken from, sends the same request, and compares the two bodies: every member the adapter reads (listed under "Routes and wire shapes") is there, of the same JSON type and with the same value, and a number has the same text. A member the adapter does not read may be missing. The canned responses of the extract are files of `Migration.Extract.Tests`, and the stand-in is held to them in the same way, for every member that the extract reads (MG4 R30). | CH roadmap, principle 7 | Tests |
| R35 | **Which test runs against what.** `Channels.Tests` goes on testing intake against the canned backend, in the port's terms. `Backends.Fineract.Tests` tests one response against a canned response, and what takes several reads against the stand-in. `Hosts.Tests` starts each host against the stand-in. `Contract.Tests` gets no test from CH9: there is no route yet, and CH3 starts `bank-api` against the stand-in. No automated test needs a running Fineract. | CH roadmap, principle 7; ADR 0005 point 58 | Review |

The stand-in (R32):

| What a test asks of it | What it then holds and answers | Rule |
|---|---|---|
| An account, with its account number, a product and a currency | An account found by its external id, with a balance of zero. Another external id is the refusal `error.msg.resource.not.found`, with the status `404`. | LG2 R24; LG3, "Routes and wire shapes" |
| A product, with a control account | `accountingMappings.savingsControlAccount.id` | LG2 R9 |
| A deposit, a withdrawal, an interest posting, a tax, each with an amount and a date | A transaction with the next id, that date and the business date as `submittedOnDate`; one entry on the control account, with the next entry id, the side of LG6 R41, the same two dates and the `transactionId` `S` and the transaction's id; and a balance that has moved by the amount | LG6 R11, R27 and R41 |
| An interest posting of zero | A transaction and no entry | LG6 R19 and R41 |
| A hold, and its release | A transaction each, no entry, and the same `accountBalance`. `availableBalance` moves. | LG6 R40 |
| An undo of a transaction | The transaction marked in place, no new transaction, one new entry on the control account with the next entry id, the same `transactionId`, the other side, the transaction's date and the business date as `submittedOnDate`; and the balance put back. A second undo changes nothing. | LG6 R33 and R34 |
| A new business date | `GET /businessdate` gives it, and the day before as the `COB_DATE`. With none set it gives `[]`. | LG4 R12; LG3, "Routes and wire shapes" |
| The journal of an account | The entries of that `savingsId` and `glAccountId`, by id, cut by `offset` and `limit`, with `totalFilteredRecords`, and with `transactionDetails` when asked. A `savingsId` it does not hold gives no entry, not a refusal. | LG6 R67 and R68 |
| Any amount | A JSON number with six decimal places | LG6 R13 |
| Any date | An array of three numbers | LG3, "Routes and wire shapes" |

The bookings that the stand-in takes over HTTP are the table "The stand-in's bookings" of CH4 (CH4 R49).

For an account on a product that has only a control account, the stand-in keeps the entry on that account only. The other entry of each pair is on a GL account the adapter never asks for.

What the stand-in holds and answers for an extract, from [MG4](mg4-the-extract.md) on (MG4 R30):

| What a test asks of it | What it then holds and answers | Rule |
|---|---|---|
| A customer, with its customer number, a legal form, names and dates | An entry of `GET /clients`, in pages that `offset` counts by entries, with `totalFilteredRecords` | LG5 R6 and R8 |
| An identifier of a customer | An entry of `GET /clients/{id}/identifiers`, and `[]` for a customer with none | LG6 R73 |
| An account, now with its customer | An entry of `GET /savingsaccounts`, in pages, with `clientId`, `savingsProductId`, the `timeline`, the `subStatus`, the account's own rate, and a `summary` worked out from the transactions that it holds | LG5 R9 and R12; LG6 R72 and R74 |
| A figure of interest and its date, for an account | `summary.interestNotPosted` and `summary.lastInterestCalculationDate`. The stand-in works out no interest. | LG5 R13; LG6 R21 |
| A hold, and its release | As above, and the hold then carries the id of its release as `releaseTransactionId` | MG4, as seen |
| The search of an account's transactions by Fineract's id | `total` and `content`, in pages that `offset` counts by pages, in the order of the ids, each with its running balance | LG5 R6 and R10; LG6 R20 |
| A GL account, with its `glCode` and its type | An entry of `GET /glaccounts` | LG2 R3 |
| A product with its accounting, and a tax group | `GET /savingsproducts`, `GET /savingsproducts/{id}` with all nine `accountingMappings`, and `GET /taxes/group`. Every transaction that moves money on an account of such a product has its two journal entries, the debit with the lower id, the second on the GL account that the product or its tax names. | LG2 R6 to R9; LG6 R41 |
| The job that gives running balances | The latest entry of a GL account, by `entry_date` and then by id, with `organizationRunningBalance`, and `runningBalanceComputed` true when the job has run since the entry was made. `GET /journalentries` with no filter gives the number of all entries. | LG6 R43 and R81 |
| A customer, an account or a transaction dated or booked as the test says | The `timeline` and the two dates of a transaction as given | LG6 R11 and R12 |

### The legacy-bank checks

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R36 | **Two variables.** A legacy-bank check runs only when `MYBANK_TEST_FINERACT` holds the base address of Fineract's API, such as `http://127.0.0.1:14480/fineract-provider/api/v1`, and `MYBANK_TEST_FINERACT_PASSWORD` holds the password of Fineract's user. Without the first it is skipped, and the test run says so and names the variable. With the first and without the second it is skipped with a reason that names the second. The tenant is `default` and the user `mifos`, which is what LG1 sets up (LG1 R8 and R15). No test reads the legacy tooling's password store, and no file under `tests/` names a path into `legacy/` (SK1 R9): a person reads the password as `legacy/README.md` says and sets the variable. CI sets neither. The legacy-bank checks of the extract, in `Migration.Extract.Tests`, run under the same two variables ([MG4](mg4-the-extract.md) R31). | CH roadmap, section 7, row 16; LG1 R4, as the pattern | Tests |
| R37 | **They only read, unless a third variable says otherwise.** A legacy-bank check of CH9 sends Fineract nothing but `GET` requests: the adapter's, and reads of its own to compare with. After a run the legacy bank is what it was, and a baseline is still the baseline. A check that writes runs only when a third variable, `MYBANK_TEST_FINERACT_WRITES`, holds `yes`, as LG6 R2 has one, and it runs after every check that only reads (CH4 R51). After it the legacy bank is not the baseline. | CH roadmap, item CH9; LG6 R2 | Review; by hand |
| R38 | **What they show**, against a baseline: that the real Fineract answers in the shapes of the canned responses, and that what the adapter gives agrees with what Fineract says by another path. The checks are in the test list. Each compares two reads of the same Fineract and holds no figure of the baseline but the two of LG4's live checks. What the checks of the extract show is MG4 R31's to say: they hold no figure of a bank, and run against a baseline of either bank. | CH roadmap, item CH9 and principle 7 | Legacy-bank checks |
| R39 | **No contract test runs against a real Fineract.** The contract tests need a backend in a state they choose, they need the hooks of ADR 0006 point 67, and from CH4 on they write. They run against the stand-in. The run of the whole bank against a real legacy bank is the closing demo, by hand. | CH roadmap, section 7, row 16 | Review |

### The local run, and the legacy tooling

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R40 | **The AppHost.** Started with the argument `--fineract` (`dotnet run --project src/AppHost -- --fineract`), the AppHost gives both hosts the backend `fineract`, the tenant `default`, the user `mifos`, and two values that it takes from two parameters: `fineract-base-url` and `fineract-password`, the second a secret. A person sets each once, with `aspire secret set`, and Aspire keeps them in the secrets store of SK3 R18, outside the repository. The AppHost makes neither up. Without the argument the hosts are given no backend, as before, and the parameters are not asked for: a local run needs no legacy bank. `--fineract` and `--reset` may be given together. The AppHost names no path into `legacy/` and no port of Fineract (SK3 R19), and it neither starts Fineract nor waits for it. | CH roadmap, section 7, row 17; ADR 0001 point 43; SK3 R18 and R19 | By hand |
| R41 | **One legacy bank, one database of the bank.** An intake position, and every source reference, belongs to the Fineract it was read from. Fineract's ids are not the same in two builds of the same bank (LG roadmap, section 7, row 3). So after `rebuild`, `restore` or `remove` of the legacy bank, the bank's database is reset (SK3 R17) before the bank runs beside it again. Nothing enforces this. A change of backend is another thing: a feed goes on in the new core by a carry-over, in the same database ([CO2](co2-the-change-of-backend.md) R11), and the legacy bank that it left is then no longer asked. A bank that was not reset finds positions that no longer hold (R22), and then items with other content or a balance that differs, and its feeds stop. | LG roadmap, principle 2 and section 7 row 3; ADR 0005 point 56 | By hand |
| R42 | **What the legacy tooling may do to a legacy bank that the bank uses.** The table "The legacy tooling beside the bank" below. In CH9 the bank only reads, so every verb does what it did, and a baseline stays the baseline. From the first write of the bank, in CH4, that legacy bank is no longer the baseline: it is advanced, and never booked. Nothing in the tooling enforces it, and CH changes no code of the tooling for it. | CH roadmap, section 7, row 29; LG3 R11 | Review |
| R43 | **What LG6 gained.** Two rules were added to LG6 for this spec, each with a behaviour check, in the form of LG6 R1 to R8: R67, the journal of one account, and R68, a journal entry names its transaction. They were added, and their checks were run against a baseline, on 2026-12-22, before this spec was accepted, in the change under `legacy/` that paid what LG left. LG6 holds their texts, and this spec cites them. | CH roadmap, principle 6 and section 7 row 5 | Behaviour checks |
| R44 | **Documents.** The root `README.md` says: the settings of R1, R2 and R27; how to start the bank beside the legacy bank, how to set the two parameters, and what Aspire does while one has no value; what `channels:backend` shows; R41; and the two variables of R36. `legacy/README.md` says what R42 says. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9 | Review |

The legacy tooling beside the bank (R42):

| Verb | While the bank only reads (CH9) | Once the bank has written (from CH4) |
|---|---|---|
| `start`, `stop` | As before. While Fineract is stopped the bank's reads are unreachable, and no feed stops for it. | The same. |
| `advance` | As before. The backend watch reports the new date. | The same. It is the one way that legacy bank's business dates end. |
| `book` | As before: the generator's business of the date is taken in like any other. | Never. The generator plans a withdrawal against the balance its own plan gives (LG3 R11), and the bank has moved money the plan does not know. |
| `report`, the live checks | As before. The report of a baseline is the baseline's. | They are not the baseline's any more. |
| The behaviour checks of LG6 | They write, and leave a bank that is not the baseline (LG6 R7). | The same. |
| `rebuild`, `restore`, `remove` | With a reset of the bank's database (R41). | The same. |
| `backup` | As before. | As before. It is a backup of that bank, not of the baseline. |

### The rules added to LG6

LG6 holds them, with their checks in its test list (R43). In short:

- **LG6 R67, the journal of one account.** `GET /journalentries` with `savingsId` and `glAccountId` gives the entries that name that account on that GL account, and no other, by id, cut by `offset` and `limit`, with a total that counts them all. An offset at the end gives none. A `savingsId` no account has gives none, not a refusal. A hold and a release add no entry. The credits less the debits are the account's balance.
- **LG6 R68, a journal entry names its transaction.** With `transactionDetails=true` an entry carries the id and the type of its savings transaction. The entries an undo adds carry the same, on the other side.

What these rules do not see:

- **A wrong date or a wrong kind that adds up.** The backend balance check compares amounts (CH2, "What these rules do not see"). An adapter that swapped the two dates would pass it. The tests of R16 and R17, and the legacy-bank checks, are what holds them.
- **A journal that is wrong in Fineract.** The adapter reads the journal and the balance, and intake compares their sums. An entry that Fineract never wrote, with a balance that leaves it out too, is seen by nobody. LG6 R42 says the two agree, for what was tried.
- **An undo that LG6 R68 did not try.** Its check undid a withdrawal that had an interest posting after it, and the check of R67 undid a deposit, read without the details. An undo of an interest posting or of a tax by itself (LG6 R37) was not read through the journal with its details. An entry that came without `transactionDetails`, or with a type the table lacks, is an unreadable item (R19), and the feed stops: a safe failure.
- **Whether Fineract writes a transaction's journal entries and its balance together.** R23 assumes nothing: where the balance is ahead of the journal for a moment, the check differs, the feed stops, and it starts again at the next run that agrees (CH2 R45). That alert would be a false one. None was seen.
- **A position that fails for good.** R22 reads again from the start, which costs one call for every 200 entries, and one read for each deposit and withdrawal among them ([CH4](ch4-payment-instructions.md) R40). An account whose journal keeps changing below the position would be read again and again. Nothing known makes that happen.
- **Many feeds.** A run with nothing new costs five reads for each feed, every tick: the account, the product, the journal, the account, the journal. At six feeds that is nothing. The adapter keeps nothing between calls on purpose (R5): Fineract's ids change when a legacy bank is rebuilt.
- **An account whose currency the bank lacks, or a balance that `Money` refuses.** The call is unusable, the answer is unreachable at every tick, and the feed is only behind: `Warning` after `Warning`, and no alert. The legacy bank has no such account (LG2 R2 and R8).
- **A deposit of zero.** Fineract books one when it rounds an amount to zero (LG6 R14), and writes a journal entry of `0.000000` for it: the canned journal of such an account has two. By R18 each is no item, and each has its place in the journal.
- **A wrong credential.** Fineract refuses it, every read is unreachable, and `channels:backend` is `degraded`. Nothing tells a wrong password from a Fineract that is down but the reason in the log.
- **A second bank on one Fineract, or two Fineracts for one bank.** R41 is a rule for a person.
- **Who may read `/health`.** It shows the business date to whoever reaches it. What stands in front of a host is CO1's (SK3, "What these rules do not see").
- **Fineract's name in a comment, or reached another way.** R6 reads literals and the names of types.
- **The stand-in against Fineract.** R34 holds it to the canned responses, and the legacy-bank checks hold the adapter to Fineract. Where Fineract does something that no canned response shows, the stand-in may differ, and no test says so.

## Types

### In `Backends.Fineract`

Public, for a host to compose:

| Type | Holds | Keeps |
|---|---|---|
| `FineractSettings` | The base address, the tenant, the user and the password. It is made from a function that reads a setting by its name, and gives the problems of R2. It knows the four names. | R2, R3. It never writes the password. |
| `FineractBackend` | The implementation of `IBackendActivity` and of `IBackendBusinessDate`, and from CH4 on of `IBackendBooking`. Its `Name` is `fineract`. It is made from the settings, a `TimeProvider`, the function of R5, and a second one that writes a line at level `Error` (CH4 R36 to R39). | R7 to R26; CH4 R35 to R41 |

Everything else of the adapter is internal: the client, the position, and what is read of a response. The turning of one journal entry into an item (R15 to R19) is given values and gives an item back, and reaches nothing.

### In `Channels`

| Type | Holds | Keeps |
|---|---|---|
| The backend watch | The last business date, whether the last question was answered, and the two times of CH7 R25 | R27 to R29 |

It is not domain code. `Channels` still names no type of `Backends.Fineract`: it is given the port's two interfaces.

## Routes and wire shapes

CH9 adds no route to the outward contract and no operator route.

### What the adapter asks of Fineract

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-22, on a baseline, and the canned responses are made from them. Paths are below the base address.

| Request | The adapter reads |
|---|---|
| `GET /businessdate` | An array. Of the entry whose `type` is `BUSINESS_DATE`: `date`. |
| `GET /savingsaccounts/external-id/{account number}` | `id`, `savingsProductId`, `currency.code`, `summary.accountBalance`. |
| `GET /savingsproducts/{id}` | `accountingMappings.savingsControlAccount.id`. |
| `GET /journalentries?savingsId={id}&glAccountId={id}&orderBy=id&sortOrder=ASC&offset={n}&limit={n}&transactionDetails=true` | `pageItems`, an array. Of each entry: `id`, `glAccountId`, `entityId`, `transactionId`, `entryType.value`, `amount`, `currency.code`, `transactionDate`, `submittedOnDate`, `transactionDetails.transactionId`, `transactionDetails.transactionType.code`. |
| The same without `transactionDetails`, for the second look of R23 | `pageItems`, and of each entry `id`. |
| `GET /savingsaccounts/{id}/transactions/{transaction id}`, from CH4 on | `id`, and `externalId` when it is there (CH4 R40). |
| The requests of a booking, from CH4 on | CH4, "What the adapter asks of Fineract for a booking". |

The adapter does not read `totalFilteredRecords`: Fineract counts and lists in two steps, and R21 and R23 decide by the entries alone.

The business date:

```json
[
  { "description": "Business Date", "type": "BUSINESS_DATE", "date": [2026, 12, 6] },
  { "description": "Close of Business Date", "type": "COB_DATE", "date": [2026, 12, 5] }
]
```

An account, as far as the adapter reads it. The whole body is in LG3:

```json
{
  "id": 1, "externalId": "99-0001-0000002-000", "savingsProductId": 3,
  "currency": { "code": "NZD", "name": "New Zealand Dollar", "decimalPlaces": 2 },
  "summary": { "accountBalance": 390609.250000, "availableBalance": 380646.800000 }
}
```

A product, as far as the adapter reads it. The whole body is in LG2:

```json
{
  "id": 3, "shortName": "CNZD",
  "accountingMappings": {
    "savingsControlAccount": { "id": 3, "name": "Customer deposits (NZD)", "glCode": "2010-NZD" }
  }
}
```

The journal of the account `99-0001-0000045-000`, which is Fineract's savings account 8, from its fourth entry on: `offset=3`. The entries are the interest posting of 2026-12-01 and its tax. Members the adapter does not read are left out here, and are in the canned response. The code of a debit is in Fineract's spelling:

```json
{
  "totalFilteredRecords": 5,
  "pageItems": [
    {
      "id": 2232, "glAccountId": 3, "glAccountCode": "2010-NZD",
      "transactionDate": [2026, 12, 1], "submittedOnDate": [2026, 12, 1],
      "entryType": { "id": 1, "code": "journalEntryType.credit", "value": "CREDIT" },
      "amount": 22.860000, "currency": { "code": "NZD" },
      "transactionId": "S1279", "manualEntry": false, "reversed": false,
      "entityType": { "id": 2, "code": "productType.saving", "value": "SAVING" }, "entityId": 8,
      "transactionDetails": {
        "transactionId": 1279,
        "transactionType": { "id": 3, "code": "savingsAccountTransactionType.interestPosting", "value": "Interest posting" }
      }
    },
    {
      "id": 2234, "glAccountId": 3, "glAccountCode": "2010-NZD",
      "transactionDate": [2026, 12, 1], "submittedOnDate": [2026, 12, 1],
      "entryType": { "id": 2, "code": "journalEntrytType.debit", "value": "DEBIT" },
      "amount": 4.000000, "currency": { "code": "NZD" },
      "transactionId": "S1278", "manualEntry": false, "reversed": false,
      "entityType": { "id": 2, "code": "productType.saving", "value": "SAVING" }, "entityId": 8,
      "transactionDetails": {
        "transactionId": 1278,
        "transactionType": { "id": 18, "code": "savingsAccountTransactionType.withholdTax", "value": "Withhold Tax" }
      }
    }
  ]
}
```

A deposit and a withdrawal also carry `paymentDetails` in `transactionDetails`, which the adapter does not read. An offset at the end gives `{"totalFilteredRecords":5,"pageItems":[]}`.

What Fineract answered when it did not answer the question:

| Request | Status | Body | The adapter's answer |
|---|---|---|---|
| An account number that no account has | `404` | Fineract's error body, with `error.msg.resource.not.found` at the top and the entry `error.msg.saving.account.id.invalid` | Unknown account |
| Any request with a wrong password | `401` | The other shape of LG1, with no error code | Unreachable: credential refused |
| Any request with a tenant Fineract does not have | `400` | The other shape | Unreachable: unusable |
| A `savingsId` that no account has | `200` | `{"totalFilteredRecords":0,"pageItems":[]}` | Not asked: the id comes from the account just read |

### The health check

A host that has a backend has one check more, `channels:backend`, after `channels:feeds`, and that check has fields of its own. The fields of the two checks beside it are [CH7](ch7-credentials-and-what-the-bank-reports.md)'s (R28 and R32):

```json
{
  "status": "healthy",
  "checks": [
    { "name": "database:core", "status": "healthy" },
    { "name": "database:channels", "status": "healthy" },
    { "name": "database:payments", "status": "healthy" },
    { "name": "channels:feeds", "status": "healthy", "feeds": "6", "stopped": "0", "unchecked": "0", "oldestCheckedDateTime": "2026-12-22T03:09:12Z", "inAnotherBackend": "0" },
    { "name": "channels:backend", "status": "healthy", "backend": "fineract", "businessDate": "2026-12-06", "answeredDateTime": "2026-12-22T03:10:00Z" },
    { "name": "payments:waiting", "status": "healthy", "instructions": "0", "recalls": "0", "clearingBookings": "0" }
  ]
}
```

| Field | Holds |
|---|---|
| `checks[].backend` | On `channels:backend` only: the name of the host's backend ([CO2](co2-the-change-of-backend.md) R20). It is always there. |
| `checks[].businessDate` | On `channels:backend` only: the last business date the backend gave, as `yyyy-MM-dd`. Left out until the backend has given one. While the check is `degraded` it is the date of the last answer, which may be old. |
| `checks[].answeredDateTime`, `checks[].unreachableSinceDateTime` | On `channels:backend` only: when the backend last answered, and since when it has not ([CH7](ch7-credentials-and-what-the-bank-reports.md) R26). |

| The watch | `channels:backend` | `/health`, when nothing else is wrong |
|---|---|---|
| Its last question was answered | `healthy`, with `businessDate` and `answeredDateTime` | `200`, `healthy` |
| Its last question was not answered | `degraded`, with `unreachableSinceDateTime`, and with `businessDate` and `answeredDateTime` when it ever had an answer | `200`, `degraded` |
| No question has ended yet | `degraded`, with `backend` alone | `200`, `degraded` |
| The host has no backend | The check is not there | As in CH2 |

### Configuration

What CH9 adds to both hosts:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Backend:Name` | `Backend__Name` | The backend behind the port: `fineract` (R1). | The host has no backend. |
| `Fineract:BaseUrl` | `Fineract__BaseUrl` | The base address of Fineract's API, such as `http://127.0.0.1:14480/fineract-provider/api/v1` (R2). | A problem, when the backend is `fineract`. |
| `Fineract:Tenant` | `Fineract__Tenant` | The tenant identifier: `default` in the legacy bank. | The same. |
| `Fineract:User` | `Fineract__User` | The user the adapter reads as: `mifos` in the legacy bank. | The same. |
| `Fineract:Password` | `Fineract__Password` | That user's password. | The same. |
| `Channels:BackendWatch:Interval` | `Channels__BackendWatch__Interval` | The wait between two questions of the backend watch (R27). | `00:01:00` |

What a legacy-bank check reads:

| Variable | Holds |
|---|---|
| `MYBANK_TEST_FINERACT` | The base address of a real Fineract's API. |
| `MYBANK_TEST_FINERACT_PASSWORD` | The password of its user `mifos`. |

## Test list

Tests are in these projects.

- `Backends.Fineract.Tests`: the adapter. A test of one response gives the adapter a canned response through a message handler, with a `TimeProvider` it controls. A test of several reads starts a stand-in and makes the adapter with its address. The legacy-bank checks are here too.
- `FineractStandIn.Tests`: the stand-in against the canned responses, and its hooks.
- `Channels.Tests`: the backend watch and its health check, against the canned backend of CH2, which gives the business date a test set.
- `ServiceDefaults.Tests`: a check's own field in the body of `/health`.
- `Hosts.Tests`: each host as a process, with a stand-in as its Fineract. It references `FineractStandIn`.
- `Architecture.Tests`: R6, proved against a case made to break it.

Unless a test says otherwise, the stand-in holds one product `CNZD` with a control account, one account `99-0001-0000002-000` in NZD, and the business date 2026-12-06, and "the account" is that one. A test of a rule about amounts uses a product in JPY and one in KWD as well (ADR 0004 point 41).

### R1 to R4 Configuration and composing

In `Hosts.Tests`, for both hosts. In each test of a problem the connection strings name a server that does not exist, and Fineract's address a port where nothing listens.

- With no `Backend__Name` the host starts as in CH2: `bank-worker` says at level `Warning` that it has no backend, and `/health` has five checks, none of them `channels:backend`.
- With `Backend__Name` empty: the same.
- `Backend__Name` of `newcore`, and of `Fineract` with a capital, exits with `2`, and what the process wrote names `Backend__Name`.
- With `fineract` and no `Fineract__BaseUrl`: exits with `2` and names that variable. The same for each of the other three.
- A problem that names `Fineract__BaseUrl`: `127.0.0.1:14480`; `ftp://127.0.0.1/x`; `http://mifos:secret@127.0.0.1:14480/api`; `http://127.0.0.1:14480/api?x=1`; `/fineract-provider/api/v1`.
- No problem: `http://127.0.0.1:14480/fineract-provider/api/v1`, and the same with `/` at its end; `https://fineract.example/api/v1`.
- A tenant with a space, a user with `:`, and a password with a line feed are each a problem that names its variable.
- Three settings wrong at once give three problems. None of them, and nothing else the process wrote, holds the password.
- With no backend named, four Fineract settings that are all wrong are no problem.
- **A host that starts with a backend.** With the stand-in's address: the host starts, and what it wrote names the backend `fineract` and the base address, and not the password.
- **Fineract is not there.** With an address where nothing listens: the host starts, `/health` answers `200`, and `channels:backend` is `degraded`.
- **Intake, end to end.** The stand-in holds three deposits and a withdrawal. The test starts a feed for the account, as the owner login, and `bank-worker` with an interval of one second. The feed gets four entries, a serving limit of 4 and the stand-in's balance, and is not stopped. The stand-in was sent no request but `GET`.

### R5, R6 The project, and Fineract's name

- The real repository passes R6.
- A case project `Channels` with the literal `"fineract"` is a failure that names the type and ADR 0001 point 9. So is `"Fineract-Platform-TenantId"`, and a type named `FineractThing`.
- The same literal in a case project `Backends.Fineract` is no failure.
- R5 is for review, beside SK1 R7.

### R7 to R11 The client

- Every request the stand-in was sent, in every test of this project, is a `GET` or one of the two `POST` requests of a booking ([CH4](ch4-payment-instructions.md) R38 and R41), has the tenant header, the basic credential and `Accept: application/json`, and has no `Idempotency-Key`. The fixture asserts it when a test ends.
- **An answer.** The canned business date is read as 2026-12-06.
- **No answer.** The stand-in gives no response. When the test has moved the time on by 30 seconds, and not before, the call answers unreachable. Its reason names `GET` and the path. The stand-in was sent the request once.
- A connection that is refused answers unreachable at once.
- **Credential refused.** The canned `401` answers unreachable, and the reason says that the credential was refused.
- **Unusable.** Each answers unreachable with a reason that names the status: the canned `400` of a tenant Fineract does not have; a `500` in the framework's shape; a `200` with the body `<html>`; a `200` with `{}` to `GET /businessdate`; a `403` with an error code.
- No reason in any test holds the password, a header, a query or a `defaultUserMessage` of the body.
- **Numbers.** `250000.000000`, `0`, `4.0` and `-5.00` are read as those decimals. `1E+2`, `"12.34"` as a JSON string, and `null` are not read.
- **Dates.** `[2026,12,1]` is read. `[2026,2,30]`, `[2026,12]`, `"2026-12-01"` and `[2026,12,1.5]` are not.
- Under a culture with a decimal comma the same texts are read the same.

### R12, R13 The account

- The canned account `99-0001-0000002-000` gives the id 1, the product 3, NZD and 390,609.25.
- **Unknown account.** The canned `404` of an account number that no account has answers unknown account.
- The stand-in was asked for `/savingsaccounts/external-id/99-0001-0000002-000`, and never by an `accountNo`.
- **The control account.** The canned product gives the GL account 3. With a stand-in whose product names the GL account 11, the journal is asked for with `glAccountId=11`.
- A product with no `accountingMappings` answers unreachable.
- An account with no `summary` answers unreachable.
- A closed account with a history answers a page.

### R14 to R19 An entry becomes an item

Each from a canned response, or from the stand-in where the test says so.

- **The eight cases.** A deposit's entry is a credit movement of the kind ordinary, with the source reference `fineract` and `S1`, the amount `250000.00` NZD, the value date 2026-11-01 and the booking date 2026-11-01. A withdrawal's is a debit. The interest posting of the wire shape above is a credit of `22.86` of the kind interest, `S1279`, and its tax a debit of `4.00` of the kind tax, `S1278`.
- **An undoing.** From the canned journal of an undone deposit: the entry the undo added is an undoing with the reference `J` and that entry's id, which undoes `S` and the deposit's id. Its value date is the deposit's date, and its booking date is the business date of the undo. The same for an undone withdrawal, an undone interest posting and an undone tax.
- **Booking date and value date.** A deposit booked on the business date 2026-12-06 with the date 2026-11-05 is a movement with the booking date 2026-12-06 and the value date 2026-11-05.
- **A posting made anew.** From the canned journal of LG6's account after its undo (LG6 R35): the page has the undoing of the deposit, the undoing of the posting of 38.00 and of the tax of 6.65, a new interest movement of 28.00 and a new tax movement of 4.90, each with a reference of its own.
- **Nothing for a hold.** With the stand-in: after a deposit, a hold, a release and an interest posting of zero, the page has one item.
- An entry of zero gives no item, and the position after the page counts it.
- **JPY and KWD.** An entry of `1050.000000` JPY is a movement of `1050`. One of `1.234000` KWD is a movement of `1.234`.
- **Unreadable**, each with the reference `J` and the entry's id, and a reason: no `transactionDetails`; the type `savingsAccountTransactionType.feeDeduction`; the side `SIDEWAYS`; the `transactionId` `L12`; the `transactionId` `S7` beside the details' id 8; an amount of `10.005000` NZD; an amount of `-1.000000`; an amount `"10.00"` as a string; the currency `XXX`; a `transactionDate` of `[2026,2,30]`.
- A page with an unreadable entry in second place of three has three items, in order: the adapter leaves nothing out and stops nowhere.

### R20 to R22 The position, and a page

With the stand-in.

- **From the start.** An account with three entries, asked with no position: three items, the position `1:3:` and the third entry's id, and the read had `offset=0` and `limit=200`.
- **After a position.** Two more deposits. Asked after that position: two items, the position of place 5, and the read had `offset=2` and `limit=201`.
- **Nothing new.** Asked after the position of place 5: no item, the same position, the last page.
- **An empty journal.** An account with no entry: no item, no position, the last page, and a balance of zero.
- **Pages.** An account with 450 entries: three calls give 200, 200 and 50 items. The first two are not the last and carry no balance. The positions are of the places 200, 400 and 450.
- **Exactly 200.** An account with 200 entries: the first page has 200 items and is not the last. The second has none and is the last.
- **Another account's entries are not given.** With two accounts written to in turn, each account's pages hold its own entries alone, and its positions count its own places.
- **The same again.** Every page of the tests above, asked for a second time after the same position, has the same items in the same order and the same position after it. So after more was written to the account.
- **An undoing comes after its movement**, in every page of this project that has one.
- **A position the adapter cannot read.** `2:3:17`, `1:3`, `1:0:17`, `1:x:17` and `S17` each make the call throw.
- **An entry that shows late.** The test holds back a second deposit, books a third, and asks: the page has the first and the third. It then lets the second go. Asked after the position of place 2: the place holds the second deposit's entry, not the anchor. The answer is the first page of the journal, with all three in the order of their ids. It is the last page, with the balance of all three, and the line for the log names the account. The next call, after the position of place 3, has no item.
- **A journal that is shorter.** The test builds a new stand-in with one deposit, and asks after the position `1:65:2994`. The answer is the first page, with that one item.
- **A journal that is empty.** Asked after the position `1:65:2994`: unreachable, with a reason that names the position.
- **Ids that do not rise, an entry of another account, an entry on another GL account**, each given by a hook: unreachable.

### R23 One picture

With the stand-in.

- **Quiet.** An account with three entries: the last page has the balance the stand-in holds. The stand-in was sent, in order: the account, the product, the journal with `offset=0`, the account, the journal with `offset=2` and `limit=2`, and then each of the three transactions ([CH4](ch4-payment-instructions.md) R40).
- **The balance is `accountBalance`.** With a hold of 5.00 on an account of 21.00, the balance of the last page is `21.00`.
- **A write between the page and the balance.** A hook books a deposit just before the second read of the account. The page has its entries, is not the last and has no balance. The next call gives the deposit and is the last, with the new balance.
- **A write between the balance and the second look.** The same.
- **A write, with nothing in the page.** Asked after the end, with a hook that books a deposit before the second look: the adapter reads again, and the call answers the last page, with that deposit and the new balance.
- **The guard.** By hooks, every second look shows an entry that the next read of the journal does not give, which a real Fineract is not expected to do. After three tries the answer is unreachable, with a reason that says the activity and the balance did not hold still. The stand-in was sent no fourth try.
- **The balance does not add up.** A hook gives the account a balance of 10.00 more than its journal. The adapter gives the page and that balance: it does not judge. Intake's check does (CH2 R42).
- **The anchor is gone at the second look.** A hook lets a transaction that was held back go before the second look: the answer is the first page (R22).
- A balance of `10.005000` NZD, and an account in the currency `XXX`, answer unreachable.

### R24, R25 The answers, and what the adapter keeps

- Each of these answers unreachable, with nothing thrown: the stand-in stops before the first read; before the product; before the journal; before the second read of the account; before the second look.
- A refusal with the error code `error.msg.resource.not.found` to the read of the product is unreachable, not unknown account.
- **Intake against the adapter.** In `Backends.Fineract.Tests`, with a test database, the use cases of `Channels` and the stand-in: after deposits, a withdrawal, a hold, an undo of one deposit and a back-dated deposit, a run takes all of it in; the undo is an entry whose return of is the deposit's entry; the feed's last balance is the stand-in's; the check agrees. A second run appends nothing and checks again. The invariants of CH2 hold.
- **A stopped run.** The same history, with the stand-in stopped after the first of three pages: the store holds one page, and the next run brings the feed to the same entries as a run that was never stopped.
- **A late entry, through intake.** The history of "An entry that shows late": after the run that rewinds, the feed has three entries, the late one last, no entry twice, and the check agrees.

### R26 The business date on the port

- The canned response gives 2026-12-06, and not 2026-12-05.
- `[]` answers unreachable, with a reason that says Fineract has no business date. So does a list with the `COB_DATE` alone.
- With the stand-in: after the test set 2026-12-07, the next call gives it.
- The stand-in stopped: unreachable.

### R27 to R29 The backend watch

In `Channels.Tests`, with the canned backend and the test's `TimeProvider`:

- **The first question** is asked when the host has started. The check is `degraded` with no `businessDate` before it has ended, and `healthy` with `2026-12-06` after.
- **The next** comes when the test has moved the time on by the interval, and not before.
- **The date moves.** The canned backend gives 2026-12-07: after the next question the check has that date, the log has one entry of level `Information` with both dates, and the gauge reads `20261207`.
- **The date moves back.** 2026-12-05 after 2026-12-07: the entry is of level `Warning`, and the check has 2026-12-05.
- **Unreachable.** The check is `degraded` and still carries the last date. The log has one entry of level `Warning` with the canned backend's reason. Three more questions that are not answered log nothing.
- **Back again.** The check is `healthy`, and the log has one entry of level `Information`, with the time since which there was no answer.
- **Unreachable from the start.** `degraded`, no `businessDate`, one `Warning`, and no value of the gauge.
- An exception from the canned backend logs one entry of level `Error`, the check is `degraded`, and the next question is asked.
- A question that gives the same date logs nothing.
- **No backend.** No question is asked, and the host has no check `channels:backend`.
- **Stopping.** A host asked to stop while a question waits inside the canned backend stops.
- **A failure as the host stops.** The canned backend waits until its question is cut off, and then throws an exception that is no cancellation. The host stops, the work of the watch ended with no fault, and the log has one entry of level `Error`, that of a backend that failed.
- **The configuration.** No problem: no value; `00:00:01`; `01:00:00`. A problem that names the variable: `00:00:00`; `01:00:01`; `soon`.

In `ServiceDefaults.Tests`:

- A check that gives the field `businessDate` with `2026-12-06` has it in its object in the body, after `status`. A check that gives none has `name` and `status` and no other member.

In `Hosts.Tests`, for both hosts, with the stand-in and a watch interval of one second:

- `/health` answers `200`, and its check after `channels:feeds` is `channels:backend`, `healthy`, with the stand-in's business date.
- **The date moves while the host runs.** The test sets the next date in the stand-in. `/health` then shows it, and what the process wrote names both dates.
- **Fineract goes away and comes back.** The stand-in gives no response: `/health` answers `200`, the whole is `degraded`, and the check carries the last date. The stand-in answers again: `healthy`.
- `Channels__BackendWatch__Interval` of `soon` exits with `2` and names the variable.

### R30 to R35 The canned responses and the stand-in

In `FineractStandIn.Tests`:

- **Held to the canned responses** (R34). One test for each canned response: the business date; the account; the product; the journal of the account `99-0001-0000045-000` with `offset=0` and with `offset=3`; the journal with an offset at its end; the journal of an undone deposit; the unknown account.
- Each row of the table "The stand-in": what the stand-in holds and answers after the test asked for it.
- **Paging** as LG6 R67 says: for a journal of five entries, each offset from 0 to 6 with the limits 1, 2 and 200 gives the entries of those places and a total of 5.
- Without the tenant header: `400` in the framework's shape. With another password: `401` in the framework's shape.
- `POST /savingsaccounts/external-id/99-0001-0000002-000?command=close` answers `404`, as every write does but the two of a booking, which [CH4](ch4-payment-instructions.md) R49 adds.
- **The hooks** (R33), one test each: no response; a wait; a status and a body for the next request; a transaction held back has its ids, is not listed and not in the balance, and is listed at its place when it is let go; a function before a named request; a balance that does not add up; and the list of requests.
- Two stand-ins in one test listen at two ports and share nothing.

R30, R32 and R35 are for review.

### R36 to R38 The legacy-bank checks

In `Backends.Fineract.Tests` unless one says otherwise. Each is skipped as R36 says.

- Without `MYBANK_TEST_FINERACT` every legacy-bank check is reported as skipped, with a reason that names it. With it and without `MYBANK_TEST_FINERACT_PASSWORD`: skipped, with a reason that names the second.
- **The business date** the adapter gives is the one the check reads with `GET /businessdate` itself.
- **The six corporate accounts** (LG3 R6). For each, the check reads every page through the port, from no position to the last page, and reads the account's transactions with Fineract's search, which is another path. Then: there is one movement for each deposit and each withdrawal of the search that is not reversed, found by the transaction's id, with its amount, its direction, its `date` as the value date and its `submittedOnDate` as the booking date; every item is a movement of the kind ordinary; there is none for an `onHold` or a `release`; the credits less the debits are the balance of the last page; and that balance is the `summary.accountBalance` the check reads itself. An account in USD has its amounts in USD.
- **Interest and tax.** For the first ordinary account, `99-0001-0000037-000`: one movement of the kind interest, a credit of 5.29 with the value date 2026-12-01, and one of the kind tax, a debit of 0.93. These are the two figures the live checks of LG4 hold.
- **The same again.** Every page of every account above, asked for again after the same position, is the same. Asked after the last position: no item, the last page, the same balance.
- **Unknown account.** `99-0001-0099999-000` answers unknown account.
- **The shapes.** Each canned response of the baseline, asked for again from the real Fineract, has every member the adapter reads, of the same JSON type.
- **The bank beside the legacy bank**, in `Hosts.Tests`: `bank-worker` is started on a fresh test database with the real Fineract as its backend, and a feed for each of the six accounts. Each feed gets a serving limit equal to its last sequence number, which is the number of deposits and withdrawals the search gives, and a last balance equal to Fineract's `accountBalance`. No feed is stopped. `/health` has `channels:backend` `healthy`, with the business date.

### R11, R37, R39 to R44

No automated test of their own, beyond the fixture's assertion that only `GET` was sent. R39, R42 and R43 are for review. R11, R37, R40, R41 and R44 are shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `report`, by the legacy tooling, into a file outside the repository.
2. `dotnet run --project src/AppHost -- --reset --fineract`, with neither parameter set. What Aspire then does is noted, and written into the root `README.md`.
3. The two parameters are set with `aspire secret set`, the base address as `legacy/README.md` gives it and the password as it says to read it. The AppHost is started again with `--fineract`. Both hosts are healthy, and `/health` of each, at `14410` and at `14411`, has `channels:backend` `healthy` with `2026-12-06`.
4. The `curl` request of `docs/operator-routes.md` starts a feed for `99-0001-0000002-000` in `NZD`. Within a minute `channels.Feed` has for it a serving limit of 65, a last balance of 390,609.25 and no stop, and `channels.StatementEntry` has 65 rows for it: what was read on 2026-12-22.
5. Feeds are started for the other five corporate accounts. Each gets a serving limit equal to its last sequence number, and none is stopped.
6. The legacy-bank checks are run, with the two variables set, and pass. Without the variables they are skipped.
7. `report` gives the file of step 1, and the live checks of the legacy tooling pass: the bank has written nothing.
8. `advance 2026-12-06`, by the legacy tooling. Within a minute `/health` of both hosts shows `2026-12-07`, and the log of each has the entry with both dates.
9. `stop`, by the legacy tooling. `/health` of both hosts answers `200` and is `degraded`. The log of `bank-worker` has a `Warning` for each feed at each tick, and no feed is stopped. After `start` both hosts are `healthy` again.
10. The AppHost is started without `--fineract`: `bank-worker` says that it has no backend, and `/health` has five checks, none of them `channels:backend`.
11. `git status` shows no new file, and no file of the repository holds Fineract's password.
12. The legacy bank of step 8 is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (R41).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root and in `legacy/`, after every commit but a red one.

Done on 2026-12-22, before this spec was accepted: the two rules of R43 are in LG6, and their behaviour checks have run against a baseline. The canned responses of an undo, of a back-dated transaction and of a posting made anew are not taken then, for the project that holds them is made in step 1: they are taken in step 1, after another run of the behaviour checks (R30).

1. **Wiring: the projects.** `Backends.Fineract.Tests`, `FineractStandIn` and `FineractStandIn.Tests`, with no test, and the solution. The canned responses: those of the baseline, and those taken after a run of the behaviour checks of LG6 (R30).
2. **The stand-in** (R31 to R34). Red, then green: the tests of `FineractStandIn.Tests` fail against a stand-in that answers `404` to everything.
3. **The client** (R7 to R10). Red, then green.
4. **The business date on the port** (R26). Red, then green.
5. **An entry becomes an item** (R15 to R19). Red, then green.
6. **The account, a page and its position** (R12 to R14, R20, R21, R24). The page of this step takes the end of the journal as the last page, with the balance of one read of the account. Red, then green.
7. **One picture** (R23). Red, then green.
8. **A position that no longer holds** (R22). Red, then green.
9. **Intake against the adapter** (R25). The tests pass when they are written, if steps 5 to 8 are right: each is shown to assert, by one expected value changed and not committed, as LG6 does.
10. **Fineract's name stays in the adapter** (R6). Red, then green.
11. **The settings, and the choice of a backend** (R1 to R5). The hosts reference `Backends.Fineract`, and `bank-worker` gives the adapter to intake. `Hosts.Tests` references `FineractStandIn`. Red, then green.
12. **A check's own field** (the part of R28 that is in `ServiceDefaults`). Red, then green.
13. **The backend watch** (R27 to R29). Both hosts compose it. Red, then green.
14. **The legacy-bank checks** (R36 to R38). No red: each is shown to assert, as in step 9, against a baseline, and to be skipped without each variable.
15. **Wiring: the local run** (R40). The AppHost's argument and its two parameters.
16. **Wiring: how to work** (R41, R42, R44). The root `README.md`, `legacy/README.md`, and the twelve steps shown by hand.

Packages used: the four test packages of SK1 in each new test project, and `Microsoft.Extensions.TimeProvider.Testing` where a test controls the time. `FineractStandIn` uses the ASP.NET Core framework to listen, and declares no package. `Backends.Fineract` declares none.

CH9 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Fineract stand-in", "Legacy-bank check" and "Backend watch". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, rows 14 to 17 and 29: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Before this spec was accepted, on 2026-12-22 | [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md) | R67 and R68, with their checks in the test list and their requests under "Routes and wire shapes" (R43). The summary: what it adds for CH9. Made in the change under `legacy/` that added the checks. |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 9: the check of R6. Point 28: the setting `Backend:Name`. Point 43: the settings of Fineract, and the AppHost's argument and parameters. Point 46: `FineractStandIn` is a second library under `tests/`, with tests of its own. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | What the ADR leaves to CH2 about the Fineract adapter is CH9's. Point 41: the backend watch, the check `channels:backend` and the gauge; with Fineract there is no state to report. "What is left open": how the adapter learns the business date. |
| When this spec is accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | What the ADR leaves to CH2 about the Fineract adapter is CH9's. Points 22 and 28, and "What is left open": the adapter reads the journal; an undoing is an entry of its own; the position is a place and an id, checked at every read; the balance is read between two looks at the end of the journal. Point 59: CH9 builds the Fineract adapter's reading. |
| When this spec is accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 67: the stand-in holds state and is held to canned responses; it does not only play responses back. No contract test runs against a real Fineract. |
| When this spec is accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | The tracking table, and "Current work". |
| Step 10 | [sk4-code-checks-of-the-architecture-test.md](sk4-code-checks-of-the-architecture-test.md) | Summary: the check of CH9 R6 is beside those of CH2. |
| Step 11 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md), [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | SK3 R10: both hosts reference `Backends.Fineract`. CH2 R48 and R49: a host is given a backend by its configuration, and `bank-api` is given one too. |
| Step 12, step 13 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R7 and "Routes and wire shapes": a check may carry a field of its own, and `channels:backend`. "SK3 leaves these to later items": the business date in a health check is CH9's. |
| Step 13 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R24: the backend watch is the caller of the port's business date. "Routes and wire shapes": the fifth check. |
| Step 16 | Root `README.md`, `legacy/README.md` | What R44 lists. |
| When CH9 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
