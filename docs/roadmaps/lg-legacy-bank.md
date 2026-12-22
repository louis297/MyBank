---
title: "LG: Legacy bank"
status: note
language: en
created: 2026-12-19
updated: 2026-12-22
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/overview.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/consumers/mywealth.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
---

# LG: Legacy bank

**Closed on 2026-12-21.** Every item has landed, LG1 to LG6, the closing demo (section 3) has been shown, and the next roadmap to open is the Channel layer (CH).

The first roadmap after bootstrap. It builds the bank that exists before the new core does: a Fineract instance, run from its official image and filled by the legacy tooling with reference data, customers, accounts and business. One command rebuilds it from nothing. The channel layer is then built on top of it (CH), and the migration takes its data (MG).

In section 7, a row marked "Open" is a choice made in the spec the row names. The suggestion in such a row is only a suggestion.

## 1. Assessment

**Is this one piece of work?** Yes. Everything here makes or observes one thing, the legacy bank, and all of its code lives under `legacy/`. No project under `src/` or `tests/` changes. It ends in one demonstration (section 3). It has six items. It is small in code, but it is the first work against a system the bank does not control, so its length is harder to tell than SK's was.

**Why a roadmap and not a step of setting up.** The generator, the advancing of the business date and the control reports are code with logic. That code is built test-first, from an `accepted` spec. And two later roadmaps stand on what this one finds: CH builds the Fineract adapter on Fineract's behaviour, and MG takes its control totals from the control reports.

**Does it need a new ADR first?** No (section 7, row 1). The directions LG works under are settled, and what the foundation ADRs left open about Fineract they left to the specs of this roadmap:

| Settled | Where |
|---|---|
| The legacy tooling is written in .NET, in a solution of its own under `legacy/`, with its own tests and the root namespace `MyBank.Legacy`. | ADR 0001 point 47 |
| No reference between `legacy/` and `src/` or `tests/`, in either direction. The tooling reaches Fineract only through Fineract's API or its database. | ADR 0001 point 48 |
| The test framework is NUnit, for every test project. | ADR 0001 point 45 |
| Only the legacy tooling moves Fineract's business date. | ADR 0003 point 18 |
| Which currencies Fineract keeps accounts in is reference data of Fineract. | ADR 0004 point 4 |

| Left to | What | By |
|---|---|---|
| LG1 | What starts the Fineract container locally. | ADR 0001 point 43 |
| LG1 | How Fineract's database is backed up. | ADR 0002, Context |
| LG2 | That each deposit product has the decimal places of its currency. | ADR 0004, "What is left open" |
| LG4, LG6 | How Fineract keeps and moves its business date. | ADR 0003, "What is left open" |
| LG6 | How Fineract rounds; what an undone and a back-dated transaction look like; what Fineract offers for one booking per booking reference and for a consistent picture of activity and balance. | ADR 0004 and ADR 0005, "What is left open" |

**Are the prerequisites in place?** Yes.

- SK is closed. The architecture test already keeps `legacy/` apart: the bank's solution lists nothing under `legacy/` (SK1 R1), and no path leads into `legacy/` or out of it (SK1 R9).
- The six foundation ADRs are `accepted`. What LG finds wrong or unfinished in one is added under its "Amendments" (principle 9).
- An informal check of Fineract 1.16.1, through its API, gave first answers. They are written in ADR 0003, ADR 0004 and ADR 0005, under "What is left open", and in [README.md](README.md), section 4. Nothing in them stops Fineract from being the legacy core and the channel layer's first backend.
- A machine that builds the legacy bank needs the .NET SDK and Docker, and about 2 GB of memory for Fineract and its database ([../overview.md](../overview.md), section 4.8).

## 2. Starting point

- There is no `legacy/` folder. Nothing in the repository starts Fineract, and nothing talks to it.
- CI runs `dotnet test` at the root (SK1 R11). The bank's solution does not hold the legacy tooling, so that command does not build or test it.
- What is known about Fineract comes from the informal check. It was made by hand, on data that was thrown away. None of it has been repeated on a bank that tooling built, and no script of it is in the repository.
- The glossary has the terms legacy core, Fineract, legacy tooling, control report and control totals. This roadmap adds legacy bank, baseline and generator.
- [../consumers/mywealth.md](../consumers/mywealth.md) says what a first consumer needs to find in the bank: for a corporate customer, one account in NZD and one in USD, on a product of their own.

