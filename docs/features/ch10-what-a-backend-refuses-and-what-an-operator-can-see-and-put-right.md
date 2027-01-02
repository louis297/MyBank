---
title: "CH10: What a backend refuses, and what an operator can see and put right"
status: accepted
language: en
created: 2026-12-23
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/ch-channel-layer.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/consumers/mywealth.md
  - docs/contracts/README.md
  - docs/operator-routes.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch8-the-end-of-day-statement-as-camt-053.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/co2-the-change-of-backend.md
---

# CH10: What a backend refuses, and what an operator can see and put right

The tenth item of the [CH roadmap](../roadmaps/ch-channel-layer.md), and the last that CH waits for. It was added on 2026-12-23, when the first nine items had landed and the code and the documents of CH were read against each other (CH roadmap, section 7, row 30). It builds no new part of the bank. It closes what several specs left to "the item that first needs it": a booking that the backend will never make, a credit that never ends, what an operator cannot see, what an operator cannot put right, a business date that jumps, and the check that a declared version of the outward contract needs.

It relies on [CH4](ch4-payment-instructions.md) for the booking side of the backend port and for the Fineract adapter's booking; on [CH5](ch5-simulated-clearing.md) and [CH6](ch6-return-of-an-inward-payment-and-recalls.md) for clearing, return debits and recalls; on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) and [CH3](ch3-the-statement-feed.md) for feeds and for the accounts that a corporate customer may use; on [CH7](ch7-credentials-and-what-the-bank-reports.md) for waiting work; on [CH8](ch8-the-end-of-day-statement-as-camt-053.md) for the business date of a tick; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written; and on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for what a breaking change is.

## Summary

CH10 has seven parts. Each mends one thing that the review of CH found.

1. **More that the backend port can refuse.** Until now a booking was refused for one reason: the account does not hold the money. A booking on an account that is closed or blocked, on an account that the backend does not have, or in another currency than the account's was answered "try again later", and was asked for again for good. The port gets a refusal for each, for a debit and for a credit. The Fineract adapter tells them by what Fineract answers.
2. **The contract change that follows**, to version `0.8.0`: four more codes of `rejectionReason`. An instruction that got `unavailable` for ever is now rejected, once.
3. **An end for a credit that the backend refuses.** A clearing booking gets a state in which it ends, `refused`. Its settlement window settles, and `payments:waiting` is healthy again. An inward payment that was refused has not arrived. A payment that came back and could not be credited is money that the bank holds for its customer, and the bank says so.
4. **What an operator can read.** Five operator routes that read: the feeds; the corporate customers and their accounts; the waiting work, with what the backend last said of each; the credits that were refused; and one inward payment.
5. **What an operator can put right.** A feed that never agreed with the backend can be withdrawn, and the account can then be given a new feed. A corporate customer's use of an account can be ended, and the account can then be given to another. Each is a new record, and no old record changes.
6. **A business date that jumps.** When the backend's business date moves on by more than a few days at once, no date ends. An alert is raised, and an operator says whether the move is right.
7. **A check for breaking changes** of the contract description, so that it is there when version `1.0.0` is declared.

It adds:

- the contract change to version `0.8.0`, written with this spec in [../contracts/v1/](../contracts/v1/), and accepted with it (ADR 0006 point 14);
- in `Backends.Port`: four more reasons of a refusal;
- in `Backends.Fineract`: the reading of four more answers of Fineract, and in LG6 three rules, each with a behaviour check;
- in `Payments`: the codes of the new reasons; the reason on a return debit and on a recall that was refused; the clearing booking that ends `refused`; the record of what a backend last said of a booking that it has not made; and three operator routes that read;
- in `Channels`: the withdrawal of a feed and the feed that replaces it; the end of a corporate customer's use of an account; the business dates that the bank took as right, and the jump; two operator routes that read and three that act;
- in `Contract.Tests`: the check for breaking changes, and the description of the landed version that it compares with;
- under `tests/`: what the canned booking backend, the Fineract stand-in and the test backend need to refuse a booking, and the tests of all of the above.

When CH10 has landed, the repository has these new files:

```
database/schema/
  0011_refused_bookings.sql
  0012_withdrawals_and_business_dates.sql
docs/contracts/v1/
  openapi.landed.yaml
docs/contracts/v1/examples/sendPaymentInstruction/
  rejectedAccountClosed.response.json
```

It adds no project and no package.

It leaves these to later items:

- a second try of a credit that the backend refused, and paying out the money of a payment that came back and could not be credited: when one is needed. Until then the bank reports the money that it holds (R14, R21);
- the correcting entry of CH2 R51: not built (R30). No fault that needs one has been met;
- taking back a feed that has agreed with the backend: never. Its entries were served, or may be (R24);
- a slow feed that holds up the others, a hundred pieces of waiting work that never end, and five small corrections: CH11;
- paging of the reads: when a read grows past what one answer should hold (R17);
- an operator console: a later candidate ([../overview.md](../overview.md), section 7);
- version `1.0.0` of the outward contract: the user declares it (CH roadmap, section 7, row 27).

### The choices the roadmap left

The CH roadmap left these to this spec (item CH10, and section 7, rows 8, 12, 27 and 30).

| Choice | Decided | Rule |
|---|---|---|
| The reasons of a refusal | Five: `insufficientFunds`, `accountClosed`, `accountBlocked`, `unknownAccount` and `currencyDiffers`. The first is for a debit alone. | R5 |
| Whether a refusal is for good | Behind the port, no: a backend refuses now, and may book later. For the payments module, yes: it records what it was told, and asks no more. | R6, R10 to R13 |
| How the Fineract adapter tells them | An account that Fineract does not have, by the refusal of a read. Another currency, by the account as it was read. A closed and a blocked account, by the error code with which Fineract refuses the write. | R7 |
| What LG6 gains | Three rules, R70 to R72, each with a behaviour check, in the first step of the build. | R8 |
| The codes of ISO 20022 | `AC04` for a closed account, `AC06` for a blocked one, `AC01` for an account that the books do not have, and `AM03` for another currency. `AC05`, the closed account of a debtor, was the other candidate for the first: the first consumer knows "account closed", and `AC04` is the code that the bank already gives for it as a return reason. | R3 |
| Whether `unknownAccount` and `currencyDiffers` reach a client | Yes, as rejections. Each says that the bank started a feed wrongly. An error would leave the instruction without an answer for ever, which is what this item ends. | R3, R10 |
| A recall that the backend refuses for another reason than money | A new outcome, `refused`, with the reason. `notCovered` stays the outcome for lack of money. | R12 |
| The state in which a clearing booking ends | `refused`, with the port's reason, from `settling`. It never goes on from there. | R13 |
| A credit to a blocked account | Ended like any refused credit. The other way, to ask again until the block is lifted, would leave a window that never settles for a block that is never lifted. | R13 |
| An inward payment whose credit was refused | It has not arrived. Nothing is booked, and nothing shows in a feed. A recall of it is told `notArrived`. | R14 |
| The credit of a returned outward payment that was refused | The instruction stays `sent`. The bank holds the money for its customer, reports it in a read for as long as that is so, and builds no way to pay it out. | R14, R21 |
| How the operator is told | One log entry of level `Error` and a counter when a credit is refused, and the reads. No health check changes its status for it: nothing waits. | R15, R21 |
| What the backend last said | Kept in the `payments` module schema, for each booking that got "try again later": how often, when last, and the port's text. | R16 |
| Which reads | Five: feeds, corporate customers, waiting work, refused credits, one inward payment. The read of a window gains one count. | R18 to R23 |
| Which feeds can be withdrawn | Only a feed that has never had a backend balance check that agreed. Such a feed has served no entry and has no statement day. | R24 |
| What keeps an account to one feed | Keys of the database, over records that are written once: a feed may replace a feed of the same account that was withdrawn, and one feed at most replaces each. | R26 |
| How a corporate customer's use of an account is ended | By a record of its own. The record of the giving is not changed. The account may then be given again, to the same corporate customer or to another, by a giving that follows the one that ended. | R28 |
| What a client sees | `unknownAccount`, from the next request, on every route. What it holds is good again if the account is given back to it. | R29 |
| Whether a repeat of a withdrawal is harmless by what it asks for | No. After a withdrawal the account may have a new feed, or be given again, and the same request would then take that away. Each has a request id. | R25, R28 |
| The correcting entry (section 7, row 12) | Not built. | R30 |
| What a jump is | The backend gives a business date that is more than five days after the last one that the bank took as right. The number is a setting. | R31 |
| Whether a jump is of a feed or of the bank | Of the bank. A tick asks for the business date once, and decides once. A feed that was stopped for a month is no jump. | R31, R32 |
| What a held date does | The runs of the tick are given no business date, which CH8 already has: they take activity in, make their checks, serve their entries, and end no date. | R32 |
| What an operator confirms | The date at which the bank is held, and no other. | R34 |
| What the check for breaking changes compares with | The description of the landed version, kept beside the description as a file of its own. A test cannot read an earlier version from git. | R35 |
| When the check fails | From `1.0.0` on. Below it, it reports and passes (section 7, row 8). | R37 |
| Version `1.0.0` (section 7, row 27) | Not decided here. With this item the check is there. | |

### What was found while this spec was written

Nothing was written to Fineract for this spec. A legacy bank that is the baseline was read, with `GET` requests alone, on 2026-12-23, and the files of Fineract's pinned image were read. The two scripts under "Tables" were run on a SQL Server.

- **Fineract says which account it does not have, in the read that the adapter makes first.** A booking begins with the look (CH4 R36): `GET /savingsaccounts/external-id/{account number}/transactions/external-id/{booking reference}`. For the account number `99-0001-9999999-000`, which the baseline does not have, Fineract answered `404`, `error.msg.resource.not.found`, with the entry `error.msg.saving.account.id.invalid`. For an account that it has and a reference that it does not have, it answered the same code with the entry `error.msg.saving.account.trasaction.external.id.invalid`, as LG6 R25 says. `GET /savingsaccounts/external-id/99-0001-9999999-000` answered as the first. So the adapter can tell an unknown account in the look, before it reads the account. Today the look turns that refusal into "try again later", with a line at level `Error` each time (CH4 R36).
- **The baseline has closed accounts.** Of its 170 savings accounts, 158 are active and 12 are closed, each with a balance of zero. A closed account is read like any other. Its `status` has `closed` true and `active` false. Its `subStatus` has the members `block`, `blockCredit` and `blockDebit`, all false: no account of the baseline is blocked. None of the six corporate accounts is closed.
- **What Fineract answers to a write on a closed or a blocked account was not seen.** That needs a write. The file `fineract-savings-1.16.1.jar` of the pinned image holds four error codes, each once: `error.msg.savingsaccount.transaction.account.is.not.active`, in the class of the account itself; `error.msg.saving.account.blocked.transaction.not.allowed`, in an exception named for a blocked account; `error.msg.savings.account.debit.transaction.not.allowed`, in one named for blocked debits; and `error.msg.savings.account.credit.transaction.not.allowed`, in one named for blocked credits. The three exceptions are of the kind that Fineract answers as a broken rule of its domain, as it answers a lack of money (LG6 R9). So R7 names these four codes, and R8 has a behaviour check see each before any code of the bank relies on it. If a check sees something else, R7 is corrected in the same change (CH roadmap, principle 6).
- **Another currency needs no rule of Fineract.** A write to Fineract carries no currency. The adapter reads the account before it writes, and compares the currency itself (CH4 R37).
- **A feed that has never agreed has served nothing.** The serving limit moves only in a check that agreed, and a statement day is written only there (CH2 R43, CH8 R14). A client that pulled such a feed got an empty page with a cursor at its start, or `feedStopped`, and no statement. So nothing that was served is taken back when such a feed is withdrawn. A feed that was started in the wrong currency never agrees: it stops at its first movement, or at its first check (CH2 R39 and R42). A feed for an account that the backend does not have never agrees either (CH2 R40).
- **A cursor names its feed.** A cursor holds the feed's own number beside the place (CH3 R18). The feed that replaces a withdrawn feed has another number, so a cursor of the withdrawn feed is answered `unknownCursor` there, as a cursor of another account is.
- **A feed that has agreed cannot be started again without harm.** A new feed takes the account's activity in from its first movement, with new entry ids. A client that holds the entries of the first feed would get every one of them again, under another id. That breaks what ADR 0005 promises of an entry id. So R24 lets only a feed go that has served nothing.
- **A feed that replaces another meets the bookings of the first again.** CH4 lets one entry of the store carry a booking reference, with a unique index over all feeds, and intake refuses a second with `itemBookingTwice` (CH4 R45). A withdrawn feed keeps its entries. So a feed that had taken in a payment of the bank before it was withdrawn, such as one whose balance never agreed, would stop the feed that replaces it at that same payment, and every feed after that. R26 makes the rule one of each feed. Nothing is lost by it: a booking reference that turns up on the feed of another account is refused with `itemBookingDiffers`, since the payments module knows the account of each booking.
- **CH7 withdraws a credential by two columns of its own row.** That row is made to change. The row that says whose account is whose is written once, by rights (CH3 R8), and the roadmap asks for a new record. With the end of a use in a table of its own, "at most one corporate customer uses an account" cannot be a filtered index, since an index does not see another table. R28 makes it a chain: each giving of a feed but the first names the giving before it, which must have ended, and at most one giving follows each. Keys keep all of it. R26 does the same for the feeds of one account.
- **A check constraint passes what is unknown.** The first draft of `CK_ClearingBooking_State` said that a `refused` row has a reason that is one of four. SQL Server took a `refused` row with no reason: a comparison with null is not false, and a check refuses only what is false. The constraint under "Tables" says "is not null" first. CH6 met the same.
- **What else the scripts showed.** On a database that the scripts `0001` to `0010` had built, and that held two feeds, two corporate customers and two givings: both scripts ran, each in one transaction. `0012` needs one `GO` line, before the two foreign keys that name columns which the same script adds. The two givings got the numbers 1 and 2 when the column was added. A unique constraint over two columns takes one row with a null in the second for each value of the first, and no more: one first feed for an account, and one first giving for a feed. A unique index over a column, among the rows where that column is null, takes one such row: one jump that has not ended. Every key and every check under "Tables" refused what it is there to refuse, and the module role was refused an update and a delete of each record that is written once.
- **A window settles by itself once a credit has ended.** A window is settled when no clearing booking of its batch is `settling` (CH5 R17), and `payments:waiting` counts the clearing bookings that are `settling` (CH7 R30). So a state beside `booked` in which a clearing booking ends needs no change to either.
- **The credit of a return that is refused leaves the payment `sent`.** The instruction becomes `returned` only in the transaction that writes `booked` (CH5 R16). The return is recorded, so nobody can say a second time that the payment comes back (CH5 R12). Nothing was booked, so in Fineract the money stands where it stood: on the GL account `Settlement` (CH5 R19).
- **The codes exist.** `AC01` `IncorrectAccountNumber`, `AC04` `ClosedAccountNumber`, `AC06` `BlockedAccount` and `AM03` `NotAllowedCurrency` were read in the tables of ISO's status reasons that several banks and payment services publish, which agree on the four names. `AC09`, `InvalidAccountCurrency`, is there too, for an account whose currency is invalid or missing, which is not this case. ISO's own file was not read: its site refuses an automated request, as it did for CH3 to CH6. `AC01`, `AC04` and `AC06` are also return reasons that the bank already takes from an operator (CH5 R5). The first consumer knows "invalid account" and "account closed" as reasons of a rejection, and treats any other code as "refused" ([../consumers/mywealth.md](../consumers/mywealth.md), section 5). The user accepted the four codes with this spec, on 2026-12-23.
- **ADR 0006 point 10 keeps no copy of an earlier version.** It says that git has them. A check that compares two descriptions needs both as files: a test that reads git history fails wherever the history is not there. R35 keeps one copy, of the landed version, and ADR 0006 is amended.
- **ADR 0003 point 17 says that the channel layer keeps no business date of its own.** CH8 already records the business date that the backend gave at each check. R31 records one thing more: which of the backend's dates the bank took as right. It is still the backend's date, and the bank still works none out. ADR 0003 is amended.
- **The contract change passes the checks that are there.** With the description at `0.8.0` and the new example in the tree, the checks of `Contract.Tests` that need no bank were run, and found nothing.
- **The words.** "Withdrawn" is CH7's word for a credential that is no longer good. Here a feed is withdrawn too. A corporate customer's use of an account is "ended", and the route says `withdrawn-accounts`, as CH7's says `withdrawn-credentials`.

## Rules

