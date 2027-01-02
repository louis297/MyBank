---
title: "CL7: Postings to an account"
status: accepted
language: en
created: 2026-12-24
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/operator-routes.md
  - docs/guides/local-run.md
  - docs/guides/using-the-bank.md
  - docs/features/sk2-schema-applicator-and-test-database.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/pe1-products.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
---

# CL7: Postings to an account

The fourth item of the [CL roadmap](../roadmaps/cl-core-ledger.md) in its order, after CL1, CL3 and CL2. It relies on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 12, 16 to 27, 34 to 37 and 41 to 50 for the line number, a repeat, a reversal, the kept balance, the lock on an account, the other side of a customer's money and the two kinds of refusal; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 18 to 21 for the wall between the ledger and `Core.Accounts` and the transaction that they share; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 39 to 42 for the update lock, the order of locks, a read that is one picture and a use case that is run again; on [ADR 0004](../adr/0004-money-currency-and-rounding.md) for `Money` and an amount's columns; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written; on [CL1](cl1-business-date-and-clock.md) for the business date and the module transaction; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the posting engine, a repeat and the reasons of bookkeeping; and on [CL2](cl2-customers-and-accounts.md) for accounts.

The user accepted this spec on 2026-12-24, when CL2 had landed.

## Summary

CL7 lets money be booked on an account. After it an account can be credited and debited against a GL account, money can be moved from one account to another, and each of the three can be reversed. `Core.Accounts` decides whether a posting to an account is allowed, under a lock on the account, and the ledger writes it, in one transaction. Each account has a kept balance and an order of its lines with no gap. It is the first item in which the two core projects write in one transaction.

It adds:

- in `Platform`: a third way to run in a module transaction, a picture, which reads the tables of several projects as they were at one moment, and writes nothing;
- the fifth schema script of the new core, which is `Core.Accounts`': one table, with a row for each account that holds its kept balance and its last line number, and a key of an account for that row to point to;
- in `Core.Ledger`: reversing with the line numbers that its caller gives, in place of the answer "names an account"; and the read of the lines of an account. The use case of a GL reversal goes, and so does its route from the ledger's table: every reversal is asked for at `Core.Accounts`;
- in `Core.Accounts`: the balance row that an opening writes; the lock on an account; four use cases, which are a credit, a debit, a transfer and a reversal; the read of an account with its balance and its available balance; and the read of an account's lines with its balance, as one picture;
- operator routes under `/operator/core/`: three new ones that post, one that reads an account's lines, the route of a reversal, which moves to the table of `Core.Accounts`, and three fields more on the read of an account;
- in both hosts: the two reads composed, and in `bank-api` the four use cases. No setting and no health check is added;
- in `Testing`: an account that holds money, and the check of the subledger, which every test that posts runs beside the check of the ledger.

When CL7 has landed, the repository has one new file, `database/schema/0017_kept_balances.sql`, and no new folder. It adds no project and no package, and no project gets a new reference.

It leaves these to later items:

- a value date that a caller gives, the refusal of one that is before the account was opened, the balance of an account on a value date, and the balance as the books stood at the close of a business date: CL4. In CL7 no caller gives a value date, and the only balance of an account is the kept balance (R8);
- holds, account freezes and the states of an account, with the reasons of a refusal that they bring, and what a reversal does on a closed account: CL5. In CL7 the available balance is the kept balance (R14);
- the trial balance, and the comparison of the subledger with the GL as a read that an operator asks for: [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md). CL7 builds the comparison as a check of the tests (R24);
- a posting to an account of another kind than a movement, such as interest and tax, and a posting to an account that is made in its caller's own transaction or for many accounts at once: PE2 and PE4 (R11, R13);
- which GL account an adapter books a payment against, and how it knows that GL account: [MG1](mg1-the-new-core-as-the-second-backend.md) R5 and R22 (R15);
- what a migration books, and the migration transit account: [MG3](mg3-the-load-path-in-the-new-core.md) R7, R9 and R16;
- an overdraft: not planned (CL roadmap, section 6);
- a read over many accounts at once: the item that needs one (ADR 0001 point 20).

### The choices the roadmap and ADR 0008 left

The CL roadmap left "who may ask for a reversal" in row 15 of its section 7 to this spec, and ADR 0008 left what its points 20, 27 and 46 name. Rows 13 and 19 of the roadmap are decided as directions, and this spec fixes their tables and their steps.

| Choice | Decided | Rule |
|---|---|---|
| Where the kept balance is (row 19; ADR 0008 point 36) | In a table of its own, `core.AccountBalance`, with one row for each account: the **balance row**. The row of an account stays written once (CL2 R2). | R2, R8 |
| What else the balance row holds | The last line number of the account. The next line number is taken from it, under the lock that the posting holds already (ADR 0008 point 12). | R8, R10 |
| When the balance row is made | When the account is opened, by the opening, with a balance of zero. The script makes one for each account that exists when it is applied. So every account has one, and a posting never makes one. | R2, R8 |
| What the update lock on an account is taken on (ADR 0008 points 36 and 37) | The balance row. No row of `core.Account` is locked: nothing of it changes. | R9 |
| Which GL accounts may be the other side of a credit or a debit (row 13; ADR 0008 point 46) | Any GL account of the chart that has no subledger and is in the currency of the money. The caller names it. The ledger refuses another, for a reason of bookkeeping, and `Core.Accounts` looks at nothing of it. The core keeps no record that says which GL account is a settlement account. | R11, R15 |
| What a credit, a debit and a transfer are, as postings | Two lines each, of one `Money`, in a fixed order, with the kind `movement`. A transfer is one posting between two accounts, with no GL account that the caller names (ADR 0008 point 45). | R12 |
| A transfer from an account to itself | Refused, `sameAccount`. | R14 |
| What a debit is checked against | The available balance, which in CL7 is the kept balance. A debit that leaves the account at zero is taken. A credit is never checked. | R14 |
| The reasons of the bank's business, their words and their order | `unknownAccount`, `sameAccount`, `wrongCurrency`, `insufficientFunds`, in this order, each with what it found. CL4 and CL5 put four more between the last two (R14). | R14 |
| How a caller tells the two kinds of refusal apart (CL roadmap, principle 7) | In code they are two answers of two types: one holds a reason of `Core.Accounts`, the other the ledger's reason, unchanged. On the wire both are the result `refused`, with a field `reasonKind` that says `business` or `bookkeeping`. | R13, R21 |
| A repeat, and the reasons of the bank's business (ADR 0008 point 17) | A reason of the bank's business is looked for only when no posting holds the posting reference. A request under the reference of a posting is answered from that posting, by the ledger, whatever the account holds now. | R13 |
| Two requests at once under one reference (ADR 0008 point 20) | With one content they name the same accounts, so the lock makes them one after the other, and the second finds the posting of the first. With two contents the key lets one be written, and the use case of the other is run once more (CL3 R1). The kept balance moves once. | R17 |
| Who may ask for a reversal (row 15; ADR 0008 point 27) | Whoever calls the use case of `Core.Accounts`. It is the one use case of the new core that reverses, for a posting that names an account and for one that names none. In CL an operator calls it, through its route, and nothing else does. | R16 |
| Where the route of a reversal is | In the table of `Core.Accounts`, at the path that it has: `POST /operator/core/reversals`. An operator does not have to know whether a posting names an account. The ledger's use case of a GL reversal goes, with the answer "names an account". | R5, R6, R21 |
| How the engine is given the line numbers of a reversal | With the request: for each line of the posting to reverse that names an account, the place and the line number that the reversal's line takes. `Core.Accounts` reads the posting first, which never changes, and takes the numbers under its locks. | R5, R16 |
| A reversal and the money (row 15) | Decided by ADR 0008 point 25: a reversal is not checked against the available balance. In CL7 a reversal has no reason of the bank's business at all. From CL5 on it has one, the closed account ([CL5](cl5-holds-account-freezes-and-account-states.md) R8). | R16 |
| What the answer of a posting holds | What the ledger's does: the posting id, the booking date and the value date. It holds no balance: an account is read for that. | R13 |
| The form of an operator's references | `OP-`, as on the ledger's routes (CL3 R25). | R21 |
| The read of an account's lines (ADR 0008 point 41) | `Core.Accounts` gives it: the lines after a line number, at most 100, with the kept balance, the available balance and the last line number, read as one picture. The ledger reads the lines, in the transaction of the picture. | R1, R7, R19 |
| How a reader says how far it has read, on an operator route | In the path: no operator route names a query parameter, and the frame refuses each (CH2 R58). | R21 |
| The second check of the tests (ADR 0008 point 50) | A check of its own beside the check of the ledger: the line numbers, the kept balances and the subledger. A test of the engine that gives a line an account of its own making runs the check of the ledger alone. | R24 |

### What was found while this spec was written

No code was changed for this spec. The script under "Tables" was run on the test server, SQL Server 2022, on 2026-12-24, after the scripts `0013` to `0016`, in a database made for the trial and dropped after it, and two things more were tried there. The rest was read in the repository.

- **The script does what it is there for.** Two accounts that were there before it each had a balance row afterwards, with a balance of zero and the last line number 0. As a member of `core_module`, a third account was inserted and then its balance row, and a balance row was updated, also to a balance below zero. A `DELETE` of a balance row was refused with error 229. A second row for one account was refused with error 2627. A row for an account id that no account has, a row in another currency than its account's, and a last line number below zero were refused with error 547. An `UPDATE` and a `DELETE` of an account were still refused with error 229.
- **The lock holds one account and no other.** While one transaction held a balance row with `UPDLOCK` and `ROWLOCK`, a second took the row of another account with the same hints at once, and read the held row with no hint at once. Its request for the held row with the hints was not granted, and ended with error 1222 after its lock time-out. So postings to one account are made one after the other, postings to other accounts do not wait, and a read of a balance waits for nothing (R9, R18).
- **A `SNAPSHOT` transaction gives the balance row and the lines as one picture.** A transaction at `SNAPSHOT` read a balance row. Another transaction then wrote a posting with a line for that account, moved the balance row, and committed. The first transaction then read no line for the account and the balance row as before. After it had ended, both were read as the second left them. The two tables belong to two projects, so the picture needs one transaction that both read in (R1, R19).
- **`Platform` has no such transaction yet.** A module transaction is begun at `READ COMMITTED`, to be written in (CL1 R3). The ledger's read of the chart begins a `SNAPSHOT` transaction on a context of its own, which no second project can join. R1 adds the picture, once, for every core project. CL6 will need it too: the comparison of the subledger with the GL reads the tables of both projects (ADR 0008 point 40).
- **The engine does not count a line number as content** (CL3 R15). So a repeat that `Core.Accounts` hands on with the next line numbers of today is still told "already posted", and `Core.Accounts` can leave the question of content to the ledger.
- **The engine cannot be asked "does a posting hold this reference" without being asked to post.** But the ledger reads a posting by its reference (CL3 R21), and sees what has committed. After the lock on the account is taken, that is every posting that an earlier holder of the lock made. So step 3 of R13 needs no new question of the ledger: its read is given the module transaction of the use case, and is made in it.
- **A GL reversal cannot give line numbers.** The ledger's use case knows no account, and cannot take a lock on one. With the answer "names an account" gone, as CL3 R19 says it goes, that use case could reverse only some postings, and its route would send an operator to another route for the rest. So the use case goes, and the route moves (R6, R21). ADR 0007 point 41 puts the code of a route with its use case, which is now in `Core.Accounts`.
- **CL2 says that an opening writes nothing but the account, and that an account holds no record of money** (CL2 R11 and R12). Both change: an opening writes the balance row too (R8).
- **Accounts may exist before the script is applied.** A local bank that was not reset has the accounts that an operator opened under CL2. None has a posting line: until CL7 no posting could name an account but one that a test made up, on a database of its own. So the script gives each a balance row of zero, and that is true of each (R2).
- **No operator route names a query parameter, and the frame refuses each** (CH2 R58). So the line number after which a reader asks is a part of the path (R21).
- **Some tests of CL3 give a line an account that nobody opened**, on fresh test databases (CL3 R18 and R27). The second check would fail on them: such an account has no balance row. So the second check is a check of its own, and those tests run the first alone (R24).
- **The amounts of an account add up without a limit of their own.** A `Money` holds at most 15 digits before the point (ADR 0004 point 9), and a kept balance is one `Money`. A posting that would take it past that fails as a fault, and writes nothing.