## 3. Goal

At the end there is a legacy bank that anyone can rebuild, that has a history, that can be counted from its own books, and whose behaviour is written down and can be checked again.

**The closing demo.** On a machine with the .NET SDK and Docker, and with no Fineract data on it:

1. One command builds the baseline. It starts Fineract and Fineract's database from their pinned images, loads the reference data, and then, for each business date of the configured stretch, books that date's business from the seed, runs Fineract's end-of-day jobs and moves Fineract's business date on by one day. The stretch crosses at least one month end, so interest has been posted.
2. The control report is produced, from Fineract's own GL and reports. Its trial balance balances for each currency, and the balances of the accounts add up to the GL account for customer deposits, for each currency.
3. The bank is removed and step 1 is run again with the same seed. The control report is the same as the first, figure for figure, and so is the account number of every account (section 7, row 3).
4. Through Fineract's API: a corporate customer has an account in NZD and one in USD, each with a New Zealand account number, each with business on several business dates.
5. Fineract's database is backed up, the bank is removed, and the backup is restored. The control report is the same again. The machine's container service is restarted, and Fineract comes back by itself.
6. The checks of LG6 are run against this Fineract. Each passes: Fineract behaves as the LG6 spec says it does. They come last because they write: after them the bank is not the baseline, and a control report is refused until the bank is restored or rebuilt (LG6 R7).

## 4. Principles

1. **Fineract is someone else's system.** It runs from its pinned official image. It is not forked or patched. In this roadmap the legacy tooling reaches it through its API and nowhere writes to its database. Its database is not read either, unless a spec says which figure Fineract's API cannot give (section 7, row 8). Creating Fineract's two databases empty, and dumping and restoring them whole, is the work of running a database server and is not meant here (LG1 R23, R29 and R31).
2. **The bank is rebuilt, not kept.** The baseline is what one command builds from the seed. Once anything else has written to Fineract (a check of LG6, the Fineract adapter, a hand) it is no longer the baseline, and the way back is to rebuild it or to restore a backup of the baseline. No later work may depend on Fineract data that the command cannot build again.
3. **The same seed gives the same bank.** The legacy tooling reads no clock and draws no random number that the seed does not fix. Every date it uses follows from the configured first business date. What "the same" covers is section 7, row 3. A time limit and a local password are not part of the bank: the tooling measures the first by the clock and draws the second at random (LG1 R21).
4. **The control reports know nothing of the generator.** They read Fineract's own GL and reports. They do not read what the generator planned or logged. A report computed from the generator's own record would only prove that the generator can add up.
5. **Only the legacy tooling moves Fineract's business date**, one day at a time and never back (ADR 0003 point 18). Fineract allows more than that, so the tooling is what keeps the rule. No job of Fineract runs by itself. The tooling switches every job off and leaves the scheduler as it is: a stop of the scheduler was seen to be lost when Fineract starts again (LG4 R1).
6. **Clean business only.** The generator books what a bank's ordinary day holds. Dirty data, and with it undone and back-dated transactions, belongs to MG6. LG6 makes the few it needs in order to look at them, on accounts it opens for itself (section 7, row 15).
7. **Test-first where there is logic, and no automated test needs a running Fineract.** The logic of the tooling is tested alone, and its calls to Fineract against canned responses in the wire shape Fineract documents. A run against a real Fineract is opt-in and is never part of CI (section 7, row 5). The compose file, the build files and CI are wiring: they are exempt, and the closing demo shows that they work.
8. **An observation can be made again.** Each thing LG6 says about Fineract has a check that makes it happen on a real Fineract and looks at the result. When the pinned version changes, the checks are run again. There is one way out: an observation that no check can make again, because it would need the business date moved, the reference data changed or a race won, is marked as seen by hand, with the reason (LG6 R46 to R53).
9. **A mistake found in an ADR is put right by an amendment**, in the same change as the spec that found it. An ADR's own text is no longer changed ([../README.md](../README.md), "Status").

## 5. Items

### LG1 Fineract running locally