The words of CH1 to CH9 hold here: the frame, a problem; activity, a movement, a run, a tick; the operator frame, an operator's name, a request id; the caller, the bank under test, the test backend, the reference consumer; an instruction, an answer, a booking, completion, the canned booking backend; clearing, a window, a batch, an inward payment, a return, a clearing booking; a return debit, a recall; waiting work; the adapter, a write, a look, a refusal of Fineract, an entry of an error, the stand-in, a behaviour check. Words added or changed below.

- A **refusal**, of the port, is the answer "refused" to a booking that was asked for, with its **reason** (R5). A refusal of Fineract is still what LG1 calls one: an answer of Fineract that says no.
- A **refused credit** is a clearing booking that is `refused` (R13).
- A feed is **withdrawn** when the store holds a withdrawal of it (R24). A feed that is not withdrawn is **live**. From here on "the feed of an account" is its live feed, in this spec and in every earlier one.
- A **giving** is the record that an account was given to a corporate customer (CH3 R8). It has **ended** when the store holds the record of R28 for it, and is **live** when it has not ended and its feed is live.
- An **accepted business date** is a business date of the backend that the bank took as right (R31). A **jump** is a business date that the bank did not take as right (R32). The bank is **held** while a jump has not ended.
- The **landed description** is the file of R35.

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.8.0`.** The contract change of this spec is four things in `docs/contracts/`: the description at `0.8.0`, the entry `0.8.0` of the changelog, the example `sendPaymentInstruction/rejectedAccountClosed.response.json`, and `0.8.0` under "Described" in the table of versions. They are written with this spec and are a build contract when this spec is accepted. The description is the source of truth for the routes and their shapes. Where the two disagree on a shape, the description is right and this spec is corrected. | ADR 0006 points 14 and 69; CH roadmap, principle 1 | Contract tests (CH1 R1 to R11) |
| R2 | **What changes on the wire.** No route, no schema, no field and no error kind is added, and none changes its form. Two things are new for a client. `rejectionReason` has four more codes (R3). And a case that had an error has a result: an instruction for an account that the backend will not book on was answered `503`, `unavailable`, each time it was sent, and is now answered `200`, `rejected`, once. Below `1.0.0` any change may be made (ADR 0006 point 15). From `1.0.0` on the first would be a compatible change, a new value of an open set, and the second a breaking one (ADR 0006 point 17). That is one reason why this item comes before `1.0.0`. | ADR 0006 points 11 and 15 to 17; CH4 R4 and R5 | Contract tests |
| R3 | **Four more reasons of a rejection.** A payment instruction and a return instruction are rejected with one of four more codes of ISO 20022's external code set for status reasons, when the backend refuses the debit: `AC04`, the account is closed; `AC06`, the account is blocked; `AC01`, the backend has no account with this number; `AM03`, the backend keeps the account in another currency than the amount's. Each is about the account in the path, which is the customer's own, and never about a payee or a payer. The payments module holds the list once, beside the codes of CH4 R5 and CH6 R4. This adds to CH4 R5 and to CH6 R4. | ADR 0006 point 49; CH4 R5; CH6 R4; CH roadmap, item CH10 | Tests; contract tests |
| R4 | **What the description says in prose.** The sections "Payment instructions" and "Return instructions" of the description's introduction list the four codes, and the section "Credentials" says what a client sees when the bank ends a corporate customer's use of an account. Each rule is kept by a contract test: an instruction for a closed account is rejected with `AC04`, and one for a blocked account with `AC06`; the rejection is the answer for good, also after the block is lifted; a new instruction id is then accepted; after a return instruction was rejected with one of the four codes the inward payment has not gone back, and a later return instruction may send it back; a corporate customer whose use of an account was ended gets `unknownAccount` on every route, also for an instruction that it sends again; and when the account is given back to it, its cursor, its entry ids and the answers to its instruction ids are good again. | ADR 0006 point 4; ADR 0005 point 58 | Contract tests |

### The backend port: refusals

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R5 | **The reasons of a refusal.** The answer "refused" of the port (CH4 R32) has one of five reasons. `insufficientFunds`: the account does not hold the money, for a debit alone. `accountClosed`: the backend has the account, and takes no booking on it any more. `accountBlocked`: the backend has the account, and takes no booking of this direction on it now. `unknownAccount`: the backend has no account with this number. `currencyDiffers`: the backend keeps the account in another currency than the amount's. The last four are for a debit and for a credit. The words are the bank's own, and no name on the port is Fineract's. The new core gives all five ([MG1](mg1-the-new-core-as-the-second-backend.md) R23): an account freeze that stands in the way, and a dormant account that money would leave, are both `accountBlocked`. This changes CH4 R32. | ADR 0003 point 35; ADR 0001 points 29 to 32; CH4 R32; CH roadmap, item CH10 | Tests |
| R6 | **What every adapter keeps of a refusal.** As before: an adapter answers refused only when the backend holds nothing for the booking reference and will not make the booking as things are, and a refusal is not remembered behind the port (CH4 R33). So the same booking, asked for again after an account was unblocked, may be booked. Whether to ask again is the caller's to decide, and R10 to R13 say that no caller does. An adapter that cannot tell why a backend said no answers "try again later", and never a refusal that it guessed. The text that comes with "try again later" is for an operator: it may name the backend, a path, a status and an error code, and holds no secret, no name of a person and no text of a payment. This adds to CH4 R33. | ADR 0005 points 47 and 48; ADR 0007 point 26; CH4 R33 | Each adapter's own tests |

### The Fineract adapter

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **Where each refusal comes from.** The order of a call is as CH4 R36 to R39 have it: the look, the account, the business date, the payment types, the write. (1) **The look.** The refusal `error.msg.resource.not.found` with the entry `error.msg.saving.account.id.invalid` says that Fineract has no account with this number: the answer is refused, with `unknownAccount`, and nothing more is asked. (2) **The account.** When Fineract has no such account, the answer is refused with `unknownAccount`. When its currency is not the amount's, the answer is refused with `currencyDiffers`. Neither hands the host a line at level `Error` any more: the caller records the refusal, and logs it (R10). (3) **The write.** The table "The answer of a write" under "Routes and wire shapes" has four rows more, for an account that is not active and for the three ways in which Fineract blocks one. Before the adapter answers refused for a refusal of the write, it looks once more, as it does for a lack of money (CH4 R39): a booking that is found is booked, and a look that gets no answer makes the call "try again later". A refusal that the table does not name is still "try again later", with a line at level `Error`. This changes CH4 R36, R37 and R39. | LG6 R9, R25 and R70 to R72; CH4 R36 to R39; CH roadmap, item CH10 and principle 6 | Tests |
| R8 | **What LG6 gains.** Three rules are added to LG6 for this spec, in the form of LG6 R1 to R8, each with a behaviour check on check customers and check accounts. **R70, an account that Fineract does not have.** A read of an account by an external id that no account has, a read of a transaction through such an account, a deposit and a withdrawal to it are each refused with the status `404`, the error code `error.msg.resource.not.found` and the entry `error.msg.saving.account.id.invalid`. **R71, a closed account takes no transaction.** A deposit and a withdrawal to a closed account are refused with the entry `error.msg.savingsaccount.transaction.account.is.not.active`, and nothing is booked. The account is still read, with `status.closed` true, and a transaction that was booked on it before is still read by its external id. **R72, a blocked account.** The commands `block`, `blockDebit` and `blockCredit` of an account, and what takes each off. On an account that is blocked, a deposit and a withdrawal are refused with the entry `error.msg.saving.account.blocked.transaction.not.allowed`. On one that is blocked for debits, a withdrawal is refused with the entry `error.msg.savings.account.debit.transaction.not.allowed`, and a deposit is booked. On one that is blocked for credits, a deposit is refused with the entry `error.msg.savings.account.credit.transaction.not.allowed`, and a withdrawal is booked. The account read shows which, in `subStatus`. Each rule says the status and the error code at the top as the check saw them. The two reads of R70 were seen on 2026-12-23. The rest is what the pinned image's files suggest, and was not seen ("What was found while this spec was written"). The rules are added, and their checks are run against a baseline, in the first step of the build, in a change under `legacy/`, before any code of the bank relies on them. If a check sees anything else than this rule says, R7 and its table are corrected in the same change, and the user is told. | CH roadmap, principle 6; LG6 R1 to R8; CH4 R42, as the pattern | Behaviour checks |
| R9 | **The stand-in, and the canned responses.** The stand-in's library can close an account, and block one, for debits, for credits or for both, and take a block off. The stand-in answers a write to such an account, and every request that names an account it does not have, as LG6 R70 to R72 say, and books nothing. `Backends.Fineract.Tests` gets the bodies of the refusals of R70 to R72, taken by hand in the first step of the build from the legacy bank that the checks were run against, and the stand-in is held to each (CH9 R34). The test backend (CH3 R30) gets three things more, in the bank's words: close an account; block an account, for one direction or for both; and take the block off. A test takes the money out of an account before it closes it, as a bank does, and a block for credits alone is a state that not every backend has ([MG1](mg1-the-new-core-as-the-second-backend.md) R30 and R32). An account that the backend does not have, and one in another currency than its feed, need nothing new: a test starts a feed for an account that it did not make, or made in another currency. | CH9 R31 to R34; CH4 R49, R50 and R52; CH roadmap, principle 7 | Tests |

### The payments module: a debit that is refused

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R10 | **The code of a refusal.** The payments module holds, once, the table from a reason of the port to a code: `insufficientFunds` to `AM04`, `accountClosed` to `AC04`, `accountBlocked` to `AC06`, `unknownAccount` to `AC01`, and `currencyDiffers` to `AM03`. When the port refuses the debit of an instruction, of either kind, the answer `rejected` is written with that code, as CH4 R21 and CH6 R16 say. The answer is for good: nothing asks a backend for the debit again, also when the reason has passed. When the reason is `unknownAccount` or `currencyDiffers`, the payments module logs one entry more, of level `Error`, with the payment id, the account number and the reason: the bank's own records and the backend do not agree about an account, and an operator has to put that right (R24). A reason that the table lacks is a fault. This changes CH4 R5 and R21. | ADR 0005 point 48; ADR 0003 point 35; CH4 R5 and R21; CH6 R16 | Tests |
| R11 | **A return debit that is refused keeps its reason.** The transaction that moves a return debit to `refused` (CH6 R16 and R24) also writes the port's reason to its row. A return debit that was refused before this spec has none, and that means `insufficientFunds`: CH6 had no other. A refused return debit still keeps nobody from asking later (CH6 R14): after a return instruction was rejected with `AC06`, a later return instruction for the same inward payment, or a recall of it, asks the backend anew. This adds to CH6 R14 and R16. | CH6 R14 and R16; ADR 0005 point 50 | The database; tests |
| R12 | **A recall that is refused.** When the port refuses the debit of a recall, the outcome is **not covered** for `insufficientFunds`, as before, and **refused**, with the reason, for each of the other four. Either is the bank's answer to the recall for good, and nothing was booked. A repeat is told the same outcome, with the same reason, from the row of the return debit (R11). The counter of CH6 R28 has `refused` as a third value of its attribute. A recall of an inward payment whose credit was refused is told **not arrived**, with the state `refused` (R14). This changes CH6 R23 to R25 and R28. | CH6 R23 to R25; ADR 0007 points 23 and 36 | Tests |

### The payments module: a credit that is refused

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **A clearing booking ends `refused`.** When the port refuses a credit of clearing with `accountClosed`, `accountBlocked`, `unknownAccount` or `currencyDiffers`, one transaction moves the clearing booking from `settling` to `refused`, and writes the reason and the system time. It changes nothing else: not the instruction of a return, and not the window. `refused` is a last state, as `booked` is: the booking is never asked for again, by clearing or by an operator, and it never becomes `booked`. A window is settled when no clearing booking of its batch is `settling` (CH5 R17), so a window whose batch has a refused credit settles like any other. A credit that the port refuses with `insufficientFunds` is still a fault, logged at level `Error`, and stays `settling`: no credit is refused for lack of money. A stop after the port has refused and before `refused` is written leaves the booking `settling`: the next tick asks again, and writes what it is then told. This changes CH5 R13, R16 and R18. | ADR 0005 points 2, 48 and 50; ADR 0003 point 35; ADR 0002 point 38; CH5 R13 and R16 to R18; CH roadmap, item CH10 | The database; tests |
| R14 | **What a refused credit leaves.** **Of an inward payment:** the payment has not arrived, and never will. Nothing was booked, no entry is made, and no return instruction can name it. A recall of it is told not arrived, with `refused`. The record of the inward payment stays, with the refused credit beside it. If the payer's bank sends the money again, an operator injects a new inward payment. **Of a return:** the payment came back, and the bank could not put the money on the account that it came out of. The instruction stays `sent`, and never becomes `returned`. The return stays recorded, so a second request that the payment comes back is still answered already returned (CH5 R12). The feed has the payment's debit entry and no entry that returns it, which is true: the account was debited and was not credited. The money is the customer's, and the bank holds it: in Fineract it stands on the GL account `Settlement`, where the debit put it (CH5 R19). The bank reports it for as long as that is so (R21). CH10 builds no way to pay it out. | ADR 0005 points 2 and 48; ADR 0007 point 37; CH5 R12, R16 and R19; CH6 R23 | Tests; review |
| R15 | **How the bank tells of a refused credit.** When the transaction of R13 has committed, clearing logs one entry of level `Error`: the inward payment id or the payment id, the account number, the reason, and the window's number. The meter `MyBank.Payments` has one counter more, `mybank.payments.clearing.bookings.refused`, which goes up by 1 with each, with the kind, `inwardPayment` or `return`, and the reason as attributes. The read of a window counts its refused credits (R23), and R21 and R22 name them. No health check changes: a refused credit is not waiting work, and `payments:waiting` counts what is `settling` (CH7 R30). No log entry holds a payer's name, a payer's account or a reference. No message is sent to anyone. This adds to CH5 R23. | CH5 R23; CH7 R30 to R33; CH2 R46, as the pattern | Tests |
| R16 | **What the backend last said.** For each booking that the port answered "try again later", the payments module keeps one row: how often that was the answer, when last, and the port's text, cut to 400 code points. Whoever asked writes it, in a transaction of its own, after the answer and before it gives "try again later" to its own caller: a request for an instruction or for a recall, completion, or clearing. The row is written anew at each such answer, and is left as it is when the booking is later booked or refused. A row that cannot be written is logged at level `Warning` and changes nothing else: the answer to the caller is the same. Nothing decides by this row. It is read by R20 alone. This adds to CH4 R21, CH5 R16 and CH6 R16 and R24. | ADR 0007 point 26; CH7 R33; CH roadmap, item CH10 | Tests |

### What an operator reads

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **A read.** Each read of R18 to R22 is a use case of its module that reads its own module schema, with no lock, and changes nothing. It asks no backend, so `bank-api` needs none for it, and it is answered at once from what the store holds (ADR 0007 point 28). An operator may be told what a client may not: an account of any corporate customer, a reason that a feed stopped, a source reference, the port's text. No read gives a secret, a booking reference, a payer's or a payee's name or account, or a reference of a payment. The reads of R18 and R19 give every row: at this bank's size that is six feeds and three corporate customers. The reads of R20 and R21 give at most 100 items, with the number of all. No read has a page or a query parameter. | ADR 0007 points 9, 26, 28 and 30; ADR 0005 point 11 | Tests |
| R18 | **Reading the feeds.** `Channels` has a use case that gives every feed, live and withdrawn, by account number and then in the order in which they were started. For each: the feed's number; the account number and the currency; who started it and when; its last sequence number, its serving limit and its last statement balance; when its check last agreed, or nothing; its next statement date, or nothing; when it is stopped: since when, the reason, and the source reference of the item when an item was the reason; the corporate customer of its live giving, or nothing; the number of the feed that it replaces, or nothing; when it is withdrawn: by whom, when and why; the backend that it is in, or nothing; and its carry-overs, the first first ([CO2](co2-the-change-of-backend.md) R21). With them it gives the latest accepted business date, or nothing, and, while the bank is held, the date at which it is held and since when (R33). | ADR 0007 points 26 and 30; CH2 R27, R43 and R44; CH roadmap, item CH10 | Tests |
| R19 | **Reading the corporate customers.** `Channels` has a use case that gives every corporate customer, by its id: the id, who made it and when, and its accounts. An account is there for each live giving: the account number, the currency of its feed, who gave it and when. A giving that has ended is not listed, and neither is one of a withdrawn feed. The credentials of a corporate customer are read by the route of CH7 R19. | ADR 0007 points 26 and 30; CH3 R7 and R8; CH roadmap, item CH10 | Tests |
| R20 | **Reading the waiting work.** `Payments` has a use case that gives the waiting work of CH7 R30, whether or not it has waited longer than the limit: how many instructions, recalls and clearing bookings wait, and the 100 that have waited longest, the longest first. For each: its kind, `instruction`, `recall` or `clearingBooking`; the payment id, for an instruction and for the credit of a return, or the inward payment id, for a recall and for the credit of an inward payment; for an instruction, the corporate customer id, the instruction id and whether it is a return instruction; for a clearing booking, whether it is the credit of an inward payment or of a return, and its window; the account number; the amount; since when it waits; and what the backend last said of its booking (R16), when it said anything: how often, when last, and the text. | CH7 R30; ADR 0007 points 26 and 30; CH roadmap, item CH10 | Tests |
| R21 | **Reading the refused credits.** `Payments` has a use case that gives the refused credits: how many there are of each kind, and the 100 that were refused last, the last first. For each: whether it is the credit of an inward payment or of a return; the inward payment id or the payment id; the account number; the amount; the reason; when it was refused; and its window. The refused credits of returns are the money that the bank holds for its customers (R14): their number is given by itself, and their sum for each currency. | R13 and R14; ADR 0007 points 26 and 30 | Tests |
| R22 | **Reading one inward payment.** `Payments` has a use case that is given an inward payment id, and gives: the account number and the amount; who injected it and when; the state of its credit, with the window from `settling` on, since when it is so, and the reason when it is `refused`; and each return debit of it, the oldest first: whether a return instruction or a recall asked for it, the payment id of the return instruction, its state, since when, and the reason when it was refused. For a recall it also gives who asked and when. For an id that no inward payment has, it answers **unknown inward payment**. This is the read that CH6 left to this item. | CH6, "It leaves these to later items"; ADR 0007 points 30 and 36 | Tests |
| R23 | **The read of a window counts the refused.** The read of CH5 R21 gives one number more: how many clearing bookings of the batch are `refused`. "Not booked" still counts those that are `settling`, so a window that is `settled` has none not booked, and may have some refused. This changes CH5 R21. | CH5 R21 | Tests |

### What an operator puts right

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R24 | **A feed that never agreed can be withdrawn.** A withdrawal is one row of the channel store: the feed, the request id, the reason that the operator gave, the operator's name and the system time. It is written once, and is never changed or removed. Only a feed that has had no backend balance check that agreed can be withdrawn: its serving limit is zero, it has no statement day, and no entry of it was ever served (CH2 R43; CH8 R14). A feed that has agreed is for good, as CH2 R27 says of every feed: it is put right in the backend, or by an entry, and never by taking it away. The feed's row, its entries and its checks stay as they are. This changes CH2 R27. | ADR 0005 points 9, 13 and 29 to 31; ADR 0007 points 3 and 38; CH2 R27; CH roadmap, item CH10 | The database; tests |
| R25 | **Withdrawing a feed.** `Channels` has a use case that is given a request id, an account number, a reason and the operator's name. The reason is a text of 1 to 140 characters of the schema `Text`. A value outside its form is refused before anything is read. In one transaction it first makes the read of CH5 R8 among the withdrawals of feeds: with a withdrawal under the request id and the same content it answers **withdrawn** again, and with other content "request id reused". The content is the account number and the reason. Otherwise it takes the update lock on the row of the account's feed (CH2 R31), and answers the first of these that holds. **No feed**: the account has no live feed. **Has agreed**: the feed has had a check that agreed. Otherwise it writes the withdrawal, and answers **withdrawn**. A no writes nothing and uses up no request id. Of a withdrawal and a run of intake at once, the lock lets one go first: after a check that agreed the feed is answered has agreed, and after a withdrawal the run writes nothing (R27). The use case asks no backend. | ADR 0007 points 23, 31, 32 and 38; CH5 R8; CH2 R31 | The database; tests |
| R26 | **The feed that replaces one.** An account has at most one live feed. Starting a feed (CH2 R28) reads the account's live feed where it read the account's feed: with one in the same currency it answers already started, and with one in another currency, currency differs. With none it writes a feed, which **replaces** the account's last withdrawn feed when the account has one: the new feed's row names it. A feed may replace only a withdrawn feed of the same account, and at most one feed replaces each. So the feeds of an account are a chain, of which only the last can be live, and keys of the database keep that: the unique key of CH2 R27 over the account number alone is gone, and two keys and a foreign key stand in its place ("Tables"). A feed that replaces another starts as every feed starts: at the account's first activity, with nothing of the feed before it. So it meets the bookings that the withdrawn feed took in, and takes them in anew: a booking reference is on at most one entry of a feed, and no longer on at most one of the store, which a key keeps. This changes CH2 R27 and R28, and CH4 R45. | ADR 0005 point 9; ADR 0002 point 17; CH2 R27 and R28; CH4 R45 | The database; tests |
| R27 | **What a withdrawn feed is to the rest of the bank.** Nothing. A tick of intake starts no run for it (CH2 R32). The transaction of a page and that of a check read, under the lock of CH2 R31, whether the feed is withdrawn, and with a withdrawn feed write nothing: the run ends. The two gauges of CH7 R29 have no value for it from the next tick on. The health check `channels:feeds` counts live feeds alone, so a withdrawn feed that was stopped no longer makes it `degraded` (CH2 R47; CH7 R28). Every route of the contract answers by the account's live feed: an account whose only feeds are withdrawn has no feed, and gets `unknownAccount` (CH3 R17). A giving of a withdrawn feed gives nothing. An account can be given only when it has a live feed (CH3 R10). The payments module knows nothing of feeds: an instruction that was recorded for the account is brought to its answer as before (R10), and a movement on the account is taken in by the feed that is live when intake reads it. This changes CH2 R32 and R47, CH3 R10 and R17, and CH7 R28 and R29. | ADR 0005 points 9, 30 and 34; CH2 R32 and R47; CH3 R17; CH7 R28 and R29 | Tests |
| R28 | **Ending a corporate customer's use of an account.** The end of a giving is one row of the channel store: the giving, the request id, the reason, the operator's name and the system time. It is written once. The row of the giving is not changed: it is still written once, by rights (CH3 R8 and R28). `Channels` has a use case that is given a request id, a corporate customer id, an account number, a reason, in the form of R25, and the operator's name. In one transaction, after the read of CH5 R8 among the ends, whose content is the corporate customer id, the account number and the reason, it answers the first of these that holds. **Unknown corporate customer**: no corporate customer has the id. **Not given**: the account has no live feed, or its feed has no live giving to this corporate customer. Otherwise it writes the end, and answers **withdrawn**. An account whose giving has ended may be given again (CH3 R10), to the same corporate customer or to another: the new giving **follows** the one that ended, and names it. A giving may follow only a giving of the same feed that has ended, and at most one follows each. So an account is used by at most one corporate customer at a time, and keys of the database keep that. This changes CH3 R8 and R10. | ADR 0005 point 2; ADR 0006 points 63 and 65; ADR 0007 points 3, 31 and 38; CH3 R8 and R10; CH roadmap, item CH10 | The database; tests |
| R29 | **What a client sees.** From the next request after the end of a giving, every route of the contract answers the corporate customer `404`, `unknownAccount`, for the account, with the body that an account gets that was never its own: the feed, the statements, the payment route and the return route (CH3 R17). Nothing says why. An instruction that it sends again gets `unknownAccount` too, and not its answer: the account is checked first (CH4 R12; CH6 R9). Nothing that was served changes, and nothing is removed: the entries, the statement days and the records of its instructions stay. An instruction of it that has no answer yet is still brought to one, and may still be booked. When the account is given to it again, its cursor, its entry ids, its statement ids and the answers to its instruction ids are good as before. A corporate customer that is given the account next reads the account's whole feed, from its start, with the same entry ids. That feed holds the entries of what the first corporate customer did with the account, and an `endToEndId` on such an entry is an instruction id of the first. With a withdrawn feed, a client that held a cursor of it had read no entry: the cursor is answered `unknownAccount` while the account has no live feed that is given to the caller, and `unknownCursor` at the feed that replaces it (CH3 R19). | ADR 0005 points 13, 38 and 42; ADR 0006 points 41 and 65; CH3 R17 and R19; CH4 R12 | Tests; contract tests |
| R30 | **The correcting entry is not built.** CH2 R51 stands as it is: what a correcting entry would be is said there, and there is still no route, no column and no value for it. The review that led to this item found no fault of the store that needs one. | CH2 R51; CH roadmap, section 7, row 12 | Review |

### A business date that jumps

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R31 | **The accepted business dates.** The channel store keeps one row for each business date of the backend that the bank took as right: the date, the system time, and the name of the operator who confirmed it, or none when the bank took it by itself. A row is written once. Let `B` be the business date that the port gave a tick (CH8 R12), `A` the latest accepted business date that is not after `B`, and `L` the limit: `Channels:Intake:BusinessDateJumpLimit`, a whole number of days from 1 to 366, and 5 when the configuration gives none. The bank takes `B` as right when any of these holds: there is no `A`, which is so for the first business date that the bank meets and for a date before every accepted one; or `B` is at most `L` days after `A`. Otherwise `B` is a jump. The date is still the backend's: the bank works none out, and keeps none of its own. | ADR 0003 points 16 and 17; CH8 R12; LG6 R46; CH roadmap, item CH10 | The database; tests |
| R32 | **A tick takes the date, or is held.** At a tick, after the port has given `B` and before the tick asks for its runs, intake decides in one transaction of the `channels` module schema, under an exclusive application lock with a fixed name, owned by the transaction and taken without waiting. When `B` is taken as right, it writes the row of `B` when there is none, ends the jump that has not ended, when there is one, and gives its runs `B`, as CH8 R12 says. When `B` is a jump, it gives its runs no business date. They then do what CH8 R12 and R17 say of a run with none: they take activity in, make their checks, move their serving limits, and end no date. So during a jump every entry is still served, and no statement is made. When the lock is not free, or the transaction fails, the tick gives its runs no date either, and the next tick decides. A run that a held tick asked for has no date, also when it had to wait and the jump has ended by the time it goes on ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R4). A tick that the port gave no date decides nothing, and neither does one that finds a live feed in another backend than the host's: it does not ask ([CO2](co2-the-change-of-backend.md) R4). The feeds do not change: a feed's next statement date and its statement days are CH8's, and the first business date that a feed meets is still set by CH8 R11, whatever the date. This adds to CH8 R12 and R17, and to CH2 R32. | ADR 0005 points 27 to 30; ADR 0002 points 23 and 38; CH8 R11, R12, R14 and R17; CH2 R32 | Tests |
| R33 | **A jump is recorded, and is the alert.** When `B` is a jump and no jump to `B` is open, the transaction of R32 ends the open jump, when there is one, and writes a new one: the date `A` that it comes from, the date `B`, and the system time. At most one jump is open, and a key keeps it so. After the transaction has committed, intake logs one entry of level `Error`, with both dates and the limit, and adds 1 to the counter `mybank.channels.business_date.jumps`, of the meter `MyBank.Channels`. A later tick that finds the same jump open logs one entry of level `Warning` when its worker has told of that jump, and otherwise the entry of level `Error`, once, and the counter does not go up ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R16). A tick that ends a jump, because the backend's date is back within the limit, logs one of level `Information`. An operator who confirms the date ends the jump there and then, and the use case of R34 logs that, at the same level. The health check `channels:feeds` gets a fifth field, `heldBusinessDate`, which is the date of the open jump and is left out when there is none, and the check is `degraded` while there is one. It reads the store, so both hosts say so. The backend watch and `channels:backend` are as they were: they report the date that the backend gives, held or not (CH9 R27 and R28). This adds to CH2 R46 and R47, and to CH7 R28. | CH2 R46 and R47; CH7 R28; CH9 R27 to R29; CH roadmap, section 7, row 13 | The database; tests |
| R34 | **Confirming a business date.** `Channels` has a use case that is given a date and the operator's name. A text that is no date in the form `yyyy-MM-dd` is refused before anything is read. In one transaction, under the lock of R32, taken with a wait of at most five seconds, it answers the first of these that holds. **Already accepted**: the date is an accepted business date. **Not held**: no jump is open, or the open jump is to another date; the answer gives the date at which the bank is held, when it is held. Otherwise it writes the accepted business date, with the operator's name, and ends the jump: **confirmed**. The request names a state, so a repeat is harmless by what it asks for, and it has no request id. The next tick then finds `B` accepted, and gives its runs `B`: each feed's next check that agrees ends every date before `B`, for good, as CH8 R14 says. That is what the operator has said is right. An operator confirms only the date at which the bank is held: a date that was typed wrong is answered not held, and no date can be confirmed before the backend has given it. The use case asks no backend. | ADR 0007 points 3, 23, 31 and 38; ADR 0003 point 17; CH8 R14 | Tests |

### The check for breaking changes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **The landed description.** `docs/contracts/v1/openapi.landed.yaml` is the contract description of the version that has landed: a copy, byte for byte, of `openapi.yaml` as it was when that version landed. The last commit of an item that brings a contract change, which moves "Landed" (CH1 R16), copies `openapi.yaml` over it. So the two files are the same between items, and differ while an item is being built. It is first added by the step that builds the check, as the description of `0.7.1`, taken from the commit of `master` before this spec's contract change. A check holds it to the table of versions: its `info.version` is the version under "Landed" (CH1 R2), and it is one valid OpenAPI document, written as CH1 R5 to R9 say. The other checks of CH1 read `openapi.yaml`, as before. The layout of CH1 R1 has one file more in `v1/`, and the check of the layout knows it. No route serves either file. This is the one copy of an earlier version that the folder keeps, and ADR 0006 point 10 is amended. This changes CH1 R1. | ADR 0006 points 10, 14 and 19, and "What is left open"; CH1 R1, R2, R5 and R16; CH roadmap, section 7, row 8 | Contract tests |
| R36 | **What the check finds.** The check is code of `Contract.Tests`, beside the checks of CH1, and needs no bank. It reads the landed description and the description, follows every `$ref`, and gives one finding for each difference in the table "What the check finds" under "Routes and wire shapes", with the place of the difference in the description. In short: an operation, a parameter, a response, a field or a value that is gone; a request that must now have what it could leave out, or whose value has a narrower form; a response that may now lack what it always had, or whose value has a wider form; a closed enumeration of a response with a new value; an error kind that is gone or has another status; and another way to present a credential. A schema that is read in a request and written in a response is held to both sides. The check judges by the keywords of CH1 R7, which are all that a schema may use, and by nothing else of a schema: not its `description`, and not `x-origin` or `x-iso20022`. | ADR 0006 points 16 and 17; CH1 R6, R7, R9 and R12 | Contract tests |
| R37 | **When it fails.** With a landed version below `1.0.0`, the check writes its findings to the output of its test, and the test passes: below `1.0.0` any change may be made (ADR 0006 point 15). With a landed version of `1.0.0` or above, in the same major version, the test fails on any finding. Two things fail at every version: a described version that is below the landed one; and a description that differs from the landed description in anything that the check reads, under the same version. A change that the check calls breaking and that a person judges compatible is not waved through: the check is corrected, with a proof, in the same change. | ADR 0006 points 15 to 17; CH roadmap, section 7, rows 8 and 27 | Contract tests |
| R38 | **Each finding is proved.** As CH1 R12 has it for the checks of CH1: for each row of the table there is a test that gives the check two made-up descriptions which differ in that one thing, and asserts the finding and its place. For each compatible change of ADR 0006 point 16 there is a test that asserts no finding: a new route, a new field of a request that may be left out, a new field of a response, a new value of an open enumeration, a new error kind, a limit of a request made wider, and a promise of a response made stronger. The check is also run on the real pair of files: `0.8.0` against `0.7.1` has no finding, since a code of `rejectionReason` is no value of an enumeration in the description. | CH1 R12; ADR 0006 point 16 | Contract tests |

### Operator routes

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R39 | **Five routes of `Channels`**, in its table (CH2 R61). `GET /operator/channels/feeds` calls the use case of R18, and `GET /operator/channels/corporate-customers` that of R19. `POST /operator/channels/withdrawn-feeds` calls that of R25, and `POST /operator/channels/corporate-customers/{corporateCustomerId}/withdrawn-accounts` that of R28: each has a request id, and is harmless to repeat by it. `POST /operator/channels/confirmed-business-dates` calls that of R34, and is harmless to repeat by what it asks for. Each `POST` is given the operator's name by the frame. Each route does nothing but call its use case and write what it answers, as "Routes and wire shapes" says. An answer about the bank's business is a result, also when it is a no. `docs/operator-routes.md` gets a row and a `curl` request for each, in the commit that adds the route (CH2 R63). | ADR 0007 points 7, 9, 22 to 26, 28 to 32, 38, 41, 43, 46 and 48; CH2 R61 to R63 | Tests |
| R40 | **Three routes of `Payments`**, in its table (CH5 R24). `GET /operator/payments/waiting-work` calls the use case of R20, `GET /operator/payments/refused-credits` that of R21, and `GET /operator/payments/inward-payments/{inwardPaymentId}` that of R22, which is refused with `invalidRequest` for a value in the path that is not 1 to 35 letters, digits and hyphens. The read of a window writes the number of R23, and the route of a recall writes the outcome of R12. A response of these routes may hold a payment id, an inward payment id, an instruction id, a corporate customer id, an account number and a window number, and holds no booking reference. `docs/operator-routes.md` gets a row and a `curl` request for each of the three. | ADR 0007 points 7, 9, 22 to 26, 28, 30, 36, 41, 43, 46 and 48; CH5 R24 and R25; CH6 R30 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R41 | **The script of the payments module.** `database/schema/0011_refused_bookings.sql`, owned by `Payments`, adds the reason of a refusal to `payments.ReturnDebit` and to `payments.ClearingBooking`, lets a clearing booking be `refused`, and creates `payments.BookingWait`. It changes no row: every return debit and every clearing booking that is there keeps null in the new column. The module login may not delete from `payments.BookingWait`. The `DbContext` of `Payments` maps the eleven tables. | ADR 0002 points 13 to 17 and 22; ADR 0005 points 2 and 50 | Script tests (SK2 R31 to R39; CH2 R12 and R13); the database |
| R42 | **The script of the channel layer.** `database/schema/0012_withdrawals_and_business_dates.sql`, owned by `Channels`, creates four tables: `channels.FeedWithdrawal`, `channels.AccountWithdrawal`, `channels.AcceptedBusinessDate` and `channels.BusinessDateJump`. On `channels.Feed` it drops the unique key over the account number, and adds the feed that a feed replaces, with the keys of R26. On `channels.CorporateCustomerAccount` it adds a number for each giving, which becomes the primary key in place of the feed, and the giving that a giving follows, with the keys of R28. Every giving that is there gets a number, and follows none. On `channels.StatementEntry` it makes the unique index over the booking reference anew, over the feed and the booking reference (R26). It changes nothing else of a row. It has one `GO` line. The `DbContext` of `Channels` maps the four tables and the new columns. | ADR 0002 points 14 to 17 and 22; ADR 0005 point 2 | Script tests; the database |
| R43 | **Written once, by rights.** The script of R42 denies `UPDATE` and `DELETE` on `channels.FeedWithdrawal`, `channels.AccountWithdrawal` and `channels.AcceptedBusinessDate` to `channels_module`, and `DELETE` on `channels.BusinessDateJump`. So the module login can record a withdrawal, the end of a giving and an accepted business date, and can never change or remove one, and can end a jump and never remove one. The denials of CH2, CH3 and CH8 stand: a giving is still written once, and a feed is never deleted. | ADR 0002 point 13; ADR 0007 point 3 | The database; tests |

### The hosts, the tests' own tools, the local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R44 | **Composing.** `bank-api` composes the eight use cases that an operator route calls (R18 to R22, R25, R28 and R34), and hands the operator frame the tables of `Channels` and `Payments` with the routes of R39 and R40. `bank-worker` composes intake with the decision of R32, and reads `Channels:Intake:BusinessDateJumpLimit`. A value outside its form is a problem that names the variable, and with a problem `bank-worker` does not start (CH2 R50). `bank-api` does not read it. Completion and clearing are composed as before, and each writes what R16 says. Neither host calls a module's store itself. | ADR 0001 points 5 and 23 to 25; ADR 0007 points 43 and 45; SK3 R13; CH2 R48 and R50 | Architecture test (SK1 R7); tests |
| R45 | **A host with no backend.** A `bank-api` that has no backend serves every route of R39 and R40: none asks a backend. A `bank-worker` that has no backend runs no tick, so it decides nothing about a business date, and a jump that is open stays open. | CH2 R49; CH4 R48; CH5 R34 | Tests |
| R46 | **The canned booking backend** of `Payments.Tests` can be told to refuse with any of the five reasons, for a debit and for a credit, and to say "try again later" with a text of the test's own. | CH4, the words of its rules | Tests |
| R47 | **The bank under test, and the reference consumer.** A contract test closes and blocks an account through the test backend (R9), and withdraws a feed, ends a giving and gives an account again through the operator routes. The bank under test has a jump limit of 366: its tests move the test backend's business date on a day at a time (CH8 R34), many times in one run, and two ticks of its intake may be several of those days apart. No contract test shows a jump: a client sees nothing of one but a statement that is not ready, which CH8's tests have. `Hosts.Tests` shows one. The reference consumer needs nothing new: it takes a `rejectionReason` that it does not know (CH6, the test list of R38 and R39). One of its rules is in the way of one test: it refuses a debit entry whose `endToEndId` it never sent (CH4 R53). A test that gives an account to a second corporate customer pulls its feed with a reference consumer on an account for which the first sent no instruction. | CH3 R29 to R32; CH4 R52 and R53; CH8 R34; ADR 0006 point 67 | Contract tests |
| R48 | **The run against a bank that is already running** (CH3 R35) is as it was: a run of reads, with the rules that it had. | CH3 R35 | Contract tests; by hand |
| R49 | **The local run.** The AppHost does not change: `bank-worker` has the default limit of R31. An operator reaches the eight routes at the local operator listener (CH2 R64). A legacy bank that is advanced by more than five days while the bank is stopped, or between two ticks, holds the bank at its next tick, and one request confirms the date. An account of a legacy bank that a hand has closed or blocked makes the bank no different from before: its feed is read as ever, and a booking on it is refused. | CH2 R64; CH9 R40 to R42; LG4 R13 | By hand |
| R50 | **Documents.** The root `README.md` says: the four more codes of a rejection, and that such an instruction is rejected once and no longer gets `unavailable`; what a refused credit is, and where an operator reads the refused credits and the waiting work; how a feed that was started wrongly is withdrawn and started again, and how an account is taken from a corporate customer and given to another; the setting of R31, what a held business date looks like in `/health`, and the request that confirms one; and that `docs/contracts/v1/openapi.landed.yaml` is what the bank serves, with what the check for breaking changes does. `docs/operator-routes.md` gets what R39 and R40 say. `docs/contracts/README.md` gets a row for the landed description. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A refusal that passes.** A block may be lifted a minute after an instruction was rejected with `AC06`, or after a credit was refused. The rejection stands, and the refused credit stays refused (R10, R13). A client sends a new instruction. For a credit there is no second try: an inward payment is injected anew, and the money of a return stays held (R14).
- **An account that is not open yet.** Fineract says "not active" of a closed account and of one that was never activated. The adapter gives `accountClosed` for both. The legacy tooling activates every account that it opens, so the legacy bank has none of the second sort.
- **Why an account is closed or blocked.** The backend says that it is. The bank knows no more, and tells a client the code alone.
- **Money that the bank holds for a customer.** After a refused credit of a return the bank owes its customer the amount, and the account that it would go to is closed, blocked or wrong. Paying it out is the work of people. Nothing in CH books it, and the read of R21 lists it for as long as the bank exists. The item that first needs it builds the second try.
- **A booking that lands after a refusal was recorded.** As for a payment instruction (CH4, "What these rules do not see"): a write whose caller did not wait may be booked after a later write of the same booking was refused. The adapter looks once more before every refusal (R7). For a credit that would mean an entry for a clearing booking that is `refused`: the entry is taken in, with what the payments module knows of the booking, and the store then holds a credit that it calls refused. Nothing was seen that makes this happen.
- **A reason that the adapter has no rule for.** A refusal of Fineract that R7 does not name is still "try again later", for good (CH4 R39). It is waiting work, and R20 now says which, and what Fineract said.
- **An unknown account whose number is right.** `unknownAccount` is told by the number alone. An account that the legacy tooling has not opened yet looks the same as one that never will be. An instruction for it is rejected for good, and an inward payment for it is refused for good.
- **The feed that should not have agreed.** A feed that was started for a wrong account which the backend has, in that account's own currency, agrees at its first check, and can then never be withdrawn (R24). An operator ends the corporate customer's use of it (R28). The feed goes on, read by nobody, and intake goes on taking it in.
- **What the first corporate customer saw.** Ending a use takes nothing back that was pulled (R29). And the next corporate customer sees, in the account's feed, the payments of the first.
- **An instruction that is paid after the use has ended.** An instruction that was recorded before the end, and has no answer, is still booked when the backend answers (R29). The corporate customer cannot ask for its answer, and does not see its entry.
- **A bank that was behind looks like a backend that jumped.** A `bank-worker` that was stopped for a week, beside a backend that moved on a day at a time, finds a business date more than five days after the last that it accepted. The bank is held until an operator confirms the date (R34). It cannot tell the two cases apart: it did not see the days between.
- **A jump within the limit.** A backend that moves on by five days at once is taken as right, and five dates end at the next check. And a backend whose date moves on by more, five days at a tick, is never a jump.
- **A date that moves back.** As before, it ends nothing and takes nothing back (CH8 R17). The bank takes it as right when an accepted business date is at most the limit before it, or when none is before it. Otherwise it is a jump, from the latest accepted date before it, though the backend moved back: after a jump from `2026-12-08` to `2027-01-01` was confirmed, a backend that goes back to `2026-12-20` holds the bank again. No date would have ended in any case. A date that was accepted once is taken as right whenever the backend gives it again.
- **A confirmation that was wrong.** An operator who confirms a date that the backend should not have had lets every feed end every date before it, for good (CH8 R14). Nothing takes a statement day back.
- **A change of meaning.** The check for breaking changes reads shapes. A field that keeps its form and means another thing, a rule of the introduction that changes, and an example that changes are for a person to judge (ADR 0006 point 17).
- **Both files changed at once.** A change that edits the landed description together with the description passes the check. The landed description is changed by one kind of commit (R35), and a review sees any other.
- **The size of a read.** R18 and R19 give every feed and every corporate customer in one answer. That is right for six feeds, and wrong for six thousand.
- **Who reads.** Every operator may call every read (ADR 0007 point 19), and a read tells the accounts of every corporate customer.
- **Whether an ISO code is the right one for a case.** That each exists was read in the tables that others publish. That is for review.

## Domain types

### In `Backends.Port`

| Type | Holds | Keeps |
|---|---|---|
| The reason of a refusal | One of the five of R5 | A closed set of the port. No name is Fineract's. `insufficientFunds` is a reason of a debit alone, which the type of a refusal does not keep: the callers do (R13). |

### In `Payments`

In the namespace `Domain` of `Payments`. They are given values and give values back, and reach no database and no port (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The code of a rejection | A reason of the port, or one of the two of CH6 | The table of R10, beside `AG09` and `FF12`. A reason with no code is a fault. |
| The outcome of a recall | The state of its return debit, and the reason when it is `refused` | R12: recalled; not covered, for `insufficientFunds` and for a refused row with no reason; refused, with the reason, for the other four. |
| What may follow a state | A state of a clearing booking, and the next | CH5 R13, with R13: `settling` to `refused`, and nothing from `refused`. |
| What a credit may be refused for | A reason of the port | R13: the four that are not `insufficientFunds`. |
| What the backend last said | The port's text | R16: the text, cut to 400 code points, never in the middle of a pair of surrogates. |

The use cases that reach the database or the port are not domain code: the three reads, the writing of what the backend last said, clearing, completion, and the taking of an instruction and of a recall. Each is tested against a database, with the canned booking backend where it asks one (ADR 0001 point 15).

### In `Channels`

In the namespace `Domain` of `Channels`.

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| Taking a business date | The date `B` that the port gave, the accepted business dates, and the limit `L` | R31: taken as right, or a jump, with the date `A` that it comes from. |
| The reason of an operator | Text | R25: 1 to 140 code points of the schema `Text`. |
| Whether a feed can be withdrawn | Whether it is live, and the time of its last check that agreed, or none | R24 and R25: yes, no feed, or has agreed. |

The use cases that reach the database are not domain code: withdrawing a feed, starting one, ending a giving, giving an account, deciding about a business date at a tick, confirming one, and the two reads.

## Tables

All text is matched exactly, in the binary collation. No column has a default. A text of n code points is a column of `nvarchar(2n)` (ADR 0002 point 8). Both scripts below were run on SQL Server ("What was found while this spec was written").

### `payments.ReturnDebit`

One column more (R41). Every row that was written before has null in it.

| Column | Type | Null | Holds |
|---|---|---|---|
| `RefusalReason` | `nvarchar(20)` | Yes | The port's reason, in the words of R5, on a row that is `refused`. `CK_ReturnDebit_RefusalReason`: there only when the state is `refused`, and then one of the five. A `refused` row with none was refused before CH10, for lack of money (R11). |

### `payments.ClearingBooking`

Changed (R41). Every row that was written before has null in the new column.

| Column | Type | Null | Holds |
|---|---|---|---|
| `State` | `nvarchar(10)` | No | `waiting`, `settling`, `booked` or `refused`. |
| `RefusalReason` | `nvarchar(20)` | Yes | The port's reason, on a row that is `refused`: one of the four of R13, and never `insufficientFunds`. |

`CK_ClearingBooking_State` is made anew: a `waiting` row has no window and no reason; a `settling` and a `booked` row have a window and no reason; a `refused` row has a window and a reason. `Since` is, for a `refused` row, the time at which it was refused.

### `payments.BookingWait`

One row for each booking that a backend was asked for and answered "try again later" (R16). Its rows change.

| Column | Type | Null | Holds |
|---|---|---|---|
| `BookingReference` | `nvarchar(35)` | No | The booking. The primary key, `PK_BookingWait`. `FK_BookingWait_Booking`. |
| `Times` | `int` | No | How often the port has answered "try again later" for it. At least 1. |
| `LastAt` | `datetimeoffset` | No | The system time of the last such answer. |
| `LastReason` | `nvarchar(800)` | No | The port's text of the last such answer, cut to 400 code points. Not empty. |

### The script of the payments module

```sql
-- owner: Payments
-- What a backend refuses: the reason on a return debit and on a clearing booking, the clearing booking that ends
-- refused, and what a backend last said of a booking that it has not made (CH10).