## Rules

The words of CL1, CL3 and CL2 hold here: the business date, taking the business date, taking business, a module transaction, a use case, "try again later", who asks, the chart, a GL account that has a subledger, the posting engine, the place of a line, a repeat, the narrative, a GL posting, the rule, an account that stands under a GL account. Words added below.

- **A posting to an account** is a posting with a line that names an account.
- **The balance row** of an account is its row of `core.AccountBalance`: its kept balance and its last line number (R8).
- **The lock on an account** is the update lock on its balance row (R9).
- **An account posting** is one of three use cases: **a credit**, **a debit** or **a transfer** (R11). With **a reversal** (R16) they are the four use cases that post.
- **The other side** is the GL account that a credit or a debit names beside the account (R11).
- **A refusal of the bank's business** is the answer of `Core.Accounts` when it does not allow a posting (R14). **A refusal of bookkeeping** is the ledger's (CL3 R14). Neither records anything.
- **A picture** is a read that sees the database as it was at one moment (R1).

### `Platform`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **A picture.** `Platform` runs a function in a module transaction in a third way, for a read that needs one picture of the tables of more than one project. The transaction is begun at the isolation level `SNAPSHOT`, which every database of the bank allows (SK2 R8). Each project makes its `DbContext` in it as CL1 R3 says, and every statement of every such context reads the database as it was at one moment, the moment at which the first of them read, whatever commits while the run goes on. A picture takes no lock on a row and waits for none. It is for reading: the transaction is rolled back when the function has ended, whether it ended well or threw, so nothing that was written in it by mistake stays. The function is run once, and a failure reaches the caller as it is. The new core's runner of module transactions gives the picture, for every core project. The two runs of CL1 R3 and CL3 R1 stay as they are. This adds to CL1 R3. | ADR 0002 points 8, 24 and 40; ADR 0008 points 40 and 41; CL1 R3 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R2 | **The script.** `database/schema/0017_kept_balances.sql`, owned by `Core.Accounts`, does three things. It adds one unique key to `core.Account`, over the account id and the currency. That key says nothing new of an account: the id alone is unique already. It is there for the foreign key of a balance row to point to. It creates one table in the module schema `core`, `core.AccountBalance`. And it inserts one row of that table for each account that exists, with a kept balance of zero in the account's currency and the last line number 0: no account that was opened before this script has a posting line, since nothing could name one. It inserts no other row. If another script has taken the number `0017` on `master` first, this one takes the next free number (ADR 0002 point 14). | ADR 0002 points 14 to 17; ADR 0008 point 36; CL2 R1 | Script tests (SK2 R31 to R39; CH2 R12) |
| R3 | **The rights, and what the database keeps of a balance row.** The script denies `DELETE` on `core.AccountBalance` to `core_module`. The module login inserts a balance row and updates one: it is the one table of the new core's books that is updated in place (ADR 0008 point 36). There is one balance row for an account at most. It is of an account that exists, and in that account's currency: one foreign key over the two keeps both. Its last line number is not below zero. Its kept balance may be below zero, but for a closed account, whose row the database keeps empty. [CL5](cl5-holds-account-freezes-and-account-states.md) adds four columns, for the amount on hold, the account state and the account freeze in place, and its R3 says what the database keeps of them. The database does not keep these: that every account has a balance row; that a kept balance is the credits less the debits of the lines that name its account; that a last line number is the number of those lines, and the highest of their line numbers; that the line numbers of an account have no gap; and that a line which names an account names one that exists, in the line's currency, and against the GL account that the account stands under. Code keeps them (R8, R10, R12, R16), and the check of R24 holds every test to them. | ADR 0008 points 3, 12, 36 and 50, and "What is left open"; ADR 0002 points 13 and 17; ADR 0004 points 7, 12 and 13 | The database; R8 to R16; the check of R24 |
| R4 | **The model.** `AccountsDbContext` maps `core.AccountBalance` beside the three tables of CL2 and, from [CL5](cl5-holds-account-freezes-and-account-states.md) on, the five that it adds (its R4), and still no table of the ledger. The kept balance is mapped as CH2 R7 says of an amount, and is read back with the currency of its own row. So is the amount on hold. This changes CL2 R4. | ADR 0002 point 22; ADR 0004 points 12, 13 and 15; CH2 R7 and R13; CL2 R4 | Script tests (CH2 R13); tests |

### The ledger

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **Reversing, with line numbers.** The operation of CL3 R19 is given one thing more: the line numbers that the reversal's lines take, each with the place of its line. A caller gives one for each line of the posting to reverse that names an account, and none for another line. For a posting none of whose lines names an account it gives none. The steps 1 to 4 of CL3 R19 are as they were, and answer whatever numbers were given: a repeat is told "already posted" though the caller came with other numbers than the reversal holds, since a line number is not content (CL3 R15). Step 5, the answer "names an account", goes. In its place the engine looks at the numbers: when they are not for exactly the places whose lines name an account, it throws, and writes nothing. That is a mistake of the calling code and not a refusal. At step 6 a line of the reversal that names an account is written with the account of the line that it reverses and with the line number that was given for its place. The engine does not ask whether a number is the next one of its account: it cannot (CL3 R18). So a posting that names an account can be reversed, by a caller that knows accounts, and the only such caller is `Core.Accounts` (R16). This changes CL3 R19. | ADR 0008 points 12, 21 to 26 and 37; ADR 0001 points 18 and 19; CL3 R15, R18 and R19 | Tests; review, for a caller of the engine that is not `Core.Accounts` and gives a line number |
| R6 | **The GL reversal goes.** The use case "a GL reversal" of CL3 R20 is removed, and `POST /operator/core/reversals` leaves the table of `Core.Ledger`, which then holds eleven routes. That use case knows no account and can give no line number, so with R5 it could reverse only a posting that names none, and an operator would have to know which kind a posting is before asking. From CL7 on every reversal is asked for at `Core.Accounts` (R16), at the same path (R21). The use case "a GL posting" of CL3 R20 stays as it is, with its route. The engine still reverses a posting that touches only GL accounts for any caller that comes with no line number (ADR 0008 point 26), and no use case of the ledger does so. What CL3 R23 says of logging a reversal is now R20's. This changes CL3 R20, R23, R24, R25 and R26, and CL1 R25. | ADR 0008 points 25 to 27; ADR 0001 point 19; ADR 0007 point 41; CL3 R19 and R20 | Tests |
| R7 | **The lines of an account.** The ledger's public interface has a read that is given a module transaction, an `AccountId`, a line number to read after, which is 0 or above, and how many lines to give at most, which is 1 or above. It gives the lines that name the account and whose line number is above the one given, in the order of their line numbers, the lowest first, and no more of them than was asked for. Each line is given with its line number, its side and its money, and, since [MG1](mg1-the-new-core-as-the-second-backend.md) R9, with its place in its posting, from 1; and with these of its posting: the posting id, the posting reference, the posting kind, the booking date, the value date, the system time, the narrative when there is one, and the id of the posting that it reverses when it is a reversal. It is not given with the posting that reverses its posting: everything of a line is the same whenever it is read, so what a reader has read never changes (ADR 0008 point 12). The read takes no lock and changes nothing. It reads in the transaction that it is given, so in a picture it is part of the picture. It does not ask whether the account exists: for an id that no line names it gives no line. It reads by the index of an account and its line number (CL3, "Tables"). | ADR 0008 points 9, 12 and 41; ADR 0001 point 20; ADR 0002 point 40 | Tests |

### The balance of an account

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **The balance row.** `Core.Accounts` keeps one balance row for each account. It holds the **kept balance**, a `Money` in the account's currency, which is the credits less the debits of every line that names the account, and may be below zero; and the **last line number**, which is the line number of the last of those lines, and 0 for an account that no line names. The opening of an account (CL2 R12) writes the balance row at its step 6, with the account, in the same module transaction: a kept balance of zero and the last line number 0. The row also holds the amount on hold, the account state and the account freeze in place, which no posting writes ([CL5](cl5-holds-account-freezes-and-account-states.md) R5). And since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R5) it holds the date since which the account is **unused**: the latest of its opening date, the booking date of its last credit, debit or transfer, and the business date on which it was last made open again. The opening writes its opening date, and a taking on the day that the account brings ([MG3](mg3-the-load-path-in-the-new-core.md) R18). So an account is still opened with no money, and every account has a balance row from the moment it is there. An account that is taken on gets its balance row with what its opening posting gives it, a kept balance and the last line number 1, or zero and 0 when it brings no money ([MG3](mg3-the-load-path-in-the-new-core.md) R16). After that only R10 moves the kept balance and the last line number, and R10 and a change of state to `open` move that date. The row is never removed. The kept balance is not part of the ledger and holds nothing that the posting lines do not say (ADR 0008 point 36). It is the balance of an account with no date named. The balance on a value date is not kept: it is added up from the lines each time ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R12). This changes CL2 R11 and R12. | ADR 0008 points 12, 34 and 36; ADR 0001 points 19 and 20; CL2 R11 and R12 | The database, for one row of an account; tests; the check of R24 |
| R9 | **The lock on an account, and the order of locks.** A use case that posts to an account takes the lock on that account before it reads anything of the account that it decides by: it reads the balance row with an update lock on that one row, and holds the lock to the end of its module transaction. It does so for every account that its posting names: for a credit too, and for a reversal, though neither is checked against a balance, because each takes a line number and moves the kept balance. The locks have one order. First the business date lock, in shared mode, by taking the business date (CL1 R13). Then the accounts, in ascending order of their account ids, each by a statement of its own. Then anything else, which for the use cases of CL7 is nothing. No row of `core.Account` is locked: nothing of it changes. So postings to one account are made one after the other, and postings to different accounts do not wait for each other. Two transfers at once between the same two accounts, in opposite directions, wait for each other and do not deadlock. A use case that lost a lock is run again (CL1 R3 and R4). This is the first use of the place that CL2 R14 leaves for the lock on an account. | ADR 0002 points 39, 41 and 42; ADR 0008 point 37; ADR 0001 point 19; ADR 0003 point 22; CL roadmap, principles 3 and 6; CL2 R14 | Tests |
| R10 | **Line numbers, and moving the balance.** Under the lock, `Core.Accounts` works out the line numbers that the lines of a posting take: the lines that name one account take the numbers after the account's last line number, one by one, in the order of their places. It gives them to the engine with the posting (CL3 R18; R5). When the engine has answered **posted**, and only then, it writes the balance row of each account that the posting names, in the same module transaction: the kept balance, raised by the credits and lowered by the debits of the lines that name the account, and the last line number, which is the last number that those lines took. For an account posting (R13) it also writes the booking date, as the date since which each of these accounts is unused ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5): it is a use of them. A reversal (R16) and a bank posting ([PE2](pe2-accrual-and-interest-payment.md) R11) are no use, and leave that date as it is. When the engine answered anything else, nothing of a balance row is written: "already posted" moves nothing, since the posting moved the balance when it was made. Both sums are domain code. The operation that takes accounts on ([MG3](mg3-the-load-path-in-the-new-core.md) R19) works out the first balance row of an account by the same sums. No other code of the bank writes a kept balance or a last line number, and none takes a line number from `IDENTITY` or from a `SEQUENCE`. When the use case fails after the engine has written, nothing of either stays: they are one transaction. | ADR 0008 points 12, 32, 36 and 37; ADR 0005 point 10, as the pattern; ADR 0001 points 19 and 21; CL3 R15 and R18 | The database, for one line of an account and a line number; tests; the check of R24; review, for a kept balance that is written by another path |