- The `legacy/` folder and its solution (ADR 0001 point 47): the build files, the first project of the tooling, its test project. How CI builds and tests it (section 7, row 5).
- The compose file: Fineract and its database, each from an official image pinned by digest; the tenant's time zone set to the bank's (ADR 0003 point 11); data volumes; limits on memory; a restart policy that brings both back after a reboot. Fineract's database is PostgreSQL, the only one the official image has a driver for.
- Ports, and whether Fineract speaks HTTPS locally (section 7, row 7). Nothing listens outside the loopback interface.
- The local credentials: Fineract's API user and the password of its database. None enters git (section 7, row 16).
- The commands of the tooling that start Fineract, wait until it is ready, stop it, and remove it with its data.
- The tooling's client for Fineract's API: the credential, the tenant, and the shape of an error. A refusal for a business reason is told from a failure by Fineract's error code, not by the HTTP status.
- Backup and restore of Fineract's database.
- `legacy/README.md`, and a pointer to it in the root `README.md`.

### LG2 Reference data

- The currencies Fineract keeps accounts in: NZD and USD.
- The chart of accounts: the GL accounts the deposit products book to, and no more.
- The deposit products: for ordinary customers in each currency, and the product of the corporate customers' accounts. Each has the decimal places of its currency (ADR 0004 point 3). Their interest settings, and which of them pay interest (section 7, row 10).
- The accounting rule of the products: cash or accrual (section 7, row 9).
- Withholding tax on interest (section 7, row 17).
- How a New Zealand account number is held in Fineract, and which bank and branch numbers the legacy bank uses (section 7, row 11). The tooling has its own code for the number's check digit: it shares none with the bank (ADR 0001 point 48).
- The settings of Fineract that the bank relies on, each named in the spec: the business date switched on, among them.
- Loading is a command of the tooling. Run on a Fineract that already has the reference data, it changes nothing.

### LG3 The generator

- Input: a seed, the first business date, and the size of the bank. Output: the customers, accounts and business of one business date, as a plan that follows from the input alone. The plan is made without Fineract, so it is tested without one.
- Carrying out a plan through Fineract's API, one account at a time: Fineract refuses concurrent writes to one account.
- Safe to repeat. Each thing the generator books carries a reference that follows from the seed, so a run that stopped halfway is run again and books nothing twice.
- The corporate customers and their accounts in NZD and USD, with account numbers that are the same in every rebuild. A consumer is configured with them.
- An ordinary day: accounts opened, deposits, withdrawals, and whatever else the spec counts as ordinary (a hold, an account closed at zero). Money comes into a corporate account as a plain deposit. Payments and clearing are CH's.
- The size of the default bank, and how long a rebuild may take (section 7, row 12).

### LG4 Advancing the business date

- Nothing of Fineract runs at midnight by the system time. The roadmap first asked for the scheduler to be stopped. As seen while the LG4 spec was written, the stop does not last through a restart of Fineract, and a job that is switched off stays off. So the tooling switches every job off and leaves the scheduler running (LG4 R1).
- The first business date set in Fineract, before anything is booked. `book` carries out the plan of the business date Fineract has, and refuses a Fineract that has none (LG3 R22).
- One step, which the spec calls an advance, because a step is the generator's: the end-of-day work of the current business date, then the move of the business date on by one day. The step never moves the date back, or on by more than one day (LG4 R7 and R12).
- Which jobs belong to the step, and what a failed job leaves behind. Decided in LG4: one job, `ACC_RBAL`, which the advance starts and waits for (LG4 R2 and R11); a failure stops the advance, the date has not moved, and the same advance is sent again (LG4 R14).
- What posts interest. As seen while the LG2 spec was written, Fineract's job "Post Interest For Savings" posts nothing for a product with cash accounting and still ends as a success, and for other products it withholds no tax. The command `postInterest` on one account posted the interest and withheld the tax. The products have cash accounting (section 7, row 9), so the advance does not leave interest to the job: on the first day of a month it sends `postInterest` for each active account (LG4 R10).
- What it means that Fineract "has closed a business date". Fineract has no closing for savings accounts, and the glossary's extract waits for one. The step defines it.
- The command of the closing demo, which puts LG1 to LG4 together: remove, start, load the reference data, then for each business date the generator's plan and the step.

### LG5 Control reports

