---
title: "CL5: Holds, account freezes and account states"
status: accepted
language: en
created: 2026-12-25
updated: 2026-12-31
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
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/pe2-accrual-and-interest-payment.md
  - docs/features/pe6-interest-after-a-back-dated-posting.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/mg3-the-load-path-in-the-new-core.md
---

# CL5: Holds, account freezes and account states

The sixth item of the [CL roadmap](../roadmaps/cl-core-ledger.md) in its order, after CL1, CL3, CL2, CL7 and CL4. It relies on [ADR 0008](../adr/0008-postings-value-dates-and-balances.md) points 17, 25, 36, 37, 42 and 48 to 50 for a repeat that is answered whatever has become of the account, a reversal on a closed account, the kept balance, the lock on an account, the available balance and the two kinds of refusal; on [ADR 0001](../adr/0001-modules-and-hosts.md) points 18 to 21 for the wall between the ledger and `Core.Accounts`; on [ADR 0002](../adr/0002-database-and-schema-management.md) points 13, 17 and 39 to 42 for tables that are written once, what a script may do, the update lock, the order of locks, a read that is one picture and a use case that is run again; on [ADR 0003](../adr/0003-clock-and-business-date.md) points 23 and 33 for a change that takes the business date though it posts nothing; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written; on [CL1](cl1-business-date-and-clock.md) for the business date and the module transaction; on [CL3](cl3-the-gl-and-the-posting-engine.md) for the posting engine and a repeat; on [CL2](cl2-customers-and-accounts.md) for accounts and a request id; on [CL7](cl7-postings-to-an-account.md) for account postings, the balance row, the lock on an account, a picture and the reasons of the bank's business; and on [CL4](cl4-back-dated-postings-and-the-balance-on-any-date.md) for a value date and the order of those reasons.

The user accepted this spec on 2026-12-25. It was written on that day, when the CL4 spec had been accepted and CL4 had not been built: it rests on CL4 as its spec says it will be. CL5 is built after CL4 has landed, in the order of the roadmap. If building CL4 changes something that this spec cites, this spec is changed in that change.

## Summary

CL5 lets the bank restrain an account without moving its money. After it an operator can set an amount aside on an account by a hold, stop an account by an account freeze, make an account dormant, and close it. Each of these is a record that is written once, with who asked, when and why, and none of them is a posting: no line is written, no balance moves, and the ledger learns nothing of it. From CL5 on the available balance of an account is its balance less its holds, and a posting to an account is refused when the state of the account or an account freeze stands in its way.

It adds:

- the sixth schema script of the new core, which is `Core.Accounts`': five tables that are written once, for a hold and its release, an account freeze and its lifting, and a change of state; and four columns on the balance row, for the amount on hold, the account state and the account freeze in place;
- in `Core.Accounts`: the available balance as the kept balance less the amount on hold; three reasons of the bank's business more for an account posting, and the first one for a reversal; five use cases, which place a hold, release one, place an account freeze, lift one, and change the state of an account; the read of an account with its state, its amount on hold and its account freeze; and the read of the holds of an account that are in place;
- operator routes under `/operator/core/`: five new ones that change something, one that reads the holds of an account, and three fields more on the read of an account;
- in both hosts: the two reads composed, and in `bank-api` the five use cases. No setting and no health check is added;
- in `Testing`: what the check of the subledger looks for of holds, account freezes and account states.

`Core.Ledger` does not change: it knows nothing of a state, a hold or an account freeze (ADR 0001 point 18). When CL5 has landed, the repository has one new file under `database/schema/`, `0018_holds_freezes_and_states.sql`, and no new folder. It adds no project and no package, and no project gets a new reference.

It leaves these to later items:

- the rule that makes an account dormant by itself, what makes it active again without an operator, and what becomes of the money of an account that stays dormant: PE5. CL5 builds the state and what it does (R16);
- a hold that ends by itself on a date, a hold of a part of what was asked, and a hold that anything but an operator places: not built. Nothing of the payments module places a hold, ever (ADR 0005 point 48);
- an account freeze that blocks credits alone, and more than one account freeze on an account at a time: not built (R13);
- opening a closed account again: never (R16);
- interest on a dormant account, and what a hold or an account freeze means for interest: PE2. Neither changes a balance, so neither changes what interest is worked out from;
- how the new-core adapter gives these refusals on the backend port: [MG1](mg1-the-new-core-as-the-second-backend.md) R23. CL5 tells them apart so that the adapter does not have to guess (R7);
- the trial balance and the comparison of the subledger with the GL as reads: CL6. Its random test covers holds and closed accounts (CL roadmap, section 8);
- a read of the holds that were released, of the account freezes that were lifted, and of the earlier changes of state: the item that needs one. They are in the store, and on no route (R20);
- a second person who confirms a hold, an account freeze or a closing: not planned (ADR 0007 point 19).

### The choices the roadmap and ADR 0008 left

Rows 22 and 23 of the CL roadmap's section 7 are open, with a suggestion each, and ADR 0008 leaves what its points 25, 42 and 48 name, and one question under "What is left open". This spec decides them.

| Choice | Decided | Rule |
|---|---|---|
| Where the state, the holds and an account freeze are kept (CL2 R11; CL roadmap, row 18) | Each event is a row that is written once, in a table of its own: a hold, its release, an account freeze, its lifting, a change of state. What an account is now is on its balance row: the amount on hold, the account state, and the account freeze in place. The row of an account stays written once. | R1, R5 |
| Why what an account is now is on the balance row | The lock on an account is taken on that row, and every posting reads it under the lock already. So a decision reads one row, and adds up no history. The records beside it say the same by another path, and the check of the tests sets the two against each other. | R5, R6, R25 |
| What a hold is, as a record (row 23) | As suggested: a hold that is placed and its release are two records, each written once. A hold is of one account, of money above zero in the account's currency, with a stated reason. It has a hold id, which the core gives. It has no end date. | R10 |
| A hold of a part, and a release of a part (row 23) | Neither. A hold is placed in whole and released in whole, once. To hold less is to release it and to place another. | R10, R12 |
| What a hold is checked against (row 23) | The available balance, like a debit: a hold above it is refused, `insufficientFunds`. A hold of exactly the available balance is taken. | R11 |
| Who places and releases a hold (row 23) | An operator, through a route, and nothing else in CL. | R11, R12 |
| The available balance (ADR 0008 point 42) | The kept balance less the amount on hold. It has no overdraft limit in it (CL roadmap, section 6). It may be below zero. | R5 |
| How many account freezes an account may have at a time | One. A second is refused, `alreadyFrozen`. To change what a freeze blocks is to lift it and to place another. | R13, R14 |
| What an account freeze takes and refuses (row 22) | As suggested. One that blocks debits refuses money that leaves the account and a hold, and takes money that comes in. One that blocks all activity refuses money in both directions and a hold. | R7, R11 |
| What an account freeze does to a reversal (ADR 0008 point 25) | Nothing. A reversal corrects the bank's own books, whatever the customer may do with the account. | R8 |
| Whether an account freeze keeps a hold from being released, or a freeze from being lifted | No. Neither takes anything from the account. | R12, R15 |
| What a dormant account takes (row 22) | What an account takes under an account freeze that blocks debits, with a reason of its own: money comes in, none leaves, and no hold is placed. | R7, R16 |
| What makes a dormant account active again (row 22) | An operator, by a change of state to `open`. In CL nothing else changes a state: no posting does. | R16, R17 |
| What a closed account takes (row 22; ADR 0008 point 25) | Nothing: no posting, no reversal, no hold, no account freeze and no change of state. Its reads answer as before. | R7, R8, R16 |
| What closing needs (row 22) | As suggested, and one thing more: a balance of zero, no hold in place, and no account freeze in place. | R17 |
| Whether a closed account can be opened again (ADR 0008, "What is left open") | No. Closed is for good, as a closed business date is. | R16 |
| How a wrong posting is put right that is found after its account was closed (ADR 0008, "What is left open") | By a new posting that does not name the closed account: a GL posting, or a credit of another account of the customer. The wrong posting and the correction both stay in the books. | R8 |
| The reasons that CL5 adds to a posting, and how they are told apart (row 22; ADR 0008 point 48) | Three words: `accountClosed`, `accountFrozen` and `accountDormant`, each with the account number. The new-core adapter gives the first as `accountClosed` and the other two as `accountBlocked` (CH10 R5; [MG1](mg1-the-new-core-as-the-second-backend.md) R23) without a guess. | R7 |
| Their place in the order of the reasons | After `valueDateBeforeOpening` and before `insufficientFunds`, in the order closed, frozen, dormant: what an account is for good, then what an operator has made of it, then what it holds. | R7 |
| Whether a state or an account freeze is looked at as it was on a value date | No. A back-dated posting is held against what the account is now, as a back-dated debit is held against what it holds now (CL4 R10). | R7 |
| What makes each request harmless to repeat (ADR 0007 point 31) | Placing a hold, placing an account freeze and changing a state ask for an event that could come again: each has a request id, which is a column of the row that it wrote (CL2 R7). Releasing a hold and lifting an account freeze name a state that is reached once and for good: each is harmless by what it asks for. | R11, R12, R14, R15, R17 |
| The ids of a hold, an account freeze and a change of state | Whole numbers from 1, which the database gives. They may have gaps. Within one account they rise in the order of recording, since each is written under the lock on the account. | R10, R13, R16 |
| What the database keeps of a closed account | That its balance row says a balance of zero, nothing on hold and no account freeze. So the database refuses to move the kept balance of a closed account, whoever asks. | R3 |
| Whether a hold is in the lines of an account | No. A hold has no line number, and the read of an account's lines is as it was (glossary, "Hold"; LG6 R40, as what the new core does not do). | R10, R19 |
| The routes | `POST /operator/core/holds`, `/released-holds`, `/account-freezes`, `/lifted-account-freezes` and `/account-state-changes`, and `GET /operator/core/accounts/{accountNumber}/holds`. | R22 |

### What was found while this spec was written

No code was changed for this spec. The script under "Tables" was run on the test server, SQL Server 2022, on 2026-12-25, after the scripts `0013` to `0017`, in a database made for the trial and dropped after it. The rest was read in the repository.

- **The script does what it is there for.** Two accounts that were there before it, one of which held 75.00, each had the new columns afterwards: nothing on hold, the state `open` and no account freeze. No default was left on the table. As a member of `core_module`, a row of each of the five tables was inserted, and the balance row was updated with each of the four columns.
- **The five tables are written once.** An `UPDATE` and a `DELETE` of a hold, a release, an account freeze, a lifting and a change of state were each refused with error 229. A `DELETE` of a balance row was still refused.
- **What the keys refuse.** A second hold under one request id, a second release of one hold and a second lifting of one account freeze were refused with error 2627. With error 547: a hold in USD on an account in NZD, a hold of zero, a hold of an account id that no account has, a release of a hold id that no hold has, an account freeze that blocks `credits`, a change of state from `closed`, from `open` to `open`, and to a word that is no state.
- **The balance row cannot lie about its account freeze.** A row that names an account freeze of another account, one that says `allActivity` of a freeze that blocks `debits`, and one with an id and no word were each refused with error 547.
- **The database refuses a closed account that holds something.** A balance row was refused the state `closed` while it held 75.00, while it had an amount on hold, and while it named an account freeze. A row that was `closed` was refused a kept balance of 10.00. So a posting that names a closed account fails in the database, also if code let it through.
- **What the database takes all the same.** An amount on hold above the kept balance, which a reversal may leave (R8). And the state `open` on a row that was `closed`: that closed is for good is kept by code and by the check of the tests (R3).
- **An id is used up by a refusal of the database.** The account freeze that was inserted after one that a check refused got the id 3, and no freeze has the id 2. So the ids have gaps, and no rule reads a count from one.
- **The available balance is worked out in one place.** The domain type of a balance gives it, and gives the kept balance (CL7, "Domain types"). The check of a debit and the reads all ask that type. R5 changes that one place.
- **A posting reads the whole balance row under the lock** (CL7 R9), by the statement that takes the lock. So the state and the account freeze of an account come with the row that a posting has already, at no further read.
- **Reversing does not look at the posting reference before it asks the engine** (CL7 R16): until now it had no reason of its own to refuse, and the engine tells a repeat. With `accountClosed` it has one, and a repeat of a reversal must still be answered from the posting when its account has been closed since (ADR 0008 point 17). So R8 has the use case read the reference first, as an account posting does (CL7 R13).
- **CL2 says that an account holds no state, and is opened open** (CL2 R11). The row of an account still holds none. The state is beside it, on the balance row, which the opening writes (R5).
- **The request id is a type of `Core.Accounts` already**, and an opening keeps it as a column of the row that it wrote, with a unique key, and with no record beside it (CL2 R7). The three use cases of CL5 that have one keep it in the same way. They read it after the lock on the account, as an account posting reads its posting reference (CL7 R13). Read before the lock, the second of two requests at once would find no hold, wait for the first, and then be refused for lack of money, though its hold was placed.
- **The operator frame refuses a field that a route did not name, and every query parameter** (CH2 R58). So the read of the holds has no parameter, and gives every hold in place.
- **Every test that reads an available balance holds an account with no hold**, so each of them stays true (CL7 and CL4, test lists).
- **The check of the subledger reads the balance rows** (CL7 R24). R25 adds what it looks for in the four new columns and the five new tables.
- **The glossary says that an account is dormant after a period that its product sets.** CL has no product. In CL an operator makes an account dormant, and PE5 builds the rule (CL roadmap, section 6).

## Rules

The words of CL1, CL3, CL2, CL7 and CL4 hold here: the business date, taking the business date, taking business, a module transaction, a use case, "try again later", who asks, a request id, the rule, the posting engine, a repeat, an account posting, a credit, a debit, a transfer, a reversal, the balance row, the kept balance, the lock on an account, a picture, a refusal of the bank's business, a refusal of bookkeeping, the opening date. Words added below.

