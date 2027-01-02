---
title: "MG1: The new core as the second backend"
status: accepted
language: en
created: 2026-12-30
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/operator-routes.md
  - docs/roadmaps/mg-migration.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/adr/0009-accrual-interest-payment-and-withholding-tax.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/consumers/mywealth.md
  - docs/guides/local-run.md
  - docs/guides/host-configuration.md
  - docs/guides/using-the-bank.md
  - docs/guides/build-and-test.md
  - docs/features/sk1-solution-and-reference-checks.md
  - docs/features/sk3-hosts-and-the-local-run.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
  - docs/features/co2-the-change-of-backend.md
---

# MG1: The new core as the second backend

The first item of the [MG roadmap](../roadmaps/mg-migration.md). It relies on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md), [CH4](ch4-payment-instructions.md), [CH8](ch8-the-end-of-day-statement-as-camt-053.md) and [CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) for the backend port and for what every adapter keeps, on [CL7](cl7-postings-to-an-account.md) and [CL5](cl5-holds-account-freezes-and-account-states.md) for the postings to an account and their refusals, on [CL1](cl1-business-date-and-clock.md) for the business date, on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) for what the ledger gives a backend, and on [CH9](ch9-the-fineract-adapter-reading.md) as the pattern of an adapter's spec.

## Summary

MG1 puts the new core behind the backend port. Until now the new core had two callers, an operator and EOD, and the bank's only backend was Fineract. With MG1 a bank can run on the new core from an empty database: the channel layer reads its accounts' postings as activity, and the payments module books through it. MG1 migrates nothing. The legacy bank's accounts are still in Fineract.

It adds:

- the project `Backends.NewCore`, the new-core adapter: the three interfaces of the backend port, implemented by calls to the public interface of `Core.Accounts` and `Core.Ledger`, in the same process;
- the reading side: an account's posting lines as activity, in the order of their line numbers, with the kept balance of the same picture; a reversal as an undoing; a posting of interest and one of tax as movements of their kinds; and the new core's business date;
- the booking side: a credit or a debit of `Core.Accounts` under the booking reference, against the settlement account of the currency, with the refusals of the new core given in the five words of the port;
- in `Core.Ledger`, one thing more on the read of an account's lines: the place of a line in its posting;
- the second value of `Backend:Name`, `newcore`, and the setting that names the settlement accounts, in both hosts;
- the AppHost's argument `--newcore`, which starts a local bank on the new core;
- in `Contract.Tests`, the second implementation of the test backend, so that the contract tests run against both backends, and what changes in the tests where the two backends cannot be put into the same state.

When MG1 has landed, the repository has these new projects:

```
src/
  Backends.NewCore/MyBank.Backends.NewCore.csproj
tests/
  Backends.NewCore.Tests/MyBank.Backends.NewCore.Tests.csproj
```

MG1 adds no table, no schema script, no route and no health check. It changes nothing of the backend port: no interface, no type and no duty (R2). It makes no contract change, and the contract keeps its version. It changes nothing under `legacy/` and nothing of `Backends.Fineract`.

It leaves these to later items:

- taking on a customer or an account, the opening posting and its posting kind: MG3. What the adapter gives for an opening posting is said here (R11), and [MG3](mg3-the-load-path-in-the-new-core.md) built it with the kind;
- the channel store and the payments module's store under another backend than the one that they were filled from, and the intake position in the new one: [CO2](co2-the-change-of-backend.md) built it, as a carry-over;
- a settlement window at a time of day, and a calendar of working days: CO1 (R27). The user decided it with this spec, on 2026-12-30 (MG roadmap, section 7, row 10);
- the new core on the VPS, on the real calendar, with a connected consumer: CO;
- routing by account, with two backends in one bank: CX2. A bank of MG1 has one backend at a time, as a whole (ADR 0001 point 28).

### The choices the roadmap left

The MG roadmap left these to this spec (section 7, rows 6 to 10).

| Choice | Decided | Rule |
|---|---|---|
| What the activity of an account is | Its posting lines, in the order of their line numbers. Nothing else of the new core is activity. | R9, R13 |
| What a line becomes | A movement, by the posting kind and the side of the line; or an undoing, when its posting is a reversal. A kind that the adapter does not know is an unreadable item. | R10 to R12, R14 |
| The source reference | The name `newcore`, and the posting id with the place of the line in its posting: `8812.2`. An undoing names the line at the same place of the posting that its own posting reverses. | R11, R12 |
| A back-dated posting | An item at the end, like any other, with its booking date and its earlier value date. | R11 |
| An opening posting | A movement of the kind `ordinary`. The posting kind and the row came with MG3. | R11 |
| What the intake position is | The number of its form and a line number: `1:57`. | R15 |
| One picture of activity and balance | One read of `Core.Accounts`, which is one picture already (CL7 R19). The adapter adds nothing. | R16, R17 |
| The business date and its state on the read of the lines | Neither. The adapter asks for the business date by the ledger's own read, and no duty of the port needs the two in one picture. The port gives no state. | R20, R21 |
| What "unreachable" means for a core in the same process | The core's store failed: the call ended with an exception of the database. A core with no business date is unreachable for the business date alone. | R19, R20 |
| What a booking is | A credit or a debit of `Core.Accounts`, with the booking reference as its posting reference, unchanged. | R22, R24 |
| The GL account on the other side | The settlement account of the amount's currency, which the adapter is told by configuration. | R5, R22 |
| The refusals | `unknownAccount`, `currencyDiffers`, `accountClosed`, `accountBlocked` and `insufficientFunds`. An account freeze and a dormant account are both `accountBlocked`. | R23 |
| A core that is closing its date | "Try again later", as for a lock that was not granted. | R25 |
| A settlement window | The adapter is asked for the credits of what arrived, and books nothing else. | R27 |
| A settlement window at a time of day | Not in MG. The user decided it on 2026-12-30. | R27 |
| Whether the port changes | It does not. | R2 |
| Whether the outward contract changes | It does not. | R2 |
| The backend's name, and the local bank | `newcore`, and the AppHost's argument `--newcore`. | R4, R37 |
| The second test backend | It sets its bank up through operator routes of the core, and runs it in fast-forward. | R28, R29 |
| The hooks of the new core | Two: a balance that differs, and a date that stays closing. A backend out of reach and an answer that is lost are states of a backend in another process, and the new core has no hook for them. | R30 to R32 |

### What was found while this spec was written

The code was read on 2026-12-30, at the commit that accepted ADR 0010.