### The use cases that post

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **What a caller gives of an account posting.** Of a credit and of a debit: a posting reference (CL3 R11); an account number, which the rule has read (CL2 R9); a `Money` greater than zero; the GL account number of the other side; a value date, or none ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R8); a narrative, or none; and the name of who asks. Of a transfer: a posting reference; the account number of the account that the money leaves, and that of the account that it goes to; a `Money` greater than zero; a value date for both accounts, or none; a narrative, or none; and the name of who asks. A caller gives no booking date: it is the ledger's. It gives no posting kind: the kind of an account posting is `movement` (CL3 R12). What the bank posts to an account by itself, such as an interest payment, is no account posting but a **bank posting** ([PE2](pe2-accrual-and-interest-payment.md) R11), which has a kind of its own. It gives no account id and no line number. A value outside its form makes no request: a route refuses it with `invalidRequest` (R21), and in code it is a mistake of the caller and not a refusal. Each kind of caller makes its references in a form of its own (ADR 0008 point 15). | ADR 0008 points 6, 8, 10, 14, 15, 28 and 43 to 45; ADR 0004 points 7 and 10; ADR 0003 point 22; CL3 R11 and R12 | Tests |
| R12 | **The lines of an account posting.** Each of the three is a posting of two lines, both of the money that the caller gave. **A credit**: at place 1 a debit of the other side, which names no account; at place 2 a credit of the GL account that the account stands under, which names the account. **A debit**: at place 1 a debit of the GL account that the account stands under, which names the account; at place 2 a credit of the other side. **A transfer**: at place 1 a debit of the GL account that the first account stands under, which names that account; at place 2 a credit of the GL account that the second account stands under, which names that one. The two accounts of a transfer may stand under one GL account or under two. So a credit raises the balance of the account and a debit lowers it (ADR 0008 point 4), money that moves between two accounts of the bank is one posting with no GL account between them that the caller names (ADR 0008 point 45), and the line that names an account is always against the GL account of that account. These lines, with the kind `movement`, are the content by which the ledger tells a repeat (CL3 R15): the same reference with another account, another amount, another other side, or as a debit where the first was a credit, is other content. | ADR 0008 points 3, 4, 6, 16, 43 and 45; CL3 R15 and R18; CL2 R11 | Tests; the check of R24 |
| R13 | **An account posting, step by step.** Each of the three use cases is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date (CL1 R13). (2) It reads each account that the request names, by its account number, and takes the lock on each one that is there (R9). (3) It reads the posting that holds the posting reference, by the ledger's read (CL3 R21), in its own module transaction. When there is one, the answer is the ledger's, from that posting (CL3 R15), and nothing of steps 4 and 5 is looked at. When every account that the request names is there, the use case gives the engine the lines of R12 and the value date as asked, and gives back what it answers: **already posted**, with the id and the dates of the posting, or a refusal of bookkeeping, `referenceUsed`. When an account is not there, the request has the content of no posting, and the answer is `referenceUsed`, with the id of the posting that holds the reference. (4) When the core is not taking business, the answer is "try again later". (5) It answers with **a refusal of the bank's business**: the first reason of R14 that holds. (6) It gives the engine the posting: the reference, the kind `movement`, the value date as asked, who asks, the narrative, and the lines of R12 with the line numbers of R10. When the engine answers **posted**, the use case moves the balance (R10), and answers **posted**, with the posting id, the booking date and the value date, which is the booking date when the caller gave none ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R8). Any other answer of the engine is given back as it is, and nothing moves: a refusal of bookkeeping (R15); or, when another request under the same reference has committed since step 3, what CL3 R15 says of it. Nothing is written before step 6. So a request under the reference of a posting is answered from that posting whatever the state of the business date, whatever the account holds by now, and whatever has become of the account (ADR 0008 point 17). The answer holds no balance. The four answers are four different things to a caller in code: posted, already posted, a refusal of the bank's business with a reason of R14, and a refusal of bookkeeping with the ledger's reason, unchanged. "Try again later" is neither refusal (ADR 0008 point 49). A posting to an account that is made in its caller's own transaction, or for many accounts at once, is a bank posting ([PE2](pe2-accrual-and-interest-payment.md) R11): it takes the lock, the line number and the kept balance as an account posting does, and is refused only for an account that nobody has, money in another currency than the account, and a closed account. | ADR 0001 points 18, 19 and 21; ADR 0008 points 16 to 20, 37 and 47 to 49; ADR 0002 points 38, 39 and 42; ADR 0003 points 22, 23 and 33; CL1 R13; CL3 R1, R13 to R16 and R21; CL roadmap, principles 3, 6 and 7 | Tests; review, for a posting to an account that is made past `Core.Accounts` |
| R14 | **The reasons of the bank's business**, in the order in which an account posting looks for them. `unknownAccount`, with the account number: no account has it. For a transfer the account that the money leaves is looked at first. `sameAccount`: the two account numbers of a transfer are one. `wrongCurrency`, with the account number and the currency of that account: the money is in another currency. For a transfer the account that the money leaves is looked at first, so the two accounts of a transfer are in the currency of the money, and in one currency. `valueDateBeforeOpening`, with the account number and the opening date of that account: the value date as asked is before the date on which the account was opened ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R9). For a transfer the account that the money leaves is looked at first. `accountClosed`, with the account number: an account that the request names is closed ([CL5](cl5-holds-account-freezes-and-account-states.md) R7). `accountFrozen`, with the account number, the id of the account freeze and what it blocks: the account that the money leaves has an account freeze in place, of either kind, or the account that the money comes into has one that blocks all activity. For each of the two the account that the money of a transfer leaves is looked at first. `accountDormant`, with the account number: the account that the money leaves is dormant. `insufficientFunds`, with the available balance: the money of a debit, or of a transfer for the account that the money leaves, is more than the **available balance** of that account, read under the lock. The available balance is the kept balance less the amount on hold ([CL5](cl5-holds-account-freezes-and-account-states.md) R5). A debit of exactly the available balance is taken, and leaves what is on hold and nothing more. A credit is never checked against a balance, and neither is the account that a transfer goes to. An account whose balance is below zero, which only a reversal can leave it at (R16), takes a credit and no debit. Since 2026-12-29 there is one more, the last: `unusedSinceLaterDate`, with the account number and the date since which that account is unused, when that date is after the business date ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5). For a transfer the account that the money leaves is looked at first. No use case leaves an account so, and a taking on refuses an account that would be ([MG3](mg3-the-load-path-in-the-new-core.md) R14): only a row that was put right by hand may. There is no other reason. A refusal names one reason and what it found. It writes nothing, so it uses up no posting reference and no line number: the same request is posted when what was wrong has been put right. | ADR 0008 points 19, 33, 42 and 48; ADR 0001 point 19; ADR 0004 points 5 and 7; CL roadmap, principle 7 and section 6 | Tests |
| R15 | **The other side, and the reasons of bookkeeping that an account posting can meet.** `Core.Accounts` looks at nothing of the other side: whether it may take the line is a rule of bookkeeping, and the ledger's to keep. The engine's refusal is given to the caller unchanged, with the place that it names: the other side is at place 1 of a credit and at place 2 of a debit (R12). `unknownGlAccount`: the chart has no GL account of that number. `wrongCurrency`, with the currency of the GL account: the other side is in another currency than the money. `missingAccount`: the other side has a subledger, so its line would have to name an account; money moves from one account to another by a transfer. `referenceUsed` is R13's. `valueDateAfterBusinessDate` is CL4's, for a value date that the caller gave ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3); a value date before the first business date is refused by `Core.Accounts` before the ledger is asked, since no account was opened before that date. The lines of R12 cannot be refused for another reason: they are two, they balance, and the line that names an account is against the GL account of that account, which is in its currency (CL2 R3). So the other side of a credit or a debit is any GL account of the chart that has no subledger and is in the currency of the money. For money that comes from outside the bank or leaves it, that is the settlement account of the currency (ADR 0008 point 43): the caller names it, and the core keeps no record that says which GL account is one. A later roadmap that books interest, tax or a migration names its GL accounts in the same way (ADR 0008 point 46): the migration transit account of a taking on is named by the caller, for each currency, and nothing in the chart says which GL account is one ([MG3](mg3-the-load-path-in-the-new-core.md) R7). | ADR 0008 points 43 to 47; ADR 0001 point 18; CL3 R13 and R14; CL roadmap, section 7, row 13 | Tests |
| R16 | **Reversing through `Core.Accounts`.** `Core.Accounts` has a use case that reverses a posting, whether or not it names an account. It is given a posting reference, the id of the posting to reverse, a narrative or none, and the name of who asks. It is one module transaction, run in the way of CL3 R1. (1) It takes the business date. (2) It reads the posting to reverse, by the ledger's read (CL3 R21), in its own module transaction, as it does at step 3. Nothing of that posting ever changes. When there is one, the use case takes the lock on each account that its lines name, in the order of R9, and works out the line numbers of the reversal's lines (R10). (3) It reads the posting that holds the posting reference, by the same read. When there is one, it goes on at step 6, and the engine says what the repeat is told. (4) When the core is not taking business, the answer is "try again later". (5) When the posting to reverse has another kind than `movement`, the answer is a refusal of the bank's business, `notAMovement`, with the kind ([PE2](pe2-accrual-and-interest-payment.md) R12): the bank's own postings are not taken back by a reversal alone, and an opening posting is not taken back at all ([MG3](mg3-the-load-path-in-the-new-core.md) R10). When an account that the posting to reverse names is closed, the answer is a refusal of the bank's business, `accountClosed`, with the number of the first such account in the order of the places of the lines ([CL5](cl5-holds-account-freezes-and-account-states.md) R8). It is given before the ledger is asked. (6) When step 2 found no posting and step 3 none that holds the reference, the answer is `unknownPosting`, the ledger's reason, from the ledger's read, and the engine is not asked: the engine reads in the transaction, and a posting that was recorded since step 2 would be one for which the use case took no lock and worked out no line number. In every other case it gives the engine the reversal (R5): with those numbers, or with none when no line of the posting names an account, or when the request is a repeat and no posting has the id. (7) When the engine answers **posted**, the use case moves the balance of each account (R10), by the reversal's lines, which have the sides exchanged: an account that the posting credited is debited. It answers posted, with the id and the dates of the reversal. Any other answer of the engine is given back as it is, and nothing moves: already posted, a refusal of bookkeeping (`isAReversal`, `alreadyReversed`, `referenceUsed`), or not taking business, for which the use case gives "try again later". A reversal has two reasons of the bank's business, those of step 5. It is not checked against the available balance and is not refused for lack of money: it corrects the bank's own books, and the kept balance may go below zero by it (ADR 0008 point 25). Neither an account freeze nor a dormant account stands in its way ([CL5](cl5-holds-account-freezes-and-account-states.md) R8). **Who may ask.** This is the one use case of the new core that reverses a posting, and whoever may call `Core.Accounts` may call it. In CL the only caller is an operator, through the route of R21. A later item that reverses a posting of its own says so in its spec. A reversal is not how money goes back to someone (ADR 0008 point 27). | ADR 0008 points 21 to 27 and 37; ADR 0001 points 19 and 21; ADR 0004 point 7; CL3 R15, R19 and R21; CL roadmap, section 7, row 15 | The database, for one reversal of a posting; tests |
| R17 | **Two at once.** Two postings that name one account are made one after the other, by the lock (R9): the second reads the balance row as the first left it. So of two debits at once that the account can cover one of, one is posted and the other is refused, `insufficientFunds`; and of two credits at once both are posted, with two line numbers that follow each other. Two requests at once under one posting reference with one content name the same accounts: the second waits for the lock, finds the posting of the first at step 3 of R13, and is told already posted, and the kept balance has moved once. Two at once under one reference that name different accounts do not wait for each other at step 2. The key of the reference lets one be written, and the use case of the other is run once more (CL3 R1 and R16), finds the posting, and is refused, `referenceUsed`. Nothing of its first run stays, its balance row included. Of two reversals at once of one posting, under two references, one is posted and the other is refused, `alreadyReversed`: when the posting names an account by the lock, and otherwise by the key (CL3 R16). None of these ever gets a fault. Postings that name different accounts under different references do not wait for each other: each holds the business date lock in shared mode. | ADR 0008 points 20, 22 and 37; ADR 0002 points 39, 41 and 42; ADR 0003 point 22; CL3 R1 and R16 | The database; tests |