- **A hold** is an amount of money that is set aside on an account (R10). It is **in place** from when it is placed until it is released.
- **The amount on hold** of an account is the sum of the money of its holds that are in place (R5).
- **The available balance** of an account is its kept balance less its amount on hold (R5).
- **An account freeze** is a restriction on one account that blocks debits, or all activity (R13). It is **in place** from when it is placed until it is lifted, and its account is **frozen** for that long.
- **The account state** is `open`, `dormant` or `closed` (R16).
- **A stated reason** is the text for a person that says why an operator asked: 1 to 140 characters, none a control character, kept as it was given. Nothing decides by it. It is not the reason of a refusal, which is a word.
- **Money that leaves** an account is a debit of it, and a transfer for the account that the money leaves. **Money that comes in** is a credit of it, and a transfer for the account that the money goes to.
- **The five use cases** of this spec place a hold, release a hold, place an account freeze, lift an account freeze, and change the state of an account.

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The script.** `database/schema/0018_holds_freezes_and_states.sql`, owned by `Core.Accounts`, does two things. It creates five tables in the module schema `core`: `core.Hold`, `core.HoldRelease`, `core.AccountFreeze`, `core.AccountFreezeLift` and `core.AccountStateChange`. And it adds four columns to `core.AccountBalance`: the amount on hold, the account state, and the id of the account freeze in place with what that freeze blocks. For each balance row that exists when it is applied, the amount on hold is zero, the state is `open` and there is no account freeze: before this script nothing could place a hold or an account freeze or change a state. The script gives the two columns that are never empty their value by a named default, and drops both defaults again, so that no column has a default when it has ended. It inserts no row. If another script has taken the number `0018` on `master` first, this one takes the next free number (ADR 0002 point 14). | ADR 0002 points 14 to 17; ADR 0008 point 36; CL7 R2 | Script tests (SK2 R31 to R39; CH2 R12) |
| R2 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on each of the five tables to `core_module`. So the module login can place a hold and release it, place an account freeze and lift it, and record a change of state, and can never change or remove what it wrote. A hold is released, an account freeze is lifted and a state is changed by a new row, and never by a change to a row. On `core.AccountBalance` the rights are as they were: the module login inserts a balance row and updates one, and is denied `DELETE` (CL7 R3). | ADR 0002 point 13; CL roadmap, principle 1; CL7 R3 | The database; tests |
| R3 | **What the database keeps**, beside the rights. A hold is of an account that exists, in that account's currency, and of an amount above zero. There is one hold for a request id, and one release for a hold at most, of a hold that exists. An account freeze is of an account that exists, and blocks `debits` or `allActivity`. There is one account freeze for a request id, and one lifting for an account freeze at most. A change of state is of an account that exists, goes from `open` to `dormant` or `closed`, or from `dormant` to `open` or `closed`, and never from `closed`. There is one change of state for a request id. On a balance row the amount on hold is not below zero, the state is one of the three words, and the account freeze is named whole or not at all: the row names an account freeze of its own account, with the word that this freeze has. And a balance row that says `closed` has a kept balance of zero, nothing on hold and no account freeze, so the database refuses to move the kept balance of a closed account. The database does not keep these: that the amount on hold is the sum of the holds in place; that an account has one account freeze in place at most, and that the row names it; that the state on the row is where the last change of state went, and `open` when there is none; that each change of state begins where the one before it ended; that a row which says `closed` is never changed again; that the business date on a record was the business date; and that an amount on hold is covered by the kept balance. Code keeps all but the last (R5 to R17), and the check of R25 holds every test to them. The last is not a rule: a reversal may take the kept balance below the amount on hold (R8). | ADR 0008 points 25, 36, 42 and 50; ADR 0002 points 13 and 17; ADR 0004 points 12 and 13; CL7 R3 | The database; R5 to R17; the check of R25 |
| R4 | **The model.** `AccountsDbContext` maps the five tables beside the four that it has, and the four new columns of `core.AccountBalance`, and still no table of the ledger. From [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R3 on it maps `core.ProofRun` too: ten tables. The money of a hold and the amount on hold are mapped as CH2 R7 says of an amount: the money of a hold is read back with the currency of its own row, and the amount on hold with the currency of the balance row. The account state and what an account freeze blocks are written as the words under "Tables", matched exactly. This changes CL2 R4 and CL7 R4. | ADR 0002 point 22; ADR 0004 points 12, 13 and 15; CH2 R7 and R13; CL2 R4; CL7 R4 | Script tests (CH2 R13); tests |

### The balance row, and the lock

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **What an account is now.** The balance row of an account (CL7 R8) holds three things more. The **amount on hold**: a `Money` in the account's currency, zero or above, which is the sum of the money of the account's holds that are in place. The **account state** (R16). And the **account freeze in place**, with its id and what it blocks, or none (R13). The opening of an account writes them with the row: nothing on hold, the state `open` and no account freeze. An account that is taken on gets them with its first balance row too: the sum of the holds that it brings, the state `open`, and the account freeze that it brings or none ([MG3](mg3-the-load-path-in-the-new-core.md) R17). After that only the five use cases write them: placing a hold raises the amount on hold and releasing one lowers it (R11, R12), placing an account freeze names it on the row and lifting it clears the row (R14, R15), and a change of state sets the state (R17). Each writes the balance row in the module transaction of the record that it writes, under the lock on the account, so neither stays without the other. A posting writes none of the three: it moves the kept balance and the last line number, as before (CL7 R10). The **available balance** is the kept balance less the amount on hold. It is domain code, worked out from the one row, in the one place that CL7 has for it. It is below the kept balance while a hold is in place, and it may be below zero: when the kept balance is, and when a reversal has taken the kept balance below the amount on hold. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R5) the row also holds the date since which the account is unused. The opening of the account writes it, a credit, a debit and a transfer do, and so does a change of state to `open`; no hold, no account freeze and no other change of state does. So whatever a posting, a hold, an account freeze or a change of state decides by is on the row that it has locked and read, and no decision adds up a history (ADR 0008, "What this gives"). The three things that this rule adds hold nothing that the records of R10, R13 and R16 do not say, as the kept balance holds nothing that the posting lines do not say. This changes CL7 R8, R14 and R18, CL2 R11 and R12, and CL4 R10. | ADR 0008 points 36, 37 and 42; ADR 0001 point 19; CL2 R11 and R12; CL7 R8 to R10 and R14 | The database, for what R3 lists; tests; the check of R25 |
| R6 | **The lock, and the order of locks.** Each of the five use cases takes the lock on its account (CL7 R9) before it reads anything of the account that it decides by, and holds it to the end of its module transaction. The order is the one of CL7 R9. First the business date lock, in shared mode, by taking the business date (CL1 R13). Then the lock on the one account. Then nothing else: no use case of CL5 names two accounts, and none takes a number from a series. Releasing a hold and lifting an account freeze name a record by its id: the use case reads that record first, which never changes, to learn its account, as reversing reads the posting first (CL7 R16), and then takes the lock. So a posting, a hold, an account freeze and a change of state on one account are made one after the other, and each reads the balance row as the one before it left it. Those on different accounts do not wait for each other. A use case that lost a lock is run again (CL1 R3 and R4). | ADR 0002 points 39, 41 and 42; ADR 0008 point 37; ADR 0001 point 19; ADR 0003 points 22 and 23; CL roadmap, principles 3 and 6; CL7 R9 | Tests |

### Postings to an account

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **What an account posting is refused for.** The reasons of the bank's business have three more (CL7 R14; CL4 R9). `accountClosed`, with the account number: an account that the request names is closed. `accountFrozen`, with the account number, the id of the account freeze and what it blocks: the account that the money leaves has an account freeze in place, of either kind; or the account that the money comes into has one that blocks all activity. `accountDormant`, with the account number: the account that the money leaves is dormant. They are looked for after `valueDateBeforeOpening` and before `insufficientFunds`, so the order is `unknownAccount`, `sameAccount`, `wrongCurrency`, `valueDateBeforeOpening`, `accountClosed`, `accountFrozen`, `accountDormant`, `insufficientFunds`: what an account is for good, then what an operator has made of it, then what it holds. For a transfer each reason looks at the account that the money leaves first, and names the first of the two for which it holds. So money comes into a dormant account and into one that is frozen for debits, and none leaves either. `insufficientFunds`, with the available balance, is now said against the available balance of R5: the money of a debit, or of a transfer for the account that the money leaves, is more than the kept balance less the amount on hold. A debit of exactly the available balance is taken, and leaves the holds covered and nothing more. The state and the account freeze are read from the balance row, under the lock, as they are now: nothing looks at what an account was on the value date of a back-dated posting, as nothing looks at what it held then (CL4 R10). Like every reason of the bank's business, these are looked for only when no posting holds the posting reference (CL7 R13): a request under the reference of a posting is answered from that posting, also when its account has been frozen, made dormant or closed since (ADR 0008 point 17). A refusal names one reason and what it found, writes nothing, and uses up no posting reference and no line number: the same request is posted when the freeze has been lifted or the account made open again. A refusal for `accountClosed` is the one that no later request under the same reference can get past. This changes CL7 R14 and CL4 R9. | ADR 0008 points 17, 19, 42, 48 and 49; ADR 0001 point 19; CH10 R5, as what a backend will be asked to tell apart; CL roadmap, section 7, row 22, and principle 7; CL7 R13 and R14; CL4 R9 and R10 | Tests |
| R8 | **A reversal, and a closed account.** The use case that reverses a posting (CL7 R16) has one reason of the bank's business: `accountClosed`, with the account number. From [PE2](pe2-accrual-and-interest-payment.md) R12 on it has one more, `notAMovement`, which step 5 looks for first. Its steps are now these. (1) It takes the business date. (2) It reads the posting to reverse, and takes the lock on each account that its lines name, as before. (3) It reads the posting that holds the posting reference, by the ledger's read (CL3 R21). When there is one, it gives the engine the reversal and gives back what the engine answers, which is **already posted** or `referenceUsed`: a reversal that was made before its account was closed is told so again afterwards. (4) When the core is not taking business, the answer is "try again later". (5) When an account that the posting to reverse names is closed, the answer is a refusal of the bank's business, `accountClosed`, with the number of the first such account in the order of the places of the lines. It is given before the ledger is asked, so also for a posting that the ledger would refuse to reverse for a reason of its own. (6) It gives the engine the reversal, and moves the balances, as CL7 R16 says. A reversal has no other reason of the bank's business than these two. An account freeze does not stand in its way, of either kind, and neither does a dormant account: a reversal corrects the bank's own books, whatever the customer may do with the account. It is still not checked against the available balance, so it may take the kept balance below the amount on hold, and the available balance below zero. A wrong posting that is found after its account was closed cannot be reversed, and the account is never opened again (R16). What such a posting left is a claim of the bank on a person, or a debt of the bank to one. It is booked by a new posting that does not name the closed account: a GL posting (CL3 R20), or a credit of another account of the customer. All of them stay in the books. This changes CL7 R16. | ADR 0008 points 17, 21 to 25 and 27, and "What is left open"; ADR 0001 point 19; CL3 R19 and R21; CL7 R13 and R16 | Tests |
| R9 | **Two at once.** Whatever names one account is made one after the other, by the lock (R6), and the second reads the balance row as the first left it. So of a hold and a debit at once that the account can cover one of, one is taken and the other is refused, `insufficientFunds`; and so of two holds. Of a closing and a credit at once, either the credit is posted and the closing is refused, `balanceNotZero`, or the account is closed and the credit is refused, `accountClosed`: never both, and never a closed account that holds money. Of an account freeze that blocks debits and a debit at once, either the debit is posted first or it is refused, `accountFrozen`. Of two account freezes at once under two request ids, one is placed and the other is refused, `alreadyFrozen`. Of two releases of one hold at once, one answers released and the other already released, and the amount on hold falls once; and so of two liftings. Two requests at once under one request id and with one content name one account: the second waits for the lock, finds at its step 3 what the first made, and is told so, and the balance row has moved once. Two at once under one request id that name different accounts do not wait for each other. The key of the request id lets one be written, and the use case of the other is run once more (CL3 R1), finds that row, and is told request id reused. Nothing of its first run stays, its write of the balance row included. None of these ever gets a fault. | ADR 0002 points 39, 41 and 42; ADR 0008 point 37; CL3 R1; CL2 R7; CL7 R17 | The database; tests |

What each state and each account freeze takes, and what it is refused with (R7, R8, R11, R12, R14, R15):

| The account | Money that comes in | Money that leaves | A hold is placed | A reversal | A hold is released, an account freeze is lifted |
|---|---|---|---|---|---|
| Is `open`, with no account freeze | Taken | Taken, up to the available balance | Taken, up to the available balance | Taken | Taken |
| Is `dormant` | Taken | `accountDormant` | `accountDormant` | Taken | Taken |
| Has an account freeze that blocks `debits` | Taken | `accountFrozen` | `accountFrozen` | Taken | Taken |
| Has an account freeze that blocks `allActivity` | `accountFrozen` | `accountFrozen` | `accountFrozen` | Taken | Taken |
| Is `closed` | `accountClosed` | `accountClosed` | `accountClosed` | `accountClosed` | It has none in place |

### Holds

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **A hold.** A hold is one row, written once: a hold id, the account, a `Money` above zero in the account's currency, a stated reason, the business date on which it was placed, the name of who placed it, the system time, and the request id of the placing. The **hold id** is a whole number from 1, which the database gives; it may have gaps, and among the holds of one account it rises in the order in which they were placed. The **release** of a hold is a row of its own, written once: the hold, a stated reason, the business date on which it was released, the name of who released it, and the system time. A hold has one release at most. A hold is **in place** when it has none. Nothing of a hold ever changes: not its money, not its account, not its reason. It has no end date, and no part of it is released: it is in place in whole until it is released in whole. A hold is not a posting. It has no line, takes no line number and is in no read of lines; it moves no kept balance and no balance of a GL account; and the ledger is not asked and is told nothing (ADR 0001 point 18). It lowers the available balance of its account by its money for as long as it is in place, and does nothing else. An account may have any number of holds in place. An account that is taken on brings the holds that it had where it was kept before ([MG3](mg3-the-load-path-in-the-new-core.md) R17). Each is a hold of this rule, placed on the business date of the taking on, under a request id that begins with `TKO-H-`, and is released like any other. | Glossary, "Hold"; ADR 0008 point 42; ADR 0001 points 18 and 19; ADR 0005 point 48; LG6 R40, as what the new core does not do; CL roadmap, section 7, row 23 | The database; tests; the check of R25 |
| R11 | **Placing a hold.** `Core.Accounts` has a use case that is given a request id (CL2 R7), an account number, which the rule has read, a `Money` above zero, a stated reason and the name of who asks. It is one module transaction, run in the way of CL3 R1. It goes through these steps, and answers at the first that gives an answer. (1) It takes the business date (CL1 R13). (2) It reads the account by its number, and takes the lock on it when it is there (R6). (3) It reads the hold that holds the request id. When there is one of the same account, of the same money and with the same stated reason, the answer is **already placed**, with its hold id. When there is one that differs in any of the three, the answer is **request id reused**, and one entry of level `Warning` is logged. Both are so whatever the state of the business date, and whatever has become of the hold or of the account since, and nothing is written. The read comes after the lock, so that of two requests at once under one request id the second finds the hold of the first (R9). (4) When the core is not taking business, the answer is "try again later". (5) It answers **refused**, with the first of these reasons that holds. `unknownAccount`, with the account number. `wrongCurrency`, with the account number and the currency of the account: the money is in another. `accountClosed`. `accountFrozen`, with the id of the account freeze and what it blocks: the account has an account freeze in place, of either kind. `accountDormant`. `insufficientFunds`, with the available balance: the money is more than the available balance of the account. They are the words of R7, with the same fields. (6) It writes the hold, with the business date of step 1 and the system time, read once from the `TimeProvider`, and the balance row, with the amount on hold raised by the money. The answer is **placed**, with the hold id. A hold of exactly the available balance is taken, and leaves it at zero. An account whose available balance is zero or below takes no hold. Who asks is not content: a repeat under another operator's name is a repeat. A refusal writes nothing, and uses up no request id. A taking on places the holds that an account brings without this use case, and holds them to one thing of step 5: together they are no more than the balance ([MG3](mg3-the-load-path-in-the-new-core.md) R17). An account freeze that the account brings does not stand in their way. | ADR 0007 points 29, 31, 32 and 38; ADR 0003 points 23 and 33; ADR 0002 points 39 and 42; ADR 0008 point 42; CL1 R13; CL2 R7; CL3 R1; CL roadmap, section 7, row 23 | The database; tests |
| R12 | **Releasing a hold.** `Core.Accounts` has a use case that is given a hold id, a stated reason and the name of who asks. It is harmless to repeat by what it asks for: that this hold is released. It is one module transaction. (1) It takes the business date. (2) It reads the hold. When no hold has the id, the answer is **unknown hold**. Otherwise it takes the lock on the account of the hold (R6). (3) It reads the release of the hold. When there is one, the answer is **already released**, whatever the state of the business date, and nothing is written: the stated reason and the name of the first release stay. (4) When the core is not taking business, the answer is "try again later". (5) It writes the release, with the business date of step 1 and the system time, and the balance row, with the amount on hold lowered by the money of the hold. The answer is **released**. Nothing of the account refuses a release: not an account freeze of either kind, and not a dormant account. A release takes nothing from the account. A closed account has no hold in place (R17). | ADR 0007 points 29, 31 and 38; ADR 0003 points 23 and 33; CL7 R16, as the pattern; CL roadmap, section 7, row 23 | The database, for one release of a hold; tests |