- **The port fits the new core as it is.** Each duty of CH2 R26, CH4 R33 and CH8 R18 is something that the ledger already keeps, as ADR 0008 set out to make it (its Consequences). The table under R18 says how. Nothing was found that the new core cannot give in the port's words, and nothing that it gives and the port cannot carry.
- **The adapter does not need the business date in the picture of the lines.** PE3 R23 and the amendment of ADR 0003 of 2026-12-25 expected that it would. Intake asks for the business date before it reads, once for a tick (CH8 R12), and ends only the dates before the one it was given (CH8 R14). The new core books a posting on its business date, and EOD books on the date that it is closing and on no other (ADR 0003 point 22; PE3 R23). So once the core has given the date `B`, nothing is ever booked on a date before `B`, whatever the state of `B` and however long ago it was asked. The duty of CH8 R18 holds with two reads. R20 says so, and this spec amends PE3 R23 and ADR 0003.
- **A reversal names a posting, and a line has no id of its own.** The read of an account's lines gives the posting id of each line, and for a line of a reversal the id of the posting that is reversed (CL7 R7). An undoing has to name one movement of the same account (CH2 R21). No use case of the new core makes a posting that names one account in two lines, and no key of the database forbids one. With the place of a line in its posting, which the table of the lines has (CL3), a line has an id that needs no such belief, and a reversal's line names its movement without a second read: a reversal has the lines of its posting in the same order (ADR 0008 point 21). The read gets the place (R9).
- **No two callers meet on a posting reference.** A booking reference begins with `MB-` (CH4 R16), an operator's reference with `OP-` (CL3 R25), and the references of interest with `INT-` (PE2 R17). So a posting whose reference has the form of a booking reference was asked for through the port (ADR 0008 point 15).
- **The core's read gives 100 lines, and a page of the port has room for 200.** A page of this adapter has at most 100 items. The port allows a smaller page (CH2 R18).
- **`bank-worker` does not compose the postings to an account.** Until now only an operator posts to an account, through `bank-api`. Completion and clearing book in `bank-worker`, so it composes them too (R6).
- **The new core has no account freeze for credits alone.** A freeze blocks `debits` or `allActivity` (CL5). The test backend of Fineract can block credits alone (CH10 R9).
- **An account of the new core is closed only when it holds nothing** (CL5 R16), and an interest payment or a tax is made by the core alone, with an amount that the core works out (PE2 R25; PE4). Three contract tests close an account that holds money, and three ask the backend for an interest of 1.23 and a tax of 0.35. R32 says what becomes of each.
- **The hosts of a bank under test are processes of their own** (CH3 R29). The test backend of Fineract holds a stand-in in the test's process, and changes it there. The new core is inside both hosts and in the bank's database: a test reaches it through an operator route, or through the database, and through nothing else. ADR 0006 point 67 asks for "a test hook of each backend", and names a backend that cannot be reached and a core that is closing its day as two examples. R30 reads it so: each backend has the hooks of the states that it can be in.
- **An account of the new core has no day before the one on which it was opened, and no day after the business date** (CL4 R3 and R9). Four contract tests give a movement an earlier value date on an account that they have just opened, and one of them gives another a value date of the next day. Fineract's stand-in takes both.
- **The new core lets no debit take an account below zero** (CL7 R14). One contract test debits 1.00 more than its account holds, to see a statement that closes below zero. A reversal can leave an account there (CL7 R16).
- **While `bank-api` is stopped, nothing can be asked of the new core.** One contract test books a movement while both hosts are stopped. R32 says what becomes of these too.
- **An exception of the database does not always arrive as one.** EF Core gives an error that it takes for a passing one, such as a server that cannot be reached, as the cause of an `InvalidOperationException`. So the words below look at the cause too.
- **A lock that is not granted in 5 seconds is "try again later"** (ADR 0002 point 42), and a step of EOD that is told so is taken up again at the next tick (PE3 R14). The hook that keeps a date closing is built on that (R31).

## Rules

The words of CH2 hold here: activity, an item, a movement, an undoing, an unreadable item, a page, the last page, a run, a tick, a problem, the projects above the hosts. The words of CL7 hold for the new core: a line, a line number, the kept balance, an account posting. Words added below.

- **The adapter** is the new-core adapter: the code of `Backends.NewCore`.
- A **call** is one call of an operation of the port.
- The **place** of a line is its number among the lines of its posting, counted from 1 (CL3).
- **The core's store failed** when a call of the core's public interface ends with an exception of the database: a `DbException` or a `TimeoutException`, or an exception that one of these is the cause of. The type that a reason names is that of the exception of the database. A call that its caller has cancelled is no failed store, whatever it ends with.
- A **state** of a backend is something that a contract test can ask its test backend for (R30).

### The project, the port and the core

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The project.** `Backends.NewCore` is `src/Backends.NewCore/MyBank.Backends.NewCore.csproj`. It references `Backends.Port`, `Core.Accounts`, `Core.Ledger` and `Primitives`, and no other project: not `Platform`, not `Core.Products`, not `Core.Interest`, not `Core.Eod`. It declares no package and does not use the ASP.NET Core framework. It keeps no table and no file, opens no connection to the database, and names no table: whatever it knows of the new core it asks the public interface of the two core projects, at every call. It remembers nothing from one call to the next. What it has to say to a person it hands to a function that the host gives it, which writes to the host's log at level `Error`. Its public types are the two of "Domain types". Its test project is `tests/Backends.NewCore.Tests`. | ADR 0001 points 5, 20 and 32; MG roadmap, section 7, row 5 | Architecture test (SK1 R7 and R9); review |
| R2 | **The port and the contract do not change.** MG1 changes no interface, no type and no duty of the backend port: CH2 R16 to R26, CH4 R30 to R34, CH8 R18 and CH10 R5 and R6 stand as they are. So `Backends.Fineract`, the Fineract stand-in and the canned backend are not touched. MG1 changes no route and no wire shape of the outward contract, and nothing under `docs/contracts/`: the contract keeps its version. The entry kinds `interest` and `tax` have been in the contract since CH3 R5. | MG roadmap, principle 12 and section 7, row 8; ADR 0001, "What is left open" | Review; contract tests |
| R3 | **The new core does not know the adapter.** No `Core.*` project references `Backends.NewCore` or `Backends.Port`, and nothing in one names a backend, a booking reference, activity or an intake position. MG1 changes one thing in the new core: the read of an account's lines gives the place of each line (R9). It adds no table, no column, no script, no use case and no operator route there. | ADR 0001 point 7; ADR 0008, Consequences; MG roadmap, principle 3 | Architecture test (SK1 R7); review |

### Configuration and composing

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R4 | **Which backend.** `Backend:Name` has a second value, `newcore`. With it a host composes the new-core adapter, and it is the name that the adapter gives in every source reference (CH2 R19). `fineract` and no value are as CH9 R1 has them, and any other value is a problem that names `Backend__Name` and lists both names. Both hosts of one bank are given the same value. This adds to CH9 R1. | ADR 0001 points 24 and 28; CH9 R1 | Tests |
| R5 | **The settlement accounts.** `NewCore:SettlementAccounts:<currency>` names the settlement account of a currency, by its GL account number: `NewCore__SettlementAccounts__NZD=1010-NZD`. The currency is the code of one of the currencies of CH2 R1, in capital letters, and the value is a GL account number in its form (CL3 R8). When the backend is `newcore`, a key that is no such currency and a value that is no such number are each a problem that names the variable, and so is a configuration that names no settlement account at all. With a problem the host does not start: it logs each, connects to nothing and exits with `2` (SK3 R13). When the backend is not `newcore`, the settings are not read. No host asks the chart whether the GL account exists: an operator makes the chart after the hosts have started (R7), and a booking finds what is wrong (R24). Nothing in the chart says which GL account is a settlement account (CL7 R15), so the setting is the one place that does, and both hosts are given the same. | ADR 0008 point 43; CL7 R15; MG roadmap, section 7, row 7; SK3 R11 and R13 | Tests |
| R6 | **Composing.** `BankApi` and `BankWorker` reference `Backends.NewCore`, which is a change to SK3 R10. A host whose backend is `newcore` makes one adapter when it composes, from the settings of R5 and from the public interface of the core that it has composed already, and logs one entry of level `Information` with the backend's name and the settlement accounts. It gives the adapter to everything that it gave the Fineract adapter to: in `bank-worker` to intake, to the backend watch, to completion and to clearing, and in `bank-api` to the backend watch and to the taking of an instruction (CH9 R4; CH4 R47; CH5 R33). `bank-worker` composes the postings to an account, which only `bank-api` composed until now. A host composes one backend or none, never two. No host calls the adapter itself. | ADR 0001 points 24, 28 and 32; CH9 R4 | Tests; architecture test (SK1 R7) |
| R7 | **What a bank on the new core needs before it is used.** A first business date, the ledger currencies, a chart with the settlement accounts that R5 names, products, and customers with accounts. An operator makes each, by the operator routes that exist (CL1, CL3, PE1, CL2), after the hosts have started. None is a condition for a host to start, and a host asks nothing of the core before it listens. Until they are there the bank answers as R19, R20 and R24 say: an account that the core does not have is an unknown account, and a core with no business date gives none. | ADR 0003 point 24; ADR 0001 point 32; MG roadmap, section 7, row 9 | Tests |

### The account

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **From the port's account number to the core's.** The adapter gives the text of the port's account number to the account number rule that the core is composed with (CL2 R9), and uses the account number that the rule reads. It knows no part of an account number itself. A text that the rule does not read is the number of no account of this bank: a read of activity answers **unknown account**, and a booking is refused with `unknownAccount`, and the core is asked nothing more. An account in any state is an account: one that is closed has its lines and a balance of zero. | CH2 R17; CL2 R9 and R10; ADR 0001 point 31 | Tests |