- Counts: customers, accounts by product, currency and state, transactions by kind and business date.
- Sums by currency: deposits, withdrawals, interest posted, tax withheld, balances, interest earned and not yet posted. As seen while the LG5 spec was written, Fineract works the last of these out for an account when money moves on that account, and not when a business date ends: the sum over all accounts is as at no one date. So the report gives what Fineract holds, and says as at which dates (LG5 R13). What makes Fineract work it out for every account on one date is for MG4.
- The trial balance, from Fineract's GL, for each currency. It is read from Fineract's own report `Trial Balance Table`, which needs no job (LG5 R14).
- The report's own check: for each currency, the accounts' balances add up to the GL account for customer deposits. There are three more, each between two figures the report has anyway (LG5 R16).
- All of it is read from Fineract (principle 4), as at a business date that Fineract has closed (LG4). Fineract says most things of an account as they stand now, so the report is made of a Fineract that holds nothing dated after that date, and is refused otherwise (LG5 R4).
- One file in a fixed form, with nothing in it that differs between two builds of the same bank. That is what the closing demo compares. What a control file needs of it is for MG4.

### LG6 Verifying Fineract's behaviour

- Every observation of the informal check that an ADR or a later item relies on, made again by a check (principle 8). The list is in [README.md](README.md), section 4. Such a check is a behaviour check: a live check that writes, and that runs only when a second variable allows it (LG6 R1 and R2). No check moves the business date: a check opens its account dated in the past, which Fineract allows, and asks for the interest (LG6 R6).
- The questions the informal check left: why interest at an exact half was rounded up; whether the transactions of one account always become visible in the order of their ids; whether a transfer between accounts can carry an external id; how withholding tax is rounded. As seen while the LG6 spec was written: interest and tax are both rounded half to even, and "rounded up" was not seen again (LG6 R15 and R16); no transaction was seen out of the order of its id, which is not proof (LG6 R52); a transfer keeps no external id (LG6 R50).
- What it did not try: a repeat of a request whose first try is still running; what the "in multiples of" setting does to interest. As seen: the repeat gets the first try's answer (LG6 R31), and the setting changed nothing (LG6 R17).
- What was seen while the LG2 spec was written, and is listed there under "What this spec takes from Fineract as seen": that accrual accounting leaves each day's rounding in the GL; what the job "Post Interest For Savings" does and does not do; that withholding tax is rounded half to even; what Fineract does not enforce of a product, a GL account and a tax group; that a transfer between accounts is refused until a GL account is named for it; and how an account is found by its external id.
- What was seen while the LG3 spec was written, and is listed there under "What this spec takes from Fineract as seen": that Fineract closes an account without posting the interest it has earned, and posts none afterwards; that an `Idempotency-Key` remembers a refusal; that a hold and its release are transactions with external ids of their own and no journal entry; that a deposit and a withdrawal need a payment type; and what a withdrawal books under cash accounting.
- What was seen while the LG5 spec was written, and is listed there under "What this spec takes from Fineract as seen": that Fineract's report `Trial Balance Table` and the running balances of the journal entries agree; when Fineract works out the interest an account has earned and not yet been posted; that `postInterest` gives an account on a savings product that has earned nothing a transaction with the amount zero; and that `offset` counts pages in the search of an account's transactions. What LG5 did not try, because it writes: the command `calculateInterest`.
- The things that looked like defects: the `reverse` command, the rounding at an exact half, and the job "Post Interest For Savings" under cash accounting. How far LG6 goes in explaining them is section 7, row 14. As seen: `reverse` fails with the status `500` when an interest posting lies after the transaction, and otherwise leaves a transaction that the search does not list; the wrong balance of the informal check was not seen again (LG6 R39 and R53). The rounding is no defect (LG6 R15). The job posts nothing and ends as a success (LG6 R22).
- What nobody had asked, and was seen while the LG6 spec was written: Fineract works out interest on a balance from which the tax withheld was never taken off (LG6 R18); an undone transaction keeps its external id (LG6 R26); an `Idempotency-Key` is kept with the kind of request and not with the account (LG6 R29); undoing an interest posting leaves its tax, and undoing a hold leaves the money on hold (LG6 R37 and R38); and after a back-dated journal entry the entry with the highest id no longer carries the last balance of its GL account (LG6 R43).
- The rules for anyone who writes to Fineract, as far as the observations give them: what the generator, the Fineract adapter and MG6 must do and must never do. That the tooling undoes and never reverses is the first. There are twelve, for readers as well as writers (LG6 R54 to R65).
- The amendments to ADR 0003, ADR 0004 and ADR 0005: what was "seen in an informal check" becomes verified, or is corrected.