### Reading

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **Reading an account, with its balance.** The read of CL2 R13 also gives the **balance** of the account, which is its kept balance; its **available balance**, which is that less the amount on hold; and its last line number. It also gives what the account is now ([CL5](cl5-holds-account-freezes-and-account-states.md) R18). It gives the balance with no date named; the balance on a value date is a read of its own ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R12). The account, its balance row and its account freeze in place are read by one statement. The read takes no lock and waits for none: it gives the balance as the last posting that committed left it. It is answered whatever the state of the business date. This changes CL2 R13. | ADR 0008 points 34, 36 and 42; ADR 0002 point 40; ADR 0007 point 30; CL2 R13 | Tests |
| R19 | **Reading the lines of an account.** The public interface of `Core.Accounts` has a read that is given an account number, which the rule has read, and a line number to read after, which is 0 or above. In one picture (R1) it reads the account, its balance row, and, through the ledger (R7), the lines of the account after that line number, 100 of them at most. It gives **unknown account**, or: the account number, the currency, the balance, the available balance ([CL5](cl5-holds-account-freezes-and-account-states.md) R5), the last line number, and the lines. So the lines and the balance are one picture (ADR 0008 point 41): when the last line that is given has the last line number, the balance is the sum of every line up to it, and the reader has missed nothing. When the last line that is given has a line number below the last line number, there are more, and the reader asks again, after the line number of that line. What it was given before is the same then: an account's lines only grow, at the end. A line number above the last gives no line. The 100 is written once, in the code of `Core.Accounts`. The place of each line is passed on as the ledger gives it ([MG1](mg1-the-new-core-as-the-second-backend.md) R9), and the operator route does not show it. The read takes no lock, and is answered whatever the state of the business date. | ADR 0008 points 12, 36 and 41; ADR 0002 point 40; ADR 0001 point 20; ADR 0005 points 18, 22 and 28, as what a backend will be asked for; CL roadmap, principle 5 | Tests |
| R20 | **What is logged.** One entry of level `Information` each, by the use case, after its transaction has committed: when an account posting or a reversal is posted, with the word for the use case, which is `credit`, `debit`, `transfer` or `reversal`, the posting id, the posting reference, the account number or the two, the booking date, the value date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R13) and who asked, and for a reversal the id of the posting that it reverses; and when one is refused, with the reference and the reason, also when that is the `accountClosed` of a reversal. A refusal with `referenceUsed` is logged at level `Warning` (CL3 R23). A repeat that is told already posted logs nothing. A use case that is run once more logs once. No entry holds an amount, a balance, a narrative or the name of a customer, and none holds a connection string. CL7 adds no metric. | CL3 R23 and CL2 R15, as the pattern | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **The routes.** The table of `Core.Accounts` (CL2 R16) gets five routes, and then holds nine; from [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R14 on it holds eleven, and from [CL5](cl5-holds-account-freezes-and-account-states.md) R22 on seventeen, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R16 on nineteen. `POST /operator/core/credits`, `POST /operator/core/debits` and `POST /operator/core/transfers` call the three use cases of R13, each with the value date that the request gives, or none ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R14). `POST /operator/core/reversals` calls the use case of R16: the path is the one that the ledger's table had (R6), and the request is the same. `GET /operator/core/accounts/{accountNumber}/lines/{afterLineNumber}` gives the read of R19. `GET /operator/core/accounts/{accountNumber}` gives the read of R18, with three fields more, and with three of [CL5](cl5-holds-account-freezes-and-account-states.md) R22 beside them. Each `POST` is given the operator's name by the frame, as who asks. Each is harmless to repeat by its posting reference, as CL3 R25 says of a posting: it takes no request id, the posting is the record, the same reference with the same content is told the posting that the first made, and the same reference with other content is the result `refused`, with `referenceUsed`, and never the error `requestIdReused`. A posting reference of these four routes is an operator's: `OP-` and then 1 to 32 letters, digits and hyphens (CL3 R25). A request that is refused records nothing. A refusal is the result `refused`, with `reasonKind`, which is `business` for a reason of R14, and for the `accountClosed` and the `notAMovement` of a reversal (R16), and `bookkeeping` for a reason of the ledger, and with `reason` and the fields of that reason. A value outside its form is refused with `invalidRequest` before anything is read: a posting reference, an account number that the rule does not read, an amount, a GL account number, a value date, a narrative, a posting id or a line number. An amount of zero or below is outside its form. A posting id is written as digits, with no sign and no leading zero, and so is a line number, but that `0` is one. Each route does nothing but call `Core.Accounts` and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. `docs/operator-routes.md` gets a row and a `curl` request for each new route, and the row of a reversal names this spec, in the commit that adds or moves the route (CH2 R63). This changes CL2 R16 and CL3 R25. | ADR 0007 points 3, 7 to 9, 22 to 25, 28 to 31, 38, 41, 43 to 46 and 48; ADR 0008 points 14 to 19; CL roadmap, section 7, row 5, and principle 10; CL2 R16; CL3 R25 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **Composing.** Both hosts compose, with the ledger, the read of R7, and, with `Core.Accounts`, the reads of R18 and R19. `bank-api` also composes the four use cases of R13 and R16, which its routes call, and no longer the ledger's use case of a GL reversal (R6). `bank-worker` runs nothing new: nothing of CL7 is scheduled work. Since [MG1](mg1-the-new-core-as-the-second-backend.md) it composes the credit, the debit and the transfer too, for the new-core adapter (MG1 R6). No setting is added, and no health check. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches an account of the new core. This adds to CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; CL roadmap, principle 13; CL1 R27; CL2 R17; CL3 R26 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The fixture.** `Testing` gives a test an account that holds money: it opens an account in the currency of the money (CL2 R18), which has a product that pays no interest ([PE1](pe1-products.md) R23), opens an asset of that currency with no subledger (CL3 R27), unless the test gives one, and credits the account from it by the use case of R13, as the module login, under the name `test-fixture` and under a posting reference of the fixture's own (CL3 R27). No fixture writes a balance row, or a line that names an account, past the use cases. Two kinds of test write a balance row themselves, each into a fresh database: the tests of what the database refuses (R3), and the test of the check of R24, which writes what the use cases never would. This adds to CL2 R18 and CL3 R27. | ADR 0002 points 27 to 29; ADR 0001 point 46; CL roadmap, principle 2; CL2 R18; CL3 R27 | Tests |
| R24 | **The check of the subledger.** `Testing` holds a second check, written once, which a test runs on a database after its own assertions, beside the check of the ledger (CL3 R28) and the check of the history (CL1 R31). It reads the tables itself, as the module login, in one `SNAPSHOT` transaction, and not through the code that it checks. It fails, with a message that names the account or the GL account, when: an account has no balance row; a line names an account that no account has the id of, or is against another GL account than the one that the account stands under; a line names an account whose opening date is after the value date of the line's posting ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R16); the line numbers of an account do not run from 1 with no gap; the last line number of a balance row is not the number of the lines that name its account; a kept balance is not the credits less the debits of those lines; what a balance row says of holds, of an account freeze and of the account state is not what the records beside it say ([CL5](cl5-holds-account-freezes-and-account-states.md) R25); since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R21), the date since which an account is unused is not the latest of its opening date, the latest booking date of its lines of a movement that is no reversal and the business date of its last change to `open`, or something of its dormancy is not what the rule says; since [MG3](mg3-the-load-path-in-the-new-core.md) (R34), something that was taken on is not as its rules say: an opening posting is not the first line of an account that was taken on, a credit, booked on its opening date under the reference of its batch and its account id, or a customer or an account was taken on with a number that the core issues, for which the check asks the account number rule of the test; or, for a GL account that has a subledger, the sum of the kept balances of the accounts that stand under it is not the balance of the GL account from its posting lines. The last is the comparison of the subledger with the GL (ADR 0008 point 40): its two figures were written by two projects into two tables. The bank makes the same comparison itself when an operator asks for it ([CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R7 and R8). The check does not use that code: it reads the tables with statements of its own, so the one can find a defect of the other. Every test that posts, or that changes anything else of an account, runs both checks, in every test project of the new core, and on the shared test database they read what every test of the run has written. The one exception is a test of the engine that gives a line an account of its own making (CL3 R18 and R27): it runs on a fresh database, and runs the check of the ledger alone. With this check the whole of ADR 0008 point 50 is built. This adds to CL3 R28 and CL1 R31. | ADR 0008 points 40 and 50; ADR 0002 point 40; CL roadmap, principles 8 and 9; CL3 R28 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **The local run.** The AppHost changes nothing. A local bank whose database was made before CL7 gets a balance row of zero for each of its accounts when the script is applied (R2), and needs no reset. Money comes into an account of the local bank by a credit from the settlement account of its currency, `1010-NZD` or `1010-USD` (CL3 R29), and leaves it by a debit against the same. | CL roadmap, closing demo, steps 4 and 5; CL3 R29; CL2 R19 | By hand |
| R26 | **Documents.** [../guides/local-run.md](../guides/local-run.md) says how an account of a local bank gets money. [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: a credit, a debit, a transfer, the reversal of one, the read of an account with its balance, and the read of its lines. `docs/operator-routes.md` gets what R21 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A posting to an account that is made past `Core.Accounts`.** The ledger writes the account and the line number that it is given (CL3 R18). Code of another project that gave the engine a line with an account would write a line with no lock, and move no kept balance. The architecture test cannot see it (ADR 0001, "What is left open"). Review keeps it, and the check of R24 finds what such code left behind in a test.
- **A kept balance that is wrong.** The module login may update a balance row. The comparison of [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R7 and R8 holds a kept balance against its lines, and finds it when an operator asks. Nothing in a running bank looks by itself.
- **The comparison proves that two figures agree**, not that either is right. A posting of a wrong amount is in both (ADR 0008, "What is left open").
- **What an operator may book.** An operator can credit any account from any GL account without a subledger, alone and with no second person: every operator may do everything (ADR 0007 point 19). A wrong one is reversed, and both stay in the books.
- **A settlement account is still not known as one.** A credit from `3010-NZD`, capital, is taken as one from `1010-NZD` is. Which GL account the new-core adapter books a payment against is a setting of the hosts ([MG1](mg1-the-new-core-as-the-second-backend.md) R5).
- **An account below zero.** A reversal of a credit whose money has been spent leaves the account with a balance below zero, though the bank has no overdraft. It then takes no debit, and nothing reports it. What the bank does about the customer is not the core's (ADR 0008, "What it costs").
- **A reversal of a transfer moves the money back whatever the first account's owner wants.** It is the bank's correction, and it asks nobody.
- **A refusal is not remembered** (ADR 0008 point 19). A debit that is refused today for lack of money is posted tomorrow, under the same reference, when the account holds it.
- **The reason that is given is the first that holds.** A transfer between two accounts that are both not there names the first only.
- **Postings to one account wait for each other**, a credit too. An account that takes many postings at once takes them one after the other (ADR 0008, "What it costs"). A transfer holds two accounts.
- **A lock that is not granted in time.** A posting that waits for the lock on an account longer than the lock time-out, three times over, gives "try again later" (CL1 R3). Nothing was written.
- **The ledger's read at step 3 of R13 sees what has committed.** It is made in the module transaction of the use case, which is at `READ COMMITTED` and has written nothing by then: the use case takes no second connection for it. That is enough because it comes after the lock: every earlier posting to the same account under the same reference has committed by then.
- **A repeat takes the locks too.** A request under the reference of a posting waits for the accounts that it names, though it will write nothing.
- **The clock, read twice.** The use case takes the business date, and the engine takes it again (CL3, "What these rules do not see"). On the real calendar the engine may say `due` a moment after the use case was told that the core takes business. Nothing is written, and the caller is told to try again later.
- **A kept balance past fifteen digits.** A posting that would take a kept balance past what a `Money` holds fails as a fault, and writes nothing (ADR 0004 point 9).
- **The picture is as old as its first statement.** The read of R19 gives the account as it was at one moment. A posting that commits while the read runs is not in it, and is in the next.
- **The read of R18 and the read of R19 are two reads.** A reader that calls both may be given two balances, when a posting committed between them.
- **A picture that writes.** Nothing keeps a function that is run as a picture from writing. What it wrote is rolled back (R1).
- **An account that no posting ever named** has a balance row of zero and the last line number 0, and its lines are an empty list.

## Domain types

### In `Core.Accounts`

In the namespace `MyBank.Core.Accounts.Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). They use the public types of the ledger's domain code where the ledger has one: the posting reference, a posting line, the side, the line number, `AccountId`, the GL account number, the narrative and who asks.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| What an account is to a posting | An account id, an account number, a currency, the GL account number that the account stands under, and its opening date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R9) | What R12 and R14 need of an account, and no more. |
| The balance of an account | A kept balance and a last line number; and an amount on hold, an account state, and the account freeze in place or none ([CL5](cl5-holds-account-freezes-and-account-states.md) R5) | R8: the balance is in one currency, and the last line number is 0 or above. The amount on hold is in that currency, and is zero or above. |
| The lines of a credit, of a debit, of a transfer | The account or the two, a `Money`, the other side for a credit and a debit, and a line number for each line that names an account | R12: the two lines, in their order. |
| The next line numbers | A last line number, and the lines of a posting that name the account | R10: for each such line, by its place, the number that it takes; and the last line number afterwards. |
| The balance after a posting | A kept balance, and the lines of a posting that name the account | R10: the kept balance, raised by the credits and lowered by the debits. Nothing else of what the account is moves. |
| The available balance | A kept balance and an amount on hold | R14, and [CL5](cl5-holds-account-freezes-and-account-states.md) R5: the kept balance less the amount on hold. |
| Whether an account covers a debit | An available balance and a `Money` | R14: yes when the money is no more than the available balance. |
| The reason of a refusal | `unknownAccount` with an account number, `sameAccount`, `wrongCurrency` with an account number and a currency, `valueDateBeforeOpening` with an account number and an opening date, `accountClosed` with an account number, `accountFrozen` with an account number, an account freeze id and what the freeze blocks, `accountDormant` with an account number, `insufficientFunds` with an available balance, or `unusedSinceLaterDate` with an account number and the date since which the account is unused | Written as these words (R14). |
| The reason to refuse an account posting | What was asked, with its value date or none, each account that was found, with its balance, and the business date | R14: the first reason that holds, or none. |

The answers of the four use cases and of the two reads are public types of `Core.Accounts`, and so are the types of this table that a caller gives or is given. The use cases and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

### In `Core.Ledger`

In `MyBank.Core.Ledger.Domain`, beside the types of CL3.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| What a caller gives of a reversal | What CL3 R19 lists, and the line numbers of the reversal's lines, each with a place | R5: a place is from 1, and no place is there twice. |
| The lines of a reversal | The lines of a posting, and line numbers by place | R5: the same lines with each side exchanged, each line that names an account with the number of its place; or "not the places of the lines that name an account". This changes the calculation of CL3. |
| A line of an account | A line number, a side, a `Money`, and of its posting the id, the reference, the kind, the two dates, the system time, the narrative or none, and the posting that it reverses or none | R7. |

## Tables

All text is matched exactly, in the binary collation. No column has a default.

### `core.Account`, changed

The table of CL2 gets a third unique key, `UQ_Account_AccountId_Currency`, over the account id and the currency. No column changes. The model of `AccountsDbContext` maps the account as it did.

### `core.AccountBalance`

One row for each account: its balance row. The opening of the account writes it (R8), every posting that names the account updates it (R10), and it is never removed (R3).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountId` | `bigint` | No | The account. The primary key, `PK_AccountBalance`. |
| `Currency` | `char(3)` | No | The currency of the kept balance, which is the currency of the account. |
| `KeptBalance` | `decimal(19,4)` | No | The kept balance: the credits less the debits of every line that names the account. It may be below zero. |
| `LastLineNumber` | `bigint` | No | The line number of the last line that names the account, and 0 when no line does. Never below zero: `CK_AccountBalance_LastLineNumber`. |

[CL5](cl5-holds-account-freezes-and-account-states.md), "Tables", adds the columns `AmountOnHold`, `AccountState`, `AccountFreezeId` and `FreezeBlocks`, by a script of its own, and [PE5](pe5-dormancy-and-other-end-of-day-rules.md), "Tables", the column `UnusedSince`, by another.

`FK_AccountBalance_Account` points from `AccountId` and `Currency` to the new key of `core.Account`. So a balance row is of an account that exists, and cannot say another currency than its account does (ADR 0004 point 13). The lock on an account is taken on this row, by its primary key (R9). Nothing here points to a table of the ledger: the lines that a kept balance is the sum of are the ledger's, and `Core.Accounts` reads them through the ledger (ADR 0001 point 20).

### The script

`0017_kept_balances.sql`:

```sql
-- owner: Core.Accounts
-- The kept balance of each account, and the number of its last posting line (CL7).
-- A row is moved by every posting that names its account, and is never deleted.

ALTER TABLE core.Account ADD CONSTRAINT UQ_Account_AccountId_Currency UNIQUE (AccountId, Currency);

CREATE TABLE core.AccountBalance
(
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    KeptBalance decimal(19,4) NOT NULL,
    LastLineNumber bigint NOT NULL,
    CONSTRAINT PK_AccountBalance PRIMARY KEY (AccountId),
    CONSTRAINT FK_AccountBalance_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_AccountBalance_LastLineNumber CHECK (LastLineNumber >= 0)
);

INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber)
SELECT AccountId, Currency, 0, 0 FROM core.Account;

DENY DELETE ON core.AccountBalance TO core_module;
```

No table of the ledger changes. The read of R7 goes by `IX_PostingLine_AccountId_LineNumber`, and takes the side and the amount of each line from the line's row and the rest from the row of its posting, by the primary keys of both: at most 100 lines for one answer.

## Routes and wire shapes

CL7 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" each of the four `POST` routes answers `503`, `unavailable`. That is the answer while the new core has no business date, while its business date is closing, and on the real calendar while it is due, to every request but one under the reference of a posting, which is answered from that posting (R13, R16).

An amount is the object of ADR 0006 point 55: `{ "amount": "100.00", "currency": "NZD" }`. A posting id is a string of digits. A line number is a JSON number. A date is `yyyy-MM-dd`, and an instant is written as ADR 0006 point 54 writes one.

**A credit.**

```
POST /operator/core/credits
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "postingReference": "OP-2026-12-24-credit-1",
    "accountNumber": "99-0001-0500007-000",
    "amount": { "amount": "500.00", "currency": "NZD" },
    "glAccountNumber": "1010-NZD",
    "narrative": "Paid in at the counter"
  }
```

| Field | Holds |
|---|---|
| `postingReference` | A string that must be there: `OP-` and 1 to 32 letters, digits and hyphens. The operator makes it up, new for each posting. |
| `accountNumber` | A string that must be there: an account number that the rule reads. |
| `amount` | An object that must be there: an amount above zero, with its currency. |
| `glAccountNumber` | A string that must be there: the GL account number of the other side (CL3 R8). |
| `valueDate` | A string that may be left out: a date, from which the credit counts. Left out, it counts from its booking date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md), "Routes and wire shapes"). |
| `narrative` | A string that may be left out: 1 to 140 characters, none a control character. |