ALTER TABLE payments.ReturnDebit ADD
    RefusalReason nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_ReturnDebit_RefusalReason CHECK (
        RefusalReason IS NULL
        OR (State = N'refused' AND RefusalReason IN (
            N'insufficientFunds', N'accountClosed', N'accountBlocked', N'unknownAccount', N'currencyDiffers')));

ALTER TABLE payments.ClearingBooking DROP CONSTRAINT CK_ClearingBooking_State;

ALTER TABLE payments.ClearingBooking ADD
    RefusalReason nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_ClearingBooking_State CHECK (
        (State = N'waiting' AND WindowNumber IS NULL AND RefusalReason IS NULL)
        OR (State IN (N'settling', N'booked') AND WindowNumber IS NOT NULL AND RefusalReason IS NULL)
        OR (State = N'refused' AND WindowNumber IS NOT NULL AND RefusalReason IS NOT NULL AND RefusalReason IN (
            N'accountClosed', N'accountBlocked', N'unknownAccount', N'currencyDiffers')));

CREATE TABLE payments.BookingWait
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Times int NOT NULL,
    LastAt datetimeoffset NOT NULL,
    LastReason nvarchar(800) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_BookingWait PRIMARY KEY (BookingReference),
    CONSTRAINT FK_BookingWait_Booking FOREIGN KEY (BookingReference)
        REFERENCES payments.Booking (BookingReference),
    CONSTRAINT CK_BookingWait_Times CHECK (Times >= 1),
    CONSTRAINT CK_BookingWait_LastReason CHECK (DATALENGTH(LastReason) > 0)
);