## 6. Not doing

| Left out | Where it goes |
|---|---|
| Dirty data of either kind ([../overview.md](../overview.md), section 4.6) | MG6. |
| Undone and back-dated transactions in the baseline | MG6 chooses. LG6 makes its own, outside the baseline. |
| The Fineract adapter, and any change under `src/` or `tests/` | CH2. |
| Canned responses for the Fineract adapter's tests | CH2. Nothing under `tests/` may refer to `legacy/`. |
| The bank's hosts reaching Fineract: the base URL, the credential, the business date in a health check | CH2 (ADR 0001 point 43, ADR 0003 point 41). |
| Payments into and out of the corporate accounts | CH4 and CH5. Here a corporate account takes plain deposits and withdrawals. |
| The extract, and the form of control totals in a control file | MG4. |
| A comparison of Fineract's interest and tax with the new core's | MG8. LG6 only says what Fineract does. |
| Loans, fixed and recurring deposits, shares, and every part of Fineract that is not a savings account, its customer or its GL | Not planned. The bank is deposit side only ([../overview.md](../overview.md), section 3). |
| Fineract on the VPS | Never. The tunnel to the local Fineract is CX1. |
| A second set of legacy data | CX4. The generator is built so that another seed gives another bank. |
| A newer Fineract | When something needs it. The digest changes, and the checks of LG6 are run again. |

## 7. Decisions and questions