The route has no field for a posting kind, a booking date, an account id, a line number or a side.

| The use case answers | The route answers |
|---|---|
| Posted | `200`, `{ "outcome": "posted", "postingId": "21", "bookingDate": "2026-11-01", "valueDate": "2026-11-01" }` |
| Already posted | `200`, `{ "outcome": "alreadyPosted", "postingId": "21", "bookingDate": "2026-11-01", "valueDate": "2026-11-01" }`. A repeat gets this, on any later day. |
| A refusal of the bank's business | `200`, `{ "outcome": "refused", "reasonKind": "business", "reason": "wrongCurrency", "accountNumber": "99-0001-0500007-000", "currency": "NZD" }`, with the fields of its reason, as the first table below says |
| A refusal of bookkeeping | `200`, `{ "outcome": "refused", "reasonKind": "bookkeeping", "reason": "unknownGlAccount", "line": 1, "glAccountNumber": "9999-NZD" }`, with the fields of its reason, as the second table below says |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

| `reason`, with `reasonKind` `business` | Fields beside it | On |
|---|---|---|
| `unknownAccount` | `accountNumber`: the account number that no account has. | A credit, a debit, a transfer |
| `sameAccount` | None. | A transfer |
| `wrongCurrency` | `accountNumber`, and `currency`, the currency of that account. | A credit, a debit, a transfer |
| `valueDateBeforeOpening` | `accountNumber`, and `openedDate`, the date on which that account was opened ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R9). | A credit, a debit, a transfer |
| `accountClosed` | `accountNumber` ([CL5](cl5-holds-account-freezes-and-account-states.md) R7 and R8). | All four |
| `accountFrozen` | `accountNumber`, `accountFreezeId`, and `blocks`, which is `debits` or `allActivity` ([CL5](cl5-holds-account-freezes-and-account-states.md) R7). | A credit, a debit, a transfer |
| `accountDormant` | `accountNumber` ([CL5](cl5-holds-account-freezes-and-account-states.md) R7). | A debit, a transfer |
| `insufficientFunds` | `availableBalance`: an amount, with its own sign. | A debit, a transfer |
| `unusedSinceLaterDate` | `accountNumber`, and `unusedSinceDate`, the date since which that account is unused, which is after the business date ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5). | A credit, a debit, a transfer |

| `reason`, with `reasonKind` `bookkeeping` | Fields beside it | On |
|---|---|---|
| `valueDateAfterBusinessDate` | `businessDate`: the business date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3). | A credit, a debit, a transfer |
| `unknownGlAccount` | `line`, the place of the other side, and `glAccountNumber`. | A credit, a debit |
| `wrongCurrency` | `line`, and `currency`, the currency of the other side. | A credit, a debit |
| `missingAccount` | `line`. | A credit, a debit |
| `referenceUsed` | `postingId`: the posting that holds the reference. | All four |
| `unknownPosting`, `isAReversal` | None. | A reversal |
| `alreadyReversed` | `reversedByPostingId`. | A reversal |

The fields of a reason of bookkeeping are those of CL3, "Routes and wire shapes".

**A debit.**

```
POST /operator/core/debits
```

The request is that of a credit, field for field. The results are those of a credit, with two reasons more of the bank's business, `accountDormant` and `insufficientFunds`:

```json
{ "outcome": "refused", "reasonKind": "business", "reason": "insufficientFunds", "availableBalance": { "amount": "120.00", "currency": "NZD" } }
```

**A transfer.**

```
POST /operator/core/transfers
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "postingReference": "OP-2026-12-24-transfer-1",
    "fromAccountNumber": "99-0001-0500007-000",
    "toAccountNumber": "99-0001-0500023-000",
    "amount": { "amount": "200.00", "currency": "NZD" },
    "narrative": "Rent"
  }
```

| Field | Holds |
|---|---|
| `postingReference`, `amount`, `valueDate`, `narrative` | As for a credit. The value date is one, for both accounts. |
| `fromAccountNumber` | A string that must be there: the account that the money leaves. |
| `toAccountNumber` | A string that must be there: the account that the money goes to. |

The route has no field for a GL account. The results are those of a debit, with the reason `sameAccount`, and of the reasons of bookkeeping only `referenceUsed` and `valueDateAfterBusinessDate` ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R3).

**A reversal.**

```
POST /operator/core/reversals
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "postingReference": "OP-2026-12-24-transfer-1-undo", "reversesPostingId": "23", "narrative": "Sent to the wrong account" }
```

The request is the one that CL3 describes, and it now reverses a posting whether or not it names an account.