### Activity

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **Where activity is read.** An account's activity is its posting lines, as the read of `Core.Accounts` gives them: the lines after a line number, 100 at most, in the order of their line numbers, with the balance row of the same picture (CL7 R19). A call makes one such read. The ledger's read of the lines (CL7 R7) gives one thing more for each line: its place. It is in the table already (CL3), and the read of `Core.Accounts` passes it on. The operator route that reads the lines of an account does not change its wire shape. This adds to CL7 R7 and R19. | ADR 0008 points 12, 21 and 41; ADR 0005 points 18 and 28; MG roadmap, section 7, row 6 | Tests |
| R10 | **What a line becomes** is decided by two things that its posting says: whether it is a reversal, and its posting kind. The table "A line becomes" below gives the cases. A line of a reversal is an undoing, whatever the kind. Any other line is a movement, of the kind that the table gives, or an unreadable item. The side of the line gives the direction: a credit of the account is money that came in, and a debit is money that left (ADR 0008 point 4). The adapter never looks at another line to decide. | ADR 0008 points 10, 21 and 24; CH2 R19 to R22 | Tests |
| R11 | **A movement.** Its source reference is the name `newcore` and, as the id, the posting id and the place of the line, both as decimal numbers with a point between them: `8812.2`. Its amount is the line's. Its booking date and its value date are those of the posting: the booking date is the business date on which the core recorded it, and for a back-dated posting the value date is the earlier day that its caller gave (ADR 0008 points 28 to 32). A back-dated posting is an item at the end of the activity like any other, and nothing before it changes. The movement carries a booking reference when the posting reference has the form of one, `MB-` and 32 hexadecimal digits in lower case (CH4 R16), and otherwise none: only a booking of R22 has such a reference. It carries nothing of the posting's narrative, and not who asked for it. **An opening posting** ([MG3](mg3-the-load-path-in-the-new-core.md) R16) becomes a movement of the kind `ordinary`, in the direction of its side, with no booking reference: its posting reference begins with `OPN-`. MG3 added the row to the table with the posting kind (MG3 R28). A feed that starts on an account that was taken on then begins with that movement, and agrees with its backend (CH2 R27). | CH2 R19 and R20; CH4 R34; ADR 0003 point 17; ADR 0008 point 15; ADR 0010 points 19 and 20; MG roadmap, section 7, row 6 | Tests |
| R12 | **An undoing.** Its own source reference is made as R11 says, from its own posting id and place. It undoes the movement whose id is the id of the posting that its posting reverses, with the same place: a reversal has the lines of that posting, line for line and in the same order (ADR 0008 point 21). Its booking date is the business date of the reversal, and its value date is the reversal's, which is the value date of the posting that it reverses (ADR 0008 point 24). Its amount and its side are not passed on: intake takes the movement's, turned round (CH2 R37). A posting is reversed at most once, a reversal is never reversed, and the id of a reversal is above the id of what it reverses, each by a key or a check of the database (CL3). So an undoing names a movement, one movement is undone at most once, and the undoing comes after it. | CH2 R21; ADR 0005 points 22 and 23; ADR 0008 points 21 to 24 | Tests |
| R13 | **What is not activity.** Whatever has no posting line that names the account: a hold and its release, an account freeze, a change of state, an accrual, an interest adjustment and an interest write-off (CL5; PE2 R14; PE6). Accrued interest is not money on the account, and is in no balance that the adapter gives (ADR 0009 point 12). So the adapter leaves nothing out by its kind: every line of the account becomes an item. | CH2 R26; ADR 0005 point 27; ADR 0009 points 12 and 14 | Tests |
| R14 | **An unreadable item.** A line becomes one when its posting kind is not in the table, which is so for `accrual`, whose postings name no account, and for a kind that a later spec adds and the adapter has not been given. The item carries the source reference of R11 and a reason that names the kind. The adapter does not repair such a line and does not leave it out: intake stops the feed there (CH2 R39). The amount of a line is a `Money` of the core's own, above zero, in a currency of CH2 R1, and its dates are business dates, so no other case of CH2 R22 can arise. A spec that adds a posting kind whose postings name an account says what the adapter gives for it, in the same change, as [MG3](mg3-the-load-path-in-the-new-core.md) R28 did for `opening`. | CH2 R22; ADR 0005 point 21; ADR 0008 point 10 | Tests |
| R15 | **The intake position** is text in two parts with `:` between them: the number of its form, which is `1`, and the line number of the last line that the page gave, as a decimal number. `1:57` says that intake has been given the first 57 lines of the account. An account with no line has no position. Only the adapter reads one. A position that it cannot read is not the core's answer: the call throws (CH2 R25). That is so for a position of the Fineract adapter, which has three parts (CH9 R20). A later form gets another number, and the adapter then reads both. A position can be made for any line number of an account without reading the core. A carry-over does not use that: it takes the position that the adapter gives after the account's last page ([CO2](co2-the-change-of-backend.md) R10). | ADR 0005 point 18; ADR 0008 point 12; CH2 R18; MG roadmap, section 7, row 6 | Tests |
| R16 | **A page.** Asked with no position, the adapter reads after the line number 0. Asked after the position of line `n`, it reads after `n`. The lines that the read gives become the page's items, in their order, and the position after the page is that of the last of them. The page is the last when the last line that was given has the account's last line number, and also when no line was given (CL7 R19). A last page with no item has the position that was asked after, or none when none was given. A page has at most 100 items. | ADR 0005 point 18; CH2 R18; CL7 R19 | Tests |
| R17 | **The balance at the end.** The last page comes with the kept balance of the account, in the account's currency, as the same read gave it. It is the sum of every line of the account, whatever the value date, with no hold taken off: the adapter never gives the available balance. The lines and the balance are one picture, which the core makes (ADR 0008 point 41), so the adapter reads once and looks at nothing a second time. | CH2 R23; ADR 0005 points 27 and 28; ADR 0008 points 36 and 41 | Tests |
| R18 | **A position that the account does not have.** When the position names a line number above the account's last, the lines below the position are not those that the feed was filled from: in one core a line number never goes away (ADR 0008 point 12), so the channel store and the core are not of one bank. The adapter answers unreachable, with a reason that gives both numbers, and hands the host one line for the log, with the account number. It does not read the account again from its start. The feed is behind, not stopped, and a person has to look: a local database of the core that was made anew under a channel store that was kept is the case that is expected (R39). A carry-over never makes such a position ([CO2](co2-the-change-of-backend.md) R10). | ADR 0005 point 18; CH2 R25 and R40 | Tests |
| R19 | **The answers of a read of activity.** A page; or **unknown account** (R8, and an account number that the rule reads and no account has); or **unreachable**, when the core's store failed, and in the case of R18. The reason of a store that failed names the type of the exception, and holds none of its text. The adapter throws for a position that it cannot read (R15), and passes the cancellation of its caller on as a cancellation. A read is answered whatever the state of the business date: a core that is closing its date still gives its lines, and a page may then hold what some pages of a step of EOD wrote and not what the next will (PE3 R23). That is no fault: every transaction of a step is seen whole, so the balance of a last page is the sum of its lines at every moment. | CH2 R25; ADR 0003 point 34; ADR 0001 point 32; PE3 R23 | Tests |

A line becomes (R10):

| The posting | The posting kind | The side of the line | The item |
|---|---|---|---|
| No reversal | `movement` | credit | A movement: a credit, `ordinary` |
| No reversal | `movement` | debit | A movement: a debit, `ordinary` |
| No reversal | `interest` | credit | A movement: a credit, `interest` |
| No reversal | `interest` | debit | A movement: a debit, `interest` |
| No reversal | `tax` | debit | A movement: a debit, `tax` |
| No reversal | `tax` | credit | A movement: a credit, `tax` |
| No reversal | `opening` | credit | A movement: a credit, `ordinary` |
| No reversal | `opening` | debit | A movement: a debit, `ordinary` |
| No reversal | `accrual`, or any other kind | Either | An unreadable item (R14) |
| A reversal | Any | Either | An undoing of the line at the same place of the posting that is reversed (R12) |

The new core pays interest and charges none (ADR 0009 point 6), and never gives back tax that it withheld (PE4 R19), so no use case of today makes the fourth or the sixth row. No account is taken on with a balance below zero (MG3 R14), so none makes the eighth. The adapter gives each as what the kind and the side say, and decides nothing by what the core does today. Only a posting of the kind `movement` is ever reversed (CL7 R16; PE2 R12), so every undoing of today undoes an `ordinary` movement.

What every adapter keeps (CH2 R26; CH8 R18), and how this one does:

| Duty | How |
|---|---|
| An item that was once given is given again the same, at the same place in the order | An item is made from one posting line and its posting, and from nothing else. Neither is ever updated or deleted, and the database denies the module login both (ADR 0008 point 13). The order is that of the line numbers, which have no gap and are given under the lock on the account (ADR 0008 point 12). |
| No two pieces of one account's activity have one source reference | The posting id and the place are the key of a posting line (CL3). |
| An undoing comes after the movement it undoes | A reversal has a higher posting id than the posting that it reverses, and its lines take the next line numbers (ADR 0008 points 12 and 32; R12). |
| A hold is not activity | It has no posting line (R13). |
| The balance is one picture with its page | The core's read is one picture (R17). |
| A business date never moves back, and an item's booking date is the business date at which the backend recorded it | The business date of the new core moves on by a close, one day at a time, and nothing moves it back (ADR 0003 point 21). The ledger gives every posting the business date as its booking date, in the posting's own transaction, and EOD books on the date that it is closing (ADR 0003 point 22). So when the core has given the date `B`, no line is recorded afterwards with a booking date before `B`. The booking dates of an account's lines never fall in the order of their line numbers. |

### The business date

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The business date on the port** is the business date of the ledger's read of it (CL1 R14), whatever its state. While a date is closing it is still that date, and the next day is given when the close has finished. A core that has no business date gives the answer unreachable, with a reason that says so. A store that failed gives unreachable too, as R19 says. **The port gives no state.** Nothing of the channel layer or of the payments module decides by one, and what they need of a core that is closing is the answer "try again later" to a booking (R25). **The read of the lines carries neither the date nor its state.** Intake asks for the date before it reads and never after (CH8 R12), and the duty of the last row of the table above holds for a date that was asked at any earlier moment. This is what PE3 R23 and ADR 0003 left to MG1: the new-core adapter turned out to need no read that carries both, and none is built. | ADR 0003 points 16, 17, 21, 22 and 34; CH2 R24; CH8 R12, R14 and R18; PE3 R23; MG roadmap, section 7, row 6 | Tests |
| R21 | **The backend watch and the health checks.** The backend watch asks the port as before, and `channels:backend`, its three fields, its log entries and its gauges are as CH9 R27 to R29 and CH7 R25 to R27 have them: with the new core behind the port, `businessDate` is the new core's. The state of that date, the calendar mode and the days by which the date is behind the calendar are in `core:business-date`, which both hosts have had since CL1 R24, and whether a date is closing and at which step is in `core:eod` (PE3 R25). So a host whose backend is the new core reports the business date of the backend in use and its state (ADR 0003 point 41), in two checks. MG1 adds no check, no field and no metric. A core with no business date makes `channels:backend` `degraded`, as a backend out of reach does. | ADR 0003 point 41; CH9 R26 to R29; CL1 R24; PE3 R25 | Tests |

### Booking

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **A booking** is one account posting of `Core.Accounts`: a credit of the account for a credit, and a debit for a debit (CL7 R13). The adapter gives it the account number of R8; the amount, unchanged; as the other side, the settlement account that R5 names for the amount's currency; no value date, so that it counts from the business date (CH4 R31); no narrative; and, as who asks, the name `backend-port`. Its posting reference is the text of the booking reference, unchanged (ADR 0008 point 15). So its posting kind is `movement`, it is a use of the account (PE5 R5), and it is checked against the available balance like every debit (CL7 R14). The adapter asks for nothing else: no transfer, no reversal, no hold, and no posting to the ledger alone. | ADR 0008 points 15, 43 and 44; CH4 R31 and R35, as the pattern; CL7 R13 and R15; MG roadmap, section 7, row 7 | Tests |
| R23 | **The answers.** The table "The answer of a booking" under "Routes and wire shapes" gives what the adapter answers for each answer of the core. In short: a posting that was made, by this call or by an earlier one, is **booked**. The five refusals of the bank's business that a credit or a debit can meet are **refused**, each with its word of the port: no account of that number is `unknownAccount`; another currency than the account's is `currencyDiffers`; a closed account is `accountClosed`; an account freeze that stands in the way of the money, and a dormant account that money would leave, are `accountBlocked`; and a debit that the account does not cover is `insufficientFunds`. The new core looks for them in that order (CL7 R14; CL5 R7), and the adapter gives the one that it is given. Money that comes into a dormant account is taken (CL5 R16). A hold makes a debit `insufficientFunds`: the available balance is what counts (CL5 R5). So a payment instruction that would debit a dormant account is rejected with the reason of a blocked account, `AC06` (CH10 R1 to R4), which is what PE5 left to MG1. Everything else is **try again later** (R25). | CH4 R32; CH10 R5 and R6; CL7 R14; CL5 R7 and R16; PE5, "What these rules do not see" | Tests |
| R24 | **One booking for one booking reference.** A booking that is asked for again finds its posting by the posting reference, and is answered booked: the core answers a repeat from the posting that exists, whatever has become of the account since (ADR 0008 points 16 and 17). Of two calls at once under one reference, one posts and the other is a repeat (ADR 0008 point 20). A booking reference that the core holds for another account, direction or amount is refused by the ledger, with `referenceUsed`: the adapter never answers that booked. It answers "try again later", and hands the host a line for the log. It does the same for every other reason of bookkeeping, which can only mean that a setting of R5 is wrong: the chart has no GL account of that number, it is in another currency, or accounts stand under it (CL7 R15). The adapter never answers a refusal that it guessed (CH10 R6). A refusal writes nothing, so the same booking, asked for again when the account holds the money or is no longer blocked, is made (ADR 0008 point 19). **A currency with no settlement account.** When R5 names none for the amount's currency, the adapter cannot ask for the posting. It reads the account (CL7 R18): no such account is refused with `unknownAccount`, and an account in another currency with `currencyDiffers`. An account in that very currency is "try again later", with a line for the log that names the currency: the setting is missing. | CH4 R33; CH10 R6; ADR 0005 point 47; ADR 0008 points 16 to 20; CL7 R15 | Tests |
| R25 | **Try again later.** The adapter answers it when the core does: the core is not taking business, because its date is closing or due or it has none, or the store did not grant a lock in time (ADR 0003 point 33; ADR 0002 point 42; CL7 R13). It answers it too when the core's store failed, and in the cases of R24. Whether the booking was made is then not known to the caller, and the same booking may be asked for again under the same booking reference (CH4 R32). The text that comes with it says which case it was: it may name the type of an exception, a word of the ledger's refusal, a GL account number and a currency, and holds no amount, no account number and no text of the database (CH10 R6). A core that is closing its date is no fault and gets no line in the log from the adapter: the payments module waits, and asks again (CH4 R24; ADR 0003 point 35). | ADR 0003 points 33 and 35; ADR 0002 point 42; CH4 R32; CH10 R6 | Tests |
| R26 | **What is logged.** The adapter hands the host a line, at level `Error`, in four cases: a position that the account does not have (R18); a booking reference that the core holds for another booking; another reason of bookkeeping; and a currency with no settlement account (R24). A line names the case and what a person needs in order to look: an account number, a booking reference, a GL account number, a currency, the word of the ledger. It holds no amount and no name of a person. A store that failed is logged by whoever called the port, with the reason (CH2 R32; CH4 R24). The core logs its own postings and refusals, as before (CL7 R20). The adapter has no secret: it has no credential, and no setting of R5 is one. MG1 adds no metric. | CH2 R46; CH9 R5, as the pattern; ADR 0007 point 26 | Tests |
| R27 | **A settlement window.** The adapter is asked for the credits of what arrived (CH5 R16), each a booking of R22, and for nothing else. It books nothing between GL accounts: every credit and every debit of an account was booked against the settlement account of its currency when it was made, so that account already holds what came in through clearing less what went out (ADR 0008 points 43 and 44). This is MG1's half of what CH5 R19 left open, and the port needs no operation for a window. **MG builds no settlement window at a time of day**, as the user decided on 2026-12-30 (MG roadmap, section 7, row 10). A window stays an operator's request, as it is with Fineract (CH5 R20). A window at a time of day, and the calendar of working days that it needs, come with CO1, when a bank on the real calendar has to run with nobody asking. A local bank on the new core that is on the real calendar is still settled by an operator. | CH5 R16, R19 and R20; ADR 0008 points 43 and 44; ADR 0003 point 12; MG roadmap, section 7, rows 7 and 10 | Review; tests |