| # | Topic | State |
|---|---|---|
| 1 | **No new ADR is written before LG.** The roadmap is written first. An ADR is written only if a rule turns up that CH or MG must keep and that fits no LG spec. | Decided 2026-12-19. |
| 2 | **Where the results of LG6 are kept** ([README.md](README.md), section 7, question 4). In the LG6 spec: one rule for each observation, in the words "Fineract does …", with the check that proves it in the test list. If a check shows a rule to be wrong, the spec is corrected in the same change, as for any spec. The three ADRs are amended to point to the rules. A CH or MG spec cites the rule (`LG6 R4`) and does not repeat it: a fact written twice drifts. | Decided 2026-12-19. Decided in LG6 for the details: the rules R9 to R45 each have a check, and the rules R46 to R53 were seen by hand and say why they have none. |
| 3 | **What "the same bank" means.** For the same seed, the same configuration and the same pinned images: the same control report, figure for figure, and the same account number for every account. Not promised: Fineract's own ids, which a retried request can use up, and any timestamp Fineract sets from the system time. | Decided 2026-12-19. LG3 and LG5 fix the details. Decided for the generator in LG3: the text of every plan is the same, and a test holds its hash (LG3 R19). Decided for the report in LG5: its text is the same, byte for byte, and two of its lines stand for the customer numbers and the account numbers, each as a count and a SHA-256 (LG5 R18 and R19). |
| 4 | **Baseline and live backend.** Fineract is the source of the migration and also the channel layer's first backend, so its data will be written to by more than the generator. Principle 2 is the answer: the baseline is what can be rebuilt, and everything after it is thrown away by a rebuild. | Decided 2026-12-19. |
| 5 | **Tests of the legacy tooling, and CI.** Three layers. Logic alone (the plan, the report's arithmetic, the account number). The client and the commands against canned responses in the wire shape Fineract documents. Checks against a real Fineract, switched on by an environment variable that names its base URL, as `MYBANK_TEST_SQLSERVER` does for the test server; without the variable they are skipped and say so. The first two run in CI, in the `build-and-test` job, so that the check `master` requires covers them. The third never runs in CI. SK1 R11 changes with LG1. | Decided 2026-12-19. LG1 R4 and R5 fix the details: the variable is `MYBANK_LEGACY_TEST_FINERACT`, and CI runs `dotnet test` in `legacy/` as one more step of the job. |
| 6 | **What starts Fineract locally** (ADR 0001 point 43). The compose file under `legacy/`, through a command of the tooling. Not the AppHost: no file outside `legacy/` may name a path into it (SK1 R9), and deleting `legacy/` after cutover must leave the AppHost as it is. | Decided 2026-12-19. LG1 R11 and R22 fix the details. |
| 7 | **Ports and HTTPS.** SK3 R19 says that what this repository starts on a developer's machine listens in the range `14400` to `14499`, on the loopback interface, over plain HTTP. Fineract's image serves HTTPS with a certificate it signs itself. The official image takes both the switch and the port from its environment, and was seen to serve plain HTTP with them. So HTTPS is switched off, Fineract's API listens at `14480`, and SK3 R19 gets no exception. | Decided in the LG1 spec: LG1 R8 and R9. |
| 8 | **How the tooling reaches Fineract.** ADR 0001 point 48 allows Fineract's API or its database. In LG it is the API alone. A control report may read the database only for a figure that the API cannot give, and the spec names the figure. | Decided 2026-12-19. Decided in LG5: no figure needs the database (LG5 R1). |
| 9 | **Cash or accrual accounting for the deposit products.** Under cash accounting Fineract's GL sees interest only when it is posted, and interest earned and not yet posted is a figure Fineract works out, outside its books. Under accrual accounting it is in the GL every day, as it will be in the new core, and the two trial balances can be compared in the migration. The informal check did not try accrual accounting. Suggestion: LG2 tries accrual first and falls back to cash if Fineract 1.16.1 does not carry it cleanly. | Decided in LG2: cash (LG2 R9). Accrual accounting was tried: Fineract rounds each day's accrual to the product's decimal places, and the interest posting does not clear what the rounding left, so the GL drifts for good. |
| 10 | **Interest on the corporate customers' product.** It pays none in the legacy bank. With withholding tax Fineract books interest and tax as two transactions, which a first consumer may not understand ([README.md](README.md), section 7, question 5). That question stays open for PE; this row only keeps LG and CH clear of it. | Decided 2026-12-19. |
| 11 | **The New Zealand account number in Fineract.** Whether it is Fineract's own account number or an external id of the account, and which bank and branch numbers the legacy bank uses. The numbers must not belong to a real bank. CL2 uses the same ones, because a migrated account keeps its number. | Decided in LG2: the external id of the account, the bank number `99` and one branch, `0001` (LG2 R20 to R25). |
| 12 | **The size of the bank and the length of a rebuild.** Fineract's API sets the speed. Suggestion: a default bank that rebuilds in about ten minutes and covers five to six weeks of business dates, so that it crosses a month end; a larger one by configuration, for MG. | Decided in LG3 for the size: 100 ordinary customers and three corporate ones, and 44 steps on average on a later business date (LG3 R2, R6 and R32). Booking was seen to take about two minutes for the first business date and 8 to 12 seconds for a later one, so six weeks of business dates take about ten minutes, and a whole rebuild more than the suggestion's ten (LG3 R32). Decided in LG4 for the stretch: 35 business dates, from 2026-11-01 to 2026-12-05, and a rebuild of about a quarter of an hour (LG4 R17 and R21). The limit of LG3 R32 counts by the step from then on, at 0.7 seconds. |
| 13 | **The first business date of the legacy bank.** A fixed date in configuration, in the past. Nothing ties Fineract's business date to the real calendar until a consumer is connected ([../README.md](../README.md), "Working with outside systems", rule 6). | Decided in LG3: 2026-11-01, written with the default bank, in code, because the generator is the first code that needs the date (LG3 R2). LG4 sets Fineract's business date to it, and keeps the date (LG4 R5). |
| 14 | **How far LG6 goes with behaviour it cannot explain.** Fineract's source may be read; reading is not forking. LG6 need not explain a defect in order to close. It must say what was seen, on which version, and which rule keeps the bank safe from it: the tooling never reverses; a rounding difference is an allowed difference for MG8 to list. | Decided 2026-12-19. LG6 explains none from Fineract's source, which was not read, and gives the rules that keep the bank safe (LG6 R54 to R65). |
| 15 | **Where the checks of LG6 write.** On accounts each check opens for itself, never on the generator's. After a run of the checks the bank is not the baseline (principle 2). | Decided 2026-12-19. Decided in LG6 for the details: external ids that begin with `CHK-`, two products for checks, two jobs that a check starts, and a second variable without which no check writes (LG6 R2, R4 and R5). |
| 16 | **Local credentials of Fineract.** The official image starts with a user and a password that everyone knows. The tooling makes two passwords at random on the first start, for Fineract's database and for its API user, and keeps them in a file outside the repository, as the AppHost does for the bank's database (SK3 R18). It replaces the password of every user the image brings: there are three, and two of them may do everything. | Decided in the LG1 spec: LG1 R12 to R14 and R25. |
| 17 | **Withholding tax in the legacy bank.** Suggestion: the interest-bearing products of ordinary customers withhold tax at one rate, so that LG6 can say how Fineract rounds it and MG8 has something to compare with RWT. | Decided in LG2: 17.5% on the two savings products (LG2 R6). |
| 18 | **Which Fineract.** 1.16.1, the version the informal check was made on, pinned by digest: the tag was seen to be pushed again after its release. | Decided 2026-12-19. LG1 R6 fixes the digests of both images. |
| 19 | **What the review of 2026-12-21 left.** A review of LG1 to LG6 against the code found two faults, now mended (a second `book` re-sent steps on dates whose date before ended on an account with business on the date, LG3 R23; and a verb stopped by an exception the tooling does not foresee did not exit with `1`, LG1 R19), and differences between the specs and the code, now put right. These are left. (a) Behaviour checks that assert less than their rule, each to be made whole the next time the checks are run against a Fineract: a key on a `GET` has no check at all (LG6 R28); R22 does not look at the job's error message; R32 does not look at the value 30; R12 does not look at the customer's `submittedOnDate`; R21 looks at `lastInterestCalculationDate` after `postInterest` only, not after a deposit or a withdrawal; R40 does not look that the hold is a debit. (b) `restore` takes a manifest that names a dump twice, where LG1 R31 asks for exactly the two databases: a fix to the code, test-first. (c) ADR 0005's amendment of 2026-12-20 bounds the Fineract adapter by LG6 R54 to R64, and LG6 says R54 to R65 hold for it. R65 is for MG8, so the two agree in substance; an amendment is not rewritten, and CH2 reads LG6. (d) The times of LG4 R21 and of `legacy/README.md` were measured on different runs, over 30, 31 and 34 business dates; they are left as measured. (e) The closing demo (section 3) was shown on 2026-12-21, and LG closed. | (a) and (b) were done on 2026-12-22, before the CH9 spec was accepted (CH roadmap, section 7, row 5): every check named in (a) now asserts its rule, R28 says what its new check saw of a key on a `GET`, and `restore` refuses a manifest that names a database twice. (c) is with the CH9 and CH4 specs, which cite the rules themselves. (e) is done. |

## 8. Order and tracking

LG1, LG2, LG3, LG4, then LG5 and LG6. Each of the first four needs the one before it. LG5 and LG6 need LG4 and not each other; LG5 is placed first because the closing demo compares two builds by its report.

LG6 is built last, but it is not the first time a behaviour is looked at. A spec that relies on something the informal check saw says so, and names it for LG6 to verify.

A spec is written when the item before it is close to landed. The LG1 spec is written first.

| Item | Spec | State |
|---|---|---|
| LG1 Fineract running locally | [lg1-fineract-running-locally.md](../features/lg1-fineract-running-locally.md), `accepted` | Landed |
| LG2 Reference data | [lg2-reference-data.md](../features/lg2-reference-data.md), `accepted` | Landed |
| LG3 The generator | [lg3-the-generator.md](../features/lg3-the-generator.md), `accepted` | Landed |
| LG4 Advancing the business date | [lg4-advancing-the-business-date.md](../features/lg4-advancing-the-business-date.md), `accepted` | Landed |
| LG5 Control reports | [lg5-control-reports.md](../features/lg5-control-reports.md), `accepted` | Landed |
| LG6 Verifying Fineract's behaviour | [lg6-verifying-fineracts-behaviour.md](../features/lg6-verifying-fineracts-behaviour.md), `accepted` | Landed |

States: not started, spec draft, spec accepted, landed.

LG closed on 2026-12-21, when its closing demo had been shown.

## 9. Documents each item will change

A change to an `accepted` ADR is an amendment (principle 9).

| Item | Document | Change |
|---|---|---|
| LG1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md) | Point 43: what starts Fineract locally. Point 47, if the layout of the `legacy/` solution needs more than it says. |
| LG1 | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | Context: where the backup of Fineract's database is decided. |
| LG1 | [../features/sk1-solution-and-reference-checks.md](../features/sk1-solution-and-reference-checks.md) | R11: CI also builds and tests the legacy tooling. |
| LG1 | [../features/sk3-hosts-and-the-local-run.md](../features/sk3-hosts-and-the-local-run.md) | R19: Fineract's port in the table, and an exception if Fineract keeps HTTPS (section 7, row 7). |
| LG1 | [../overview.md](../overview.md) | Section 4.8: the memory Fineract was measured to use. Section 4.7: Fineract's database is backed up by a command; a schedule comes with the item that first needs one. |
| LG1 | Root `README.md` | A pointer to `legacy/README.md`; the port. |
| LG1 | [../glossary.md](../glossary.md) | With the spec: the term "live check". |
| LG2 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md) | "What is left open": the decimal places of the legacy bank's products, as built. |
| LG2 | [../features/lg1-fineract-running-locally.md](../features/lg1-fineract-running-locally.md) | R19 and R33: the verb `load`. |
| LG2 | [../glossary.md](../glossary.md) | With the spec: the term "reference data". |
| LG3 | [../features/lg1-fineract-running-locally.md](../features/lg1-fineract-running-locally.md) | R19 and R33: the verbs `plan` and `book`. |
| LG3 | [../glossary.md](../glossary.md) | With the spec: the terms "customer number" and "generator reference". |
| LG4 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md) | Point 18 says Fineract's business date is moved by Fineract's own jobs. The tooling moves it through the API, so the point is amended, when the LG4 spec is accepted. "What is left open": how Fineract keeps and moves its business date, as LG4 saw it, when LG4 lands. |
| LG4 | [../glossary.md](../glossary.md) | With the spec: the term "advance". Extract: what "closed a business date" means for Fineract. |
| LG4 | [../features/lg1-fineract-running-locally.md](../features/lg1-fineract-running-locally.md) | R19 and R33: the verbs `open`, `advance` and `rebuild`. What it says of Fineract's scheduler. |
| LG4 | [../features/lg3-the-generator.md](../features/lg3-the-generator.md) | R32: the limit on the time of a later business date, which the busier dates pass as the bank is built. The limit counts by the step, when the LG4 spec is accepted. |
| LG5 | [../glossary.md](../glossary.md) | With the spec: the row of "Control report". |
| LG5 | [../features/lg1-fineract-running-locally.md](../features/lg1-fineract-running-locally.md) | R19 and R33: the verb `report`. |
| LG5 | [../features/lg4-advancing-the-business-date.md](../features/lg4-advancing-the-business-date.md) | The table under R2: the job `TBL_UDET` is never started. R10: what `postInterest` gives an account that has earned nothing. Both with the acceptance of the LG5 spec. |
| LG6 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md) | "What is left open": each observation of the informal check is verified or corrected, and points to its rule in the LG6 spec. |
| LG6 | [../overview.md](../overview.md) | Section 4.5: what Fineract does with an undone and a back-dated transaction, as verified. |
| LG6 | [../glossary.md](../glossary.md) | With the spec: the term "behaviour check". |
| LG6 | [../features/lg1-fineract-running-locally.md](../features/lg1-fineract-running-locally.md) | R4: the live checks of LG6 write, and run only with a second variable. R33: `legacy/README.md` says how to run them. |
| LG6 | [../features/lg5-control-reports.md](../features/lg5-control-reports.md) | "What these rules do not see": what LG6 saw of `calculateInterest`, and of a reversed and of a back-dated transaction. With the acceptance of the LG6 spec. |
| LG6 | [../features/lg2-reference-data.md](../features/lg2-reference-data.md), [../features/lg4-advancing-the-business-date.md](../features/lg4-advancing-the-business-date.md) | "What these rules do not see": where LG6 answers what they left to it. With the acceptance of the LG6 spec. |
| LG6 | [README.md](README.md) | Section 4, the list under LG6. Section 7, question 4. |
| Each item | [../README.md](../README.md), this file | "Current work", and the table of section 8, when a spec is accepted and when it lands. |
| Each item | [../glossary.md](../glossary.md) | Any term a spec needs and the glossary lacks. |
| Closing | [../README.md](../README.md), [README.md](README.md), this file, the root `README.md` | LG is closed; CH is next. In this file, the first line of the text says when LG closed. In [README.md](README.md), section 4, the line under LG says so too. In the root `README.md`, the status line. |