DENY DELETE ON payments.BookingWait TO payments_module;
```

The script has no `GO` line: each constraint that names a new column is added in the statement that adds the column.

`CK_ClearingBooking_State` says "is not null" of the reason before it says which reasons there are. Without it SQL Server takes a `refused` row with no reason: a check refuses only what is false, and "null is one of four" is not false.

No key ties the reason of a return debit to the direction of its booking, or says that a new `refused` return debit has a reason: the first is in two tables, and the second would refuse the rows of CH6. The tests assert both.

### `channels.Feed`

Changed (R42). `UQ_Feed_AccountNumber` is dropped: an account may have several feeds, of which one at most is live.

| Column | Type | Null | Holds |
|---|---|---|---|
| `Replaces` | `int` | Yes | The feed of the same account that this feed replaces. Null for the first feed of an account. `FK_Feed_Replaces`, over the account number and this column, to a withdrawal: only a withdrawn feed of the same account is replaced. |

`UQ_Feed_AccountNumber_Replaces` is over `AccountNumber` and `Replaces`: an account has one first feed, and at most one feed replaces each. `UQ_Feed_AccountNumber_FeedId` is what the foreign key of a withdrawal names.

### `channels.StatementEntry`

Its columns do not change (R42). `IX_StatementEntry_BookingReference` is dropped, and `IX_StatementEntry_FeedId_BookingReference` stands in its place: a unique index over `FeedId` and `BookingReference`, among the entries that carry a reference. One entry at most of a feed carries a reference.

### `channels.FeedWithdrawal`

One row for each feed that was withdrawn. Written once (R43).

| Column | Type | Null | Holds |
|---|---|---|---|
| `FeedId` | `int` | No | The feed. The primary key, `PK_FeedWithdrawal`, so a feed is withdrawn once. |
| `AccountNumber` | `nvarchar(19)` | No | The feed's account number. `FK_FeedWithdrawal_Feed`, over both columns, so it is the number that the feed has. It is here so that `FK_Feed_Replaces` can hold a feed to its own account. |
| `RequestId` | `nvarchar(35)` | No | The request id. Unique, `UQ_FeedWithdrawal_RequestId`. |
| `Reason` | `nvarchar(280)` | No | Why, as the operator gave it. |
| `WithdrawnAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `WithdrawnBy` | `nvarchar(35)` | No | The operator's name. |