### Account freezes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **An account freeze.** An account freeze is one row, written once: an account freeze id, the account, what it blocks, a stated reason, the business date on which it was placed, the name of who placed it, the system time, and the request id of the placing. It blocks `debits`, or `allActivity`. The **account freeze id** is a whole number from 1, which the database gives, and it may have gaps. The **lifting** of an account freeze is a row of its own, written once: the account freeze, a stated reason, the business date, the name of who lifted it, and the system time. An account freeze has one lifting at most, and is **in place** when it has none. An account has one account freeze in place at most, and its balance row names it. Nothing of an account freeze ever changes: to change what it blocks is to lift it and to place another, by two requests, between which the account is not frozen. An account freeze moves no money and no balance, and changes no hold: the holds of the account that are in place stay so when a freeze is placed and when it is lifted. No account freeze blocks credits alone. An account that is taken on brings the account freeze that it had where it was kept before ([MG3](mg3-the-load-path-in-the-new-core.md) R17): one of this rule, placed on the business date of the taking on, and lifted like any other. | Glossary, "Account freeze"; ADR 0001 point 19; LG6 R72, as what the new core does not copy; CL roadmap, section 7, row 22 | The database; tests; the check of R25 |
| R14 | **Placing an account freeze.** `Core.Accounts` has a use case that is given a request id, an account number, what the freeze blocks, a stated reason and the name of who asks. It is one module transaction, run in the way of CL3 R1. (1) It takes the business date. (2) It reads the account, and takes the lock on it when it is there. (3) It reads the account freeze that holds the request id. When there is one of the same account, that blocks the same and has the same stated reason, the answer is **already placed**, with its id, whatever has become of it since. When there is one that differs in any of the three, the answer is **request id reused**, and one entry of level `Warning` is logged. Both are so whatever the state of the business date. (4) When the core is not taking business, the answer is "try again later". (5) It answers **refused**, with the first of these that holds. `unknownAccount`. `accountClosed`. `alreadyFrozen`, with the id of the account freeze in place and what it blocks. (6) It writes the account freeze, and the balance row, which now names it. The answer is **placed**, with the account freeze id. A dormant account can be frozen, and so can an account with holds in place, one that holds nothing and one whose balance is below zero. A taking on places the account freeze that an account brings without this use case ([MG3](mg3-the-load-path-in-the-new-core.md) R17): the account is new, and has none. | ADR 0007 points 29, 31, 32 and 38; ADR 0003 points 23 and 33; CL1 R13; CL2 R7; CL3 R1 | The database; tests |
| R15 | **Lifting an account freeze.** `Core.Accounts` has a use case that is given an account freeze id, a stated reason and the name of who asks. It is harmless to repeat by what it asks for: that this account freeze is lifted. (1) It takes the business date. (2) It reads the account freeze. When none has the id, the answer is **unknown account freeze**. Otherwise it takes the lock on its account. (3) When the freeze has a lifting, the answer is **already lifted**, whatever the state of the business date, and nothing is written. (4) When the core is not taking business, the answer is "try again later". (5) It writes the lifting, and the balance row, which now names no account freeze. The answer is **lifted**. Nothing of the account refuses a lifting. A request that was refused while the freeze was in place is taken when it is sent again afterwards (R7). | ADR 0007 points 29, 31 and 38; ADR 0003 points 23 and 33; R12, as the pattern | The database, for one lifting of an account freeze; tests |

### Account states

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R16 | **The three states.** An account is `open`, `dormant` or `closed`. It is opened `open` (CL2 R11), and its state is on its balance row (R5). An **open** account takes everything that R7 to R15 do not refuse for another reason. A **dormant** account is one that is set aside as not in use, by an operator or, since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R10), by EOD. Money comes into it, a reversal is taken, a hold on it is released, and an account freeze is placed on it and lifted; no money leaves it, and no hold is placed on it. In CL only an operator makes an account dormant, and only an operator makes it open again: no posting changes a state. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) EOD also makes an account dormant, in the close of its dormancy date, when no customer has used it for the dormancy period of its product. That is one change of state too, asked for by `eod` under a request id that begins with `EOD-DOR-` (PE5 R9), and still only an operator makes the account open again. A **closed** account takes nothing: no posting, no reversal, no hold, no account freeze and no change of state. It holds nothing, has nothing on hold and is not frozen (R17). Since [PE2](pe2-accrual-and-interest-payment.md) R26 an account whose accrued interest does not round to zero is not closed either, and what is left on the interest row of a closed account is a rounding difference that nothing pays. Closed is for good, as a closed business date is: a closed account is never opened again, by no use case and by no route. A closed account is not removed, and nothing that was written of it changes: its row, its balance row, its lines, its holds with their releases, its account freezes with their liftings and its changes of state are read as before, and every read of R18 to R20 and of CL7 and CL4 answers for it. A request under the reference of a posting that was made before the closing is still answered from that posting (R7). Each change of state is one row, written once: the account, the state that it left, the state that it went to, a stated reason, the business date, the name of who asked, the system time, and the request id. An account has gone through its changes in the order of their ids. | Glossary, "Dormant account" and "Closed account"; ADR 0008 points 17 and 25, and "What is left open"; ADR 0003 point 21, as the pattern; CL2 R11; CL roadmap, section 6 and section 7, row 22 | The database, for what R3 lists; tests; the check of R25 |
| R17 | **Changing the state of an account.** Since [PE2](pe2-accrual-and-interest-payment.md) R13 the steps below are an operation of the public interface of `Core.Accounts` in the module transaction of its caller, and the use case that an operator's request reaches is the one of `Core.Interest` (PE2 R26). That use case looks first, for a closing, whether the accrued interest of the account rounds to zero, and answers **refused**, `accruedInterest`, when it does not. Only it calls the operation, which logs what it did once its caller has committed. The operation is given a request id, an account number, the state to go to, a stated reason and the name of who asks. It is one module transaction, run in the way of CL3 R1. (1) It takes the business date. (2) It reads the account, and takes the lock on it when it is there. (3) It reads the change of state that holds the request id. When there is one of the same account, to the same state and with the same stated reason, the answer is **already changed**, with the state that it left and the state that it went to, whatever the account has become since. When there is one that differs in any of the three, the answer is **request id reused**, and one entry of level `Warning` is logged. Both are so whatever the state of the business date. (4) When the core is not taking business, the answer is "try again later". (5) It answers **refused**, with the first of these that holds. `unknownAccount`. `accountClosed`: the account is closed, whatever state was asked for. `sameState`, with the state: the account is in the state that was asked for. And when the state to go to is `closed`: `accountFrozen`, with the id of the account freeze and what it blocks; `holdsInPlace`, with the amount on hold; and `balanceNotZero`, with the kept balance, which may be above zero or below it. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R8 there is one more after these for `closed`: `backDatedToday`, with the business date, when a posting that was booked on the business date with an earlier value date names the account. It is read from the ledger, under the lock on the account. Since 2026-12-29 there is one more for `open`: `unusedSinceLaterDate`, with the account number and the date since which the account is unused, when that date is after the business date ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5). (6) It writes the change of state, with the state that the row had and the state that was asked for, and the balance row, with the new state, and for a change to `open` with the business date as the date since which the account is unused ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5). The answer is **changed**, with both states. So the changes are these four: from `open` to `dormant`, from `dormant` to `open`, and from either to `closed`. Only closing needs anything of the account: a kept balance of zero, no hold in place and no account freeze in place, and since PE6 no back-dated posting of the business date. An account with holds, with an account freeze or with a balance below zero can be made dormant, and made open again. A dormant account that holds money is closed in three steps: it is made open, emptied, and closed. | ADR 0007 points 29, 31, 32 and 38; ADR 0003 points 23 and 33; ADR 0008 point 25; CL1 R13; CL2 R7; CL3 R1; CL roadmap, section 7, row 22, and the closing demo, step 8 | The database; tests |

### Reading

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R18 | **Reading an account.** The read of an account (CL2 R13; CL7 R18) also gives its account state, its amount on hold, and its account freeze in place when it has one: the account freeze id, what it blocks, its stated reason, the business date on which it was placed, who placed it and the system time. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R14) it also gives the date since which the account is unused, and for an `open` account whose product sets a dormancy period its dormancy date. The available balance that it gives is that of R5. All of it is read by one statement, with the account and its balance row, so it is of one moment. The read takes no lock and waits for none, and is answered whatever the state of the business date and whatever the state of the account. This changes CL2 R13 and CL7 R18. | ADR 0008 points 36 and 42; ADR 0002 point 40; ADR 0007 points 26 and 30; CL2 R13; CL7 R18 | Tests |
| R19 | **The other reads of an account.** The read of an account's lines (CL7 R19) gives the available balance of R5, of the same moment as the lines and the balance. Nothing else of it changes: no hold is among the lines, and no line says what the account was when it was written. The read of the balance on a value date (CL4 R12) does not change at all: a hold is in no balance. Both answer for an account in every state. This changes CL7 R19. | ADR 0008 points 34, 41 and 42; CL7 R19; CL4 R12 | Tests |
| R20 | **Reading the holds of an account.** The public interface of `Core.Accounts` has a read that is given an account number, which the rule has read. In one picture (CL7 R1) it reads the account, its balance row and the holds of the account that are in place. It gives **unknown account**, or: the account number, the currency, the balance, the amount on hold, the available balance, and every hold in place, in the order of the hold ids, each with its hold id, its money, its stated reason, the business date on which it was placed, who placed it and the system time. So the holds and the amount on hold are one picture: the money of the holds that are given adds up to the amount on hold. It gives no hold that was released. The read takes no lock, and is answered whatever the state of the business date and of the account. A hold that was released, an account freeze that was lifted and an earlier change of state are in the store and in no read of CL5. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R14) the changes of state of an account have a read of their own. | ADR 0002 point 40; ADR 0007 points 26 and 30; ADR 0001 point 20; CL7 R1 and R19; CL roadmap, principle 10 | Tests |
| R21 | **What is logged.** One entry of level `Information` each, by the use case, after its transaction has committed: when a hold is placed, with the hold id, the account number, the request id and who asked; when one is released, with the hold id, the account number and who asked; when an account freeze is placed, with its id, the account number, what it blocks, the request id and who asked; when one is lifted, with its id, the account number and who asked; when a state is changed, with the account number, both states, the request id and who asked; and when one of the five is refused, with the request id or the id that was named and the reason. A request id that is reused is logged at level `Warning`. A repeat that is told already placed, already released, already lifted or already changed logs nothing, and a use case that is run once more logs once. A refusal of a posting for one of the three reasons of R7, or of a reversal for `accountClosed`, is logged as every refusal of a posting is (CL7 R20). No entry holds an amount, a balance or the name of a customer, and none holds a stated reason: it may name a person or a matter. CL5 adds no metric. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R16) one entry of level `Information` is logged when the accounts of a business date are made dormant, with the date and their number, and the counter `mybank.core.accounts.made_dormant` goes up by that number. No entry names one of them. | CL7 R20 and CL2 R15, as the pattern | Tests |