### The second test backend, and the contract tests

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R28 | **The second test backend.** `Contract.Tests` gets the implementation of the test backend for the new core (CH3 R30), and the list of the backends that exist has two names: `fineract` and `newcore`. Every contract test that calls the bank runs once for each (CH3 R36), but for the tests of R30. The settings that the implementation gives the hosts are `Backend__Name=newcore`, the settlement accounts of R5, and an interval of EOD of one second (PE3 R17). The implementation names the new core in `Contract.Tests` and nowhere else, as the first one names Fineract. `Contract.Tests` references no core project for it: what it asks of the new core it asks over HTTP. The one exception is a bank that goes on with it ([CO2](co2-the-change-of-backend.md) R30): what it takes on, it takes on by the fixtures of `Testing`. | ADR 0006 point 67; CH3 R30 and R36; MG roadmap, section 7, row 9 | Contract tests; review |
| R29 | **Set up through operator routes.** The test backend of the new core makes its bank through the operator routes of the core, at the operator listener of `bank-api`, with the operator credential of the bank under test (CH3 R31). The interface of CH3 R30 gets one thing for that: a test backend is told when `bank-api` of its bank is alive, before any test uses the bank, and the one of Fineract does nothing then. The one of the new core then sets the first business date, in fast-forward (CL1 R10); keeps the ledger currencies NZD and USD; opens, for each currency, the settlement account that its settings name, customer deposits, interest expense, interest payable and a tax payable; opens for each currency a product that pays no interest and sets no dormancy period, and one that pays interest; opens one customer, with no tax data; opens, for the hook of R31, one account under a product that pays interest, and, for the tests that book into the past, a few accounts that it keeps; and closes three business dates. So the bank has three days before its business date, and an account that was opened on the first of them can be posted to on each. For a bank under test that goes on with it, it is made in a second way: with the business date of the backend that the bank was on as its first, with the chart and the products, with no date closed and no account of its own, and with the accounts that it takes on ([CO2](co2-the-change-of-backend.md) R30). The table "The test backend of the new core" under "Routes and wire shapes" says how it does each thing that a test asks of it. An account of a test is under the product that pays no interest, unless the test asks for interest: so the closes of a test pay nothing into an account that the test counts the entries of. | CH3 R30 and R31; ADR 0003 points 25 and 27; MG roadmap, section 7, row 9 | Contract tests |
| R30 | **The states of a backend.** A test backend says which states it can be put into, and a test that needs a state is made for the backends that have it: its fixture takes its backends from the list of those that do, and not from the list of all. No test is skipped, and none is made to pass by a state that is not real. The table "The states of a backend" below gives each state and which backend has it. Four things follow for the interface of CH3 R30. (1) The hook "out of reach" and the hook "the next booking is made and its answer is lost" (CH4 R52) stay, and only Fineract's test backend has them. (2) A new hook, **the backend takes no booking for a while**: every booking is answered "try again later" until the test says otherwise. Fineract's test backend makes it by going out of reach, and the new core's by a date that stays closing (R31). The tests of a payment instruction, a return instruction and a credit of clearing that wait and are completed afterwards use this hook, and run against both. (3) **Interest and tax** are asked for as one thing: the backend pays the account interest and withholds tax from it, and says which amounts it booked. A test no longer names the amounts. (4) **A block of credits alone** and **a value date after the business date** are states that only Fineract's test backend has, and **a business date that is closing** is one that only the new core's has. Two things more follow. A test that gives a movement an earlier value date asks for an account that is **old enough**: one that can be posted to on each of the three days before the business date. And the business date is asked for by a call that waits for its answer, since the new core gives it over HTTP. | ADR 0006 point 67; CH3 R30; CH4 R52; CH10 R9; MG roadmap, section 7, rows 8 and 9 | Contract tests |
| R31 | **The hooks of the new core** are two, and they are the one place where `Contract.Tests` reaches a database: no route of the bank can bring the new core into either state, because its rules forbid the first and nothing can hold the second still. The test backend is given the connection string of the core's module login for the database of its bank under test (ADR 0002 point 10). **A balance that differs**: it adds the amount to the kept balance of the account, in the balance row, and takes it off again when the test says so. That is the one figure of the new core that is updated in place (ADR 0008 point 36). While it differs, the backend balance check of the feed does not agree, and a proof run of the core finds the account too (CL6 R8): `core:books` may be `degraded`, which holds nothing up. **A date that stays closing**: the test backend has an account of its own under the product that pays interest, which has its interest row from a close that the test backend asked for when it made its bank (PE2 R18). It holds, in a transaction of its own, an update lock on that row, which the accrual step of every close writes. It then asks for the close of the business date, and waits until the date is closing. The step waits for the lock, is told "try again later" after 5 seconds, and is taken up again at the next tick, for as long as the hook holds (ADR 0002 point 42; PE3 R14). When the test says so, the transaction is rolled back, and the hook waits until the date has closed. Meanwhile the core takes no business, and the adapter answers every booking "try again later" (R25), while every read is answered. This changes CH3 R31: a contract test still never reads or writes the database, and a hook of a test backend may. One more place came with [CO2](co2-the-change-of-backend.md) R30: accounts are taken on as the core's module login, by the fixtures of `Testing`, since no route takes an account on. | ADR 0006 point 67; CH3 R31; ADR 0002 points 10 and 42; ADR 0008 point 36; PE3 R14 and R23; MG roadmap, section 3, step 2 | Contract tests |
| R32 | **What changes in the contract tests.** MG roadmap, section 7, row 8, asks this spec to say, for each contract test that passes against Fineract and cannot pass against the new core, which side is wrong. Eight kinds were found, and in none is the adapter or the new core wrong. (1) **Tests that close an account that holds money** (three, of CH10 R4). A bank does not close such an account, and the new core refuses to (CL5 R16). The tests are wrong to rely on it: each takes the money out first, by a debit that the feed shows, and counts one entry more. (2) **Tests that name the amounts of an interest and of a tax** (three, of CH3 and CH8). A core works those out. The tests ask for interest and tax (R30), and hold the entries to the amounts that the test backend says. With the new core the interest is made by a close and an interest payment off the cycle, so such a test has a bank of its own, as every test that moves the business date has. (3) **Tests of a backend that is out of reach, and of an answer that is lost.** Those that show that work waits and is completed use the new hook, and run against both. Those that need the state itself run against Fineract: that a read is unreachable, that `channels:backend` is `degraded`, and that a booking that was made is found again by its reference. For the new core the same is shown below the contract, in `Backends.NewCore.Tests` (R34). (4) **One test that blocks credits alone** runs against Fineract. (5) **A test that sets the business date** only ever sets a later one: the new core's date moves by closes. No contract test moves a date back. (6) **Tests of a value date that is not the business date** (four, of CH3 and CH8). Those that give an earlier one ask for an account that is old enough (R30). The one movement with a later value date gets a test of its own, which runs against Fineract. (7) **One test that debits more than its account holds** gets below zero by the undoing of a credit, which a backend may always do. (8) **One test that books while both hosts are stopped** books when `bank-worker` is stopped and `bank-api` is not yet, which shows the same: that the entry comes once intake runs again. Each test that changes still passes against Fineract. Two tests are new, for both backends where the state exists: **a payment instruction that is sent while a date is closing** is answered `unavailable`, and has its answer when the date has closed, with one debit; and **a reversal that an operator makes** is an entry with a return of, which the test of an undoing shows already. | MG roadmap, section 7, row 8, and section 3, step 2; CH10 R4; CH3 R30 and R32; CH8; CLAUDE.md, "Test-first" | Contract tests |

The states of a backend (R30):