### `channels.CorporateCustomerAccount`

Changed (R42). One row for each giving. Still written once (CH3 R28). Every row that was written before gets a `GivingId`, and has null in `Follows`.

| Column | Type | Null | Holds |
|---|---|---|---|
| `GivingId` | `int`, `IDENTITY` | No | The number of the giving. The primary key, `PK_CorporateCustomerAccount`, in place of `FeedId`. |
| `FeedId` | `int` | No | As before, and no longer unique by itself. |
| `Follows` | `int` | Yes | The giving of the same feed that this giving follows. Null for the first giving of a feed. `FK_CorporateCustomerAccount_Follows`, over the feed and this column, to the end of a giving: only a giving of the same feed that has ended is followed. |

`UQ_CorporateCustomerAccount_FeedId_Follows` is over `FeedId` and `Follows`: a feed has one first giving, and at most one giving follows each.

### `channels.AccountWithdrawal`

One row for each giving that has ended. Written once (R43).

| Column | Type | Null | Holds |
|---|---|---|---|
| `GivingId` | `int` | No | The giving. The primary key, `PK_AccountWithdrawal`, so a giving ends once. |
| `FeedId` | `int` | No | The giving's feed. `FK_AccountWithdrawal_CorporateCustomerAccount`, over both columns. |
| `RequestId` | `nvarchar(35)` | No | The request id. Unique, `UQ_AccountWithdrawal_RequestId`. |
| `Reason` | `nvarchar(280)` | No | Why, as the operator gave it. |
| `WithdrawnAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `WithdrawnBy` | `nvarchar(35)` | No | The operator's name. |

### `channels.AcceptedBusinessDate`

One row for each business date of the backend that the bank took as right (R31). Written once (R43).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BusinessDate` | `date` | No | The date. The primary key, `PK_AcceptedBusinessDate`. |
| `AcceptedAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `ConfirmedBy` | `nvarchar(35)` | Yes | The name of the operator who confirmed the date. Null when a tick took it by itself. |

At one row for each business date that the backend has, the table grows by a row a day.

### `channels.BusinessDateJump`

One row for each jump (R33). Its row changes once, when the jump ends.

| Column | Type | Null | Holds |
|---|---|---|---|
| `JumpId` | `int`, `IDENTITY` | No | The primary key, `PK_BusinessDateJump`. |
| `FromDate` | `date` | No | The accepted business date that the jump comes from. |
| `ToDate` | `date` | No | The date that the backend gave. After `FromDate`. |
| `SeenAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `EndedAt` | `datetimeoffset` | Yes | The system time at which the jump ended: by a confirmation, by a date within the limit, or by a jump to another date. Null while it is open. |

`IX_BusinessDateJump_Open` is a unique index over `EndedAt`, among the rows where it is null: one jump at most is open.

### The script of the channel layer

```sql
-- owner: Channels
-- What an operator puts right, and the backend's business date: a feed that is withdrawn and the feed that
-- replaces it, a corporate customer's use of an account that is ended and the one that follows it, the
-- business dates that the bank took as right, and the jumps that it did not (CH10).

ALTER TABLE channels.Feed DROP CONSTRAINT UQ_Feed_AccountNumber;

ALTER TABLE channels.Feed ADD
    Replaces int NULL,
    CONSTRAINT UQ_Feed_AccountNumber_FeedId UNIQUE (AccountNumber, FeedId),
    CONSTRAINT UQ_Feed_AccountNumber_Replaces UNIQUE (AccountNumber, Replaces);

DROP INDEX IX_StatementEntry_BookingReference ON channels.StatementEntry;

CREATE UNIQUE INDEX IX_StatementEntry_FeedId_BookingReference
    ON channels.StatementEntry (FeedId, BookingReference)
    WHERE BookingReference IS NOT NULL;

CREATE TABLE channels.FeedWithdrawal
(
    FeedId int NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WithdrawnAt datetimeoffset NOT NULL,
    WithdrawnBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_FeedWithdrawal PRIMARY KEY (FeedId),
    CONSTRAINT FK_FeedWithdrawal_Feed FOREIGN KEY (AccountNumber, FeedId)
        REFERENCES channels.Feed (AccountNumber, FeedId),
    CONSTRAINT UQ_FeedWithdrawal_AccountNumber_FeedId UNIQUE (AccountNumber, FeedId),
    CONSTRAINT UQ_FeedWithdrawal_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_FeedWithdrawal_Texts CHECK (
        DATALENGTH(RequestId) > 0 AND DATALENGTH(Reason) > 0 AND DATALENGTH(WithdrawnBy) > 0)
);

ALTER TABLE channels.CorporateCustomerAccount DROP CONSTRAINT PK_CorporateCustomerAccount;

ALTER TABLE channels.CorporateCustomerAccount ADD
    GivingId int IDENTITY(1,1) NOT NULL,
    Follows int NULL,
    CONSTRAINT PK_CorporateCustomerAccount PRIMARY KEY (GivingId),
    CONSTRAINT UQ_CorporateCustomerAccount_FeedId_GivingId UNIQUE (FeedId, GivingId),
    CONSTRAINT UQ_CorporateCustomerAccount_FeedId_Follows UNIQUE (FeedId, Follows);

CREATE TABLE channels.AccountWithdrawal
(
    GivingId int NOT NULL,
    FeedId int NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WithdrawnAt datetimeoffset NOT NULL,
    WithdrawnBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_AccountWithdrawal PRIMARY KEY (GivingId),
    CONSTRAINT FK_AccountWithdrawal_CorporateCustomerAccount FOREIGN KEY (FeedId, GivingId)
        REFERENCES channels.CorporateCustomerAccount (FeedId, GivingId),
    CONSTRAINT UQ_AccountWithdrawal_FeedId_GivingId UNIQUE (FeedId, GivingId),
    CONSTRAINT UQ_AccountWithdrawal_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_AccountWithdrawal_Texts CHECK (
        DATALENGTH(RequestId) > 0 AND DATALENGTH(Reason) > 0 AND DATALENGTH(WithdrawnBy) > 0)
);

CREATE TABLE channels.AcceptedBusinessDate
(
    BusinessDate date NOT NULL,
    AcceptedAt datetimeoffset NOT NULL,
    ConfirmedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_AcceptedBusinessDate PRIMARY KEY (BusinessDate),
    CONSTRAINT CK_AcceptedBusinessDate_ConfirmedBy CHECK (ConfirmedBy IS NULL OR DATALENGTH(ConfirmedBy) > 0)
);

CREATE TABLE channels.BusinessDateJump
(
    JumpId int IDENTITY(1,1) NOT NULL,
    FromDate date NOT NULL,
    ToDate date NOT NULL,
    SeenAt datetimeoffset NOT NULL,
    EndedAt datetimeoffset NULL,
    CONSTRAINT PK_BusinessDateJump PRIMARY KEY (JumpId),
    CONSTRAINT CK_BusinessDateJump_Dates CHECK (ToDate > FromDate)
);

CREATE UNIQUE INDEX IX_BusinessDateJump_Open
    ON channels.BusinessDateJump (EndedAt)
    WHERE EndedAt IS NULL;
GO

ALTER TABLE channels.Feed ADD CONSTRAINT FK_Feed_Replaces FOREIGN KEY (AccountNumber, Replaces)
    REFERENCES channels.FeedWithdrawal (AccountNumber, FeedId);

ALTER TABLE channels.CorporateCustomerAccount ADD CONSTRAINT FK_CorporateCustomerAccount_Follows
    FOREIGN KEY (FeedId, Follows) REFERENCES channels.AccountWithdrawal (FeedId, GivingId);

DENY UPDATE, DELETE ON channels.FeedWithdrawal TO channels_module;
DENY UPDATE, DELETE ON channels.AccountWithdrawal TO channels_module;
DENY UPDATE, DELETE ON channels.AcceptedBusinessDate TO channels_module;
DENY DELETE ON channels.BusinessDateJump TO channels_module;
```

The script needs one `GO` line: the two foreign keys at its end name `Replaces` and `Follows`, which the same script adds, and SQL Server reads a batch before it runs any of it.

No key says that a feed which is withdrawn had no check that agreed: `LastAgreedCheckAt` is written after the feed is started, and a check constraint does not see another table. The use case keeps it, under the lock of CH2 R31, and the tests assert it. No key ties `ConfirmedBy` to a jump.

A model that reads "the live feed of an account" reads the feeds of the account that have no row in `channels.FeedWithdrawal`. The keys leave at most one.

## Routes and wire shapes

### The outward contract

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. Version `0.8.0` adds no route and no shape. A rejection for a closed account:

```json
{
  "paymentId": "5b1f0c7ae2d94836b0a4c9e17d3f628a",
  "answer": "rejected",
  "rejectionReason": "AC04"
}
```

The reasons of a rejection, from CH10 on:

| Code | ISO's name | The port's reason | A payment instruction | A return instruction |
|---|---|---|---|---|
| `AM04` | `InsufficientFunds` | `insufficientFunds` | Yes | Yes |
| `AC04` | `ClosedAccountNumber` | `accountClosed` | Yes | Yes |
| `AC06` | `BlockedAccount` | `accountBlocked` | Yes | Yes |
| `AC01` | `IncorrectAccountNumber` | `unknownAccount` | Yes | Yes |
| `AM03` | `NotAllowedCurrency` | `currencyDiffers` | Yes | Yes |
| `AG09` | `PaymentNotReceived` | None: the bank gives it with no backend asked | No | Yes |
| `FF12` | See CH6 | None | No | Yes |

### What the adapter reads of Fineract's answers

These are Fineract's codes, not the bank's. The first two rows were seen on 2026-12-23. The others are what R8 has a behaviour check see, and are corrected with it.

The look and the account (R7), beside what CH4 R36 and R37 have:

| Fineract answers | The adapter |
|---|---|
| To the look: `error.msg.resource.not.found`, with the entry `error.msg.saving.account.id.invalid` | Refused, `unknownAccount`. |
| To the read of the account: `error.msg.resource.not.found` | Refused, `unknownAccount`. |
| An account whose `currency.code` is not the amount's | Refused, `currencyDiffers`. No write is sent. |

The answer of a write (R7), beside the rows of CH4's table:

| Fineract refuses the write with the entry | The adapter |
|---|---|
| `error.msg.savingsaccount.transaction.account.is.not.active` | Looks once more: found, booked; not found, refused with `accountClosed`; no answer to the look, try again later. |
| `error.msg.saving.account.blocked.transaction.not.allowed` | The same, with `accountBlocked`. |
| `error.msg.savings.account.debit.transaction.not.allowed`, to a withdrawal | The same, with `accountBlocked`. |
| `error.msg.savings.account.credit.transaction.not.allowed`, to a deposit | The same, with `accountBlocked`. |
| `error.msg.saving.account.id.invalid` | The account went between the read and the write. Refused, `unknownAccount`. |

### The health check

`channels:feeds` while the bank is held, in a host with no backend:

```json
{ "name": "channels:feeds", "status": "degraded", "feeds": "6", "stopped": "0", "unchecked": "0", "oldestCheckedDateTime": "2026-12-23T01:02:03Z", "heldBusinessDate": "2027-01-01" }
```

`feeds`, `stopped` and `unchecked` count live feeds. `heldBusinessDate` is left out when no jump is open.

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes". With "try again later" from the store (CH2 R9), each of the eight answers `503`, `unavailable`. An instant is written as ADR 0006 point 54 writes one, an amount as point 55 writes money, and a field that has no value is left out.

**Reading the feeds.**

```
GET /operator/channels/feeds
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "acceptedBusinessDate": "2026-12-06",
  "heldBusinessDate": "2027-01-01",
  "heldSinceDateTime": "2026-12-23T03:00:00Z",
  "feeds": [
    {
      "feedId": 1,
      "accountNumber": "99-0001-0000002-000",
      "currency": "NZD",
      "startedBy": "local",
      "startedDateTime": "2026-12-23T01:00:00Z",
      "lastSequenceNumber": 67,
      "servingLimit": 67,
      "lastStatementBalance": { "amount": "390609.25", "currency": "NZD" },
      "checkedDateTime": "2026-12-23T02:59:00Z",
      "nextStatementDate": "2026-12-06",
      "givenTo": "local",
      "backend": "fineract"
    },
    {
      "feedId": 2,
      "accountNumber": "99-0001-0000002-001",
      "currency": "NZD",
      "startedBy": "local",
      "startedDateTime": "2026-12-23T01:00:05Z",
      "lastSequenceNumber": 0,
      "servingLimit": 0,
      "lastStatementBalance": { "amount": "0.00", "currency": "NZD" },
      "stopped": { "sinceDateTime": "2026-12-23T01:01:00Z", "reason": "itemCurrency", "item": { "backend": "fineract", "id": "J5120" } },
      "withdrawn": { "by": "local", "dateTime": "2026-12-23T01:30:00Z", "reason": "Started in NZD, the account is in USD" }
    },
    {
      "feedId": 7,
      "accountNumber": "99-0001-0000002-001",
      "currency": "USD",
      "startedBy": "local",
      "startedDateTime": "2026-12-23T01:31:00Z",
      "lastSequenceNumber": 58,
      "servingLimit": 58,
      "lastStatementBalance": { "amount": "81250.00", "currency": "USD" },
      "checkedDateTime": "2026-12-23T02:59:00Z",
      "nextStatementDate": "2026-12-06",
      "replaces": 2,
      "backend": "fineract"
    }
  ]
}
```

| Field | Holds |
|---|---|
| `acceptedBusinessDate` | The latest accepted business date. Left out until there is one. |
| `heldBusinessDate`, `heldSinceDateTime` | The date of the open jump, and when it was seen. Both are left out when the bank is not held. |
| `feeds` | Every feed, live and withdrawn, by account number and then by `feedId`. Empty when there is none. |
| `feedId` | The feed's number in the store. It tells two feeds of one account apart, and no request takes it. |
| `lastSequenceNumber`, `servingLimit`, `lastStatementBalance` | As the feed's row has them. |
| `checkedDateTime` | When the feed's check last agreed. Left out for a feed that has had none: such a feed can be withdrawn. |
| `nextStatementDate` | The feed's next statement date (CH8 R11). Left out until it has one. |
| `stopped` | There while the feed is stopped: `sinceDateTime`, `reason`, and `item`, when an item was the reason: the source reference of the item, as `backend` and `id`. |
| `givenTo` | The corporate customer id of the feed's live giving. Left out when it has none. |
| `replaces` | The `feedId` of the feed that this one replaces. |
| `withdrawn` | There for a withdrawn feed: `by`, `dateTime` and `reason`. |
| `backend` | The backend that the feed is in ([CO2](co2-the-change-of-backend.md) R21). Left out until it has one. |
| `carryOvers` | The feed's carry-overs, the first first, each with `from`, `to`, `atSequenceNumber`, `businessDate`, `dateTime` and `by` ([CO2](co2-the-change-of-backend.md) R21). Left out when it has none. |