### The operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **The routes.** The table of `Core.Accounts` gets six routes, and then holds seventeen; from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R16 on it holds nineteen, and from [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R17 on twenty, with `GET /operator/core/accounts/{accountNumber}/state-changes/{afterAccountStateChangeId}`. `POST /operator/core/holds` calls the use case of R11, and `POST /operator/core/released-holds` that of R12. `POST /operator/core/account-freezes` calls the use case of R14, and `POST /operator/core/lifted-account-freezes` that of R15. `POST /operator/core/account-state-changes` calls the use case of R17; since [PE2](pe2-accrual-and-interest-payment.md) R33 it is in the table of `Core.Interest`, whose use case it calls, and the table of `Core.Accounts` has one route fewer. `GET /operator/core/accounts/{accountNumber}/holds` gives the read of R20. `GET /operator/core/accounts/{accountNumber}` gives the read of R18, with three fields more. The table of `Core.Ledger` holds eleven routes, as it did, and from CL6 R16 on thirteen. Each `POST` is given the operator's name by the frame, as who asks, and leaves it on the row that it writes, with the system time (ADR 0007 point 38). Three of the five have a request id and are harmless to repeat by it: the same request id with the same content is told what the first made, and nothing is done again; with other content it is the error `requestIdReused`. The other two are harmless by what they ask for: a hold that is released already answers `alreadyReleased`, and an account freeze that is lifted already answers `alreadyLifted`. A request that is refused records nothing. A refusal is the result `refused`, with `reason` and the fields of that reason, and with no `reasonKind`: each of the five has reasons of the bank's business only. Since [PE6](pe6-interest-after-a-back-dated-posting.md) R27 a change of state may be refused for `backDatedToday` too. On the four routes that post (CL7 R21) the three reasons of R7 are given with `reasonKind` `business`, and so is `accountClosed` on the route of a reversal. A value outside its form is refused with `invalidRequest` before anything is read: a request id, an account number that the rule does not read, an amount, a stated reason, a hold id, an account freeze id, a word that is not `debits` or `allActivity`, and a word that is no account state. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R12) so is a request id of a change of state that begins with `EOD-`, which is EOD's, and since [MG3](mg3-the-load-path-in-the-new-core.md) (R20) a request id of a hold or of an account freeze that begins with `TKO-`, which is one of a taking on. An amount of zero or below is outside its form. A hold id and an account freeze id are written as digits, with no sign and no leading zero. Each route does nothing but call `Core.Accounts` and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. "Try again later" is `503`, `unavailable`. `docs/operator-routes.md` gets a row and a `curl` request for each of the six, and the row of the read of an account names this spec, in the commit that adds the routes (CH2 R63). This changes CL2 R16, CL7 R21, CL4 R14 and CL1 R25. | ADR 0007 points 3, 7 to 9, 19, 22 to 26, 28 to 32, 38, 41, 43 to 46 and 48; CL roadmap, section 7, row 5, and principle 10; CL2 R16; CL7 R21; CL4 R14 | Tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **Composing.** Both hosts compose, with `Core.Accounts`, the read of R20; the reads of R18 and R19 are those that they have. `bank-api` also composes the five use cases, which its routes call. Since [PE2](pe2-accrual-and-interest-payment.md) R34 the fifth, which changes a state, is an operation that the use case of `Core.Interest` calls. `bank-worker` runs nothing new: nothing of CL5 is scheduled work, a close does nothing about a hold, an account freeze or a state, and no hold ends by itself. No setting is added, and no health check. Nothing of `Channels`, of `Payments` or of a backend changes, and no route of the outward contract reaches an account of the new core: a payment instruction places no hold (ADR 0005 point 48). This adds to CL1 R27. | ADR 0001 points 5, 7, 8, 23 and 24; ADR 0005 point 48; CL roadmap, principle 13; CL1 R27; CL7 R22 | Architecture test (SK1 R7); tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **The fixture.** `Testing` gives a test nothing new: a test places a hold or an account freeze, or changes a state, by the use case, through the public interface of `Core.Accounts`, as the module login, on an account that the fixture gave it (CL2 R18; CL7 R23). No fixture writes a row of the five tables, or one of the four columns, past the use cases. Two kinds of test write them themselves, each into a fresh database: the tests of what the database refuses (R2, R3), and the test of the check of R25, which writes what the use cases never would. A test that closes an account does so on an account of its own, so it meets no other test on the shared test database. | ADR 0002 points 27 to 29; ADR 0001 point 46; CL roadmap, principle 2; CL2 R18; CL7 R23 | Tests |
| R25 | **The check of the subledger, with holds, account freezes and states.** The check of CL7 R24 looks for these things more, and fails with a message that names the account when it finds one. An amount on hold that is not the sum of the money of the account's holds that have no release. An account with two account freezes that have no lifting; a balance row that names no account freeze while one of its account has no lifting; and a balance row that names one which has a lifting. A state on a balance row that is not the state to which the account's last change of state went, or that is not `open` when the account has none. A change of state that does not begin where the one before it ended, or a first change that does not begin at `open`. A release that has a business date before that of its hold, and a lifting before that of its account freeze. And, for an account that is closed, a posting line that names it whose posting has a booking date after the business date of the closing. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) (R21) it also looks at every change of state that `eod` asked for or that has a request id of EOD's: it goes from `open` to `dormant`, under the request id of its date and its account, for an account that was due, with the stated reason that says by which date and by which period; and at every `open` account that was due on a business date for which the dormancy step ended. Since [MG3](mg3-the-load-path-in-the-new-core.md) (R34) it also looks at every hold and account freeze under a request id of a taking on, whether or not it is in place: it is of an account that was taken on and names that account, it was placed on the opening date, and such holds add up to no more than the opening posting of the account. It still reads the tables itself, in its one `SNAPSHOT` transaction, and not through the code that it checks. With these, every test that changes anything of an account is held to what R3 says that the database does not keep. Every test of CL5 that changed something runs the check of the ledger, the check of the subledger and the check of the history after its own assertions, whether or not it posted. This adds to CL7 R24. | ADR 0008 point 50; ADR 0002 point 40; CL roadmap, principles 8 and 9; CL7 R24; CL4 R16 | Tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R26 | **The local run.** The AppHost changes nothing. A local bank whose database was made before CL5 gets the four columns on each of its balance rows when the script is applied, with nothing on hold, the state `open` and no account freeze (R1), and needs no reset. | CL roadmap, closing demo, step 8; CL7 R25 | By hand |
| R27 | **Documents.** [../guides/using-the-bank.md](../guides/using-the-bank.md) gets the requests by hand: a hold and its release, an account freeze and its lifting, a change of state, the closing of an account, and the read of the holds of an account. [../guides/local-run.md](../guides/local-run.md) says what an operator of a local bank can restrain an account by. `docs/operator-routes.md` gets what R22 says. The documents in the table at the end of this spec are changed when it says. | CL roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **Who may restrain an account.** An operator can hold any amount that an account covers, freeze any account and close any account that is empty, alone and with no second person: every operator may do everything (ADR 0007 point 19). The record says who did it, and why in that person's words.
- **A stated reason is not checked.** It is a text that an operator typed, and nothing decides by it. It is in the store and in the reads of R18 and R20, and in no log entry.
- **A hold is not for anything.** It names no payment, no cheque and no order of a court, and nothing takes the money that it sets aside. Whoever placed it releases it, and then books what the hold was for.
- **Nothing ends a hold but an operator.** A hold that is forgotten keeps its money from its customer for good. No read of CL5 lists the holds of all accounts.
- **The available balance below zero.** A reversal may take the kept balance below the amount on hold (R8). The account then takes no debit and no hold, its holds stay in place, and nothing reports it.
- **A moment with no freeze.** To change what an account freeze blocks is two requests. Between them a debit may be taken.
- **One freeze, one reason.** An account that two matters call for freezing has one account freeze, with the stated reason of whoever came first. The second is refused, and lifting the first leaves the account not frozen.
- **A refusal is not remembered** (ADR 0008 point 19). A debit that was refused while its account was frozen or dormant is posted when it is sent again afterwards, under the same reference. A caller that needs its answer for good keeps it itself.
- **The reason that is given is the first that holds.** A debit from a dormant account that is also frozen is refused `accountFrozen`. A debit of more than a frozen account holds is refused `accountFrozen`, and never says how much the account holds.
- **A dormant account in CL is one that an operator called dormant.** The core does not count the days without activity, and money that comes into a dormant account does not make it open. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) EOD counts them, for a product that sets a dormancy period, and still no money that comes in makes the account open.
- **A dormant account that holds money cannot be closed as it is.** It is made open first, so that the money can leave (R17). What becomes of money that nobody claims: it stays in the account, by [PE5](pe5-dormancy-and-other-end-of-day-rules.md) R13.
- **A closed account, and what was wrong in it.** A wrong posting that is found after the closing stays, and is put right beside the account (R8). The lines of the closed account then no longer say what the customer was owed.
- **What an account was on a past day.** A back-dated posting is held against the state and the account freeze of today (R7). A credit with a value date on which the account was open is refused when the account has been closed since, and a debit with a value date on which the account was frozen is taken when the freeze has been lifted.
- **The business date of a record is the date on which it was written.** No hold, account freeze or change of state is back-dated, and none has a value date.
- **A repeat takes the lock too.** A request under a request id that was used, and a release or a lifting that was made already, each wait for the account that they name, though they will write nothing.
- **The module login may update a balance row.** The database keeps a closed row empty, and does not keep it closed (R3). The comparison of [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) R8 sets the four columns against the records, and finds a row that differs when an operator asks. Nothing in a running bank looks by itself.
- **Two reads are two moments.** The read of R18 and the read of R20 may give two amounts on hold, when a hold was placed between them.
- **Many holds.** The read of R20 gives every hold in place in one answer, with no limit. An account with thousands of holds in place is not a case that CL makes.
- **An amount on hold past fifteen digits.** A hold that would take the amount on hold past what a `Money` holds cannot be placed: it would be above the available balance long before (ADR 0004 point 9).

## Domain types

All in `Core.Accounts`, in the namespace `MyBank.Core.Accounts.Domain`, beside the types of CL2, CL7 and CL4. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14). `Core.Ledger` gets no type and loses none.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The stated reason | A text | It is 1 to 140 characters, none a control character, and is kept as it was given. |
| The hold id, the account freeze id | A whole number | It is 1 or above. Written as digits, with no sign and no leading zero. |
| The account state | `open`, `dormant` or `closed` | R16 and R17: whether a state can be left, and which states it can be left for. `closed` can be left for none. Written as these words. |
| What an account freeze blocks | `debits` or `allActivity` | R7: whether it stands in the way of money that leaves, which both do, and of money that comes in, which only `allActivity` does. Written as these words. |
| The account freeze in place | An account freeze id, and what it blocks | What the balance row names (R5). |
| The balance of an account | What CL7 lists, and the amount on hold, the account state, and the account freeze in place or none | R5: the amount on hold is in the currency of the kept balance and is zero or above. This changes the type of CL7. |
| The available balance | A kept balance and an amount on hold | R5: the kept balance less the amount on hold. This changes the calculation of CL7. |
| The amount on hold after a hold is placed, and after one is released | An amount on hold, and the money of a hold | R11 and R12: raised by the money, or lowered by it. Lowering it below zero is a mistake of the caller, and throws. |
| The reason of a refusal | The reasons of CL7 R14 and CL4 R9, and `accountClosed` with an account number, `accountFrozen` with an account number, an account freeze id and what the freeze blocks, and `accountDormant` with an account number | Written as these words (R7). This changes the type of CL7. |
| The reason to refuse an account posting | What was asked, and each account that was found, with its balance | R7: the first reason that holds, in the order of R7, or none. This changes the calculation of CL7 and CL4. |
| The reason to refuse a reversal | The accounts that the lines of the posting to reverse name, in the order of the places, each with its balance | R8: `accountClosed` with the first that is closed, or none. |
| The reason to refuse a hold | An account number, a `Money`, and the account that was found with its balance, or none | R11: the first of `unknownAccount`, `wrongCurrency`, `accountClosed`, `accountFrozen`, `accountDormant` and `insufficientFunds` that holds, or none. |
| The reason to refuse an account freeze | An account number, and the account that was found with its balance, or none | R14: the first of `unknownAccount`, `accountClosed` and `alreadyFrozen` that holds, or none. |
| The reason to refuse a change of state | An account number, the state to go to, the account that was found with its balance, or none, and the business date | R17: the first of `unknownAccount`, `accountClosed`, `sameState`, for a closing `accountFrozen`, `holdsInPlace` and `balanceNotZero`, and for a change to `open` `unusedSinceLaterDate`, that holds, or none. `backDatedToday` (PE6 R8) is not among them: it needs the ledger. |
| The same content | What was asked under a request id, and the hold, the account freeze or the change of state that holds it | R11, R14 and R17: the account, and the money, what is blocked or the state to go to, and the stated reason. Who asks is not content. |

The answers of the five use cases and of the read of R20 are public types of `Core.Accounts`, and so are the types of this table that a caller gives or is given. The use cases and the reads reach the database and are not domain code: each is tested against a database (ADR 0001 point 15).

## Tables

All text is matched exactly, in the binary collation, but a stated reason, which is kept as it was given, as a narrative is (CL3, "Tables"). When the script has ended, no column has a default. A business date is a `date`, and a system time a `datetimeoffset`.

### `core.Hold`

One row for each hold that was placed, written once (R10).

| Column | Type | Null | Holds |
|---|---|---|---|
| `HoldId` | `bigint`, `IDENTITY` | No | The hold id. The primary key, `PK_Hold`. |
| `AccountId` | `bigint` | No | The account. |
| `Currency` | `char(3)` | No | The currency of the money, which is the currency of the account. |
| `Amount` | `decimal(19,4)` | No | The money that is set aside. Above zero: `CK_Hold_Amount`. |
| `Reason` | `nvarchar(280)` | No | The stated reason. |
| `PlacedOn` | `date` | No | The business date on which it was placed. |
| `PlacedBy` | `nvarchar(35)` | No | The name of who placed it. |
| `PlacedAt` | `datetimeoffset` | No | The system time. |
| `RequestId` | `nvarchar(35)` | No | The request id of the placing. Unique: `UQ_Hold_RequestId`. |

`FK_Hold_Account` points from `AccountId` and `Currency` to the key of `core.Account` that CL7 added. So a hold is of an account that exists, and in that account's currency. `CK_Hold_Texts` keeps the three texts from being empty. `IX_Hold_AccountId`, over the account and the hold id, finds the holds of one account in their order.

### `core.HoldRelease`

One row for each hold that was released, written once (R10).

| Column | Type | Null | Holds |
|---|---|---|---|
| `HoldId` | `bigint` | No | The hold. The primary key, `PK_HoldRelease`, so a hold is released once. `FK_HoldRelease_Hold` points to `core.Hold`. |
| `Reason` | `nvarchar(280)` | No | The stated reason. |
| `ReleasedOn` | `date` | No | The business date on which it was released. |
| `ReleasedBy` | `nvarchar(35)` | No | The name of who released it. |
| `ReleasedAt` | `datetimeoffset` | No | The system time. |

A hold is in place when no row here has its id.

### `core.AccountFreeze`

One row for each account freeze that was placed, written once (R13).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountFreezeId` | `bigint`, `IDENTITY` | No | The account freeze id. The primary key, `PK_AccountFreeze`. |
| `AccountId` | `bigint` | No | The account. `FK_AccountFreeze_Account` points to `core.Account`. |
| `Blocks` | `nvarchar(11)` | No | What it blocks: `debits` or `allActivity`, by `CK_AccountFreeze_Blocks`. |
| `Reason` | `nvarchar(280)` | No | The stated reason. |
| `PlacedOn` | `date` | No | The business date on which it was placed. |
| `PlacedBy` | `nvarchar(35)` | No | The name of who placed it. |
| `PlacedAt` | `datetimeoffset` | No | The system time. |
| `RequestId` | `nvarchar(35)` | No | The request id of the placing. Unique: `UQ_AccountFreeze_RequestId`. |

`UQ_AccountFreeze_AccountFreezeId_AccountId_Blocks` says nothing new of an account freeze: the id alone is unique already. It is there for the foreign key of a balance row to point to. `IX_AccountFreeze_AccountId` finds the account freezes of one account.

### `core.AccountFreezeLift`

One row for each account freeze that was lifted, written once (R13).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountFreezeId` | `bigint` | No | The account freeze. The primary key, `PK_AccountFreezeLift`, so an account freeze is lifted once. `FK_AccountFreezeLift_AccountFreeze` points to `core.AccountFreeze`. |
| `Reason` | `nvarchar(280)` | No | The stated reason. |
| `LiftedOn` | `date` | No | The business date on which it was lifted. |
| `LiftedBy` | `nvarchar(35)` | No | The name of who lifted it. |
| `LiftedAt` | `datetimeoffset` | No | The system time. |

### `core.AccountStateChange`

One row for each change of the state of an account, written once (R16).