| The use case answers | The route answers |
|---|---|
| Posted | `200`, `{ "outcome": "posted", "postingId": "24", "bookingDate": "2026-11-03", "valueDate": "2026-11-01" }` |
| Already posted | `200`, `{ "outcome": "alreadyPosted", ... }`, with the same three fields. A repeat gets this. |
| A refusal of the bank's business | `200`, `{ "outcome": "refused", "reasonKind": "business", "reason": "accountClosed", "accountNumber": "99-0001-0500007-000" }` ([CL5](cl5-holds-account-freezes-and-account-states.md) R8), or `"reason": "notAMovement"` with `"postingKind": "interest"` ([PE2](pe2-accrual-and-interest-payment.md) R12) |
| A refusal of bookkeeping | `200`, `{ "outcome": "refused", "reasonKind": "bookkeeping", "reason": "alreadyReversed", "reversedByPostingId": "24" }`. The reasons are `unknownPosting`, `isAReversal`, `alreadyReversed` and `referenceUsed`. |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

The result `namesAnAccount` is gone, and `refused` has `reasonKind`.

**Reading an account.**

```
GET /operator/core/accounts/99-0001-0500007-000
  Authorization: Bearer <the secret of an operator credential>
```

The result is the one of CL2, with three fields more, and from CL5 on with `accountState` and `amountOnHold` beside them, and `accountFreeze` while an account freeze is in place ([CL5](cl5-holds-account-freezes-and-account-states.md) R18), and since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) with `unusedSinceDate` (R17):

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0500007-000",
  "accountId": "1",
  "customerNumber": "C100001",
  "currency": "NZD",
  "glAccountNumber": "2010-NZD",
  "openedDate": "2026-11-01",
  "openedBy": "local",
  "openedDateTime": "2026-12-24T01:02:10Z",
  "accountState": "open",
  "unusedSinceDate": "2026-11-01",
  "balance": { "amount": "300.00", "currency": "NZD" },
  "amountOnHold": { "amount": "0.00", "currency": "NZD" },
  "availableBalance": { "amount": "300.00", "currency": "NZD" },
  "lastLineNumber": 2
}
```

| Field | Holds |
|---|---|
| `balance` | The kept balance. It carries its own sign (ADR 0006 point 56). |
| `availableBalance` | What a debit is checked against: the balance less the amount on hold ([CL5](cl5-holds-account-freezes-and-account-states.md) R5). |
| `lastLineNumber` | The line number of the account's last line, and `0` for an account that no posting has named. |

**Reading the lines of an account.**

```
GET /operator/core/accounts/99-0001-0500007-000/lines/0
  Authorization: Bearer <the secret of an operator credential>
```

The last segment is the line number to read after: `0` reads from the first line.

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0500007-000",
  "currency": "NZD",
  "balance": { "amount": "300.00", "currency": "NZD" },
  "availableBalance": { "amount": "300.00", "currency": "NZD" },
  "lastLineNumber": 2,
  "lines": [
    {
      "lineNumber": 1,
      "side": "credit",
      "amount": { "amount": "500.00", "currency": "NZD" },
      "postingId": "21",
      "postingReference": "OP-2026-12-24-credit-1",
      "postingKind": "movement",
      "bookingDate": "2026-11-01",
      "valueDate": "2026-11-01",
      "recordedDateTime": "2026-12-24T01:05:00Z",
      "narrative": "Paid in at the counter"
    },
    {
      "lineNumber": 2,
      "side": "debit",
      "amount": { "amount": "200.00", "currency": "NZD" },
      "postingId": "23",
      "postingReference": "OP-2026-12-24-transfer-1",
      "postingKind": "movement",
      "bookingDate": "2026-11-01",
      "valueDate": "2026-11-01",
      "recordedDateTime": "2026-12-24T01:06:00Z",
      "narrative": "Rent"
    }
  ]
}
```

| Field | Holds |
|---|---|
| `balance`, `availableBalance`, `lastLineNumber` | As on the read of an account, and of the same moment as the lines. |
| `lines` | Always there, and empty when the account has no line after the one named. In the order of the line numbers, 100 at most. When the last of them has a line number below `lastLineNumber`, there are more: the reader asks again, after that line number. |
| `side`, of a line | `credit` for money that came into the account, `debit` for money that left it. |
| `narrative`, of a line | Left out when the posting has none. |
| `reversesPostingId`, of a line | Only on a line of a reversal: the posting that its posting reverses. |

A line does not say whether its posting has been reversed: that is told by a later line, of the reversal. The other lines of a posting are read with the posting, by `GET /operator/core/postings/{postingId}` (CL3).

| The read answers | The route answers |
|---|---|
| The account, its balance and its lines | `200`, as above |
| Unknown account | `200`, `{ "outcome": "unknownAccount" }` |
| A value in the path that the rule does not read, or that is no line number | `400`, `invalidRequest`, with a `detail` that names it |

## Test list

Tests are in these projects.