**Reading the corporate customers.**

```
GET /operator/channels/corporate-customers
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "corporateCustomers": [
    {
      "corporateCustomerId": "local",
      "madeBy": "local",
      "madeDateTime": "2026-12-23T01:00:00Z",
      "accounts": [
        { "accountNumber": "99-0001-0000002-000", "currency": "NZD", "givenBy": "local", "givenDateTime": "2026-12-23T01:00:10Z" }
      ]
    }
  ]
}
```

`corporateCustomers` holds every corporate customer, by its id, and `accounts` its live givings, by account number. Either is empty when there is none.

**Withdrawing a feed.**

```
POST /operator/channels/withdrawn-feeds
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-23-feed-1", "accountNumber": "99-0001-0000002-001", "reason": "Started in NZD, the account is in USD" }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: the request id, in the form of CH5 R8. |
| `accountNumber` | A string that must be there: the account whose live feed is withdrawn, in its one spelling. |
| `reason` | A string that must be there: a text of 1 to 140 characters. |

| The use case answers | The route answers |
|---|---|
| Withdrawn | `200`, `{ "outcome": "withdrawn" }`. A repeat with the same request id and the same content gets the same, also when the account has a new feed by then. |
| No feed | `200`, `{ "outcome": "noFeed" }`. The account has no live feed. |
| Has agreed | `200`, `{ "outcome": "hasAgreed" }`. The feed has agreed with the backend, and is never withdrawn. |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field |

After it, `POST /operator/channels/feeds` (CH2 R62) starts a feed for the account again, in any currency: it answers `started`.

**Ending a corporate customer's use of an account.**

```
POST /operator/channels/corporate-customers/local/withdrawn-accounts
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-23-account-1", "accountNumber": "99-0001-0000002-000", "reason": "Given to the wrong corporate customer" }
```

| Field | Holds |
|---|---|
| `corporateCustomerId`, in the path | The corporate customer whose use ends, in the form of CH3 R7. |
| `requestId`, `accountNumber`, `reason` | As for a feed. |

| The use case answers | The route answers |
|---|---|
| Withdrawn | `200`, `{ "outcome": "withdrawn" }`. A repeat with the same request id and the same content gets the same, also when the account has been given again by then. |
| Not given | `200`, `{ "outcome": "notGiven" }`. The account has no live feed, or its feed is not given to this corporate customer now. |
| Unknown corporate customer | `200`, `{ "outcome": "unknownCorporateCustomer" }` |
| Request id reused | `409`, `requestIdReused` |
| A value outside its form | `400`, `invalidRequest`, with a `detail` that names the field or the parameter |

After it, the route that gives an account (CH3 R12) gives the account again, to this corporate customer or to another: it answers `given`.

**Confirming a business date.**

```
POST /operator/channels/confirmed-business-dates
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "businessDate": "2027-01-01" }
```

| The use case answers | The route answers |
|---|---|
| Confirmed | `200`, `{ "outcome": "confirmed" }` |
| Already accepted | `200`, `{ "outcome": "alreadyAccepted" }`. A repeat gets this. |
| Not held | `200`, `{ "outcome": "notHeld" }`, or `{ "outcome": "notHeld", "heldBusinessDate": "2027-01-02" }` when the bank is held at another date |
| Text that is no date | `400`, `invalidRequest`, with a `detail` that names the field |

**Reading the waiting work.**

```
GET /operator/payments/waiting-work
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "instructions": 1,
  "recalls": 0,
  "clearingBookings": 1,
  "waiting": [
    {
      "kind": "instruction",
      "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37",
      "corporateCustomerId": "local",
      "instructionId": "2026-12-23-pay-7",
      "returnInstruction": false,
      "accountNumber": "99-0001-0000002-000",
      "amount": { "amount": "600.00", "currency": "NZD" },
      "sinceDateTime": "2026-12-23T02:10:00Z",
      "asked": { "times": 14, "lastDateTime": "2026-12-23T02:24:00Z", "lastReason": "POST /savingsaccounts/external-id/99-0001-0000002-000/transactions: no answer within 30 seconds" }
    },
    {
      "kind": "clearingBooking",
      "of": "inwardPayment",
      "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a",
      "windowNumber": 3,
      "accountNumber": "99-0001-0000002-000",
      "amount": { "amount": "250.00", "currency": "NZD" },
      "sinceDateTime": "2026-12-23T02:20:00Z"
    }
  ]
}
```

| Field | Holds |
|---|---|
| `instructions`, `recalls`, `clearingBookings` | How many of each kind wait, whether or not they are in `waiting`. |
| `waiting` | The 100 that have waited longest, the longest first. Empty when nothing waits. |
| `kind` | `instruction`, `recall` or `clearingBooking`. |
| `paymentId` | For an instruction, and for a clearing booking that is the credit of a return. |
| `inwardPaymentId` | For a recall, and for a clearing booking that is the credit of an inward payment. |
| `corporateCustomerId`, `instructionId`, `returnInstruction` | For an instruction. |
| `of`, `windowNumber` | For a clearing booking: `inwardPayment` or `return`, and its window. |
| `amount` | The amount of the booking: for a return instruction and for a recall, that of the inward payment. |
| `sinceDateTime` | Since when it waits (CH7 R30). |
| `asked` | What the backend last said (R16): `times`, `lastDateTime` and `lastReason`. Left out when the port has not yet answered "try again later" for the booking. |

**Reading the refused credits.**

```
GET /operator/payments/refused-credits
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "inwardPayments": 1,
  "returns": 1,
  "heldForCustomers": [ { "amount": "600.00", "currency": "NZD" } ],
  "refused": [
    {
      "of": "return",
      "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37",
      "accountNumber": "99-0001-0000002-000",
      "amount": { "amount": "600.00", "currency": "NZD" },
      "reason": "accountClosed",
      "refusedDateTime": "2026-12-23T02:30:00Z",
      "windowNumber": 4
    },
    {
      "of": "inwardPayment",
      "inwardPaymentId": "1f3b5d7092ac4e6f8b0d2c4e6a8f1b3d",
      "accountNumber": "99-0001-0000002-001",
      "amount": { "amount": "250.00", "currency": "NZD" },
      "reason": "currencyDiffers",
      "refusedDateTime": "2026-12-23T02:20:00Z",
      "windowNumber": 3
    }
  ]
}
```

| Field | Holds |
|---|---|
| `inwardPayments`, `returns` | How many refused credits there are of each kind, whether or not they are in `refused`. |
| `heldForCustomers` | The sum of the refused credits of returns, one amount for each currency, by the currency's code. Empty when there is none. It is the money that the bank holds for its customers (R14). |
| `refused` | The 100 that were refused last, the last first. |
| `reason` | The port's reason, in the words of R5. |

**Reading one inward payment.**

```
GET /operator/payments/inward-payments/7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a
  Authorization: Bearer <the secret of an operator credential>
```

```json
{
  "outcome": "found",
  "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a",
  "accountNumber": "99-0001-0000002-000",
  "amount": { "amount": "250.00", "currency": "NZD" },
  "injectedBy": "local",
  "injectedDateTime": "2026-12-23T02:00:00Z",
  "credit": { "state": "booked", "windowNumber": 3, "sinceDateTime": "2026-12-23T02:20:01Z" },
  "returnDebits": [
    { "by": "returnInstruction", "paymentId": "c07e5a9134bd4f6282d1e9f0a3b56c48", "state": "refused", "reason": "insufficientFunds", "sinceDateTime": "2026-12-23T02:40:00Z" },
    { "by": "recall", "requestedBy": "local", "requestedDateTime": "2026-12-23T02:50:00Z", "state": "booked", "sinceDateTime": "2026-12-23T02:50:01Z" }
  ]
}
```

| Field | Holds |
|---|---|
| `credit` | The clearing booking of the payment's credit: `state`, which is `waiting`, `settling`, `booked` or `refused`; `windowNumber`, from `settling` on; `sinceDateTime`; and `reason`, when it is `refused`. |
| `returnDebits` | Every return debit of the payment, the oldest first. Empty when there is none. `by` is `returnInstruction`, with its `paymentId`, or `recall`, with `requestedBy` and `requestedDateTime`. `state` is `asking`, `booked` or `refused`, and `reason` is there when it is `refused`: for a row that CH6 wrote, `insufficientFunds`. |

The result holds no payer and no reference.

| The use case answers | The route answers |
|---|---|
| The inward payment | `200`, as above |
| Unknown inward payment | `200`, `{ "outcome": "unknownInwardPayment" }` |
| A value in the path that is no id | `400`, `invalidRequest`, with a `detail` that names it |

**The routes that are there** get these answers more:

| Route | The use case answers | The route answers |
|---|---|---|
| Recalling an inward payment (CH6 R30) | Refused, with the reason (R12) | `200`, `{ "outcome": "refused", "reason": "accountClosed" }`. A repeat gets the same. |
| Recalling an inward payment | Not arrived, for a credit that was refused (R14) | `200`, `{ "outcome": "notArrived", "state": "refused" }` |
| Reading a settlement window (CH5 R25) | The window | One field more, `bookingsRefused`, a whole number (R23). |

So an operator who started a feed in the wrong currency puts it right with two requests: the feed withdrawn, and a feed started. An account that was given to the wrong corporate customer takes two as well: the use ended, and the account given. And a bank that is held goes on after one.

### Configuration

What CH10 adds to `bank-worker`:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Channels:Intake:BusinessDateJumpLimit` | `Channels__Intake__BusinessDateJumpLimit` | A whole number of days, from 1 to 366 (R31) | 5 |

### What the first consumer needs, and what meets it

For each need in sections 5 and 8 of [../consumers/mywealth.md](../consumers/mywealth.md) that this item touches. Nothing here is built for that consumer: each row is a rule that holds for every client.

| Need | Met by | Left to its adapter |
|---|---|---|
| A rejected payment has a reason. It knows "invalid account" and "account closed" beside "insufficient funds", and treats any other as "refused" (section 5). | `AC01`, `AC04`, `AC06` and `AM03` (R3). | To map `AC04` to "account closed" and `AC01` to "invalid account". `AC06` and `AM03` are then "refused". In its own simulator both reasons are about the payee. Here each is about the account that pays: the bank checks no payee (CH4 R11). |
| It reads `unavailable` as "the bank is unavailable for a while", and tries again on its next tick (section 6). | An instruction that no repeat could ever end is now rejected, once (R2, R10). | Nothing. |
| An account that the bank does not know is "unknown account", and a person must act (section 6). | A corporate customer whose use of an account was ended gets `unknownAccount` for it (R29). | To tell its people. The bank says no more than that. |

## Test list

Tests are in these projects.

- `Backends.Port.Tests` and `Backends.Fineract.Tests`: the reasons of a refusal, and the adapter against canned responses.
- `FineractStandIn.Tests`: the stand-in, held to the canned responses.
- `Payments.Tests`: the domain code, with no database; instructions, recalls, completion, clearing and the reads, against a test database and the canned booking backend, with a `TimeProvider` that the test controls; and the operator routes, with the table of `Payments` in the operator frame.
- `Channels.Tests`: the domain code; the use cases, intake and the routes of the contract, against a test database and the canned backend of CH2; and the operator routes, with the table of `Channels` in the operator frame.
- `Contract.Tests`: the checks of the contract's files and the check for breaking changes, with no bank; and the contract tests, against the bank under test, once for each backend.
- `SchemaApplicator.Tests`, `Architecture.Tests`, `Hosts.Tests`: the scripts and the models, the references, and what the hosts compose.
- `Tooling.Tests`, under `legacy/`: the behaviour checks of LG6 R70 to R72.

Unless a test says otherwise: "the customer", "the account", "the instruction" and "the inward payment" are those of the test lists of CH4 to CH6; "the four reasons" are `accountClosed`, `accountBlocked`, `unknownAccount` and `currencyDiffers`, and "the four codes" are `AC04`, `AC06`, `AC01` and `AM03`, in that order.

### R1 to R4 The contract's files

In `Contract.Tests`, with no bank:

- Every check of CH1 R1 to R11 runs on the real files and finds nothing.
- The description's section "Payment instructions" lists `AM04` and the four codes, and its section "Return instructions" lists `AG09`, `FF12`, `AM04` and the four codes. Its section "Credentials" has the sentence on `unknownAccount` for an account whose use the bank has ended.
- The example `sendPaymentInstruction/rejectedAccountClosed.response.json` is valid under `PaymentAnswer` in the closed reading, by the test that is there for every example of the folder, and has `rejected` and `AC04`.
- The description has the four operations that `0.7.1` had, and no other. The test names no version.

### R5, R6 The port's types

In `Backends.Port.Tests`:

- A refusal carries each of the five reasons, and two refusals with one reason are equal.
- The reasons have the five names of R5, and no name of a reason holds the text of a backend's name.

### R7 to R9 The adapter, the stand-in and LG6

In `Backends.Fineract.Tests`, against canned responses:

- **An account that Fineract does not have.** With the canned refusal of the look for an unknown account: a debit and a credit are each answered refused, with `unknownAccount`. One request was sent, the look, and no write.
- With a look that finds no transaction and an account read that is refused as not found: refused, `unknownAccount`, and no write.
- **Another currency.** With an account in USD and a booking in NZD: refused, `currencyDiffers`, for a debit and for a credit, and no write.
- **A closed account.** With the canned refusal of R71 to the write, and a second look that finds nothing: refused, `accountClosed`, for a withdrawal and for a deposit. With a second look that finds the transaction: booked. With a second look that gets no answer: try again later.
- **A blocked account.** With each of the three canned refusals of R72: refused, `accountBlocked`. The refusal for blocked debits to a deposit, and that for blocked credits to a withdrawal, which Fineract does not send, are "try again later", with a line at level `Error`.
- **No line for a refusal.** None of the refusals above handed the host a line for the log.
- **What is still "try again later".** A refusal with an entry that the table lacks, and a refusal with no entry: as CH4 R39 says, with one line at level `Error`.
- Every test of CH4's list "R35 to R39, R41" still passes, but the two that asserted "try again later" for an unknown account and for another currency, which now assert the refusal.

In `FineractStandIn.Tests`: the stand-in's answer to a deposit and to a withdrawal on a closed account, on an account blocked in each of the three ways, and to each request of R70 on an account that it does not have, is the canned response of that case, but for the ids and the texts that name them. After each, the account's transactions are as they were. After the block is taken off, the same write is booked.

In `Tooling.Tests`, as behaviour checks (LG6 R1 to R8), each on a check customer and a check account of its own:

- **R70.** The four requests on an external id that no account has: the status, the error code and the entry of the rule.
- **R71.** An account with a deposit under a `CHK-T-` id is closed with `withdrawBalance` true. A deposit and a withdrawal are refused as the rule says, and the account's transactions are as they were. The account is read, with `status.closed` true, and the deposit is read by its external id.
- **R72.** An account with 100.00. `block`: a deposit and a withdrawal are refused. The block is taken off: both are booked. `blockDebit`: a withdrawal is refused, and a deposit is booked. `blockCredit`: a deposit is refused, and a withdrawal is booked. After each command the account read shows it in `subStatus`.

### R10 to R12 A debit that is refused

In `Payments.Tests`, with a canned booking backend that refuses:

- **The codes.** For each of the five reasons, a payment instruction is answered `rejected` with the code of R10, the state is `rejected`, and the same instruction again gets the same answer with the same payment id, with a backend that would now book, which was not asked.
- **The domain table** gives the five codes, and a reason outside the five is a fault.
- **The log.** With `unknownAccount` and with `currencyDiffers`, one entry of level `Error` has the payment id, the account number and the reason. With the other three there is none of that level.
- **A return instruction.** For each of the four reasons: `rejected` with its code, and the return debit is `refused` with that reason. A second return instruction for the same inward payment, under a new instruction id and with a backend that books, is `accepted`.
- **Completion.** An instruction that was left `received`, and that the backend refuses with `accountClosed` when completion asks, is `rejected` with `AC04`, written by completion.
- **A recall.** With `insufficientFunds`: not covered, and the return debit holds `insufficientFunds`. With each of the four reasons: refused, with the reason. The same request again: the same outcome and the same reason, and the backend was not asked. A return debit that the test wrote as `refused` with no reason is told as not covered.
- **After a refused recall,** a return instruction for the inward payment, with a backend that books, is accepted.
- **The counter** of CH6 R28 went up by 1 with the attribute `refused`.