| Column | Type | Null | Holds |
|---|---|---|---|
| `AccountStateChangeId` | `bigint`, `IDENTITY` | No | The primary key, `PK_AccountStateChange`. Among the changes of one account it rises in the order in which they were made. |
| `AccountId` | `bigint` | No | The account. `FK_AccountStateChange_Account` points to `core.Account`. |
| `FromState` | `nvarchar(7)` | No | The state that the account left. |
| `ToState` | `nvarchar(7)` | No | The state that it went to. |
| `Reason` | `nvarchar(280)` | No | The stated reason. |
| `ChangedOn` | `date` | No | The business date of the change. |
| `ChangedBy` | `nvarchar(35)` | No | The name of who asked. |
| `ChangedAt` | `datetimeoffset` | No | The system time. |
| `RequestId` | `nvarchar(35)` | No | The request id of the change. Unique: `UQ_AccountStateChange_RequestId`. |

`CK_AccountStateChange_States` keeps a change to the four of R17: from `open` to `dormant` or `closed`, and from `dormant` to `open` or `closed`. So no row leaves `closed`, and none stays where it was. `IX_AccountStateChange_AccountId` finds the changes of one account in their order.

### `core.AccountBalance`, changed

The table of CL7 gets four columns. Its other columns, its key and its rights are as they were.

| Column | Type | Null | Holds |
|---|---|---|---|
| `AmountOnHold` | `decimal(19,4)` | No | The amount on hold: the sum of the money of the account's holds that are in place, in the currency of the row. Never below zero: `CK_AccountBalance_AmountOnHold`. |
| `AccountState` | `nvarchar(7)` | No | The account state: `open`, `dormant` or `closed`, by `CK_AccountBalance_AccountState`. |
| `AccountFreezeId` | `bigint` | Yes | The account freeze in place, and empty when the account has none. |
| `FreezeBlocks` | `nvarchar(11)` | Yes | What that account freeze blocks. Empty exactly when `AccountFreezeId` is: `CK_AccountBalance_AccountFreeze`. |

`FK_AccountBalance_AccountFreeze` points from `AccountFreezeId`, `AccountId` and `FreezeBlocks` to the new key of `core.AccountFreeze`. So the account freeze that a row names is one of its own account, and the row cannot say that it blocks anything else than the freeze does. `CK_AccountBalance_Closed` keeps a row that says `closed` to a kept balance of zero, an amount on hold of zero and no account freeze. Nothing here points to a table of the ledger.

### The script

`0018_holds_freezes_and_states.sql`:

```sql
-- owner: Core.Accounts
-- Holds, account freezes and account states (CL5): what was placed, released, lifted and changed, each written
-- once, and on the balance row of each account its amount on hold, its state and the account freeze in place.

CREATE TABLE core.Hold
(
    HoldId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Reason nvarchar(280) NOT NULL,
    PlacedOn date NOT NULL,
    PlacedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PlacedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_Hold PRIMARY KEY (HoldId),
    CONSTRAINT UQ_Hold_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_Hold_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_Hold_Amount CHECK (Amount > 0),
    CONSTRAINT CK_Hold_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(PlacedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_Hold_AccountId ON core.Hold (AccountId, HoldId);

CREATE TABLE core.HoldRelease
(
    HoldId bigint NOT NULL,
    Reason nvarchar(280) NOT NULL,
    ReleasedOn date NOT NULL,
    ReleasedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ReleasedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_HoldRelease PRIMARY KEY (HoldId),
    CONSTRAINT FK_HoldRelease_Hold FOREIGN KEY (HoldId) REFERENCES core.Hold (HoldId),
    CONSTRAINT CK_HoldRelease_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(ReleasedBy) > 0)
);

CREATE TABLE core.AccountFreeze
(
    AccountFreezeId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    Blocks nvarchar(11) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) NOT NULL,
    PlacedOn date NOT NULL,
    PlacedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PlacedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_AccountFreeze PRIMARY KEY (AccountFreezeId),
    CONSTRAINT UQ_AccountFreeze_RequestId UNIQUE (RequestId),
    CONSTRAINT UQ_AccountFreeze_AccountFreezeId_AccountId_Blocks UNIQUE (AccountFreezeId, AccountId, Blocks),
    CONSTRAINT FK_AccountFreeze_Account FOREIGN KEY (AccountId) REFERENCES core.Account (AccountId),
    CONSTRAINT CK_AccountFreeze_Blocks CHECK (Blocks IN (N'debits', N'allActivity')),
    CONSTRAINT CK_AccountFreeze_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(PlacedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_AccountFreeze_AccountId ON core.AccountFreeze (AccountId, AccountFreezeId);

CREATE TABLE core.AccountFreezeLift
(
    AccountFreezeId bigint NOT NULL,
    Reason nvarchar(280) NOT NULL,
    LiftedOn date NOT NULL,
    LiftedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    LiftedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_AccountFreezeLift PRIMARY KEY (AccountFreezeId),
    CONSTRAINT FK_AccountFreezeLift_AccountFreeze FOREIGN KEY (AccountFreezeId) REFERENCES core.AccountFreeze (AccountFreezeId),
    CONSTRAINT CK_AccountFreezeLift_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(LiftedBy) > 0)
);

CREATE TABLE core.AccountStateChange
(
    AccountStateChangeId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    FromState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ToState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) NOT NULL,
    ChangedOn date NOT NULL,
    ChangedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ChangedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_AccountStateChange PRIMARY KEY (AccountStateChangeId),
    CONSTRAINT UQ_AccountStateChange_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_AccountStateChange_Account FOREIGN KEY (AccountId) REFERENCES core.Account (AccountId),
    CONSTRAINT CK_AccountStateChange_States CHECK (
        (FromState = N'open' AND ToState IN (N'dormant', N'closed'))
        OR (FromState = N'dormant' AND ToState IN (N'open', N'closed'))),
    CONSTRAINT CK_AccountStateChange_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(ChangedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_AccountStateChange_AccountId ON core.AccountStateChange (AccountId, AccountStateChangeId);

ALTER TABLE core.AccountBalance ADD
    AmountOnHold decimal(19,4) NOT NULL CONSTRAINT DF_AccountBalance_AmountOnHold DEFAULT 0,
    AccountState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_AccountBalance_AccountState DEFAULT N'open',
    AccountFreezeId bigint NULL,
    FreezeBlocks nvarchar(11) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_AccountBalance_AccountFreeze FOREIGN KEY (AccountFreezeId, AccountId, FreezeBlocks)
        REFERENCES core.AccountFreeze (AccountFreezeId, AccountId, Blocks),
    CONSTRAINT CK_AccountBalance_AmountOnHold CHECK (AmountOnHold >= 0),
    CONSTRAINT CK_AccountBalance_AccountState CHECK (AccountState IN (N'open', N'dormant', N'closed')),
    CONSTRAINT CK_AccountBalance_AccountFreeze CHECK (
        (AccountFreezeId IS NULL AND FreezeBlocks IS NULL) OR (AccountFreezeId IS NOT NULL AND FreezeBlocks IS NOT NULL)),
    CONSTRAINT CK_AccountBalance_Closed CHECK (
        AccountState <> N'closed' OR (KeptBalance = 0 AND AmountOnHold = 0 AND AccountFreezeId IS NULL));

ALTER TABLE core.AccountBalance DROP CONSTRAINT DF_AccountBalance_AmountOnHold, DF_AccountBalance_AccountState;

DENY UPDATE, DELETE ON core.Hold TO core_module;
DENY UPDATE, DELETE ON core.HoldRelease TO core_module;
DENY UPDATE, DELETE ON core.AccountFreeze TO core_module;
DENY UPDATE, DELETE ON core.AccountFreezeLift TO core_module;
DENY UPDATE, DELETE ON core.AccountStateChange TO core_module;
```

The two defaults are there for the balance rows that exist when the script is applied, and for nothing else: they are dropped three lines later, and the code gives both values with every row that it writes. No table of the ledger changes, and none is named. The holds in place of one account are found by `IX_Hold_AccountId`, and whether each has a release by the primary key of `core.HoldRelease`. A posting reads none of the five tables: what it decides by is on the balance row.

## Routes and wire shapes

CL5 adds no route to the outward contract, and changes nothing under `docs/contracts/`. It adds nothing to a health check.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46), beside those of CL2, CL7 and CL4, which it adds to. The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" each of the five `POST` routes answers `503`, `unavailable`. That is the answer while the new core has no business date, while its business date is closing, and on the real calendar while it is due, to every request but a repeat, which is told what exists (R11, R12, R14, R15, R17), and but a release or a lifting that names an id which no hold and no account freeze has: it is told `unknownHold` or `unknownAccountFreeze` before the business date is looked at (R12, R15).

An amount is the object of ADR 0006 point 55, and a balance carries its own sign (ADR 0006 point 56). A hold id and an account freeze id are strings of digits. A date is `yyyy-MM-dd`, and an instant is written as ADR 0006 point 54 writes one.

The fields that the requests share:

| Field | Holds |
|---|---|
| `requestId` | A string that must be there, on the three routes that have one: 1 to 35 letters, digits and hyphens. The operator makes it up, new for each hold, each account freeze and each change of state. |
| `accountNumber` | A string that must be there: an account number that the rule reads. |
| `reason` | A string that must be there: the stated reason, 1 to 140 characters, none a control character. |

The reasons of a refusal that more than one route gives, each with the same fields wherever it is given:

| `reason` | Fields beside it |
|---|---|
| `unknownAccount` | `accountNumber`: the account number that no account has. |
| `wrongCurrency` | `accountNumber`, and `currency`, the currency of that account. |
| `accountClosed` | `accountNumber`. |
| `accountFrozen` | `accountNumber`, `accountFreezeId`, and `blocks`: `debits` or `allActivity`. |
| `accountDormant` | `accountNumber`. |
| `insufficientFunds` | `availableBalance`: an amount, with its own sign. |

**Placing a hold.**

```
POST /operator/core/holds
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-12-25-hold-1",
    "accountNumber": "99-0001-0500007-000",
    "amount": { "amount": "120.00", "currency": "NZD" },
    "reason": "Cheque 000117 under inquiry"
  }
```

| Field | Holds |
|---|---|
| `amount` | An object that must be there: an amount above zero, with its currency. |

| The use case answers | The route answers |
|---|---|
| Placed | `200`, `{ "outcome": "placed", "holdId": "1" }` |
| Already placed | `200`, `{ "outcome": "alreadyPlaced", "holdId": "1" }`. A repeat gets this, on any later day, also when the hold has been released since. |
| Refused | `200`, `{ "outcome": "refused", "reason": "insufficientFunds", "availableBalance": { "amount": "380.00", "currency": "NZD" } }`, with the fields of its reason. The reasons are `unknownAccount`, `wrongCurrency`, `accountClosed`, `accountFrozen`, `accountDormant` and `insufficientFunds`. |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Releasing a hold.**

```
POST /operator/core/released-holds
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "holdId": "1", "reason": "Inquiry closed, cheque paid" }
```

The route has no request id: it names a state.

| The use case answers | The route answers |
|---|---|
| Released | `200`, `{ "outcome": "released", "holdId": "1" }` |
| Already released | `200`, `{ "outcome": "alreadyReleased", "holdId": "1" }`. A repeat gets this, whatever `reason` it carries. |
| Unknown hold | `200`, `{ "outcome": "unknownHold" }` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading the holds of an account.**

```
GET /operator/core/accounts/99-0001-0500007-000/holds
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "accountNumber": "99-0001-0500007-000",
  "currency": "NZD",
  "balance": { "amount": "500.00", "currency": "NZD" },
  "amountOnHold": { "amount": "120.00", "currency": "NZD" },
  "availableBalance": { "amount": "380.00", "currency": "NZD" },
  "holds": [
    {
      "holdId": "1",
      "amount": { "amount": "120.00", "currency": "NZD" },
      "reason": "Cheque 000117 under inquiry",
      "placedDate": "2026-11-01",
      "placedBy": "local",
      "placedDateTime": "2026-12-25T02:10:00Z"
    }
  ]
}
```

| Field | Holds |
|---|---|
| `balance`, `amountOnHold`, `availableBalance` | As on the read of an account, and of the same moment as the holds. |
| `holds` | Always there, and empty when the account has no hold in place. Every hold in place, in the order of the hold ids. Their amounts add up to `amountOnHold`. A hold that was released is not among them. |
| `placedDate`, of a hold | The business date on which it was placed. |

| The read answers | The route answers |
|---|---|
| The account and its holds in place | `200`, as above |
| Unknown account | `200`, `{ "outcome": "unknownAccount" }` |
| An account number that the rule does not read | `400`, `invalidRequest`, with a `detail` that names it |

**Placing an account freeze.**

```
POST /operator/core/account-freezes
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-12-25-freeze-1",
    "accountNumber": "99-0001-0500007-000",
    "blocks": "debits",
    "reason": "Order of the District Court, CIV-2026-085-113"
  }
```

| Field | Holds |
|---|---|
| `blocks` | A string that must be there: `debits` or `allActivity`. |

| The use case answers | The route answers |
|---|---|
| Placed | `200`, `{ "outcome": "placed", "accountFreezeId": "1" }` |
| Already placed | `200`, `{ "outcome": "alreadyPlaced", "accountFreezeId": "1" }`. A repeat gets this, also when the freeze has been lifted since. |
| Refused | `200`, `{ "outcome": "refused", "reason": "alreadyFrozen", "accountFreezeId": "1", "blocks": "debits" }`, with the fields of its reason. The reasons are `unknownAccount`, `accountClosed` and `alreadyFrozen`, which names the account freeze in place. |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Lifting an account freeze.**

```
POST /operator/core/lifted-account-freezes
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "accountFreezeId": "1", "reason": "Order discharged" }
```

| The use case answers | The route answers |
|---|---|
| Lifted | `200`, `{ "outcome": "lifted", "accountFreezeId": "1" }` |
| Already lifted | `200`, `{ "outcome": "alreadyLifted", "accountFreezeId": "1" }`. A repeat gets this. |
| Unknown account freeze | `200`, `{ "outcome": "unknownAccountFreeze" }` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

**Changing the state of an account.**

```
POST /operator/core/account-state-changes
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  {
    "requestId": "2026-12-25-close-1",
    "accountNumber": "99-0001-0500007-000",
    "accountState": "closed",
    "reason": "Closed at the customer's request"
  }
```

| Field | Holds |
|---|---|
| `accountState` | A string that must be there: the state to go to, `open`, `dormant` or `closed`. |

| The use case answers | The route answers |
|---|---|
| Changed | `200`, `{ "outcome": "changed", "fromAccountState": "open", "accountState": "closed" }` |
| Already changed | `200`, `{ "outcome": "alreadyChanged", "fromAccountState": "open", "accountState": "closed" }`. A repeat gets this, whatever the state of the account is now. |
| Refused | `200`, `{ "outcome": "refused", "reason": "balanceNotZero", "balance": { "amount": "140.00", "currency": "NZD" } }`, with the fields of its reason, as the table below says |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