| State | Fineract's test backend | The new core's test backend |
|---|---|---|
| A new account, a credit, a debit, each with a value date or none | The stand-in | Operator routes |
| An account that is old enough: a movement on it may have the value date of each of the three days before the business date | The stand-in, any account | An account that was opened when the bank was made |
| A movement with a value date after the business date | The stand-in | None |
| An undoing of a movement | The stand-in | The operator's reversal |
| Interest and tax | Two transactions of the stand-in, of amounts of its own | A close, and an interest payment off the cycle |
| A later business date | Set in the stand-in | Closes, in fast-forward |
| An account that is closed, and holds nothing | The stand-in | A change of state |
| An account that is blocked for debits, or for all | The stand-in | An account freeze |
| An account that is blocked for credits alone | The stand-in | None |
| A balance that differs from the activity | A hook of the stand-in | A hook: the kept balance (R31) |
| The backend takes no booking for a while | The stand-in is out of reach | A hook: the date stays closing (R31) |
| The business date is closing while the backend takes no booking: every read is answered | None | The same hook |
| The backend is out of reach: no read and no booking is answered | A hook of the stand-in | None |
| The next booking is made, and its answer is lost | A hook of the stand-in | None |

### The other tests

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **The tests of the adapter** are in `Backends.NewCore.Tests`, on a test database with the fixtures of `Testing`: the first business date, the ledger currencies, the products and the accounts of a test (CL1 R30; CL3 R27; PE1 R23; CL2 R18). They make the adapter from the core's public interface, as a host does, and call the port. A test that needs a date closed uses the fixture that closes dates by runs (PE3 R29). Every test that posts ends with the checks of CL and of PE, after its own assertions (ADR 0008 point 50; ADR 0009 point 43): the adapter posts through `Core.Accounts`, and what it posted is held to what every posting is held to. No test of the adapter needs a host, a Fineract or the Fineract stand-in. | CL roadmap, principle 8; PE roadmap, principle 12; MG roadmap, principles 9 and 11 | Tests |
| R34 | **What the contract tests cannot show of the new core** is shown in `Backends.NewCore.Tests`: a store that failed, as unreachable and as "try again later", with a store that the test takes away; a repeat of a booking, by one caller and by two at once, with one posting; a booking reference that is held for another booking; a setting of R5 that is wrong, in each way; a core with no business date; a position that the account does not have; a line of a kind that the adapter does not know; and every row of the two tables of the answers. | R19, R20, R24 and R25; CH4 R33 | Tests |
| R35 | **The architecture test.** The allow-list of SK1 R7 gets the row of `Backends.NewCore` with the four projects of R1, and both hosts may reference it: it is one of the projects above the hosts. The check that Fineract's name stays in the Fineract adapter (CH9 R6) reads the new assembly like every other, and the code checks of SK4 hold for it: it is business code. ADR 0001 point 5 is amended in the same change: the row is as it was written, and the project is created. | ADR 0001 points 5, 6 and 44; SK1 R7; SK4; CH9 R6 | Architecture test |
| R36 | **The hosts.** `Hosts.Tests` shows, for each host: that it starts with `Backend__Name=newcore` and the settings of R5 on a database with no business date, listens, and reports `channels:backend` as `degraded` until the core has a date and as `healthy` afterwards, with the core's date; that each problem of R5 ends the start with `2` and names its variable; that the settings of R5 are not read with another backend or with none; and that a host with `fineract` or with no backend is as it was. | SK3 R13; CH9 R1 to R4; R4 to R7 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R37 | **The local run.** The AppHost gets the argument `--newcore`: both hosts are given `Backend__Name=newcore` and the settlement accounts of the local bank's chart, `1010-NZD` and `1010-USD` (CL3 R29). It needs no parameter and no legacy bank. With `--fineract` and `--newcore` together the AppHost ends with an error that says that a bank has one backend. With neither the bank has no backend, as before. A local bank on the new core is made by hand, by the requests of the guide, as before: the first business date, the chart, the products, customers and accounts, and then a corporate customer, a credential and a feed for an account of the new core. | CH9 R40; ADR 0001 point 28; MG roadmap, section 7, row 9, and section 3, steps 1 and 2 | By hand |
| R38 | **Interest and tax reach a consumer.** A corporate account of the local bank is under `CNZD` or `CUSD`, which pay interest and withhold tax (PE4 R31). On a bank whose backend is the new core, the close of the first day of a month gives its feed a credit of the kind `interest` and a debit of the kind `tax`, and the end-of-day statement of that date holds both. The contract has had both kinds since `0.2.0` (CH3 R5), and no entry of either was served by a bank before MG1. A consumer has to know the kind `tax` before it is connected to such a bank: [../consumers/mywealth.md](../consumers/mywealth.md), section 8, says so already, and is changed to say that such entries are now served. Nothing in this repository changes for MyWealth. | PE roadmap, section 7, row 27; CH3 R5; MG roadmap, section 3, step 2 | Contract tests; by hand |
| R39 | **One database, one backend at a time.** A local database whose feeds were filled from Fineract is not the database of a bank on the new core: the entries of a feed were made from another backend's activity, and the positions are another adapter's (R15). It becomes one by a carry-over, which an operator asks for ([CO2](co2-the-change-of-backend.md) R11): until then the bank passes those feeds over and books nothing ([CO2](co2-the-change-of-backend.md) R4 and R18). Whoever changes the backend of a local bank in another way resets it (ADR 0002 point 37). There is no carry-over back. A reset of the bank's database resets the new core with the channel store, since they are one database, so a core that was made anew under a kept channel store arises only by a restore of a part, and R18 finds it. | ADR 0005 points 51 to 55; ADR 0002 point 37; CH9 R41, as the pattern | By hand; review |
| R40 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how a local bank is started on the new core, what it needs before a feed can start, and that a change of backend is a reset. [../guides/host-configuration.md](../guides/host-configuration.md) gets the second value of `Backend__Name` and the settings of R5. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests of the closing demo's steps 1 and 2 with the new core behind the bank. [../guides/build-and-test.md](../guides/build-and-test.md) says that the contract tests run against two backends. The documents in the table at the end of this spec are changed when it says. | MG roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **Who a movement came from.** The adapter passes on no narrative and no name of who asked (R11). An entry of the feed gets its counterparty and its reference from the payments module, by the booking reference (CH4), and a posting that an operator made has none.
- **A posting that an operator makes to an account that has a feed.** It is activity, and reaches the feed as an `ordinary` movement with no payment behind it, as a deposit at the counter would. That is what an operator's posting is.
- **A transfer between two accounts of the bank.** Each account has one line of it, and each feed one entry. Nothing in an entry says that the other side was an account of the bank.
- **Interest that is accrued and not paid.** It is in no balance and no entry (R13). A consumer sees it when it is paid.
- **A statement balance that dips.** An interest payment and its tax are two postings of one transaction, and two entries. Between them the statement balance is the balance before the tax (CH2 R31).
- **A page while a date is closing.** It may hold the interest of one account and not yet that of the next (R19). Each feed agrees with its account at every moment.
- **An account that was closed.** Its feed is served, and nothing more comes (R8).
- **A settlement account that is the wrong GL account of the right currency.** The ledger takes any GL account of the currency that has no accounts under it (CL7 R15). A setting that names interest expense books every payment there, and nothing in MG1 finds it. The trial balance shows it to a person.
- **Two hosts with different settings of R5.** Each books against its own. Nothing compares them.
- **How fast a booking is.** A booking is one transaction of the core, and a read one picture. Nothing was measured, and no limit of time is set: the adapter gives the caller's cancellation on, and the lock time-out of 5 seconds is the core's.
- **A bank on the real calendar whose date is due.** Every booking is "try again later" from the instant the date is due until EOD has closed it (ADR 0003 point 33). With `bank-worker` stopped that is for as long as it is stopped, and `payments:waiting` shows the work that waits (CH7).
- **The states that the new core's test backend lacks.** That the channel layer and the payments module are right when a backend is out of reach is shown against Fineract's test backend, and by their own tests with the canned backend. It is not shown again with the new core behind them.
- **What CO2 has to do with a booking reference that Fineract holds.** A booking that was made in Fineract is not known to the new core, and a repeat after a change of backend would be made again. ADR 0005 point 55 leaves it to CO2.

## Domain types

### In `Backends.NewCore`

| Type | What it is |
|---|---|
| `NewCoreBackend` | The adapter. It implements `IBackendActivity`, `IBackendBusinessDate` and `IBackendBooking`. It is made from the read of an account's lines, the read of an account, the postings to an account and the account number rule of `Core.Accounts`, the read of the business date of `Core.Ledger`, a `NewCoreSettings`, and the function that writes a line to the host's log (R1). It has the constant `BackendName`, which is `newcore`. |
| `NewCoreSettings` | The settlement account of each currency that the configuration names (R5). It is made from a function that reads the settings below a key, and has the check that gives the problems of R5, each as one line that names its variable. It knows the key `NewCore:SettlementAccounts` itself. |