### R13 to R15, R23 A credit that is refused

In `Payments.Tests`, on a fresh database, with an inward payment and a window whose cut-off a tick has made:

- **Refused.** With a backend that refuses the credit with `accountClosed`: after the tick the clearing booking is `refused`, with the reason and the test's system time, and the window is `settled`. The backend was asked once. A second and a third tick ask for nothing.
- **Each reason.** The same for `accountBlocked`, `unknownAccount` and `currencyDiffers`.
- **Not for lack of money.** With a backend that refuses a credit with `insufficientFunds`: the clearing booking stays `settling`, the window stays `settling`, and the log has one entry of level `Error`. The next tick asks again.
- **A batch of two.** One credit is booked and one is refused: the window is settled, and its read gives two bookings, none not booked and one refused.
- **A window does not wait.** A second window, asked for while the first has a credit that gets "try again later", is cut off and settled, as CH5 R17 says. When the backend then refuses the first credit, the first window settles too.
- **Stopped after the refusal** and before it is written: the booking is `settling`. With a backend that books at the next tick, it is `booked`.
- **A return.** A sent instruction comes back, a window takes its credit, and the backend refuses it with `accountClosed`. The clearing booking is `refused`, the instruction is `sent`, and the store holds no `returned`. A second request that the payment comes back is answered already returned.
- **A recall of an inward payment whose credit was refused** is told not arrived, with `refused`, and the store holds no recall.
- **What is known of the booking** (CH5 R22) is as it was, for the refused credit of an inward payment and of a return.
- **The log and the counter.** One entry of level `Error` for each refused credit, with the id, the account number, the reason and the window, and no payer's name, payer's account or reference. `mybank.payments.clearing.bookings.refused` went up by 1 for each, with its two attributes.
- **`payments:waiting`.** With a credit that has been `settling` for longer than the limit, the check is `degraded`. After the credit is refused, it is `healthy`, with `clearingBookings` at `0`.
- **JPY and KWD.** A refused credit of `1050` JPY and one of `1.234` KWD are read with those amounts (R21).

### R16 What the backend last said

In `Payments.Tests`, with a canned booking backend that says "try again later" with a text of the test's:

- A request for an instruction: `payments.BookingWait` has one row for the debit's booking reference, with `Times` 1, the test's system time and the text. The request then gave "try again later". Two ticks of completion later: `Times` 3, and the later time.
- The same for a recall, by a request and by completion, and for a credit of clearing, by a tick.
- A text of 500 code points is kept as its first 400. One whose 400th code point is a pair of surrogates keeps the pair whole: 401 code units.
- After the backend books, the row is as it was. With a backend that books at once, there is no row.
- A row that cannot be written, because the test holds a lock on the table past the time limit of a command, leaves the answer "try again later", and the log has one entry of level `Warning`.

### R17 to R22 The reads

In `Channels.Tests`, against a test database:

- **The feeds.** With no feed: an empty list. With a feed that has agreed, one that is stopped at an item, one that is given, and one that was withdrawn and replaced: each as R18 says, by account number and then by number. The stopped feed has the reason and the item's source reference. The feed that replaces has the number of the withdrawn one.
- **The business dates.** With no accepted business date, the read has none. With three, it has the latest. With an open jump, it has the held date and the time at which the jump was seen. After the jump has ended, it has neither.
- **The corporate customers.** With none: an empty list. With two, of which one has two accounts, one ended giving and one giving of a withdrawn feed: the first has no account, and the second has the two.
- **A read changes nothing.** The test compares every row of the `channels` module schema before and after each read.

In `Payments.Tests`:

- **The waiting work.** With nothing: three zeros and an empty list. With a payment instruction and a return instruction that are `received`, a recall whose return debit is `asking`, a clearing booking that is `settling` for an inward payment and one for a return, and one that is `waiting`: the counts are 2, 1 and 2, the list has five items, the longest first, each with the fields of its kind, and the `waiting` clearing booking is not there. An item has `asked` exactly when its booking has a row of R16.
- **A hundred.** With 120 instructions that wait: `instructions` is 120, and the list has the 100 that have waited longest.
- **The refused credits.** With none: two zeros and two empty lists. With two refused credits of returns in NZD, one in USD and one refused credit of an inward payment: the counts are 1 and 3, `heldForCustomers` has the sum in NZD and the amount in USD, and the list is by the time of the refusal, the last first.
- **One inward payment.** For an id that no inward payment has: unknown inward payment. For one whose credit is `waiting`, `settling`, `booked` and `refused`: each state, with the window and the reason where R22 says. For one with a return debit that was refused for lack of money, by a return instruction, and one that a recall booked: both, the oldest first, each with what asked for it.
- **No read holds** a booking reference, a payer's name, a payer's account, a payee or a reference.

### R24 to R27 Withdrawing a feed, and the feed that replaces it

In `Channels.Tests`, against a test database:

- **Withdrawn.** For a feed that was started in USD for an account that the canned backend has in NZD, after a run has stopped it: the store holds one withdrawal, with the request id, the reason, the operator's name and the test's system time, and the feed's row is as it was. The answer is withdrawn.
- **The same again** is answered withdrawn, and the store holds one withdrawal. The same request id with another reason, and with another account number: "request id reused".
- **No feed.** For an account with no feed, and for one whose only feed is withdrawn.
- **Has agreed.** For a feed whose check has agreed, with entries and with none. The store holds no withdrawal.
- **A no uses up nothing.** The request id of a request that was answered no feed withdraws a feed that is started afterwards.
- **The form.** A reason that is empty, has 141 characters, or holds a line break; an account number outside its one spelling; and a request id of 36 characters: each is refused before anything is read.
- **Started again.** After the withdrawal, starting a feed for the account in NZD answers started. The new feed replaces the withdrawn one, has no entry and no position, and its first run takes the account's activity in from its first movement. Starting it once more answers already started, and in USD, currency differs.
- **The bookings of the withdrawn feed.** A feed takes in a movement that carries a booking reference, and its balance differs from the backend's. It is withdrawn, the backend is put right, and a feed is started again. Its first run takes the same movement in, with what the payments module knows of the booking and with a new entry id, and agrees. A second movement of that feed with the same reference is still `itemBookingTwice`.
- **A repeat after the new feed.** The first request of the withdrawal, sent again, is answered withdrawn, and the new feed is live.
- **Against intake.** While the test holds the update lock on the feed's row, a withdrawal waits. A run whose page transaction comes after the withdrawal writes no entry, no check and no stop, and ends. With twenty withdrawals and twenty runs at once, on a feed that would agree: either the feed has agreed and every withdrawal is answered has agreed, or it is withdrawn and has no check that agreed.
- **Intake passes it over.** A tick starts no run for a withdrawn feed: the canned backend was asked for no activity of it after the withdrawal, and its two gauges have no value after the next tick.
- **The health check.** With one feed, stopped: `feeds` 1, `stopped` 1, `degraded`. After its withdrawal: `feeds` 0, `stopped` 0, `healthy`. After a feed that replaces it has agreed: `feeds` 1.
- **The routes of the contract.** With the withdrawn feed given to the caller: the feed route, the statement route, the payment route and the return route each answer `404`, `unknownAccount`. After the feed that replaces it is given to the caller: a pull from the start gets its entries, and a pull with a cursor of the withdrawn feed gets `unknownCursor`.
- **Giving.** An account whose only feed is withdrawn cannot be given: no feed.

### R28, R29 Ending a corporate customer's use of an account

In `Channels.Tests`, against a test database, with a feed that is given to `first`:

- **Withdrawn.** The store holds one end, of that giving, with the request id, the reason, the operator's name and the test's system time, and the row of the giving is as it was.
- **The same again** is answered withdrawn. The same request id with another reason: "request id reused".
- **Not given.** For an account with no feed; for a feed that is given to nobody; for one that is given to `second`; and a second request, under another request id, for the giving that has ended.
- **Unknown corporate customer.** For an id that no corporate customer has.
- **Given again.** After the end, giving the account to `second` answers given, and the new giving follows the one that ended. Giving it to `first` then answers given to another. After the use of `second` has ended too, giving it to `first` answers given.
- **A repeat after the new giving.** The first request of the end, sent again, is answered withdrawn, and the giving to `second` is live.
- **What the caller gets.** Before the end, `first` pulls a page and holds its cursor, and is answered `accepted` for an instruction. After it: the feed route with that cursor, the statement route for a date that has ended, the payment route with the same instruction, and the return route each answer `404`, `unknownAccount`, with the body that `second`'s account gets. The store of the payments module holds nothing new.
- **Given back.** After the account is given to `first` again: the pull with the cursor gets the entries after it, the statement is the same document, byte for byte, and the same instruction gets the same answer with the same payment id.
- **The next one.** `second`, given the account, pulls from the start and gets every entry of the feed, with the entry ids that `first` got.
- **Twenty at once.** Twenty requests that give the account, ten to `first` and ten to `second`, after an end: one is answered given, and the store holds one live giving.

### R31 to R34 A business date that jumps

In `Channels.Tests`, for the domain code:

- With no accepted date: taken. With `2026-12-06` accepted and a limit of 5: `2026-12-06`, `2026-12-07` and `2026-12-11` are taken, and `2026-12-12` is a jump from `2026-12-06`. With `2026-12-06` and `2027-01-01` accepted: `2026-12-09` is taken, from `2026-12-06`; `2026-11-01` is taken, with nothing to come from; and `2027-01-07` is a jump from `2027-01-01`. With a limit of 1, the day after next is a jump.

Against a test database, with the canned backend of CH2 and a `TimeProvider` that the test controls:

- **The first date.** A tick with `2026-12-06` writes one accepted business date, with no operator, and its runs end dates as CH8's tests say.
- **A day at a time.** Ticks with `2026-12-07` and `2026-12-08` write one row each. A second tick with the same date writes none.
- **A jump.** After `2026-12-08`, a tick with `2027-01-01`: no accepted date is written; one jump is written, from `2026-12-08` to `2027-01-01`; no feed has a new statement day, and no feed's next statement date has moved; an entry that the canned backend gave in that tick is in the store, and is served; the check of the tick has no business date; the log has one entry of level `Error`; and the counter went up by 1. A second tick with `2027-01-01` writes nothing more, and logs one entry of level `Warning`.
- **Another jump.** A tick with `2027-02-01` ends the open jump and writes a second, and the counter is 2.
- **Back within the limit.** A tick with `2026-12-09` writes the accepted date, ends the jump, ends the dates before `2026-12-09` for each feed, and logs one entry of level `Information`.
- **Confirmed.** While the bank is held at `2027-01-01`, the use case with that date and the operator `local` answers confirmed: the store holds the accepted date with `local`, and the jump has ended. The next tick with `2027-01-01` writes a statement day for every date from each feed's next statement date to `2026-12-31`, as CH8 R14 says. The same request again: already accepted.
- **Not held.** With no open jump, for a date that is not accepted; and while the bank is held at `2027-01-01`, for `2027-01-10`, which also gives the held date. Neither writes anything.
- **A date that was accepted by itself** is answered already accepted.
- **The form.** `2027-1-1`, `2027-02-30` and an empty text are refused before anything is read.
- **No date.** A tick whose port gave no date writes nothing, and ends no jump.
- **Two ticks at once.** While the test holds the lock of R32, a tick gives its runs no date and writes nothing. With two ticks at once for `2026-12-07`, the store holds one row for it.
- **A database from before the script.** With feeds that have statement days up to `2026-12-05` and no accepted date: a tick with `2026-12-20` takes it, and ends the dates before it.
- **The health check.** With an open jump: `degraded`, with `heldBusinessDate`. With none: no such field, and the status that the feeds give.
- **The setting.** `0`, `367` and `five` are each a problem that names `Channels__Intake__BusinessDateJumpLimit`.

### R35 to R38 The check for breaking changes

In `Contract.Tests`, with no bank:

- **The real files.** The landed description is one valid OpenAPI document, and its version is the one under "Landed". The check, run on the real pair, has no finding.
- **The layout.** The check of CH1 R1 takes `openapi.landed.yaml` in `v1/`, and still refuses any other file there.
- **Each finding** (R38). For each row of the table "What the check finds": two made-up descriptions that differ in that one thing give one finding, which names the place. Among them: an operation gone; another `operationId`; a parameter gone; a new parameter that must be there; a status gone; a field of a request gone; a new field that a request must have; a `maxLength` of a request lowered from 35 to 34; a `pattern` of a request changed; a field of a response gone; a field of a response no longer in `required`; a `maxLength` of a response raised from 35 to 36; a new value of an `enum` of a response; a value gone from an `x-extensible-enum`; an error kind gone; an error kind with another status; and another security scheme.
- **Through a `$ref`.** A `maxLength` lowered in a schema that a request body reaches through two references is found once, at the schema.
- **Both sides.** A schema that a request and a response both reach is held to both: a `maxLength` raised and one lowered are each a finding.
- **No finding** for each compatible change of R38's list.
- **When it fails.** With made-up files whose landed version is `0.9.0`, a finding is written to the output and the test of the check passes. With `1.0.0` and `1.1.0`, the same finding fails it. A described version below the landed one fails at both. Two descriptions that differ in a `maxLength` under one version fail at both, and two that differ in a `description` alone do not.

What the check finds (R36). "A request" is every parameter and every schema that a request body reaches. "A response" is every schema that a response body reaches. Each is read with every `$ref` followed.

| Where | A finding |
|---|---|
| Operations | A path and method of the landed description that the description lacks. The same path and method with another `operationId`. |
| An operation that both have | A parameter gone, by its name and where it is. A parameter that is new and must be there, or that may no longer be left out. A request body that must now be there. A media type of a request body or of a response gone. A status of `responses` gone, `default` among them. A header of a response gone. |
| A request | A field gone. A field that is new in `required`. Another `type`. A `maxLength`, `maxItems` or `maximum` that is lower, or new. A `minLength`, `minItems` or `minimum` that is higher, or new. A `pattern` that is another, or new. A value gone from an `enum`. An `enum` or a `const` that is new, or another `const`. `additionalProperties: false` where it was not. |
| A response | A field gone. A field gone from `required`. Another `type`. A `maxLength`, `maxItems` or `maximum` that is higher, or gone. A `minLength`, `minItems` or `minimum` that is lower, or gone. A `pattern` that is another, or gone. A new value of an `enum`, an `enum` gone, or another `const`. A value gone from an `x-extensible-enum`, or an `x-extensible-enum` where there was an `enum`. |
| Error kinds | A kind gone from `x-error-kinds`. A status gone from a kind, or another first status. |
| Credentials | Another `securitySchemes`, or another `security`, but for their descriptions. |

No finding: a new operation, parameter that may be left out, field of a request that is not in `required`, field of a response, value of an `x-extensible-enum`, error kind or status of an error kind; a limit of a request made wider; a promise of a response made stronger; and any `description`, `summary`, `x-origin`, `x-iso20022`, `x-iso20022-message` or `x-iso20022-elements`.

### R39, R40 The operator routes

In `Channels.Tests` and `Payments.Tests`, with the module's table in the operator frame and a test database:

- Each of the five `GET` routes answers `200` with the body of "Routes and wire shapes", for a store that the test filled, and with its empty form for an empty store. A `POST` to its path that the table lacks answers `405`, `unknownRoute`, with `Allow`.
- `GET /operator/payments/inward-payments/{id}` answers `unknownInwardPayment` for an id that none has, and `400`, `invalidRequest`, for `a_b`.
- `POST /operator/channels/withdrawn-feeds` answers `withdrawn`, `noFeed` and `hasAgreed`; `409`, `requestIdReused`, with no `detail`; and `400` without `reason`, with a field `currency`, and with a `reason` of 141 characters. `WithdrawnBy` is the name of the credential.
- `POST /operator/channels/corporate-customers/{id}/withdrawn-accounts` answers `withdrawn`, `notGiven` and `unknownCorporateCustomer`; `409`; and `400` for `Local` in the path.
- `POST /operator/channels/confirmed-business-dates` answers `confirmed`, `alreadyAccepted`, and `notHeld` with and without `heldBusinessDate`; and `400` for `2027-1-1`.
- `POST /operator/payments/recalls` answers `refused` with the `reason`, and `notArrived` with `refused`. `GET /operator/payments/settlement-windows/{n}` has `bookingsRefused`.
- With no good credential each answers `401`, and nothing is written.
- No response of this list holds the text of a booking reference or a secret.
- The test of the tables (CH2 R61) passes: each route is under its module's path, and has its row in `docs/operator-routes.md`.