| `reason` | Fields beside it | For |
|---|---|---|
| `unknownAccount`, `accountClosed` | As above. | Every state |
| `sameState` | `accountState`: the state that the account is in. | `open`, `dormant` |
| `unusedSinceLaterDate` | `accountNumber`, and `unusedSinceDate`, the date since which the account is unused, which is after the business date ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5). | `open` |
| `accountFrozen` | As above. | `closed` |
| `holdsInPlace` | `amountOnHold`: an amount. | `closed` |
| `balanceNotZero` | `balance`: an amount, with its own sign. | `closed` |
| `accruedInterest`, since [PE2](pe2-accrual-and-interest-payment.md) R26 | `accruedInterest`, an unrounded amount, and `roundedAccruedInterest`, an amount. It is looked for before the others. | `closed` |
| `backDatedToday`, since [PE6](pe6-interest-after-a-back-dated-posting.md) R8 | `businessDate`: the business date. It is looked for after the others. The account can be closed on the next one. | `closed` |

**Reading an account.**

```
GET /operator/core/accounts/99-0001-0500007-000
  Authorization: Bearer <the secret of an operator credential>
```

The result is the one of CL2 and CL7, with three fields more, and with an available balance that is no longer the balance. Since [PE5](pe5-dormancy-and-other-end-of-day-rules.md) it has `unusedSinceDate` too:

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
  "balance": { "amount": "500.00", "currency": "NZD" },
  "amountOnHold": { "amount": "120.00", "currency": "NZD" },
  "availableBalance": { "amount": "380.00", "currency": "NZD" },
  "lastLineNumber": 1,
  "accountFreeze": {
    "accountFreezeId": "1",
    "blocks": "debits",
    "reason": "Order of the District Court, CIV-2026-085-113",
    "placedDate": "2026-11-01",
    "placedBy": "local",
    "placedDateTime": "2026-12-25T02:15:00Z"
  }
}
```

| Field | Holds |
|---|---|
| `accountState` | `open`, `dormant` or `closed`. |
| `unusedSinceDate` | Always there: the business date since which the account is unused ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R5 and R17). |
| `dormancyDate` | Only for an account that is `open` and whose product sets a dormancy period: the business date in whose close it becomes dormant when it is not used before ([PE5](pe5-dormancy-and-other-end-of-day-rules.md) R6 and R17). |
| `amountOnHold` | The sum of the holds in place. `0.00` when there is none. |
| `availableBalance` | The balance less the amount on hold: what a debit and a hold are checked against. It carries its own sign. |
| `accountFreeze` | Only when the account has an account freeze in place: its id, what it blocks, its stated reason, the business date on which it was placed, who placed it and the system time. Left out otherwise. |

The read of an account's lines (CL7) has the fields that it had: its `availableBalance` is now the balance less the amount on hold.

**The routes that post.** On `POST /operator/core/credits`, `/debits` and `/transfers` the reasons with `reasonKind` `business` have three more, and on `POST /operator/core/reversals` there is now one, `accountClosed`, and from [PE2](pe2-accrual-and-interest-payment.md) R12 on also `notAMovement`:

```json
{ "outcome": "refused", "reasonKind": "business", "reason": "accountFrozen", "accountNumber": "99-0001-0500007-000", "accountFreezeId": "1", "blocks": "debits" }
```

| `reason`, with `reasonKind` `business` | On |
|---|---|
| `accountClosed` | A credit, a debit, a transfer, a reversal |
| `accountFrozen` | A credit and the account that a transfer goes to, when `blocks` is `allActivity`; a debit and the account that a transfer leaves, always |
| `accountDormant` | A debit, and the account that a transfer leaves |

## Test list

Tests are in these projects.

- `Core.Accounts.Tests`: the domain code, with no database; what the database refuses; the five use cases, the account postings and the reversal among holds, account freezes and states, and the reads, each against a database; and the operator routes, with the table of `Core.Accounts` in the operator frame.
- `SchemaApplicator.Tests`, `Architecture.Tests`: the script and the model; the references.
- `Testing.Tests`: the check of the subledger.
- `Hosts.Tests`, `Contract.Tests`: what the hosts compose, and that the contract tests pass as they did.

`Core.Ledger.Tests` gets no test: the ledger does not change.

Unless a test says otherwise, it runs on the shared test database, whose business date is 2030-01-01, in fast-forward, and whose ledger currencies are NZD, USD, JPY and KWD (CL3 R27). It opens GL accounts, customers and accounts of its own, and makes posting references and request ids of its own, so it meets no other test, and it asserts no id that the database gave: only that two differ, and which is the higher. When it changed anything, it runs the check of the ledger, the check of the subledger and the check of the history after its own assertions (R25). **Deposits**, **cash**, **an account** and **an account that holds 100.00** are what they are in the test list of CL7. **A core in fast-forward**, its **day `n`** and **a start alone** are what they are in the test lists of CL4 and CL1, and a test holds a transaction open, and sees that another waits, as CL1 R32 says. A **reason** in a test is a text of the test's own, such as "Test hold". "Refused" with no kind is the refusal of one of the five use cases; a posting is refused "for a reason of the bank's business" or "for a reason of bookkeeping", as in CL7.

### R1 to R4 The script, the rights and the model

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `AccountsDbContext` agrees with the database, with the money of a hold and the amount on hold as CH2 R7 marks them, and its project owns the nine tables, and from CL6 on ten (R4; CH2 R13).

- **Balance rows that were there before the script.** On a database that has the scripts before this one, and in which two accounts were then written with their balance rows, one in NZD with a kept balance of 75.00 and the last line number 1, and one in USD with nothing, this script is applied: each row has nothing on hold, in its currency, the state `open` and no account freeze, and its kept balance and its last line number are as they were. No column of `core.AccountBalance` has a default.

In `Core.Accounts.Tests`, as `mybank_core`, on a fresh test database, with rows that the test writes itself:

- A hold, its release, an account freeze, its lifting and a change of state are each inserted. A balance row is updated: to an amount on hold of 30.00, to an account freeze of its account with the word of that freeze, to the state `dormant`, and, when it holds nothing, has nothing on hold and names no account freeze, to `closed`.
- An `UPDATE` and a `DELETE` of a row of each of the five tables are refused with SQL Server's error 229. A `DELETE` of a balance row is refused as it was.
- These are refused, of a hold: a second under one request id; one in USD for an account in NZD; one of 0.00; one of an account id that no account has; an empty stated reason. Of a release: a second of one hold, and one of a hold id that no hold has. Of an account freeze: one that blocks `credits`, and a second under one request id. Of a lifting: a second of one account freeze. Of a change of state: from `closed` to `open`, from `open` to `open`, to the word `frozen`, and a second under one request id.
- These are refused, of a balance row: an amount on hold of -0.01; the state `gone`; an account freeze of another account; the word `allActivity` with an account freeze that blocks `debits`; an account freeze id with no word; the state `closed` with a kept balance of 75.00, with an amount on hold, and with an account freeze; and, on a row that says `closed`, a kept balance of 10.00.
- These are taken: an amount on hold of 500.00 on a row with a kept balance of 75.00; and the state `open` on a row that said `closed`.
- As `mybank_channels`: a `SELECT` from each of the five tables is refused.

### R5 What an account is now

Domain code, with no database:

- **The available balance.** A kept balance of 500.00 with 120.00 on hold gives 380.00. With nothing on hold it gives 500.00. 100.00 with 100.00 gives 0.00. 50.00 with 80.00 gives -30.00. -80.00 with nothing gives -80.00. In JPY, 100 with 40 gives 60.
- **Covering.** A kept balance of 500.00 with 120.00 on hold covers 380.00, and not 380.01.
- **The amount on hold.** Nothing on hold and a hold of 120.00 give 120.00, and a hold of 80.00 more gives 200.00. Releasing the first leaves 80.00. Lowering 30.00 by 40.00 throws.
- **The states.** `open` can be left for `dormant` and for `closed`, `dormant` for `open` and for `closed`, and `closed` for none. No state can be left for itself.
- **What a freeze blocks.** `debits` stands in the way of money that leaves and not of money that comes in. `allActivity` stands in the way of both.
- **The stated reason.** A text of one character and one of 140 are each one, kept with their spaces as given. The empty text, a text of 141 characters and a text with a line feed are none.
- The words of the three states, of the two that a freeze blocks, and of the reasons that R7, R11, R14 and R17 add are read back to their values. A hold id and an account freeze id of `0`, `-1` and `017` are none.

Against a database:

- An account that is opened has a balance row with 0.00 on hold in NZD, the state `open` and no account freeze. The read of the account gives the state `open`, the amount on hold 0.00, the available balance 0.00 and no account freeze. An account in JPY has 0 on hold.
- The repeat of an opening changes nothing of the row.

### R7 The first reason to refuse an account posting

Domain code, with no database:

- **The order.** For a transfer with a value date before the opening date of both accounts, between two accounts that are both closed: an account that is not there, whatever else is wrong; then the same account twice; then the currency of the first account, and of the second; then `valueDateBeforeOpening`; and only then `accountClosed`, with the first account.
- **Closed.** With the second account alone closed, `accountClosed` names the second. A closed first account that is also frozen is `accountClosed`.
- **Frozen.** An account freeze that blocks `debits` on the first account gives `accountFrozen`, with that account, the id and `debits`; on the second account it gives no reason. One that blocks `allActivity` gives `accountFrozen` on either, and on both it names the first. A credit to an account that is frozen for debits has no reason, and a debit of it has.
- **Dormant.** A dormant first account gives `accountDormant`, and a dormant second account gives no reason. A first account that is dormant and frozen is `accountFrozen`. A dormant first account and a closed second are `accountClosed`, with the second.
- **The money.** From an account with a kept balance of 100.00 and 30.00 on hold, a transfer of 70.01 gives `insufficientFunds`, with 70.00, and one of 70.00 gives no reason. From a frozen account that holds nothing, a debit gives `accountFrozen`.
- **A reversal.** Of the accounts that the lines of a posting name, in the order of the places: none closed gives no reason; the second closed gives `accountClosed` with the second; both closed gives it with the first. A frozen account and a dormant one give no reason.

### R10, R11 Placing a hold

- **Placed.** On an account that holds 500.00, a hold of 120.00 answers placed, with a hold id. The row of the hold has the account, 120.00 in NZD, the stated reason, the business date 2030-01-01, the name, the system time of the test's clock and the request id. The balance row holds the kept balance 500.00, the last line number 1 and 120.00 on hold. The read of the account gives the balance 500.00, the amount on hold 120.00 and the available balance 380.00.
- **No money moved.** After the hold there is no posting more than before, the account has the one line that it had, and the balances of deposits and of cash are as they were.
- **A second hold**, of 80.00, has a higher hold id, and the amount on hold is 200.00.
- **All of it.** A hold of the 300.00 that are left is placed, and the available balance is 0.00. A hold of 0.01 is then refused, `insufficientFunds`, with 0.00.
- **Refused**, each leaving no hold and the balance row as it was: an account number that the rule reads and no account has, `unknownAccount`; USD on an account in NZD, `wrongCurrency`, with the account number and NZD; 380.01 on an account that holds 500.00 with 120.00 on hold, `insufficientFunds`, with 380.00; 0.01 on an account that holds nothing, `insufficientFunds`, with 0.00; and 0.01 on an account that a reversal left at -80.00, `insufficientFunds`, with -80.00.
- **The order.** USD of more than an account in NZD holds is `wrongCurrency`.
- **A refusal uses nothing up.** After a refusal for lack of money, the same request id with an amount that the account covers is placed.
- **A repeat.** The same request again answers already placed, with the id of the first. There is one hold, and the amount on hold moved once. So it is under another name, and so it is after the hold was released. With another amount, with another account and with another stated reason it answers request id reused, logs one entry of level `Warning`, and writes nothing.
- **Other currencies.** A hold of 100 on an account in JPY that holds 250, and one of 1.005 on an account in KWD that holds 2.000, are placed.
- **Not taking business.** On a core in fast-forward, after a start alone, a hold gives "try again later", and nothing is written; the repeat of a hold that was placed before the start answers already placed. On a fresh database with no first business date a hold gives "try again later".
- **The business date of a hold.** On a core in fast-forward, on day 2, a hold has the business date 2027-03-02.
- **One after the other.** The test holds the balance row of an account with an update lock. A hold on that account that is begun then waits, and `sys.dm_tran_locks` shows a request that waits. A hold on another account, begun meanwhile, is placed without a wait. When the test ends its transaction, the first is placed.
- **A lock that is not granted.** With a lock time-out of 200 milliseconds, while the test holds the balance row, a hold gives "try again later" after three runs, and nothing is written.
- Placing a hold has no parameter that is a date, a hold id or an account id: read by reflection. So it is for the other four use cases, but that releasing has a hold id and lifting an account freeze id.

### R12 Releasing a hold

- **Released.** After a hold of 120.00 on an account that holds 500.00, its release answers released. The row of the release has the hold, the stated reason, the business date, the name and the system time. The balance row has 0.00 on hold, and the available balance is 500.00. The row of the hold is as it was.
- **One of two.** With holds of 120.00 and of 80.00 in place, the release of the first leaves 80.00 on hold.
- **Again.** The release of a hold that was released answers already released, also with another stated reason and under another name: the row of the release keeps what the first gave, and the amount on hold is as it was.
- **Unknown hold.** A hold id that no hold has answers unknown hold.
- **On a later day.** On a core in fast-forward, a hold of day 1 is released on day 3: the release has the business date 2027-03-03, and the hold still 2027-03-01.
- **Whatever the account is.** A hold is released on an account that has since been frozen for all activity, and on one that has since been made dormant.
- **Not taking business.** On a core in fast-forward, after a start alone: the release of a hold in place gives "try again later", and the hold stays in place; the release of a hold that was released before answers already released; and a hold id that no hold has answers unknown hold.

### R5, R7 Holds and postings

- **A debit above the available balance.** From an account that holds 500.00 with 120.00 on hold, a debit of 380.01 is refused for a reason of the bank's business, `insufficientFunds`, with 380.00. One of 380.00 is posted: the balance is 120.00 and the available balance 0.00, and the hold is in place.
- **It goes through once the hold is released.** From an account that holds 500.00 with 120.00 on hold, a debit of 400.00 is refused. The hold is released, and the same debit, under the same reference, is posted.
- **A transfer.** From such an account a transfer of 380.01 is refused, `insufficientFunds`, with 380.00, and one of 380.00 is posted. A transfer to an account with holds in place is posted, and the available balance of that account rises by it.
- **A credit is never checked.** An account whose available balance is 0.00 takes a credit of 50.00: the available balance is 50.00, and the amount on hold is as it was.
- **A posting moves no amount on hold, and a hold takes no line number.** After a credit, a hold and a second credit, the lines of the account have the line numbers 1 and 2.
- **A back-dated debit.** On a core in fast-forward an account is credited with 100.00 on day 1, and a hold of 60.00 is placed on day 3. On day 4 a debit of 50.00 with the value date 2027-03-02 is refused, `insufficientFunds`, with 40.00, and one of 40.00 with that value date is posted.
- **A hold is in no balance.** In that story, before the debit, the balance on 2027-03-03 is 100.00 (CL4 R12), and the read of the lines gives one line, the balance 100.00 and the available balance 40.00.

### R13 to R15 Account freezes

- **Placed.** On an account that holds 100.00, an account freeze that blocks `debits` answers placed, with an id. Its row has the account, `debits`, the stated reason, the business date, the name, the system time and the request id. The balance row names it, with `debits`. The read of the account gives the account freeze with those of its fields that R18 lists.
- **Frozen for debits.** Each of these is refused for a reason of the bank's business, `accountFrozen`, with the account number, the id and `debits`, and leaves nothing: a debit of 10.00, and a transfer of 10.00 to another account. A hold of 10.00 is refused, `accountFrozen`. A credit of 50.00 is posted, and so is a transfer to the account from another. The reversal of the credit that gave the account its 100.00 is posted. A hold that was placed before the freeze is released.
- **Frozen for all activity.** A credit is refused for a reason of the bank's business, `accountFrozen`, with `allActivity`. So are a debit, a transfer from the account, and a transfer to it, which names this account. A hold is refused. The reversal of an earlier credit is posted, and a hold that was placed before is released.
- **Lifted.** The lifting answers lifted. Its row has the account freeze, the stated reason, the business date, the name and the system time. The balance row names no account freeze, and the read of the account gives none. A debit that was refused while the freeze was in place, sent again under its reference, is posted.
- **Lifted again**, also with another stated reason, answers already lifted, and the row of the lifting keeps what the first gave. An id that no account freeze has answers unknown account freeze.
- **One at a time.** With an account freeze in place, a second under another request id is refused, `alreadyFrozen`, with the id of the one in place and what it blocks, whichever of the two each blocks. After the lifting, a new one is placed, with a higher id.
- **A repeat.** The same request again answers already placed, with the id of the first, and there is one account freeze. So it does after the freeze was lifted, and the account is then not frozen. With another account, with `allActivity` where the first said `debits`, and with another stated reason it answers request id reused, and logs one entry of level `Warning`.
- **Refused**, each leaving nothing: an account number that no account has, `unknownAccount`; and a closed account, `accountClosed`.
- **The holds stay.** On an account with 30.00 on hold an account freeze is placed and lifted: the amount on hold is 30.00 throughout.
- **A dormant account** is frozen, and the freeze is lifted.
- **The order.** A debit of more than a frozen account holds is `accountFrozen`. A debit of USD from a frozen account in NZD is `wrongCurrency`.
- **Not taking business.** On a core in fast-forward, after a start alone: an account freeze gives "try again later"; the lifting of one in place gives "try again later", and it stays in place; the repeat of a placing answers already placed; and the lifting of one that was lifted before answers already lifted.
- **The business date.** On a core in fast-forward, an account freeze of day 2 that is lifted on day 4 has 2027-03-02, and its lifting 2027-03-04.

### R16, R17 The states of an account

- **Dormant.** A change of an account to `dormant` answers changed, with `open` and `dormant`. Its row has the account, the two states, the stated reason, the business date, the name, the system time and the request id. The balance row says `dormant`, and so does the read of the account.
- **What a dormant account takes.** On a dormant account that holds 100.00: a debit of 10.00 and a transfer of 10.00 to another account are each refused for a reason of the bank's business, `accountDormant`, with the account number; a hold of 10.00 is refused, `accountDormant`; a credit of 50.00 is posted, and the account is still dormant; a transfer to it is posted; the reversal of an earlier credit is posted; a hold that was placed before is released; and an account freeze is placed on it and lifted.
- **Open again.** A change to `open` answers changed, with `dormant` and `open`. A debit that was refused while the account was dormant, sent again under its reference, is posted.
- **Closing is refused**, each leaving nothing: for an account that holds 140.00, `balanceNotZero`, with 140.00; for one that a reversal left at -80.00, `balanceNotZero`, with -80.00; for one that holds 100.00 with 100.00 on hold, `holdsInPlace`, with 100.00; and for one that holds 100.00 with 100.00 on hold and an account freeze, `accountFrozen`, with the id and what it blocks. An account that holds nothing and is frozen is refused `accountFrozen`.
- **Closed.** An account that was credited with 100.00 and debited with 100.00 is closed: changed, with `open` and `closed`. The balance row says `closed`, with 0.00, nothing on hold and no account freeze. An account that was never posted to is closed in the same way. A dormant account that holds nothing is closed: changed, with `dormant` and `closed`.
- **What a closed account takes.** Each of these is refused for a reason of the bank's business, `accountClosed`, with the account number, and leaves no posting: a credit; a debit; a transfer from the account; and a transfer to it from another, which names the closed one. Each of these is refused, `accountClosed`, and writes nothing: a hold; an account freeze; and a change to `open`, to `dormant` and to `closed`, each under a new request id.
- **Its history is still read.** The read of a closed account gives the state `closed` and the balance 0.00. The read of its lines gives the lines that it had. The balance on a value date is answered as before the closing (CL4 R12). The read of its holds gives none.
- **A repeat on a closed account.** A credit that was posted before the closing, sent again, answers already posted. Under its reference with another amount it is refused for a reason of bookkeeping, `referenceUsed`.
- **The same state.** A change of an open account to `open` is refused, `sameState`, with `open`, and so is one of a dormant account to `dormant`.
- **A repeat.** The same request again answers already changed, with `open` and `dormant`, and there is one change. So it does after the account was made open again, and the account stays open. With another account, with `closed` where the first said `dormant`, and with another stated reason it answers request id reused, and logs one entry of level `Warning`.
- **A refusal uses nothing up.** A closing that was refused for an account that holds money is sent again, under the same request id, when the account is empty, and answers changed.
- **Back and forth.** An account is made dormant, open, dormant and closed: its four changes each begin where the one before ended, and their ids rise.
- **Unknown account.** An account number that the rule reads and no account has is refused, `unknownAccount`.
- **Not taking business.** On a core in fast-forward, after a start alone, a change gives "try again later", and the repeat of an earlier one answers already changed.
- **The state of today.** On a core in fast-forward an account is opened on day 1, credited and debited with 100.00, and closed on day 3. On day 4 a credit with the value date 2027-03-02 is refused, `accountClosed`. Another account is frozen for debits on day 2, and the freeze is lifted on day 3: on day 4 a debit with the value date 2027-03-02 is posted.
- **The order.** A credit of USD to a closed account in NZD is `wrongCurrency`. On a core in fast-forward, a credit to an account that was opened on day 2 and closed on day 3, with the value date 2027-03-01, is `valueDateBeforeOpening`.

### R8 A reversal, and a closed account

- **Closed.** An account is credited with 100.00 and debited with 100.00, and closed. The reversal of the credit is refused for a reason of the bank's business, `accountClosed`, with the account number. No posting is written, and the balance row is as it was.
- **A transfer.** A transfer from a first account to a second is made, both are emptied, and the second is closed: the reversal of the transfer is refused, `accountClosed`, with the second. With both closed it names the first.
- **Before the ledger is asked.** With an account closed: the reversal of a reversal that names it is `accountClosed`, and not `isAReversal`; and the reversal, under a new reference, of a posting that was reversed before the closing is `accountClosed`, and not `alreadyReversed`.
- **A repeat.** A reversal that was posted before its account was closed, sent again, answers already posted. Its reference with another posting to reverse is refused for a reason of bookkeeping, `referenceUsed`.
- **Frozen and dormant.** On an account that is frozen for all activity, and on a dormant account, the reversal of an earlier credit is posted.
- **Below the holds.** An account is credited with 100.00, and a hold of 100.00 is placed. The reversal of the credit is posted: the kept balance is 0.00, the amount on hold 100.00 and the available balance -100.00. A debit of 0.01 is refused, `insufficientFunds`, with -100.00. The hold is released, and the available balance is 0.00.
- **As before.** A GL posting is reversed. An id that no posting has is refused `unknownPosting`.
- **Not taking business.** On a core in fast-forward, after a start alone, the reversal under a new reference of a posting that names a closed account gives "try again later".

### R9 Two at once

- **A hold and a debit.** On an account that holds 100.00, a hold of 60.00 and a debit of 60.00 are begun together: one is taken, and the other is refused, `insufficientFunds`, with 40.00.
- **Two holds** of 60.00 on such an account, under two request ids: one is placed, the other refused, and the amount on hold is 60.00.
- **A closing and a credit**, begun together on an account that holds nothing: either the credit is posted and the closing is refused, `balanceNotZero`, or the closing answers changed and the credit is refused, `accountClosed`. In neither case does a closed account hold money.
- **An account freeze and a debit**, begun together: either the debit is posted and the freeze is placed, or the freeze is placed and the debit is refused, `accountFrozen`.
- **Two account freezes** under two request ids: one is placed, the other is refused, `alreadyFrozen`, with the id of the first.
- **Two releases** of one hold: one answers released, the other already released, and the amount on hold fell once. So it is for two liftings of one account freeze.
- **One request id, twice.** On an account that holds 100.00, two holds of 60.00 under one request id, begun together: one answers placed, the other already placed, and not `insufficientFunds`, with one hold id, and the amount on hold is 60.00. So it is for two account freezes, where the other is not told `alreadyFrozen`, and for two changes of state, where it is not told `sameState`.
- **One request id, two accounts.** Two holds under one request id, on two accounts, begun together and held by the test until both have read that no hold has the request id: one answers placed, the other request id reused, and the balance row of the other's account has nothing on hold.
- **Different accounts do not wait.** A hold on one account and a hold on another are held open by the test at once. Neither waited, and both are placed when they end.

### R18 to R20 Reading

- **An account.** After a hold of 120.00 and an account freeze on an account that holds 500.00, the read gives the state `open`, the balance 500.00, the amount on hold 120.00, the available balance 380.00, and the account freeze with its id, what it blocks, its stated reason, its business date, the name and the system time. After the lifting it gives no account freeze.
- **The read does not wait.** While a hold is held open by the test, after its row was written, the read of the account answers at once, with the amount on hold as it was before the hold.
- **The lines.** The read of the lines of an account with one credit and one hold gives one line, the balance, and an available balance that is lower than it by the hold.
- **The holds.** An account with no hold gives the amount on hold 0.00 and an empty list. After three holds, of 10.00, 20.00 and 30.00, and the release of the second, the read gives two holds, in the order of their ids, of 10.00 and 30.00, each with its stated reason, its business date, the name and the system time; the amount on hold 40.00; and the available balance that the read of the account gives.
- **One picture.** While one task places and releases 50 holds of 1.00 on an account, one after the other, another reads its holds again and again. In every answer the amounts of the holds add up to the amount on hold.
- An account number that the rule reads and no account has answers unknown account.
- After a start alone, and for a closed account, each read answers as before.

### R21 What is logged

- A hold that is placed logs one entry of level `Information`, with the hold id, the account number, the request id and who asked, and without the amount and the stated reason. A release logs one with the hold id and the account number. An account freeze logs one with its id, the account number and what it blocks, and its lifting one. A change of state logs one with the account number and both states.
- A refusal of each of the five logs one entry of level `Information`, with the request id, or the id that was named, and the reason. A request id that is reused logs one of level `Warning`.
- A repeat that is told already placed, already released, already lifted or already changed logs nothing. A use case that is run once more logs once.
- A debit that is refused `accountFrozen`, and a reversal that is refused `accountClosed`, each log one entry of level `Information`, with the reference and the reason.
- No entry holds a stated reason, an amount or a connection string.

### R22 The operator routes

In `Core.Accounts.Tests`, with the table of `Core.Accounts` in the operator frame, on the shared test database unless the test needs a core of its own.

- `POST /operator/core/holds` answers `placed` with `holdId`, then `alreadyPlaced` with the same. It answers `refused` for `unknownAccount`, `wrongCurrency`, `accountClosed`, `accountFrozen`, `accountDormant` and `insufficientFunds`, each with the fields of its table and with no `reasonKind`. The same `requestId` with another amount answers `409`, `requestIdReused`.
- `POST /operator/core/released-holds` answers `released`, then `alreadyReleased`, each with `holdId`, and `unknownHold` for an id that no hold has. It answers `400` for a body with a field `requestId`.
- `POST /operator/core/account-freezes` answers `placed` with `accountFreezeId`, then `alreadyPlaced`; `refused` for `unknownAccount`, for `accountClosed`, and for `alreadyFrozen` with `accountFreezeId` and `blocks`; and `409` for the same `requestId` with another `blocks`.
- `POST /operator/core/lifted-account-freezes` answers `lifted`, then `alreadyLifted`, and `unknownAccountFreeze`.
- `POST /operator/core/account-state-changes` answers `changed` with `fromAccountState` and `accountState`, then `alreadyChanged` with the same two; `refused` for `unknownAccount`, `accountClosed`, `sameState` with `accountState`, `accountFrozen`, `holdsInPlace` with `amountOnHold`, and `balanceNotZero` with `balance`, which has a minus sign for an account below zero; and `409` for the same `requestId` with another `accountState`.
- Each of the five answers `400`, and writes nothing, for: no `reason`, a `reason` of 141 characters and the empty one; a body with a field that the route does not have; and a JSON `null`. Each of the three that have one answers `400` for no `requestId` and for one of 36 characters, and for an account number with a digit of its base changed. A hold answers `400` for an amount of `"0.00"`, of `"-1.00"` and of `"1.005"` in NZD, and for an amount that is a JSON number. A release and a lifting answer `400` for an id of `017`, of `-1` and of the number `17`. An account freeze answers `400` for `blocks` of `credits` and of `Debits`, and a change of state for an `accountState` of `frozen` and of `Closed`.
- `GET /operator/core/accounts/{accountNumber}` gives `found` with `accountState`, `amountOnHold`, `availableBalance` and, when the account is frozen, `accountFreeze` with its six fields, beside the fields of CL2 and CL7. For an account that is not frozen it has no `accountFreeze`.
- `GET /operator/core/accounts/{accountNumber}/holds` gives `found` with the fields of "Routes and wire shapes", and `holds` empty for an account with none in place. It gives `unknownAccount` for the number of the test's account with the suffix `001`. It answers `400` for an account number with a digit of its base changed, and for `holds?released=true`.
- `POST /operator/core/debits` answers `refused`, with `reasonKind` `business`, for `accountFrozen` with `accountNumber`, `accountFreezeId` and `blocks`, for `accountDormant`, and for `accountClosed`. `POST /operator/core/credits` answers so for `accountClosed`, and for `accountFrozen` with `blocks` `allActivity`. `POST /operator/core/transfers` answers so with the number of the account that it holds for. `POST /operator/core/reversals` answers `refused`, with `reasonKind` `business`, for `accountClosed`.
- Each `POST` leaves the operator's name on the row that it wrote.
- On a database with no first business date the three `POST` routes that place a hold, place an account freeze and change a state answer `503`, `unavailable`; the release and the lifting, which can name no hold and no account freeze there, answer `unknownHold` and `unknownAccountFreeze`; and each `GET` gives its result.
- With a hold and an account freeze in place and a business date that is closing, the release and the lifting answer `503`, `unavailable`, and neither is written.
- With no good credential each answers `401`, and nothing is written.
- The test of the tables (CH2 R61) passes: each route is under `/operator/core/`, and has its row in `docs/operator-routes.md`. The table of `Core.Accounts` holds seventeen routes, and from [CL6](cl6-the-subledger-against-the-gl-and-the-trial-balance.md) on nineteen.

### R23 The hosts

In `Hosts.Tests`:

- **End to end.** The first business date 2027-03-01 is set in fast-forward at the operator listener of `bank-api`. NZD is kept, and a settlement account and customer deposits are opened. A customer and two accounts are opened, and the first is credited with 500.00. A hold of 120.00 is placed: the balance of the account is 500.00 and its available balance 380.00, its lines are one, and the balance of customer deposits is 500.00. A debit of 400.00 is `refused`, `insufficientFunds`; the hold is released, and the same debit is `posted`. An account freeze that blocks `debits` is placed: a debit is `refused`, `accountFrozen`, and a credit is `posted`; the freeze is lifted, and the debit is `posted`. The second account is made dormant: a credit to it is `posted`, and a debit from it is `refused`, `accountDormant`; it is made open again. The closing of the first account is `refused`, `balanceNotZero`; the account is emptied, and the same closing answers `changed`. A credit to it, a hold on it and the reversal of its first credit are each `refused`, `accountClosed`. Its lines are read as they were. The date is closed by a close request, with `Core__Eod__Interval` of `00:00:01`, and a hold that is placed on the second account afterwards has `placedDate` `2027-03-02`.
- **The hosts stop and start.** Both hosts are stopped and started on the same database: the state of each account, each amount on hold and each balance are as they were, and the first account is still closed.
- `/health` of both hosts is what it was before CL5.
- At the contract's address each of the six new paths answers `404` with no body, and `bank-worker` serves none of them.

In `Contract.Tests`: every contract test passes as it did.

In `Architecture.Tests`, by the tests that are there: `Core.Accounts`, `Core.Ledger` and their references keep the allow-list (SK1 R7), their domain code keeps SK4, and the code of `Core.Accounts` names no table of the ledger (CH2 R14 and R15).

### R24, R25 The check

In `Testing.Tests`:

- **The check passes** on a database with an account that has two holds in place and one that was released; an account whose account freeze was placed, lifted and placed again; an account that was made dormant and open again; an account that was closed; and an account whose kept balance a reversal took below its amount on hold.
- **The check finds what is wrong.** On fresh databases whose rows the test wrote itself, as the owner login, each of these fails the check with a message that names the account: an amount on hold of 30.00 with holds in place of 20.00; an amount on hold that still counts a hold which has a release; two account freezes of one account with no lifting; a balance row that names no account freeze while one of its account has no lifting; a balance row that names an account freeze which has a lifting; a balance row that says `dormant` for an account with no change of state; one that says `open` for an account whose last change went to `dormant`; a second change of state from `open` after a first that went to `dormant`; a release with a business date before that of its hold; and, for an account that was closed on 2027-03-02, a posting line that names it whose posting has the booking date 2027-03-03.
- Each of the rows that fail it, put right, passes.

### R26, R27

No automated test of their own. Shown by hand, once, on a developer's machine, with no Fineract running. The requests are those of "Routes and wire shapes", and of CL1, CL3, CL2, CL7 and CL4.

1. On a local bank that was started before CL5 and not reset, with the accounts of CL2 R19, the bank is started again. The read of `99-0001-0500007-000` gives `accountState` `open`, `amountOnHold` `0.00` and no `accountFreeze`, and its balance is what it was.
2. `dotnet run --project src/AppHost -- --reset` starts the bank on an empty database. The first business date `2026-11-01` is set, in fast-forward, the chart of CL3 R29 is made, and the two customers and the three accounts of CL2 R19 are opened. `99-0001-0500007-000` is credited with `500.00` from `1010-NZD`, and `99-0001-0500023-000` with `50.00`.
3. A hold of `120.00` is placed on `99-0001-0500007-000`. It answers `placed`, with `holdId` `1`. The read of the account gives the balance `500.00`, `amountOnHold` `120.00` and `availableBalance` `380.00`. The read of its lines gives one line. The read of its holds gives the one hold. The balance of `2010-NZD` is `550.00`, as it was.
4. The same request again answers `alreadyPlaced`. With `130.00` under the same `requestId` it answers `409`. A hold of `380.01` answers `refused`, `insufficientFunds`, with `380.00`. A debit of `400.00` against `1010-NZD` answers `refused`, `business`, `insufficientFunds`, with `380.00`.
5. The hold is released: `released`, then `alreadyReleased`. The release of the hold `99` answers `unknownHold`. The debit of `400.00`, sent again, answers `posted`. The balance is `100.00`.
6. An account freeze that blocks `debits` is placed on `99-0001-0500007-000`: `placed`, with `accountFreezeId` `1`, and the read of the account shows it. A debit of `10.00` answers `refused`, `business`, `accountFrozen`, and so does a transfer of `10.00` to `99-0001-0500023-000`. A hold of `10.00` answers `refused`, `accountFrozen`. A credit of `50.00` answers `posted`, and so does a transfer of `10.00` from `99-0001-0500023-000`. A second account freeze answers `refused`, `alreadyFrozen`. The balances are `160.00` and `40.00`.
7. The account freeze is lifted: `lifted`, then `alreadyLifted`. The debit of `10.00`, sent again, answers `posted`. The balance is `150.00`.
8. An account freeze that blocks `allActivity` is placed on `99-0001-0500023-000`. A credit to it and a debit from it each answer `refused`, `business`, `accountFrozen`, with `blocks` `allActivity`. The transfer of step 6 is reversed, and answers `posted`: the balances are `140.00` and `50.00`. The account freeze is lifted.
9. `99-0001-0500023-000` is made dormant: `changed`, with `open` and `dormant`. A debit of `5.00` answers `refused`, `business`, `accountDormant`, and a hold of `5.00` `refused`, `accountDormant`. A credit of `5.00` answers `posted`, and the account is still dormant. It is made open again, and the debit of `5.00`, sent again, answers `posted`. Its balance is `50.00`.
10. The closing of `99-0001-0500007-000` answers `refused`, `balanceNotZero`, with `140.00`. A hold of `40.00` is placed, and a debit of `100.00` is posted: the same closing answers `refused`, `holdsInPlace`, with `40.00`. The hold is released and a debit of `40.00` is posted. The same closing, under the same `requestId`, answers `changed`, with `open` and `closed`, and then `alreadyChanged`.
11. On the closed account each of these answers `refused` with `accountClosed`: a credit and the reversal of its first credit, each with `reasonKind` `business`; a hold; an account freeze; and a change to `open`. The first credit of step 2, sent again, answers `alreadyPosted`. The read of the account gives `accountState` `closed` and the balance `0.00`. The read of its lines gives eight lines, and its balance on `2026-11-01` is `0.00`.
12. The business date is closed (CL1), and reads `2026-11-02`. A hold that is placed on `99-0001-0500023-000` now has `placedDate` `2026-11-02`. The first account is still closed.
13. The AppHost is stopped and started without `--reset`. Every state, every amount on hold and every balance is as it was.
14. `git status` shows no new file, and no file of the repository holds a secret.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds after every commit, and the tests of the parts that a commit changes pass after every commit but a red one. No step changes anything in `Core.Ledger`, under `legacy/` or under `docs/contracts/`. The tests of R9 are written with the use case that they hold, in its step, and those of R21 with the use case that logs.

1. **The tables of holds, account freezes and changes of state, and their rights** (R1 to R4). The red commit has the script without its five `DENY` lines, the model, and the tests of the database, which fail because a hold is updated and deleted. The green commit adds the lines.
2. **What an account is now** (R5, R18, and R19 for the available balance): the balance row of an opening, the available balance as the kept balance less the amount on hold, and the read of an account with its state, its amount on hold and its account freeze. CL2 R11 to R13 and CL7 R8, R14, R18 and R19 change here. Red, then green.
3. **The check of the subledger, with holds, account freezes and states** (R25). Its tests write their own rows. From here on every test of CL5 that changes something runs it. Red, then green.
4. **Placing a hold** (R6, R10, R11), with the tests of a debit, a transfer and a back-dated debit on an account with a hold (R7), which need no code of their own: they fail in the red commit because no hold can be placed yet. Red, then green.
5. **Releasing a hold** (R12), with the test of a debit that goes through once its hold is released. Red, then green.
6. **An account freeze** (R13 to R15, and R7 for `accountFrozen` on a posting and R11 for it on a hold). Red, then green.
7. **The states of an account** (R16, R17, and R7 for `accountDormant` and `accountClosed` on a posting, R11 and R14 for them on a hold and on an account freeze). Red, then green.
8. **A reversal, and a closed account** (R8). The red commit has the tests, which fail because a reversal that names a closed account is not answered `accountClosed`: the database stops it, as a fault. Red, then green.
9. **Reading the holds of an account** (R20). Red, then green.
10. **The operator routes of holds, account freezes and account states** (R22). The table, and `docs/operator-routes.md`. Red, then green.
11. **The hosts compose holds, account freezes and account states** (R23). The red commit has the tests of `Hosts.Tests`, which fail because the routes of step 10 find nothing to call in `bank-api`.
12. **Wiring: how to work** (R26, R27). The guides, and the fourteen steps shown by hand.

Packages used: none that the projects do not have.

CL5 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../glossary.md](../glossary.md) | New rows: "Account state", "Amount on hold" and "Stated reason". |
| With this spec | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | Section 7, rows 22 and 23: what this spec proposes. Section 8, and the tracking table. Section 9: the documents that this spec changes. |
| With this spec | [../README.md](../README.md) | "Current work": the spec is written, as a draft, before CL4 is built. |
| When this spec is accepted | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), Amendments | Point 17, as built: a request under the reference of a posting is answered from that posting when its account has been frozen, made dormant or closed since, and reversing reads the reference before it looks for its own reason (R7, R8). Point 25: `accountClosed` on a reversal, given before the ledger is asked; an account freeze and a dormant account do not stand in the way of a reversal, and a reversal may take the kept balance below the amount on hold (R8). Point 36: the balance row also holds the amount on hold, the account state and the account freeze in place, which the five use cases write under the lock, and which hold nothing that the records beside them do not say (R5). Point 42: a hold, its release, and the available balance as built (R5, R10 to R12). Point 48: the three reasons, their fields and their place in the order (R7). Point 50: what the check of the subledger looks for of holds, account freezes and states (R25). "What is left open", point 25 and a closed account: closed is for good, and a wrong posting that is found afterwards is put right by a new posting that does not name the account (R8, R16). |
| When this spec is accepted | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 19, as built: what `Core.Accounts` decides by, the state, an account freeze and the available balance, is on the balance row that it reads under the lock; and the five use cases that post nothing take the same lock (R5 to R7). Point 18, as kept: the ledger does not change with CL5, and learns nothing of a state, a hold or an account freeze (R10). |
| When this spec is accepted | [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), Amendments | Point 13: the five tables that are written once, and that the database keeps a closed balance row empty (R2, R3). Point 17: a script gives a column that is never empty, on a table that holds rows, its value by a named default, which it drops again (R1). Points 39 and 41: a use case that posts nothing takes the lock on its account, and one that names a record by its id reads that record first (R6). |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Points 23 and 33, as first used by a hold, an account freeze and a change of state: each takes the business date, is refused with "try again later" when the core is not taking business, and records the business date that it took; a repeat is answered all the same (R11 to R17). |
| When this spec is accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 13: the currency of a hold is a column of its own row, which a foreign key keeps the currency of its account, and the amount on hold is in the currency of its balance row (R3, R4). |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Point 31: placing a hold, placing an account freeze and changing a state are harmless to repeat by a request id, which is a column of the row that the request wrote; releasing a hold and lifting an account freeze are harmless by what they ask for (R22). Point 38: each leaves the operator's name on the row that it writes (R22). |
| When this spec is accepted | [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), [../README.md](../README.md) | Section 7, rows 22 and 23, as decided. The tracking table. "Current work". |
| Step 1 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | CL2 R4: `AccountsDbContext` maps nine tables. CL7 R3 and R4, and "Tables": the four columns of the balance row, and what the database keeps of them (R1 to R4). |
| Step 2 | [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl4-back-dated-postings-and-the-balance-on-any-date.md](cl4-back-dated-postings-and-the-balance-on-any-date.md) | CL2 R11 to R13, and "Routes and wire shapes": the state is beside the row of an account, an opening writes it, and the read gives it. CL7 R8, R14, R18 and R19, and "Domain types": what the balance row holds, and the available balance, which a debit is checked against and which the reads give. CL4 R10: the available balance is no longer the kept balance (R5, R18, R19). |
| Step 3 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | R24: what the check looks for of holds, account freezes and states (R25). |
| Steps 6 and 7 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl4-back-dated-postings-and-the-balance-on-any-date.md](cl4-back-dated-postings-and-the-balance-on-any-date.md) | CL7 R14 and CL4 R9, with "Domain types" and the test lists: `accountFrozen` at step 6, `accountDormant` and `accountClosed` at step 7, and their place in the order (R7). |
| Step 8 | [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md) | R16 and R20: the steps of reversing, and its one reason of the bank's business (R8). |
| Step 10 | [../operator-routes.md](../operator-routes.md), [cl2-customers-and-accounts.md](cl2-customers-and-accounts.md), [cl7-postings-to-an-account.md](cl7-postings-to-an-account.md), [cl4-back-dated-postings-and-the-balance-on-any-date.md](cl4-back-dated-postings-and-the-balance-on-any-date.md), [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | The six new routes of R22, each with its `curl` request, and the row of the read of an account. CL2 R16, CL4 R14 and CL1 R25: the table of `Core.Accounts` holds seventeen routes. CL7 R21, with "Routes and wire shapes": the three reasons on the routes that post, and `accountClosed` on the route of a reversal. |
| Step 11 | [cl1-business-date-and-clock.md](cl1-business-date-and-clock.md) | R27: what the hosts compose from CL5 on (R23). |
| Step 12 | [../guides/local-run.md](../guides/local-run.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | What R27 lists. |
| When CL5 lands | [../glossary.md](../glossary.md) | The rows "Hold", "Account freeze", "Dormant account", "Closed account", "Available balance", "Balance row", "Account", "Reversal" and "Request id", as built. |
| When CL5 lands | [../README.md](../README.md), [../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md) | "Current work", and the tracking table. |