Everything else is internal: the mapping of a line to an item (R10 to R14), which is domain code of the project, in the namespace `Domain`, and needs no I/O; the position (R15); and the mapping of the core's answers (R23 to R25).

### In `Core.Ledger` and `Core.Accounts`

| Type | Change |
|---|---|
| `AccountLine` of `Core.Ledger` | One member more: the place of the line in its posting, a whole number from 1 (R9). |
| The read of an account's lines of `Core.Accounts` | Nothing of its own: it gives the ledger's lines, with their places. |

### In `Contract.Tests`

| Type | Change |
|---|---|
| The test backend (CH3 R30) | It is told when `bank-api` is alive (R29). It says which states it has (R30). It has the hook "takes no booking for a while" beside the two that only Fineract's has. An account of it is asked for interest and tax as one thing, which gives the two amounts back, and no longer for a credit or a debit of a sort. An account is asked for under a product that pays interest, or not, and as old enough, or not (R30). The business date is asked for by a call. |
| The list of backends | Two names, and for each state the names of the backends that have it (R30). |

## Routes and wire shapes

MG1 adds no route and changes no wire shape: not of the outward contract, not of an operator route, and not of `/health`.

### What the adapter asks of the new core

| For | It calls | Of |
|---|---|---|
| An account number | The account number rule: the reading of a text (CL2 R9) | `Core.Accounts` |
| Activity | The read of the lines of an account after a line number, with its balance (CL7 R19) | `Core.Accounts` |
| The business date | The read of the business date (CL1 R14) | `Core.Ledger` |
| A booking | The credit or the debit of an account (CL7 R13) | `Core.Accounts` |
| A booking in a currency with no settlement account | The read of an account (CL7 R18) | `Core.Accounts` |

### The answer of a booking

| The core answers | The adapter answers |
|---|---|
| Posted | Booked |
| Already posted | Booked |
| Refused, `unknownAccount` | Refused, `unknownAccount` |
| Refused, `wrongCurrency` | Refused, `currencyDiffers` |
| Refused, `accountClosed` | Refused, `accountClosed` |
| Refused, `accountFrozen` | Refused, `accountBlocked` |
| Refused, `accountDormant` | Refused, `accountBlocked` |
| Refused, `insufficientFunds` | Refused, `insufficientFunds` |
| Refused, for any other reason of the bank's business | Try again later, with a line for the log. A booking gives no value date and names one account, and no use case leaves an account unused since a later date (PE5 R5), so none of them can arise. |
| Refused by the ledger, `referenceUsed` | Try again later, with a line for the log (R24) |
| Refused by the ledger, for any other reason of bookkeeping | Try again later, with a line for the log (R24) |
| Try again later | Try again later, with no line (R25) |
| An exception of the database | Try again later, with the type of the exception (R25) |

### Configuration

| Setting | Variable | Form | Default |
|---|---|---|---|
| `Backend:Name` | `Backend__Name` | `fineract`, `newcore`, or empty for none | None |
| `NewCore:SettlementAccounts:<currency>` | `NewCore__SettlementAccounts__NZD`, and so on | A GL account number: 1 to 20 capital letters, digits and hyphens | None. With `newcore`, one at least is needed |

### The test backend of the new core

| A test asks for | The test backend |
|---|---|
| A new account | Opens an account for its customer, under the product of the currency that pays no interest, or under the one that pays when the test asks for interest (CL2 R12; PE1 R17). The core issues the number, which no other test has. |
| A new account that is old enough | Gives one of those that it opened on the first business date, each to one test (R29). When none is left, that is a fault of the test backend, which opens too few. |
| A credit or a debit, with a value date or none | Asks for the account posting, against the settlement account, under an operator's reference of its own making (CL7 R21). The handle of the movement is the posting id. |
| An undoing | Asks for the reversal of that posting (CL7 R16). |
| Interest and tax | Needs an account under the product that pays interest, with money on it. It asks for the close of the business date and waits for it, so that a day is accrued, and then asks for an interest payment off the cycle (PE2 R25). It reads the lines of the account and gives back the amounts of the interest and of the tax. The rate of the product and the customer's lack of tax data make both above zero: for example 36.5% a year on 1,000.00 is 1.00 a day, and 0.45 of it is withheld (PE4 R10). |
| The business date | Reads it (CL1 R14). |
| A later business date | Asks for the close of every date before it, in one request (PE3 R8), and waits until the business date is the one asked for and open. An earlier date is a fault of the test. |
| The balance | Reads the account (CL7 R18): the balance, not the available balance. |
| How many movements the bank asked for | Reads the lines of the account, 100 at a time, and counts those whose posting reference has the form of a booking reference. |
| An account that is closed | Asks for the change of state (CL5). The account holds nothing: the test has seen to it (R32). |
| A block for debits, or for all | Places an account freeze that blocks `debits` or `allActivity`, and lifts it when the block is taken off (CL5). A new block first lifts the one in place. |
| A balance that differs, and its end | R31. |
| No booking for a while, and its end | R31. |

## Test list

Each rule that is kept by tests has its tests here. A test of the adapter is in `Backends.NewCore.Tests` unless another project is named.

### R1 to R3 The project, the port and the core

- The architecture test passes with the new row, and fails when `Backends.NewCore` references `Platform`, `Core.Interest` or `Channels`, and when a core project references `Backends.NewCore` (`Architecture.Tests`).
- The adapter has two public types.
- The read of the lines gives the place of each line: 2 for the account's line of a credit, 1 for that of a debit, 1 and 2 for the two accounts of a transfer, and the same places for the lines of its reversal (`Core.Ledger.Tests`, `Core.Accounts.Tests`).
- The operator route that reads the lines of an account gives the body that it gave (`Core.Accounts.Tests`).

### R4 to R7 Configuration and composing

- `Backend__Name` with `newcore`, with `fineract`, with none and with another text: the fourth is a problem that lists both names (`Hosts.Tests`).
- The settings of R5: one currency, two; a key that is no currency; a value that is no GL account number; none at all; each problem names its variable. With `fineract` and with no backend none of them is read (`Backends.NewCore.Tests` for the check, `Hosts.Tests` for the exit).
- Each host starts on a database with no business date, and logs the backend's name once (`Hosts.Tests`).
- `bank-worker` books a credit of clearing on the new core, which shows that it composes the postings to an account (`Contract.Tests`).

### R8 The account

- A text that the rule does not read: unknown account for activity, and refused with `unknownAccount` for a booking, with no read of the store.
- An account number that the rule reads and no account has: the same two answers.
- A closed account gives its lines, and a balance of zero.

### R9 to R14 A line becomes an item

- A credit, a debit, each side of a transfer: an `ordinary` movement, with the direction of its side, the amount, and both dates.
- A back-dated credit: a movement at the end, with the business date as its booking date and the earlier value date.
- An interest payment with its tax: a credit of the kind `interest` and a debit of the kind `tax`, in the order of their line numbers.
- A reversal of a credit, of a debit and of a transfer: an undoing that names the movement of the same account, with the booking date of the reversal and the value date of what it reverses. Both accounts of a transfer get one.
- The source reference of every item is `newcore`, the posting id and the place, and no two items of one account have the same.
- A movement of a booking carries its booking reference. A movement of an operator's posting carries none.
- A hold, a release, an account freeze, a change of state and a close that accrues: no item.
- A line of a kind that the mapping does not know: an unreadable item with its source reference and the kind in its reason. This is a test of the mapping alone, with a kind that the test makes up.
- The mapping is given every posting kind that the ledger has, and the test fails when the ledger has one that neither the table nor R14 names.

### R15 to R19 The position, a page and the answers