In `Hosts.Tests`: at the contract's address each of the eight paths answers `404` with no body.

### R41 to R43 The scripts

In `SchemaApplicator.Tests`, by the tests that are there: both scripts keep SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the models of `Payments` and of `Channels` agree with the database (CH2 R13). One test more: on a database that the scripts `0001` to `0010` built and that holds two givings, the script of R42 gives them two numbers and leaves both with no `Follows`.

In `Payments.Tests`, as `mybank_payments`:

- A clearing booking goes from `settling` to `refused` with each of the four reasons. The database refuses: `refused` with no reason; `refused` with `insufficientFunds`; `refused` with no window; `booked` with a reason; and a state `ended`.
- A return debit is `refused` with each of the five reasons, and with none. The database refuses a reason on a row that is `asking`, and a reason that is none of the five.
- A row of `payments.BookingWait` is inserted and updated. A `DELETE` of it is refused with SQL Server's error 229. The database refuses `Times` 0, an empty text, and a booking reference that no booking has.

In `Channels.Tests`, as `mybank_channels`:

- The database refuses: a second feed of an account that replaces none; a feed that replaces a feed which is not withdrawn; a feed that replaces a withdrawn feed of another account; a second feed that replaces one feed; a withdrawal with another account number than its feed's; a second withdrawal of one feed; and a second withdrawal under one request id.
- The same seven for a giving, its feed and its end.
- An `UPDATE` and a `DELETE` of a withdrawal, of the end of a giving and of an accepted business date are each refused with error 229, and so is a `DELETE` of a jump. An `UPDATE` of a jump's `EndedAt` succeeds.
- Two feeds, each with an entry that carries one booking reference: taken. A second entry of one feed with that reference is refused.
- The database refuses a second jump that has not ended, a jump whose `ToDate` is not after its `FromDate`, and a second accepted business date for one date.
- A feed, a giving, an entry, a check and a statement day, written as CH2, CH3 and CH8 write them, are still taken.

### R44, R45 The hosts

In `Hosts.Tests`, with a stand-in as Fineract:

- **A closed account, end to end.** With a corporate customer, a feed and the account given: the stand-in closes the account. A payment instruction sent to `bank-api` is answered `rejected`, `AC04`. Sent again: the same. The stand-in holds no withdrawal for it.
- **A refused credit, end to end.** An inward payment for the closed account, and a window: within a few ticks the window is `settled`, with one booking refused, `GET /operator/payments/refused-credits` names the inward payment with `accountClosed`, and `/health` of both hosts has `payments:waiting` `healthy`.
- **Waiting work, end to end.** The stand-in gives no response. An instruction answers `503`. `GET /operator/payments/waiting-work` has it, with `asked`.
- **A jump, end to end.** The stand-in's business date is moved on by 30 days. Within a few ticks `/health` of both hosts has `channels:feeds` `degraded`, with `heldBusinessDate`, and the statement route answers `statementNotReady` for the date that the stand-in had before. `POST /operator/channels/confirmed-business-dates` with that date answers `confirmed`. Within a few ticks the statement route gives a document, and `/health` is as before.
- **No backend.** `bank-api` with no `Backend__Name` answers each of the eight routes as with one.
- **The setting.** `bank-worker` with `Channels__Intake__BusinessDateJumpLimit` `0` exits with `2`, and names the variable.

### R2 to R4, R29, R47 What a client sees

In `Contract.Tests`, against the bank under test. Each test makes its accounts in the test backend with a credit of 1,000.00, starts their feeds and gives them to `first` through the operator routes, and sends and pulls with the reference consumer.

- **`AC04`.** The test backend closes the account, after the reference consumer has pulled its feed. A payment instruction is answered `rejected` with `AC04` and a payment id. The same bytes a second time, and a tenth: the same answer. The count of CH4 R52 does not move, and no entry ever carries the instruction id.
- **`AC06`, and for good.** The test backend blocks the account. An instruction is answered `rejected` with `AC06`. The block is taken off. The same instruction is still `rejected` with `AC06`. A new instruction id with the same content is `accepted`, and its debit entry comes.
- **`AC01`.** A feed is started and given for an account that the test backend does not have. An instruction for it is answered `rejected` with `AC01`. The feed route answers `feedStopped`.
- **`AM03`.** A feed is started in NZD and given, for an account that the test backend has in USD. An instruction in NZD is answered `rejected` with `AM03`.
- **A return instruction.** After an inward payment has arrived, the account is blocked. A return instruction for its credit entry is answered `rejected` with `AC06`. The block is taken off. A second return instruction, with a new instruction id, is `accepted`, and the debit entry comes with `MS02`.
- **An inward payment that is refused never shows.** An inward payment is injected for an account that is then closed, and a window is asked for. The window is read until it is `settled`. No entry comes for the payment: the test pulls to an empty page after a later entry of another account's feed has come.
- **The feed of a closed account is still served.** After the account is closed, a pull at the end of its feed gets an empty page, and no error.
- **Put right, as a client sees it.** The account of `AM03` above: the operator withdraws the feed, starts one in USD, and gives it to `first`. A pull from the start gets the account's entries in USD, and an instruction in USD is `accepted`.
- **`unknownAccount` after the end of a use.** The operator ends the use of `first`. The feed route with the cursor that `first` holds, the statement route, a new instruction, and an instruction that was accepted before and is sent again: each `404`, `unknownAccount`, and the bodies differ from that of an account of `second` in nothing but the `traceId`.
- **Given back.** The operator gives the account to `first` again. The reference consumer goes on from its cursor, and the earlier instruction gets its answer, with the same payment id.
- **Given to another.** On an account for which `first` sent no instruction: after the end, the account is given to `second`. A second reference consumer, with the credential of `second`, pulls from the start and gets the entries that the first got, id for id.
- **Every answer is checked.** Each `200` is valid under its schema in the closed reading, and every response of the contract carried `MyBank-Contract-Version` with the landed version.
- **No backend's word.** No response of the contract in this list holds the name of a backend, a reason of the port, or the text of a booking reference.

### R30, R46, R48 to R50

No automated test of their own. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The four `curl` requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, give it the account, and issue a credential for it.
2. A feed is started for `99-0001-0000002-001` in `NZD`, which is wrong: the account is in USD. Within a minute `GET /operator/channels/feeds` shows it stopped, with `itemCurrency` and no `checkedDateTime`, and `/health` has `channels:feeds` `degraded`.
3. The request of "Withdrawing a feed" answers `withdrawn`. `/health` is `healthy` again. A feed is started for the account in `USD`, and answers `started`. Within a minute the read shows three feeds: the withdrawn one, and two that have agreed.
4. The account `99-0001-0000002-001` is given to `local`, its use is ended by the request of "Ending a corporate customer's use of an account", and a pull of its feed with the credential answers `404`, `unknownAccount`. `GET /operator/channels/corporate-customers` shows `local` with one account. The account is given again, and the pull answers `200`.
5. An inward payment of 250.00 NZD is injected for `99-0001-0000002-001`, and a window is asked for. The window is read until it is `settled`, with `bookingsRefused` 1. `GET /operator/payments/refused-credits` names the inward payment, with `currencyDiffers`. The log of `bank-worker` has one entry of level `Error` for it. No entry comes.
6. `stop`, by the legacy tooling. A payment instruction for `99-0001-0000002-000` answers `503`, `unavailable`. `GET /operator/payments/waiting-work` shows it, with `asked`, and in `lastReason` the path that Fineract did not answer. `start`. Within two minutes the read shows nothing, and the instruction sent again answers `accepted`.
7. `advance`, by the legacy tooling, once. Within a minute `GET /operator/channels/feeds` has the new `acceptedBusinessDate`, and the statement of the date that ended is served.
8. The bank is stopped. `advance`, six times. The bank is started without `--reset`. Within a minute `/health` has `channels:feeds` `degraded`, with `heldBusinessDate` six days on, and the log of `bank-worker` has one entry of level `Error`. The feed is pulled as ever. The statement of the day before answers `503`, `statementNotReady`.
9. The request of "Confirming a business date" with another date answers `notHeld`, with the held date. With the held date it answers `confirmed`. Within a minute `/health` is `healthy`, and the six statements are served.
10. The behaviour checks of LG6 R70 to R72 were run in step 1 of the build, against a baseline, which was then put back.
11. `git status` shows no new file, and no file of the repository holds a secret.
12. The legacy bank is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41).

A closed and a blocked account are not shown by hand against the legacy bank: none of its six corporate accounts is closed, and closing one is the legacy tooling's to do, which it does for no corporate account. The behaviour checks, the stand-in and the contract tests show them.

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. Only step 1 changes anything under `legacy/`.

1. **What LG6 gains** (R8). In a change under `legacy/`, and in LG6: the rules R70 to R72, each with its behaviour check, written test-first against a baseline. The canned responses of R9 are taken by hand from the legacy bank that the checks ran against, which is then put back as `legacy/README.md` says. If a check sees anything else than R8 says, R7 and its two tables are corrected here, and the user is told.
2. **The tables of a refusal, and their rights** (R41). The red commit has the script with a check that asks no reason of a `refused` clearing booking and without its `DENY` line, the model, and the tests of the database, which fail because a `refused` clearing booking with no reason is taken and a delete of a row of `payments.BookingWait` succeeds. The green commit adds them.
3. **The tables of a withdrawal and of a business date, and their rights** (R42, R43). The red commit has the script without its `DENY` lines, without the two foreign keys after `GO`, without the index of the open jump and with the index over the booking reference as CH4 has it, the model, and the tests of the database. The green commit adds them. No use case changes here: until step 10 no feed is withdrawn, and the key over an account number and no feed replaced keeps an account to one feed.
4. **The reasons of a refusal, and their codes** (R5, R6, R10, R46). The port's type, the canned booking backend, the table of codes, and an instruction that is rejected with each. CH4 R5, R21 and R32 change here. Red, then green.
5. **A return debit and a recall that are refused** (R11, R12). CH6 R14, R16, R23 to R25 and R28 change here. Red, then green.
6. **The Fineract adapter tells the refusals** (R7, R9). The adapter, the stand-in, its library and the test backend. CH4 R36, R37 and R39 change here. Red, then green.
7. **A credit that is refused ends** (R13 to R15, R23). CH5 R13, R16, R18, R21 and R23 change here. Red, then green.
8. **What the backend last said** (R16). Red, then green.
9. **The reads of `Payments`, and their routes** (R17, R20 to R22, R40, R44 and R45 for `bank-api`). `docs/operator-routes.md` gets three rows. Red, then green.
10. **Withdrawing a feed, and the feed that replaces it** (R24 to R27, and R39 for its route). CH2 R27, R28, R32 and R47, CH3 R10 and R17, CH4 R45, and CH7 R28 and R29 change here. Red, then green.
11. **Ending a corporate customer's use of an account** (R28, R29, and R39 for its route). CH3 R8 and R10 change here. Red, then green.
12. **A business date that jumps** (R31 to R34, R39 for its route, and R44 and R45 for `bank-worker`). CH8 R12 and R17, CH2 R32, R46 and R47, and CH7 R28 change here. Red, then green.
13. **The reads of `Channels`, and their routes** (R17 to R19, R39). Red, then green.
14. **The landed description, and the check for breaking changes** (R35 to R38). The red commit has `openapi.landed.yaml` as the description of `0.7.1`, the check of the layout that takes it, and a check that finds nothing, with the tests of R38, which fail on the missing findings. The green commit writes the check. CH1 R1 changes here.
15. **The contract's files, and what a client sees** (R1 to R4, R29, R47, and the contract tests). No red: every rule that these tests hold was built in steps 4 to 13, and no production code changes but the landed version. Each contract test is shown to assert, by one expected value changed and not committed. One commit adds the tests. The next moves the landed version to `0.8.0`, in `Channels`, in `docs/contracts/README.md` and in `openapi.landed.yaml` (CH1 R16; R35), and is the commit after which the description and the code agree (CH1 R28).
16. **Wiring: how to work** (R48 to R50). The root `README.md`, and the twelve steps shown by hand.

Packages used: none that the projects do not have. The check of R36 reads the two descriptions with `Microsoft.OpenApi.YamlReader`, which `Contract.Tests` has (CH1 R26).

CH10 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.8.0`, the changelog, the example, and "Described". "Landed" stays `0.7.1`. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Withdrawn feed", "Refused credit", "Accepted business date", "Jump of the business date" and "Landed description". |
| Step 4 to step 12 | [../glossary.md](../glossary.md) | Changed rows, each in the commit that makes it true: "Rejection reason", "Recall" and "Return debit" (steps 4 and 5); "Clearing booking" and "Waiting work" (step 7); "Statement feed", "Stopped feed" and "Corporate customer" (steps 10 and 11); "Statement day" and "Alert" (step 12). |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | The tracking table, and "Current work": the spec is a draft. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 17: the channel store records which of the backend's business dates the bank took as right, and still keeps none of its own. Point 35: what a refusal can say, for a debit and for a credit, and that it is for good only above the port. |
| When this spec is accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Points 2 and 9: a feed that never agreed can be withdrawn and replaced, and a corporate customer's use of an account can be ended, each by a new record. Points 27 to 30: no date ends while the bank is held at a jump, and entries are served all the same. Points 48 and 50: a rejection for each refusal of the port; a clearing booking that ends refused; what the backend last said. |
| When this spec is accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 10: the folder keeps one copy, the landed description. Point 49: four more codes of a rejection. "What is left open": the check for breaking changes, as built. |
| When this spec is accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Points 3 and 37, as first used: what was done wrongly is put right by a new record, and a clearing booking that was recorded is not taken back but ends. Point 31: a withdrawal names a state that may come again, so it has a request id. |
| When this spec is accepted | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the row on the five reasons names the four codes of R3, and that each is about the paying account. |
| When this spec is accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | Section 7, rows 8, 12 and 30, section 9 and the tracking table. "Current work". |
| Step 1 | [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md), `legacy/README.md` | R70 to R72, their checks in the test list, and R1's range of rules. |
| Step 2, step 3 | [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md), [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch3-the-statement-feed.md](ch3-the-statement-feed.md), [ch4-payment-instructions.md](ch4-payment-instructions.md) | The tables `payments.ClearingBooking`, `payments.ReturnDebit`, `channels.Feed`, `channels.CorporateCustomerAccount` and `channels.StatementEntry`, as R41 and R42 change them. |
| Step 4 to step 6 | [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch6-return-of-an-inward-payment-and-recalls.md](ch6-return-of-an-inward-payment-and-recalls.md) | CH4 R5, R21, R32, R33, R36, R37 and R39, the table "The answer of a write", and "What these rules do not see". CH6 R4, R14, R16, R23 to R25 and R28, and the answers of the route of a recall. |
| Step 7, step 8 | [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch7-credentials-and-what-the-bank-reports.md](ch7-credentials-and-what-the-bank-reports.md) | CH5 R13, R16 to R18, R21 and R23, the read of a window, and "What these rules do not see". CH7 R30 and R33: a refused credit is not waiting work, and waiting work now ends by a refusal. |
| Step 9 to step 13 | [../operator-routes.md](../operator-routes.md) | The eight routes, each with its `curl` request, in the commit that adds it. |
| Step 10, step 11 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch3-the-statement-feed.md](ch3-the-statement-feed.md), [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch7-credentials-and-what-the-bank-reports.md](ch7-credentials-and-what-the-bank-reports.md) | CH2 R27, R28, R32 and R47, and "What these rules do not see". CH3 R8, R10 and R17, and "What these rules do not see". CH4 R45. CH7 R28 and R29. |
| Step 12 | [ch8-the-end-of-day-statement-as-camt-053.md](ch8-the-end-of-day-statement-as-camt-053.md), [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch7-credentials-and-what-the-bank-reports.md](ch7-credentials-and-what-the-bank-reports.md) | CH8 R12 and R17, and "What these rules do not see". CH2 R32, R46, R47 and R50, the health check's wire shape, and the table of the configuration. CH7 R28, and its wire shape. |
| Step 14 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md), `docs/contracts/README.md` | CH1 R1: the landed description. The row for the file. |
| Step 15 | `docs/contracts/README.md`, `docs/contracts/v1/openapi.landed.yaml` | "Landed" is `0.8.0`, and the landed description is that of `0.8.0`. |
| Step 16 | Root `README.md` | What R50 lists. |
| When CH10 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. CH closes when its closing demo has been shown (CH roadmap, section 3). |