- `Platform.Tests`: the picture, against a test database, with the two small `DbContext`s of the tests of CL1 R3.
- `Core.Ledger.Tests`: reversing with line numbers, and the read of the lines of an account, each against a database; and the table of `Core.Ledger`.
- `Core.Accounts.Tests`: the domain code, with no database; the balance row, the four use cases and the two reads, each against a database; and the operator routes, with the table of `Core.Accounts` in the operator frame.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script and the model; the references.
- `Testing.Tests`: the fixture and the check of the subledger.
- `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

Unless a test says otherwise, it runs on the shared test database, whose business date is 2030-01-01, in fast-forward, and whose ledger currencies are NZD, USD, JPY and KWD (CL3 R27). It opens GL accounts, customers and accounts of its own and makes posting references of its own, so it meets no other test, and it asserts no number that the core issued (CL2 R18). When it posted, it runs the check of the ledger, the check of the subledger and the check of the history after its own assertions (R24). In a test, **deposits** is a liability with a subledger and **cash** is an asset with none, each in NZD and each opened for that test; "in USD" is the same in another currency. **An account** is an account in NZD under deposits, opened for that test, and **an account that holds 100.00** is one that the fixture credited with that from cash (R23). "A core in fast-forward" is a fresh test database whose first business date is 2027-03-01, with the ledger currency NZD, deposits and cash. "A start alone" is what it is in the test list of CL1, and a test holds a transaction open, and sees that another waits, as CL1 R32 says.

### R1 A picture

In `Platform.Tests`:

- **One moment.** A picture reads a row of the first context's table. Another transaction then writes a row of each of the two tables, and commits. The picture then reads the second table, and the first again: it sees neither row. A read after the picture has ended sees both.
- **Nothing stays.** A function that is run as a picture and writes a row ends well, and the row is not there afterwards.
- A function that throws is run once, and its caller gets the exception.
- A picture reads a row that another transaction holds with an update lock, and does not wait.

### R2 to R4 The script, the rights and the model

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `AccountsDbContext` agrees with the database, with the kept balance and its currency as CH2 R7 marks them, and its project owns the four tables (CH2 R13).

- **Accounts that were there before the script.** On a database that has the scripts before this one, and in which two accounts were then written, one in NZD and one in USD, this script is applied: each account has a balance row, with a kept balance of zero in its currency and the last line number 0.

In `Core.Accounts.Tests`, as `mybank_core`, on a fresh test database, with rows that the test writes itself:

- A balance row is inserted for an account, and updated: to a kept balance of 100.00 with the last line number 1, and to one of -5.00 with 2.
- A `DELETE` of a balance row is refused with SQL Server's error 229. An `UPDATE` and a `DELETE` of an account are refused as they were.
- These are refused: a second balance row for one account; a balance row of an account id that no account has; a balance row in USD for an account in NZD; and a last line number of -1.
- As `mybank_channels`: a `SELECT` from `core.AccountBalance` is refused.

### R5, R6 Reversing, with line numbers

In `Core.Ledger.Tests`, through the engine, on a core in fast-forward, with accounts of the test's own making, so with the check of the ledger alone (R24):

- **Posted.** A posting debits cash and credits deposits with 100.00, with the account 7001 and the line number 1 at place 2. Its reversal, given the line number 2 for place 2, answers posted. The reversal's line at place 2 is a debit of deposits that names 7001 with the line number 2, and its line at place 1 names no account.
- A posting whose two lines name the accounts 7001 and 7002 is reversed, with a number for each place.
- **A mistake of the caller**, each of which throws and writes nothing: no number, for a posting with a line that names an account; a number for one of two such lines; a number for a place whose line names no account; and a number for a place that the posting does not have.
- A GL posting is reversed with no number, as before. With a number it throws.
- **The answers before the numbers.** With numbers that fit no posting: an id that no posting has is refused `unknownPosting`; a reversal is refused `isAReversal`; a posting that has been reversed is refused `alreadyReversed`. The repeat of a reversal with another line number than it holds answers already posted.
- A line number that a line of the account holds already throws, by the key, and writes nothing.
- The ledger has no use case that reverses: read by reflection over its public types.

### R7 The lines of an account

In `Core.Ledger.Tests`, on a core in fast-forward, with lines that the test gives the engine for the accounts 7001 and 7002:

- After three postings that name 7001 and one that names 7002, the read for 7001 after 0 gives three lines, with the line numbers 1, 2 and 3, each with its side and its money and with the id, the reference, the kind, the two dates, the system time and the narrative of its posting. After 1 it gives the lines 2 and 3. After 3, and after 9, it gives none. Asked for two lines at most, it gives the lines 1 and 2.
- A line of a posting with no narrative has none.
- **A reversal.** The second posting is reversed, on a later business date. The line of the reversal has the line number 4, the other side, the later booking date, the value date of the second posting, and the id of that posting as the one that it reverses. The line 2 is read as it was before.
- An account id that no line names gives no line.
- **In a picture.** A picture reads the lines of 7001. A posting that names 7001 is then made and committed. The same picture reads them again, and they are the same. A read in a new picture has one line more.

### R8, R18 The balance row, and the read of an account

- An account that is opened has a balance row: a kept balance of 0.00 in NZD and the last line number 0. An account in USD has 0.00 in USD, and one in JPY has 0.
- The repeat of an opening writes no second balance row. An opening that is refused writes none.
- Of two openings at once with one request id, there is one account and one balance row.
- The read of an account that was just opened gives the balance 0.00, the available balance 0.00 and the last line number 0. After a credit of 500.00 and a debit of 200.00 it gives 300.00, 300.00 and 2.
- **The read does not wait.** While a credit to the account is held open by the test, after its posting was written, the read answers at once, with the balance as it was before the credit. When the credit has ended, it gives the new one.
- After a start alone the read answers as before.

### R10, R12, R14 Domain code

With no database:

- **The lines.** A credit of NZD 500.00 gives a debit of the other side and then a credit of the account's GL account that names the account, each of 500.00. A debit gives a debit of the account's GL account that names the account, and then a credit of the other side. A transfer gives a debit that names the first account and then a credit that names the second, each against the GL account of its own account.
- **The next line numbers.** With the last line number 0, one line takes 1. With 5, the lines at the places 1 and 3 that name the account take 6 and 7, and the last line number is then 7. Lines that name another account take none.
- **The balance after.** 100.00 and a credit of 50.00 give 150.00. 100.00 and a debit of 150.00 give -50.00. A credit of 30.00 and a debit of 30.00 leave 100.00.
- **Covering a debit.** An available balance of 100.00 covers 100.00 and 99.99, and not 100.01. One of 0.00 covers nothing, and neither does one of -5.00.
- **The first reason.** For a transfer: an account that the money leaves which is not there, whatever else is wrong; then the other account; then the same account twice; then the currency of the first account, and of the second; then a value date before the opening date of one ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R9); then a closed account, an account freeze that stands in the way, and a dormant account that the money leaves ([CL5](cl5-holds-account-freezes-and-account-states.md) R7); then the money that the first does not have available. With nothing wrong there is no reason.
- The words of the reasons are read back to their values.

### R9, R11 to R15 A credit

- **Posted.** A credit of 500.00 to an account from cash answers posted, with an id and the dates 2030-01-01 and 2030-01-01. The posting, read through the ledger, has the reference, the kind `movement`, the name and the narrative that were given; at place 1 a debit of cash of 500.00 that names no account; and at place 2 a credit of deposits of 500.00 that names the account, by its account id, with the line number 1. The balance row holds 500.00 and 1. The balance of cash is 500.00, and so is that of deposits.
- A second credit, of 20.00, takes the line number 2, and the balance row holds 520.00 and 2.
- **No second connection.** With a read of the ledger whose own connections cannot be opened, because its database is not there, a credit is posted: it reads the posting under its reference in its own module transaction.
- A credit in USD to an account in USD, from cash in USD, is posted. One in JPY holds 100, and one in KWD 1.005.
- **Refused for a reason of the bank's business**, each leaving no posting and the balance row as it was: an account number that the rule reads and no account has, `unknownAccount`, with that number; USD to an account in NZD, `wrongCurrency`, with the account number and NZD.
- **Refused for a reason of bookkeeping**, each given as the ledger's reason, and each leaving nothing: an other side that the chart does not have, `unknownGlAccount`, with the place 1 and the number; cash in USD as the other side of NZD, `wrongCurrency`, with the place 1 and USD; deposits as the other side, `missingAccount`, with the place 1.
- **The order.** An account that is not there, with an other side that the chart does not have, is `unknownAccount`.
- **A refusal uses nothing up.** After a refusal for an unknown other side, the same reference with cash is posted, and its line has the line number 1.
- **Not taking business.** On a core in fast-forward, after a start alone, a credit gives "try again later", and neither a posting nor a balance row is written. So it does on a fresh database with no first business date.
- **The booking date moves.** On a core in fast-forward a credit has the booking date 2027-03-01. After a close, the next has 2027-03-02, and the line number 2.
- **One after the other.** The test holds the balance row of an account with an update lock, in a transaction of its own, as the module login. A credit to that account that is begun then waits, and `sys.dm_tran_locks` shows a request that waits. A credit to another account, begun meanwhile, is posted without a wait. When the test ends its transaction, the first credit is posted.
- **A lock that is not granted.** With a lock time-out of 200 milliseconds, while the test holds the balance row, a credit gives "try again later" after three runs, and nothing is written.
- **A close waits for a credit in flight.** On a core in fast-forward a credit is held open by the test after its posting was written. A start of a close is begun, and waits. The test lets the credit end. The start answers started, and the credit has the booking date 2027-03-01.
- A credit has one parameter that is a date, the value date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) R8), and none that is a posting kind, an account id or a line number: read by reflection. So it is for a debit and a transfer. A reversal has none of them, and no date.

### R12 to R15 A debit, and a transfer

- **A debit.** From an account that holds 100.00, a debit of 30.00 against cash is posted. The posting has at place 1 a debit of deposits that names the account, with the line number 2, and at place 2 a credit of cash. The balance row holds 70.00 and 2.
- **To zero.** A debit of the remaining 70.00 is posted, and the balance is 0.00. A debit of 0.01 is then refused, `insufficientFunds`, with the available balance 0.00.
- **Refused.** From an account that holds 100.00, each of these leaves nothing: a debit of 100.01, `insufficientFunds`, with 100.00; a debit in USD, `wrongCurrency`; a debit of an account that is not there, `unknownAccount`; an other side that the chart does not have, `unknownGlAccount`, with the place 2; and deposits as the other side, `missingAccount`, with the place 2. A debit in USD of more than the account holds is `wrongCurrency`.
- **A transfer.** The first account holds 100.00 and the second nothing. A transfer of 40.00 is posted: one posting of two lines, a debit of deposits that names the first account, with the line number 2, and a credit of deposits that names the second, with the line number 1. The balance rows hold 60.00 and 2, and 40.00 and 1. The balance of deposits is 100.00, as it was, and cash is not touched.
- Two accounts that stand under two liabilities in NZD: a transfer is posted, the balance of the first liability falls by the money and that of the second rises by it.
- A transfer of all that the first account holds is posted.
- **Refused**, each leaving nothing: the first account is not there, `unknownAccount`, with its number; the second is not there, with its number; both are not there, with the number of the first; the same account twice, `sameAccount`; USD between two accounts in NZD, `wrongCurrency`, with the first account and NZD; NZD from an account in NZD to an account in USD, `wrongCurrency`, with the second account and USD; and more than the first account holds, `insufficientFunds`, with its available balance.
- **The order of the locks.** The first account has the lower account id. The test holds its balance row. A transfer from the first to the second and one from the second to the first are begun: both wait for that row, and neither holds a lock on the row of the second account. When the test ends its transaction, both are posted, and neither was run again.
- **Different accounts do not wait.** Two transfers between two pairs of accounts are held open by the test at once. Neither waited, and both are posted when they end.

### R13, R17 A repeat, and two at once

- **Already posted.** A credit that is asked for again under its reference answers already posted, with the id and the dates of the first. There is one posting, and the balance row is as the first left it. So it is under another name, and with another narrative.
- **On a later day.** On a core in fast-forward, a credit of 2027-03-01 that is asked for again after a close answers already posted, with the booking date 2027-03-01.
- **Whatever the account holds now.** A debit of 100.00 from an account that holds 100.00 is posted. The same again answers already posted, and not `insufficientFunds`.
- **Other content.** Under the reference of a credit, each of these is refused for a reason of bookkeeping, `referenceUsed`, with the id of the credit, and moves nothing: another amount; another account; another other side; a debit of the same account, amount and other side; a transfer; and a credit to an account that is not there, which is not `unknownAccount`.
- A debit of more than the account holds, under the reference of a posting, is `referenceUsed` and not `insufficientFunds`.
- **While the date is closing.** On a core in fast-forward, after a credit and a start alone: the same again answers already posted; another amount under its reference is `referenceUsed`; and a new reference gives "try again later".
- **Two at once, one content.** Two credits of 500.00 to one account under one reference, begun together: one answers posted, the other already posted, with one id. There is one posting, and the balance row holds 500.00 and 1.
- **Two at once, one account, two amounts.** The same with 500.00 and 400.00: one answers posted, the other is refused `referenceUsed`, and the balance row holds the amount of the one that was posted.
- **Two at once, two accounts.** Two credits under one reference, to two accounts, begun together and held by the test until both have read that no posting holds the reference: one answers posted, the other is refused `referenceUsed`. The balance row of the other's account holds 0.00 and 0.
- **Two debits at once.** From an account that holds 100.00, two debits of 60.00 under two references, begun together: one is posted, the other is refused `insufficientFunds`, with 40.00. The balance row holds 40.00 and 2.
- **Two credits at once.** Two credits of 10.00 and 20.00 to an account that holds 100.00, begun together: both are posted, their lines have the line numbers 2 and 3, and the balance row holds 130.00 and 3.

### R16 Reversing

- **A credit.** After a credit of 500.00, its reversal answers posted. The reversal has at place 1 a credit of cash and at place 2 a debit of deposits that names the account, with the line number 2, and the kind `movement`. The balance row holds 0.00 and 2. The credit reads as it did, and now names its reversal.
- **A transfer.** After a transfer of 40.00 from an account that holds 100.00, its reversal is posted. The two balance rows hold 100.00 and 0.00, each with one line more than before.
- **Below zero.** An account is credited with 100.00 and debited with 80.00. The reversal of the credit is posted, and the balance is -80.00. A debit of 0.01 is then refused, `insufficientFunds`, with the available balance -80.00. A credit of 80.00 is taken, and the balance is 0.00.
- **On a later day.** On a core in fast-forward, a credit of 2027-03-01 is reversed after two closes: the reversal has the booking date 2027-03-03 and the value date 2027-03-01.
- **A GL posting.** A posting of 100.00 from capital to cash is reversed by the same use case: posted, and no balance row is touched.
- **Refused for a reason of bookkeeping**, each moving nothing: an id that no posting has, `unknownPosting`; the id of a reversal, `isAReversal`; a credit that has been reversed, under a new reference, `alreadyReversed`, with the id of its reversal.
- **A repeat.** The same reference and the same posting again answer already posted, with the id and the dates of the reversal, and the balance row is as it was. The reference of the reversal with another posting to reverse is `referenceUsed`.
- After a start alone a reversal under a new reference gives "try again later", and the repeat of an earlier one answers already posted.
- **Two at once.** Two reversals of one credit under two references, begun together: one is posted, the other is refused `alreadyReversed`, with the id of the first. The balance row was moved once.
- **No second connection.** With a read of the ledger whose own connections cannot be opened, the reversal of a credit is posted: both of its reads of a posting are made in its own module transaction.
- **A posting that is recorded meanwhile.** A reversal names the id that the next posting will get. It is held where it reads the accounts, after it has read that no posting has the id, and a posting with that id and a line that names an account is written. The reversal answers `unknownPosting`, and throws nothing. The posting is not reversed, and no balance row moved.

### R19 Reading the lines of an account

- An account that no posting has named gives the balance 0.00, the available balance 0.00, the last line number 0 and no line.
- After a credit of 500.00, a transfer of 200.00 to another account and the reversal of that transfer, the read after 0 gives the balance 500.00, the last line number 3 and three lines: a credit of 500.00, a debit of 200.00, and a credit of 200.00 that names the transfer as the posting that it reverses. The read after 2 gives the third line alone. The reads after 3 and after 9 give no line, with the same balance and the same last line number.
- The second line is the same before and after the reversal.
- **100 at most.** On a core in fast-forward, an account with 101 lines: the read after 0 gives the lines 1 to 100 and the last line number 101, and the read after 100 gives the line 101.
- **One picture.** While one task makes 50 credits of 1.00 to an account, one after the other, another reads its lines after 0 again and again. In every answer the last line has the last line number, and the balance is the sum of the lines.
- An account number that the rule reads and no account has answers unknown account.
- After a start alone the read answers as before.

### R20 What is logged

- A credit logs one entry of level `Information`, with `credit`, the posting id, the reference, the account number, the booking date, the value date and who asked, and without the amount and the narrative. A transfer logs one with both account numbers, and a reversal one with the id of the posting that it reverses.
- A refusal of the bank's business logs one entry of level `Information`, with the reference and the reason. A refusal with `referenceUsed` logs one of level `Warning`.
- A repeat that is told already posted logs nothing. A credit that is run once more logs once.
- No entry holds a connection string.

### R21 The operator routes

In `Core.Accounts.Tests`, with the table of `Core.Accounts` in the operator frame, on the shared test database unless the test needs a core of its own: one with no business date, or one in fast-forward.

- `POST /operator/core/credits` answers `posted` with `postingId`, `bookingDate` and `valueDate`, then `alreadyPosted` with the same three. It answers `refused` with `reasonKind` `business` for `unknownAccount` and `wrongCurrency`, and with `reasonKind` `bookkeeping` for `unknownGlAccount`, `wrongCurrency`, `missingAccount` and `referenceUsed`, each with the fields of its table.
- `POST /operator/core/debits` answers the same, and `refused` with `insufficientFunds` and `availableBalance`.
- `POST /operator/core/transfers` answers `posted`, `alreadyPosted`, and `refused` with `unknownAccount`, `sameAccount`, `wrongCurrency`, `insufficientFunds` and `referenceUsed`.
- Each of the three answers `400`, and writes nothing, for: a reference `PAY-1`, and one of `OP-` and 33 characters; no `amount`; an amount of `"0.00"`, of `"-1.00"` and of `"1.005"` in NZD; an amount that is a JSON number; an account number with a digit of its base changed; a narrative of 141 characters; and a `valueDate` that is no date ([CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md), test list of R14). A credit and a debit answer `400` for a GL account number in small letters and for no `glAccountNumber`, and a transfer for a body with a field `glAccountNumber`.
- `POST /operator/core/reversals` answers `posted` for a credit, with the value date of the credit, and for a GL posting; then `alreadyPosted`; and `refused` with `reasonKind` `bookkeeping` for `unknownPosting`, `isAReversal`, `alreadyReversed` and `referenceUsed`. No answer is `namesAnAccount`. It answers `400` for a `reversesPostingId` of `017`, of `-1` and of the number `17`, and for a body with a field `valueDate`.
- `GET /operator/core/accounts/{accountNumber}` gives `found` with `balance`, `availableBalance` and `lastLineNumber` beside the fields of CL2, and a balance below zero with a minus sign.
- `GET /operator/core/accounts/{accountNumber}/lines/{afterLineNumber}` gives `found` with the fields of "Routes and wire shapes": `lines/0` with every line, `lines/2` with those after the second, and a line of a reversal with `reversesPostingId`. It gives `unknownAccount` for the number of the test's account with the suffix `001`. It answers `400` for `lines/-1`, `lines/01` and `lines/abc`, for an account number with a digit of its base changed, and for `lines/0?limit=5`.
- Each `POST` leaves the operator's name on the posting that it made.
- On a database with no first business date each `POST` answers `503`, `unavailable`, and each `GET` its result.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`. The table of `Core.Accounts` holds nine routes, from [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) on eleven, from [CL5](cl5-holds-account-freezes-and-account-states.md) on seventeen, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on nineteen.