- The position after a page of 3 lines is `1:3`. Asked after it, with no new line: a last page with no item, the position `1:3` and the balance.
- An account with no line: a last page with no item, no position, and a balance of zero.
- 250 lines: pages of 100, 100 and 50; the first two are not the last and have no balance; the third is the last, with the kept balance; every item is given once, in order.
- A line that is posted between two calls is on the next page, and no item changes.
- Texts that are no position, the Fineract adapter's `1:65:2994` among them: the call throws.
- A position above the last line number: unreachable, with both numbers, and one line at level `Error`.
- A hold is in place: the balance of the last page is the kept balance.
- While a date is closing, activity is read, and the balance of a last page is the sum of its lines. A read that comes between what a step writes, an interest payment and its tax, and the commit of the two gives neither and waits for nothing. One that comes after it gives both.
- A store that failed: unreachable, with the type of the exception and none of its text. It is an exception of the database, or a time-out, or another exception that one of the two is the cause of. Any other is a fault. A call that its caller cancels while it runs ends as a cancellation, whatever exception the database made of it.

### R20, R21 The business date

- The business date of an open date; of a date that is closing, which is that date; of the next date once it has closed.
- A core with no business date: unreachable, with a reason that says so.
- `channels:backend` of each host has the core's date, and is `degraded` with no date (`Hosts.Tests`).

### R22 to R27 Booking

- A credit and a debit: booked; the posting has the booking reference as its reference, the kind `movement`, the settlement account on the other side, the business date as both dates, no narrative, and `backend-port` as who asked. The checks of CL and of PE hold.
- Each row of the table "The answer of a booking": the five refusals, with a freeze for debits, a freeze for all activity, a dormant account for a debit and for a credit, a hold that leaves too little, and an account in the other currency. The four reasons of the bank's business that no booking can have, asked of the mapping alone: try again later, with a line.
- A repeat: booked, with one posting. A repeat after the account was closed: booked. Two calls at once: one posting.
- A booking reference that is held for another amount, for the other direction and for another account: try again later, each with a line at level `Error`, and one posting.
- A settlement account that the chart does not have, that is in another currency, and that has accounts under it: try again later, with a line.
- A currency with no settlement account: `unknownAccount`, `currencyDiffers`, and try again later with a line, by what the account is.
- A date that is closing, and a core with no business date: try again later, with no line. Asked again when the date has closed: booked.
- A refusal, then the same booking when the account holds the money: booked.
- A store that failed: try again later.
- After a credit and a debit through the port, the settlement account holds the credit less the debit, and no posting was made between GL accounts.

### R28 to R32 The test backend and the contract tests

In `Contract.Tests`.

- The tests of the test backend itself, for each backend: a credit and a debit are entries, and the balance is the feed's; the count of the movements that the bank asked for; a block and a close; and each hook that the backend has.
- Every contract test that calls the bank passes against `newcore`, but for those that need a state that it lacks.
- The tests of a state that only one backend has run against that one, and the run lists them under its name.
- Interest and tax: the feed has a credit of the kind `interest` and a debit of the kind `tax`, of the amounts that the test backend said, and the end-of-day statement of the date holds both.
- A payment instruction that is sent while the backend takes no booking is answered `unavailable`, the feed is served meanwhile, and afterwards the instruction is accepted, sent again or not, with one debit. The same for a return instruction and for a credit of clearing.
- A balance that differs stops the feed's serving, and when it is put right the feed serves again.
- A movement dated in the past, on an account that is old enough, is a new last entry with the business date as its booking date, against both backends. One dated after the business date is an entry with that value date, against Fineract.
- An instruction for a closed account, which holds nothing, is rejected with `AC04`, and for an account that is blocked for debits with `AC06`.

### R33 to R36

The tests of R34 are those named under the rules above. The architecture test and the tests of the hosts are named under R1 to R7.

### R37 to R40

By hand, once, with the AppHost and `--newcore`, on a database that was reset: steps 1 and 2 of the closing demo (MG roadmap, section 3), with the requests of the guide. What was seen is written into the guide.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`, under `docs/contracts/` or under `database/schema/`.

1. **The place of a line** (R9, R3). The red commit has the member, which the read does not fill. Red, then green.
2. **Wiring: the project** (R1, R35). `Backends.NewCore` and its test project, with no code but what lets them build; the solution; the allow-list of the architecture test, and ADR 0001's amendment.
3. **A line becomes an item** (R10 to R14, without the booking reference). Domain code. Red, then green.
4. **The position, a page and the balance** (R8, R15 to R19). The adapter's reading of activity. Red, then green.
5. **The business date on the port** (R20). Red, then green.
6. **The settlement accounts** (R5, the check). Red, then green.
7. **A booking, and its answers** (R22 to R26, and the booking reference of R11). Red, then green.
8. **What the contract tests cannot show** (R34), as far as steps 4 to 7 left it: the tests, which pass when they are written.
9. **The hosts** (R4, R6, R7, R21, R36). The second value of `Backend:Name`, the composing in both hosts, and `bank-worker` with the postings to an account. Red, then green.
10. **The states of a backend** (R30, R32, for Fineract alone). The interface of the test backend, the lists by state, the new hook as Fineract's test backend makes it, interest and tax as one thing, and the tests that change. Every contract test passes against `fineract` as before. Red, then green, where a test of the test backend can fail first; the rest is a change of tests.
11. **The test backend of the new core** (R28, R29, R31). The red commit has the implementation with bodies that throw, and `newcore` in the list of backends: the contract tests fail against it. The green commit makes them pass.
12. **A payment instruction while a date is closing** (R32). The test, which passes when it is written.
13. **Wiring: the local run** (R37 to R40). The AppHost's argument, the guides, and steps 1 and 2 of the closing demo by hand.

Packages used: none that the projects do not have.

MG1 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 6 to 10: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec names and the roadmap did not. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | ADR 0001 points 5 and 32, and "What is left open": `Backends.NewCore` as it was drawn, and that the port did not change. ADR 0003 points 34, 35 and 41, and the amendment of 2026-12-25: that the adapter needs no read with the business date and its state, and where a host reports the state. ADR 0005 points 18, 22, 28 and 47: how the new-core adapter keeps each. ADR 0006 point 67: that each backend has the hooks of the states that it can be in. ADR 0008 points 15 and 44, and Consequences: the booking reference as posting reference, the place of a line, and that a window books nothing. |
| When this spec is accepted | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md), [../README.md](../README.md), [../adr/README.md](../adr/README.md) | Section 7, rows 6 to 10, as decided. The tracking table. "Current work". The projects that ADR 0001 left to MG. |
| Step 1 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md](pe3-the-eod-batch-steps-a-run-that-is-taken-up-again-catch-up.md) | CL7 R7 and R19: the place of a line. PE3 R23: that the adapter needs no read with the business date and its state. |
| Step 2 | [sk1-solution-and-reference-checks.md](sk1-solution-and-reference-checks.md) | SK1 R7: the new project in the reference checks. |
| Steps 4 to 7 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch8-the-end-of-day-statement-as-camt-053.md](ch8-the-end-of-day-statement-as-camt-053.md), [ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl5-holds-account-freezes-and-account-states.md](cl5-holds-account-freezes-and-account-states.md), [pe5-dormancy-and-other-end-of-day-rules.md](pe5-dormancy-and-other-end-of-day-rules.md) | CH2 R17 and R26, CH4 R33, CH5 R19 and R20, CH8 R18 and CH10 R5 and R6: what each left to MG1, as built. CL2 R10, CL5 and PE5: the account number of the port, and what a booking is told of a frozen and of a dormant account. |
| Step 9 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md), [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [../guides/host-configuration.md](../guides/host-configuration.md) | SK3 R10: what the hosts reference. CH9 R1 and R4: the second name, and what a host composes. CL1 R27: what `bank-worker` composes. The settings. |
| Steps 10 and 11 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md), [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md), [../guides/build-and-test.md](../guides/build-and-test.md) | CH3 R30, R31 and R36: the second test backend, the states, and what a hook may reach. CH4 R52 and CH10 R4 and R9: the hooks and the tests that changed. Two backends in the contract tests. |
| Step 13 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md), [../consumers/mywealth.md](../consumers/mywealth.md), [../overview.md](../overview.md) | What R40 lists. Section 8 of the consumer document: that entries of the kinds `interest` and `tax` are now served. Section 4.6 of the overview, as far as MG1 reaches. |
| When MG1 lands | [../glossary.md](../glossary.md) | The rows "Backend", "New-core adapter", "Activity", "Movement", "Undoing", "Source reference", "Intake position", "Settlement account" and "Test backend", as built. |
| When MG1 lands | [../README.md](../README.md), [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | "Current work", and the tracking table. |