In `Core.Ledger.Tests`: the table of `Core.Ledger` holds eleven routes, and from CL6 on thirteen, and none is `POST /operator/core/reversals`.

### R22 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. NZD and USD are kept, and a settlement account and customer deposits are opened in each. Two customers are opened. The first gets an account in NZD and one in USD, the second an account in NZD. Each account is credited from the settlement account of its currency, and 200.00 is moved from the first account in NZD to the second. A debit of more than an account holds and a credit of USD to an account in NZD are each `refused`, with their reasons, and move nothing. The first credit, sent again, answers `alreadyPosted`. The transfer is reversed: both balances are what they were before it, the lines of the first account are a credit, a debit and a credit, and the transfer is read as it was, with `reversedByPostingId`. The balance of customer deposits in NZD is the sum of the balances of the two accounts. The date is closed by a close request, with `Core__Eod__Interval` of `00:00:01`, and a credit that is made afterwards has the booking date 2027-03-02.
- **The hosts stop and start.** Both hosts are stopped and started on the same database: every balance and every line is as it was, and the next line of an account takes the next line number.
- `/health` of both hosts is what it was before CL7.
- At the contract's address each of the new paths answers `404` with no body, and `bank-worker` serves none of them.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Accounts`, `Core.Ledger` and their references keep the allow-list (SK1 R7), their domain code keeps SK4, and the code of `Core.Accounts` names no table of the ledger (CH2 R14 and R15).

### R23, R24 The fixture and the check

In `Testing.Tests`:

- An account that the fixture gives 100.00 in NZD is read with the balance 100.00 and the last line number 1. Its one line is a credit that `test-fixture` asked for. Given an asset of the test's own, the other side of that credit is that asset. An account that holds 250.00 in USD is made in the same way.
- On a database with no first business date the fixture throws.
- **The check passes** on a database with an account that no posting names; an account that was credited and debited; two accounts with a transfer between them; a credit that was reversed after its money had been debited, so that a kept balance is below zero; and accounts under two liabilities, in NZD and in USD.
- **The check finds what is wrong.** On fresh databases whose rows the test wrote itself, as the owner login, each of these fails the check with a message that names the account: an account with no balance row; a line that names an account id that no account has; a line that names an account against another liability than the one that it stands under; lines of one account with the line numbers 1 and 3; a last line number of 3 for an account with two lines; and a kept balance that is 0.01 above the sum of its lines. The last also fails with a message that names the GL account: the kept balances under it do not add up to its balance.
- A fresh database on which a test of the engine gave a line an account of its own making passes the check of the ledger, and fails the check of the subledger.

### R25, R26

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running. The requests are those of "Routes and wire shapes".

1. On a local bank that was started before CL7 and not reset, with the customers and the accounts of CL2 R19, the bank is started again. The read of `99-0001-0500007-000` gives the balance `0.00` and `lastLineNumber` `0`.
2. `dotnet run --project src/AppHost -- --reset` starts the bank on an empty database. A credit answers `503`, `unavailable`: the new core has no business date. The first business date `2026-11-01` is set, in fast-forward (CL1), the chart of CL3 R29 is made, and the two customers and the three accounts of CL2 R19 are opened.
3. `99-0001-0500007-000` is credited with `500.00` from `1010-NZD`, `99-0001-0500015-000` with `300.00` in USD from `1010-USD`, and `99-0001-0500023-000` with `50.00` from `1010-NZD`. Each answers `posted`, with the booking date `2026-11-01`. The first, sent again, answers `alreadyPosted`, with the same `postingId`. With `400.00` under the same reference it answers `refused`, `bookkeeping`, `referenceUsed`.
4. `200.00` is moved from `99-0001-0500007-000` to `99-0001-0500023-000`. Their balances are `300.00` and `250.00`. The balance of `2010-NZD` is `550.00`, and that of `1010-NZD` is `550.00`.
5. Each of these answers `refused` with its reason, and every balance stays as it was: a credit of USD to `99-0001-0500007-000`, `business`, `wrongCurrency`; a debit of `300.01` from it, `business`, `insufficientFunds`, with `300.00`; a credit to `99-0001-0500007-001`, `business`, `unknownAccount`; a credit from `9999-NZD`, `bookkeeping`, `unknownGlAccount`; a credit from `2010-NZD`, `bookkeeping`, `missingAccount`; and a transfer from an account to itself, `business`, `sameAccount`. A credit to `99-0001-0500008-000` answers `400`.
6. A debit of `300.00` from `99-0001-0500007-000` against `1010-NZD` answers `posted`, and its balance is `0.00`. Sent again, it answers `alreadyPosted`.
7. The transfer of step 4 is reversed. The reversal is a posting of its own, with the lines of the transfer and the sides exchanged. The balances of the two accounts are `200.00` and `50.00`. The transfer reads as before, with `reversedByPostingId`. A second reversal of it, under another reference, answers `refused`, `bookkeeping`, `alreadyReversed`.
8. The first credit of step 3 is reversed, though its money has gone: the balance of `99-0001-0500007-000` is `-300.00`. A debit of `0.01` from it answers `insufficientFunds`. A credit of `300.00` brings it to `0.00`.
9. The read of the lines of `99-0001-0500007-000` after `0` gives six lines, with the line numbers `1` to `6`, the balance `0.00` and `lastLineNumber` `6`. After `4` it gives two.
10. The GL posting of CL3 R29, capital paid in, is made and is reversed at the same route as the transfer was.
11. The business date is closed (CL1), and reads `2026-11-02`. A credit that is made now has the booking date `2026-11-02`.
12. The AppHost is stopped and started without `--reset`. Every balance and every line is as it was.
13. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds after every commit, and the tests of the parts that a commit changes pass after every commit but a red one. No step changes anything under `legacy/` or under `docs/contracts/`.

1. **A picture** (R1). Red, then green.
2. **The table of balance rows, and its rights** (R2 to R4). The red commit has the script without its `DENY` line, the model, and the tests of the database, which fail because a balance row is deleted. The green commit adds the line.
3. **The balance row of an opening, and the read of an account with its balance** (R8, R18). CL2 R11 to R13 change here. Red, then green.
4. **The check of the subledger** (R24). Its tests write their own rows. From here on every test that posts runs it. Red, then green.
5. **The lines of an account, in the ledger** (R7). Red, then green.
6. **A credit** (R9 to R13 and R15 for a credit, and R20 for it): the lock, the line number, the kept balance and the refusals, with the domain code of R10, R12 and R14 that a credit needs. Red, then green.
7. **The fixture's account that holds money** (R23). Red, then green.
8. **A debit, and a transfer** (R12 to R15, and R9 for two accounts). Red, then green.
9. **A repeat, and two at once** (R13, step 3, and R17). Red, then green.
10. **Reversing through `Core.Accounts`** (R5, R6, R16, and R21 for the route of a reversal). The engine is given line numbers, the answer "names an account" goes, the ledger's use case of a GL reversal goes, and the route moves to the table of `Core.Accounts`, with its row in `docs/operator-routes.md`. CL3 R19, R20 and R23 to R26 change here. Red, then green.
11. **Reading the lines of an account, with its balance** (R19). Red, then green.
12. **The operator routes of account postings** (R21). The table, and `docs/operator-routes.md`. Red, then green.
13. **The hosts compose account postings** (R22). The red commit has the tests of `Hosts.Tests`, which fail because the routes of step 12 find nothing to call in `bank-api`.
14. **Wiring: how to work** (R25, R26). The guides, and the thirteen steps shown by hand.

Packages used: none that the projects do not have.

CL7 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Balance row", "Transfer", "Other side" and "Picture". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, rows 13, 15 and 19: what this spec proposes. Section 8, and the tracking table. Section 9: the ADRs that this spec amends. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Points 12 and 36: the kept balance and the last line number are one row for each account, the balance row, which the opening writes and every posting that names the account updates (R8, R10). Point 17: a reason of the bank's business is looked for only when no posting holds the reference (R13). Point 20: two at once under one reference, by the lock or by the key (R17). Points 21 and 25: the engine is given the line numbers of a reversal by its caller, and in CL7 a reversal has no reason of the bank's business (R5, R16). Points 26 and 27: every reversal is asked for at `Core.Accounts`, and in CL an operator asks (R6, R16). Point 41: `Core.Accounts` gives the lines after a line number with the kept balance, in a picture (R19). Point 46: the other side of a credit or a debit is any GL account with no subledger in the currency of the money, which the caller names (R15). Point 48: the words of the reasons, their order, and `sameAccount` (R14). Point 50: the second check, which is one of its own (R24). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 19, as first used: the steps of an account posting, and that the refusal of the ledger is given to the caller unchanged (R13, R15). Point 20: `Core.Accounts` reads an account's lines through the ledger's read, in the transaction of a picture (R7, R19). Point 21: the first transaction in which both core projects write (R10, R13). |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: `core.AccountBalance` is updated in place, and `core_module` is denied `DELETE` on it (R3). Point 17: a script inserts a row for each row of another table that exists, the balance rows of the accounts that were there (R2). Points 39 and 41, as first used for an account: the update lock is on the balance row, one statement for each account, in ascending order of the account ids (R9). Points 24 and 40: `Platform` runs a picture, a module transaction at `SNAPSHOT` that is rolled back (R1). |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 13: the currency of a kept balance is a column of its own row, and a foreign key keeps it the currency of its account (R3). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31: the routes of an account posting are harmless to repeat by the posting reference, as a GL posting is (R21). Point 41: the route of a reversal is in `Core.Accounts`, where its use case is, though a posting is the ledger's (R6, R21). Point 23: a refusal says which kind its reason is of, in `reasonKind` (R21). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, rows 13, 15 and 19, as decided. The tracking table. "Current work". |
| Step 1 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R3: the third way to run in a module transaction (R1). |
| Step 2 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md) | R4 and "Tables": the third unique key of `core.Account`, what points to it, and that `AccountsDbContext` maps four tables (R2, R4). |
| Step 3 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md) | R11 and R12: an opening writes the balance row. R13, and "Routes and wire shapes": the read of an account gives its balance (R8, R18). |
| Step 4 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | CL1 R31 and CL3 R28: the check of the subledger beside the check of the ledger, and which tests run the first alone (R24). |
| Step 7 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md) | CL2 R18 and CL3 R27: the account that holds money (R23). |
| Step 10 | [cl3-the-gl-and-the-posting-engine.md](cl3-the-gl-and-the-posting-engine.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md), [../operator-routes.md](../operator-routes.md) | CL3 R19: the line numbers, and no answer "names an account". CL3 R20 and R23 to R26, with "Routes and wire shapes" and the test list: no GL reversal, and eleven routes. CL1 R25: the tables hold eleven routes and five, with the route of a reversal in the second. The row of a reversal names this spec (R5, R6, R21). |
| Step 12 | [../operator-routes.md](../operator-routes.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The four new routes of R21, each with its `curl` request, and the row of the read of an account. CL2 R16 and CL1 R25: the table of `Core.Accounts` holds nine routes. |
| Step 13 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R27: what the hosts compose from CL7 on (R22). |
| Step 14 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R26 lists. |
| When CL7 lands | [../glossary.md](../glossary.md) | The rows "Balance", "Available balance", "Kept balance", "Line number", "Ledger", "Subledger", "Reversal", "Posting line" and "Settlement account", as built. |
| When CL7 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. |
