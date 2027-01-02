---
title: "CH6: Return of an inward payment, and recalls"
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
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/adr/0007-operator-routes.md
  - docs/consumers/mywealth.md
  - docs/contracts/README.md
  - docs/operator-routes.md
  - docs/overview.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/co2-the-change-of-backend.md
---

# CH6: Return of an inward payment, and recalls

The seventh item of the [CH roadmap](../roadmaps/ch-channel-layer.md) in the order of building. It relies on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for which module keeps which record, for how a client's entry id reaches the payments module, and for what an idempotency record is; on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for how a route and its fields are written; on [ADR 0007](../adr/0007-operator-routes.md) for how an operator route is written and how a repeat is made harmless; on [CH4](ch4-payment-instructions.md) for the instruction, its record, its answer, its lock and completion; on [CH5](ch5-simulated-clearing.md) for inward payments, simulated clearing and what intake gives an entry that returns another; and on [CH3](ch3-the-statement-feed.md) for the feed and the route's frame.

## Summary

CH6 lets an inward payment go back to its payer. There are two ways: the corporate customer sends it back, with a return instruction that names the credit entry and no payee; or the payer's bank asks for it, and the bank takes it back, which is a recall. Either way the account is debited for the whole amount, once, and the feed gains a debit entry whose return of is the credit entry.

It adds:

- the contract change to version `0.5.0`: the route that takes a return instruction, the instruction, two more reasons of a rejection, the rules of the two sorts of debit entry that the feed now has, and two more return reasons. It is written with this spec, in [../contracts/v1/](../contracts/v1/), and is accepted with it (ADR 0006 point 14);
- in `Channels`: the route, which checks the account, finds the entry that the instruction names, and hands the instruction to the payments module with the booking reference that the entry carries;
- in `Payments`: the return instruction, which is an instruction beside the payment instruction and shares its instruction ids, its record, its answer and its lock; the return debit, the booking that sends an inward payment back, with a state of its own and a key that lets an inward payment go back once; the recall; and completion, which now also takes up a recall that was left without an outcome;
- one operator route of `Payments`, by which an operator recalls an inward payment;
- in what the payments module says of a booking: the debit of a return instruction and the debit of a recall;
- in CH5's rules: a return instruction is sent by a settlement window like any accepted instruction, and never comes back;
- under `tests/`: the tests of the return instruction and of the recall against the canned booking backend, the reference consumer's sending of return instructions and its rules for the two sorts of debit entry, and the contract tests of what a consumer relies on of them.

When CH6 has landed, the repository has these new files:

```
database/schema/
  0008_inward_payment_returns.sql
docs/contracts/v1/examples/sendReturnInstruction/
  *.request.json
  *.response.json
docs/contracts/v1/examples/listEntries/
  inwardPaymentsSentBack.response.json
```

It adds no project and no package. Nothing of the backend port, nothing of the Fineract adapter, and nothing of intake or of the feed route changes: the port books a debit since CH4, and CH5 gave an entry its return of and its return reason from any booking that returns another.

It leaves these to later items:

- a return in part: when a consumer needs one. A field `amount` that a return instruction may leave out would then be a compatible change (ADR 0006 point 16);
- a reason that the customer gives for a return, and a text of the customer's own that travels with it: when a consumer needs one. Each would be a field that may be left out;
- the customer's say in a recall. A real bank asks its customer before it gives money back. This bank asks only whether the money is there (R21);
- a second recall of one inward payment, after one that the account did not cover (R23);
- a return of an inward payment that the payer's bank cannot take: a later candidate, with the clearing house as a service of its own ([../overview.md](../overview.md), section 7). Until then nothing that went back comes back (R19);
- a time after which an inward payment can no longer go back: a real clearing has one, and simulated clearing has none;
- reading one inward payment or one recall through an operator route: CH10 ([CH roadmap](../roadmaps/ch-channel-layer.md), section 5). The route of a recall tells its outcome, and tells it again when it is asked again (R25);
- what the bank reports of a return debit that the backend never answers for, beyond a log entry: CH7;
- how an inward payment that went back is written in camt.053: CH8.

### The choices the roadmap left

The CH roadmap left these to this spec (item CH6, and section 7, row 25).

| Choice | Decided | Rule |
|---|---|---|
| The route | `POST /v1/accounts/{accountNumber}/return-instructions`. A route of its own, beside the payment route: a return instruction is not a payment instruction with a field left out. | R2 |
| The fields of a return instruction | `instructionId` and `returnOf`, the `entryId` of the credit entry. No payee, no amount, no currency, no reference and no reason. | R3 |
| A return in part (row 25) | No, as suggested. An inward payment goes back in whole, and once. | R5, R14 |
| The answer | The answer of a payment instruction, `PaymentAnswer`, unchanged: accepted means debited. | R4 |
| The reasons of a rejection | Three codes of ISO 20022's status reasons. `AG09`: the entry is no inward payment of this account. `FF12`: the inward payment has gone back already. `AM04`: the account does not hold the money. | R4 |
| Whether an entry that is not there is an error or a rejection | A rejection, `AG09`, with a payment id, recorded like any answer. The first consumer knows "return target not found" as a reason of a rejection, and an error would have it try again for ever. | R4, R15 |
| What the channel layer tells the payments module | The entry id as the client sent it, and the booking reference that the entry carries, or none. It judges nothing: the payments module says what that booking is. | R10, R11 |
| Which entries a client may name | An entry of the account's own feed that is at or below the serving limit: one that the bank has given out or may give out. | R10 |
| The idempotency record | The one of a payment instruction. A return instruction is a row of the same table, and an instruction id is unique for the corporate customer among both kinds. | R13 |
| What "the same content" compares | The account and `returnOf`. An instruction of the other kind under the same id is other content. | R13 |
| What keeps an inward payment from going back twice | A row for each debit that would send it back, with a state, and a unique key over those that are being asked for or were made. Not a lock, and not a key over all bookings: a debit that the backend refused must leave the way open. | R14 |
| Two that ask for one inward payment at once | One asks. The other is told "try again later" until the first has its answer: a doubt keeps the inward payment. | R14, R15, R23 |
| The debit entry of a return instruction | A debit entry whose `returnOf` is the credit entry, with that entry's amount, `counterparty` and `reference`, the instruction id as `endToEndId`, and the `returnReason` `MS02`. | R5, R6 |
| A recall | An operator asks for one, by the inward payment id, through an operator route with a request id. The bank answers it in the request: it books the debit at once, or says why not. | R21 to R25, R30 |
| A recall that finds no money (row 25) | Not booked, as suggested, and the operator is told in the answer: `notCovered`. That is the bank's answer to the recall for good. The customer may still send the payment back. | R24 |
| A recall of a payment that the customer has sent back | Not booked. The operator is told: `alreadyReturned`. Nothing is recorded. | R23 |
| How often an inward payment can be recalled | Once. A second request for the same inward payment is told that one was asked. | R23 |
| The debit entry of a recall | As that of a return instruction, with no `endToEndId` and with the `returnReason` `FOCR`. | R5, R6 |
| Whether a return or a recall waits for a settlement window | No. Each is a debit, and a debit is booked when it is asked for, as that of a payment instruction is. What an accepted return instruction waits for is to be sent, at the next window, like any accepted instruction. | R16, R19, R24 |
| Whether what went back can come back | No. An operator who says that a return instruction comes back is told that it is no outward payment. | R19 |
| Who finishes a recall that was left without an outcome | Completion, in `bank-worker`, after one interval, as it finishes an instruction. | R27 |
| What stops a feed | Nothing new. | R33 |

### What was found while this spec was written

Nothing was sent to Fineract for this spec. One thing was tried on a SQL Server, and ISO's code sets were read in a copy outside the repository, both on 2026-12-23.

- **Intake and the feed need nothing new.** CH5 R29 gives the entry of a movement its return of and its return reason whenever the booking of the movement returns another, whatever the direction. CH5 R30 stops a feed that has no entry for the booking returned, or has one in the movement's own direction, which reads the same for a debit that returns a credit. The check of `channels.StatementEntry.ReturnReason` asks for a return of, a booking reference and an entry made from a movement, and for no direction. The feed route writes all five fields from their columns. So what CH6 adds to the feed is what the payments module says of two more kinds of booking (R29).
- **CH5 left room for the debit of a recall.** `payments.Booking` lets an inward payment have one booking for each direction, and its text says that CH6 writes the debit. That fits a recall: one for an inward payment (R23). It does not fit the debit of a return instruction, of which an inward payment may see several, each refused for lack of money but the last. That debit is a booking of its own instruction, as the debit of a payment instruction is.
- **A refused debit must leave the way open.** A booking is recorded before the backend is asked, and is never removed (CH4 R17, R28). A debit that the backend refuses for lack of money leaves its row behind. So "once" cannot be a key over the bookings of an inward payment. It is a key over those that are being asked for or were made: `payments.ReturnDebit`, with a state, and an index that is unique among the rows that are not `refused` (R14).
- **Two that ask for one inward payment do not ask for one booking.** The instruction lock of CH4 keeps two from asking for the same booking. Two return instructions for one entry, or a return instruction and a recall, ask for two bookings, of which the backend would make both. A lock between them would not outlast a host that stops between the booking and the answer: the next would find the lock free and no answer. So what keeps the second away is a row, written before the first asks and changed when its answer is written (R14 to R16).
- **ISO has both refusals, in another code set.** "The original transaction was never received" and "it has already been returned" are `NOOR` and `ARDT` in ISO's set for refusing a cancellation and in its set of return reasons. `rejectionReason` holds a code of the set for status reasons (CH4 R5), which has neither. It has `AG09`, "Original payment never received", and `FF12`, "Original payment is not eligible to be returned given its current status". Both were read in a copy of ISO's external code sets that a public package of code carries, which lists 301 status reasons. ISO's own file was not read: its site refuses an automated request, as it did for CH3, CH4 and CH5. Several payment services publish `AG09` under ISO's name `PaymentNotReceived`. No second source was found for the name of `FF12`, only for its meaning, in a change request that proposed it for a return of a payment that is not in a state to be returned. The user accepted the codes with this spec.
- **The two return reasons exist.** The same copy has, among 104 return reasons, `MS02`, "Reason has not been specified by end customer", and `FOCR`, "Return following a cancellation request". The first is the code that a bank gives when its customer sends a payment back and says no more. The second is the code of a return that answers a recall.
- **The first consumer tells its own return from a recall by the end-to-end id.** It reads a debit whose end-to-end id is an instruction id it sent as a payment of its own, and a debit with a return of and no end-to-end id as a payment that was recalled ([../consumers/mywealth.md](../consumers/mywealth.md), section 4). So the debit entry of a return instruction carries the instruction id, and that of a recall carries none (R5).
- **The first consumer sends more with a return than the bank takes.** Its port has an amount, a currency and a reference beside the return of (section 5). The bank knows the amount and sends back what came, so a return instruction has none of the three, and the bank refuses a field it does not know (ADR 0006 point 24). The consumer's adapter leaves them out.
- **SQL Server lets a column that a check constraint names become nullable.** The script under "Tables" was run on SQL Server, in one transaction and as one batch, on a database that the scripts `0001` to `0007` had built and that held an instruction, two inward payments and their bookings. The four columns of `payments.PaymentInstruction` were made nullable with `CK_PaymentInstruction_Amount` and `CK_PaymentInstruction_Texts` in place, and both still refuse what they refused: a check refuses only what is false, and a comparison with a null is not. Each constraint under "Tables" refused what it is there to refuse, and the module role was refused an update and a delete of a recall and a delete of a return debit. The script needs no `GO` line: its one filtered index is over a table that the same batch creates, not over a column that it adds.
- **An operator route may ask a backend.** ADR 0007 point 33 lets a request do what it can finish itself, "and a call through the backend port where its use case makes one", and point 23 names "an account that cannot cover a recall" as a result. The route of a recall is the first operator route that asks a backend, and `bank-api` already has the booking side of the port for the payment route.
- **A settlement window would send a return instruction, and an operator could say that it comes back.** The cut-off of CH5 R15 takes every instruction that is `accepted`. A return instruction is one, and it is right that it is sent: its money leaves the bank at the window. CH5 R12 would then find it `sent`, and would book a credit of an amount that the instruction does not have. R19 gives R12 one more answer.
- **One test of CH3 counts the examples of the feed.** "Each of the five examples of `listEntries` is valid" asserted that there are five. The checks of `Contract.Tests` that need no bank were run on the contract change of this spec: with a sixth example of `listEntries` in the tree that test failed, and no other of the 201. A test is not changed by a docs task, so the example of an inward payment that went back was first left out. R41 changed the test and added the example, before this spec was accepted (see "Behaviour commits").
- **The words.** CH5 calls "a return" the record that an outward payment comes back. Here the customer's instruction is a "return instruction", and "return" alone stays CH5's.
- **ISO has no message by which a customer returns a payment** (ADR 0006, Context). So the two fields of a return instruction are the bank's own, and the answer keeps the elements of `pain.002` that CH4 gave it.

## Rules

The words of CH1 to CH5 and CH9 hold here: the frame, a problem; a movement, a page, a run, a tick; the caller, the bank under test, the test backend, the reference consumer; an instruction, the record, the content, an answer, a booking, the instruction lock, completion, the canned booking backend; clearing, a window, an inward payment, its payer, a clearing booking, a request id. Words added or changed below.

- A **return instruction** is a corporate customer's instruction to send an inward payment back, as R3 has it. The **return route** is the route of R2.
- An **instruction** is from here on a payment instruction or a return instruction. Where only one kind is meant, the rule says which.
- A **recall** is the record that the payer's bank asked for an inward payment (R23).
- A **return debit** is a booking that would send an inward payment back: the debit of a return instruction, or the debit of a recall (R14).
- An inward payment **has gone back** when a return debit of it is `booked`. It **is asked for** while a return debit of it is `asking`.
- The **recall lock** is the lock of R24.
- "A return", alone, is still the record of CH5 R12: an outward payment that comes back.

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.5.0`.** The contract change of this spec is four things in `docs/contracts/`: the description at `0.5.0`, the entry `0.5.0` of the changelog, the examples in `v1/examples/sendReturnInstruction/`, and `0.5.0` under "Described" in the table of versions. They were written with this spec, and are a build contract since it was accepted. One example more belongs to the change, `listEntries/inwardPaymentsSentBack.response.json`, which came with the change of a test that R41 describes. The description is the source of truth for the route and its shapes. Where the two disagree on a shape, the description is right and this spec is corrected. | ADR 0006 points 14 and 69; CH roadmap, principle 1 | Contract tests (CH1 R1 to R11) |
| R2 | **The route** is `POST /v1/accounts/{accountNumber}/return-instructions`, with the `operationId` `sendReturnInstruction`. `accountNumber` is the account that the inward payment arrived on, in the one spelling of the schema `AccountNumber`. It has no query parameter. Its body is the schema `ReturnInstruction`, and its result is the schema `PaymentAnswer`. `Channels` adds the route to the route table, and to nothing else (CH1 R25). | ADR 0006 points 27, 28 and 30; ADR 0005 points 3 and 4; CH roadmap, item CH6 | Contract tests |
| R3 | **A return instruction on the wire** is the schema `ReturnInstruction`: `instructionId` and `returnOf`, which must both be there, and no other field. `returnOf` is the `entryId` of the credit entry of the inward payment, as the feed gave it. Both are the bank's own fields: ISO 20022 has no message by which a customer returns a payment. An instruction names no payee, no amount and no reason: the bank knows who paid and how much, and sends back what came. | ADR 0006 points 24, 46, 48 and 51; ADR 0005 points 4 and 8; CH roadmap, item CH6 | Contract tests |
| R4 | **The answer, and the reasons of a rejection.** The answer is the schema `PaymentAnswer`, as CH4 R4 has it: a result with the status `200`, also when it is a rejection. `accepted` means that the bank has debited the account for the amount of the inward payment. A return instruction is rejected with one of three codes of ISO 20022's external code set for status reasons. `AG09`: `returnOf` names no inward payment of this account, which is no entry of the account's feed, or an entry that is not the credit entry of an inward payment. `FF12`: the inward payment has gone back already. `AM04`: the account does not hold the money. The payments module holds the list once, beside the code of CH4 R5. This adds to CH4 R5. From CH10 on a return instruction can also get `AC04`, `AC06`, `AC01` and `AM03`, as a payment instruction can ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R10). | ADR 0005 point 45; ADR 0006 points 35 and 49; CH4 R4 and R5; CH roadmap, item CH6 | Tests; contract tests |
| R5 | **An inward payment that went back, in the feed,** is one debit entry, made from the movement that its return debit booked. Its `returnOf` is the entry id of the inward payment's credit entry, which is an entry of the same feed. It has the amount of that entry, and its `counterparty` and its `reference` when it has one: the payer, and the text that came with the payment. Its kind is `ordinary`. It has a `returnReason`, the code of R6. When a return instruction sent the payment back, the entry has `endToEndId`, which is the instruction id of that instruction, unchanged. When a recall took it back, the entry has none. An inward payment goes back in whole, and at most once: no second entry with a `returnReason` names the same credit entry. An entry made from an undoing has no `returnReason`, as before (CH3 R4). | ADR 0005 points 4, 6, 8, 23 and 25; ADR 0006 points 48 and 49; CH5 R3 and R4; CH roadmap, item CH6 | Contract tests |
| R6 | **Two more return reasons.** The entry of R5 has `MS02` when a return instruction sent the payment back, and `FOCR` when a recall took it back. Both are codes of ISO 20022's external code set for return reasons, and the description lists them beside the six of CH5 R5. The bank gives each itself: no client and no operator sends one, and the list of codes that the bank takes from an operator (CH5 R5) stays as it is. This adds to CH5 R5. | ADR 0006 point 49; CH5 R5 | Tests; contract tests |
| R7 | **What the description says in prose.** The section "Return instructions" of the description's introduction, and what the section "Payments in the feed" gains, hold the rules that no schema can express. Each is kept by a contract test: a return instruction and a payment instruction share their instruction ids; the same id with the same content gets the first answer, with the same payment id; the content of a return instruction is the account and `returnOf`; a rejection uses up its id; an accepted return instruction shows in the feed as a debit entry whose `returnOf` is the credit entry and whose `endToEndId` is the instruction id, and a rejected one never shows; an inward payment that went back is a debit entry with the amount, the `counterparty` and the `reference` of the credit entry and with a `returnReason`; an inward payment goes back in whole and at most once; a recall comes with no request of the client, has no `endToEndId`, and is made only when the account holds the money; neither waits for a settlement window; and a stopped feed does not stop a return instruction. | ADR 0006 point 4; ADR 0005 point 58 | Contract tests |

### The return route

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **The form of a return instruction.** The frame reads the body as CH4 R9 says: the route names two strings that must be there. The route refuses with `400`, `invalidRequest`, and a `detail` that names the field, before anything is read from the database: an account number outside its one spelling; an `instructionId` that is not 1 to 35 characters, each a letter, a digit or a hyphen; and a `returnOf` that is not such a text. Nothing is trimmed or changed. | ADR 0006 points 43, 50 and 51; CH4 R9 and R11 | Tests |
| R9 | **The order.** After the frame, the return route does these in order and stops at the first that answers. (1) The form (R8). (2) The account: the request is answered `404`, `unknownAccount`, in each of the three cases of CH3 R17 and as that rule says, by the same read. That a feed is stopped changes nothing here. (3) The entry (R10), which never answers. (4) The instruction is handed to the payments module (R11). Nothing of an instruction is kept by the channel layer. | ADR 0005 points 3, 4 and 34; ADR 0006 points 43, 45 and 65; CH4 R12 | Tests; contract tests |
| R10 | **Finding the entry.** `Channels` reads, in one statement of the `channels` module schema, the entry of the account's feed whose entry id is `returnOf`, compared exactly, and whose sequence number is not above the feed's serving limit. It takes one thing from it: the booking reference that the entry carries. When there is no such entry, or the entry carries no booking reference, it has none. It looks at nothing else of the entry: not its direction, not its return of, and not whether another entry returns it. An entry above the serving limit is not found: the bank has not given it out, so no client can have its id from the bank. An entry of another feed is not found, the caller's own other accounts included. | ADR 0005 points 4, 11 and 29; CH4 R29 | Tests |
| R11 | **Handing over, and what the route answers.** The route gives the payments module the caller's corporate customer id, the account number, the instruction id, the entry id as it came, and the booking reference of R10 or none. The payments module gives back one of three, as CH4 R13 has them. **An answer** is written as a result: `paymentId`, `answer`, and the code of R4 when it is a rejection. **Used with other content** is answered `409`, `instructionIdReused`. **Try again later** is answered `503`, `unavailable`. None of the three has a `detail`. The payments module never looks anything up by the entry id: it keeps it as part of what the client sent. | ADR 0005 points 3, 4, 45, 46 and 48; ADR 0006 points 35, 36 and 43; CH4 R13 | Tests; contract tests |
| R12 | **A method the route does not have.** `GET`, and every other method but `POST`, to the path of the return route is answered `405`, `unknownRoute`, with the header `Allow: POST`. | CH1 R21; CH4 R10 | Contract tests |

### Return instructions

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R13 | **A return instruction is an instruction.** It is a row of the table that holds payment instructions, with a payment id, an answer and a row of state, and what CH4 R16, R17 and R19 to R22 say of an instruction holds for it, with what R14 to R17 add. An instruction id is unique for the corporate customer among both kinds, and one key keeps it so. The **content** of a return instruction is the account number and the entry id, each compared exactly. An instruction of one kind that comes under an instruction id that the corporate customer has used for the other kind has other content: it is answered "used with other content", and the first instruction is untouched. The booking reference of R10 is not content: it is what the channel layer found, not what the client sent. The idempotency record of a return instruction is its row together with its answer, kept for ever. This changes CH4 R18 and R19. | ADR 0005 points 42 to 46, 49 and 50; CH4 R17 to R19 | The database; tests |
| R14 | **The return debit.** A booking that would send an inward payment back has a row of state of its own, written in the transaction that records the booking: the booking reference, the inward payment, and the state. It is `asking` from that transaction, and becomes `booked` when the port has answered booked, or `refused` when the port has refused it. It never goes another way, and never back: the write that ends it names the state `asking`, and changes nothing when another has ended it ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R15). Of the return debits of one inward payment, at most one is `asking` or `booked`, and a unique key of the database keeps it so. So one at most asks a backend for a debit of an inward payment at a time, an inward payment goes back at most once, and a debit that the backend refused keeps nobody from asking later. A `refused` row keeps the port's reason from CH10 on, and one with no reason was refused before that, for lack of money ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R11). A return debit is for the account and the whole amount of its inward payment. | ADR 0005 points 2, 6 and 47; ADR 0002 point 38; CH roadmap, section 7, row 25 | The database; tests |
| R15 | **Recording a return instruction.** Taking one begins with one transaction of the `payments` module schema. It reads the record that the corporate customer has under the instruction id, and with one goes on as CH4 R19 and R13 say. With none, it finds the inward payment: the booking reference it was given names a booking that is the credit of an inward payment for the instruction's account. It then does the first of these that holds. (a) **No inward payment**: it was given no booking reference, or that reference is not such a credit. It writes the record, the state `rejected` and the answer `rejected` with `AG09`. (b) **Gone back**: a return debit of the inward payment is `booked`. It writes the record, the state `rejected` and the answer `rejected` with `FF12`. (c) **Asked for**: a return debit of the inward payment is `asking`. It writes nothing and gives "try again later". (d) Otherwise it writes four rows: the record; the booking of the debit, for the instruction, with a new booking reference; the return debit of that reference, `asking`; and the state `received`. Only after that transaction has committed is anything asked of a backend. A record holds the entry id as it came, and the booking reference that the channel layer gave or none, and no payee and no amount. An answer of (a) or (b) is written by `request`, and no booking is recorded for it. Of two requests at once for one inward payment, the key of R14 lets one write (d); the other reads again and is answered as (b) or (c) says. The use case does not look at the state of the inward payment's credit: the entry says that the backend made it. | ADR 0005 points 2, 4, 43, 45 and 47; ADR 0002 point 38; CH4 R17 | The database; tests |
| R16 | **Asking the backend, and the answer.** For a return instruction that is `received`, the payments module does what CH4 R20 and R21 say, under the instruction lock, with these differences. It asks the port to book a debit on the account of the instruction, for the amount of the inward payment, under the booking reference of the record. When the port answers **booked**, the one transaction that writes the answer `accepted` and the state `accepted` also moves the return debit to `booked`. When it answers **refused**, the transaction that writes the answer `rejected`, with the code of CH4 R5 for the port's reason, and the state `rejected`, also moves the return debit to `refused`, with the port's reason ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R11). When it answers **try again later**, nothing is written but what the port said ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R16): the return debit stays `asking`, and the inward payment stays asked for. When the return debit is no longer `asking` as the answer is to be written, that transaction writes nothing, neither the answer nor the state of the instruction, one entry of level `Error` is logged with the booking reference, and it is "try again later" ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R15). The debit waits for no settlement window. With no backend the payments module gives "try again later" before it records anything, also for an instruction that (a) or (b) of R15 would reject. This adds to CH4 R21. | ADR 0005 points 45, 47, 48 and 50; ADR 0003 point 35; CH4 R20 and R21 | Tests |
| R17 | **A stop after each step leaves nothing half done.** The table "A return instruction that stops" below says what the store and the backend hold after a stop at each place, and what comes next. There is no step that undoes anything. | CH roadmap, principle 3; ADR 0002 point 38; CH4 R22 | Tests |
| R18 | **Completion** takes up a return instruction that is `received` as it takes up a payment instruction (CH4 R24): after one interval, the oldest first, and again at every tick until the backend answers. Until then the inward payment stays asked for: another return instruction for it, and a recall of it, are told "try again later". | ADR 0005 point 48; CH4 R24 | Tests |
| R19 | **Sent, and never returned.** A return instruction that is `accepted` is taken by the cut-off of the next settlement window as any accepted instruction is (CH5 R15): it becomes `sent`, with the window's number, and the window counts it among the payments it sent. `sent` is its last state. Nothing that went back comes back: the use case of CH5 R12 gets one more answer, **not an outward payment**, for a payment id that is a return instruction's. It comes after "unknown payment" and before the others, and like every no it writes nothing and uses up no request id. A recall has no state after its outcome: its money leaves the bank at the next window, and nothing records that. This changes CH5 R12, R13 and R15. | ADR 0005 points 2 and 50; CH5 R12, R13 and R15 | The database; tests |
| R20 | **What is logged and counted.** One entry of level `Information` when a return instruction is recorded, with the payment id, the corporate customer id, the instruction id, the account number and the entry id. The entry and the counter of CH4 R25 for an answer that is written hold for a return instruction too. One entry of level `Information` when (c) of R15 gives "try again later", with the corporate customer id and the instruction id. No log entry holds a payer's name, a payer's account or a reference. This adds to CH4 R25. | CH4 R25 | Tests |

A return instruction that stops (R17). "The next" is a request with the same instruction, or completion, whichever comes first. "Another" is another return instruction for the same entry, or a recall of the same inward payment.

| The work stops | The store then holds | The backend holds | The next, and another |
|---|---|---|---|
| Before the transaction of R15 has committed | Nothing of the instruction | Nothing | A request is a first request. Completion finds nothing. Another is free to ask. |
| After it, with (a) or (b) | The record and its rejection | Nothing | A request is given the rejection. |
| After it, with (d), and before the port is asked | The record, the booking, the return debit `asking` and the state `received` | Nothing | The next takes the lock and asks the port. Another is told "try again later". |
| While the port is asked, or after its answer was lost | The same | The debit, or nothing | The next asks the port with the same booking reference. A debit that was made is found and is not made again (CH4 R33). Another is told "try again later". |
| After the port has answered booked, and before the answer is written | The same | The debit | The next asks the port, which answers booked, and writes `accepted` and `booked`. |
| After the port has answered refused, and before the answer is written | The same | Nothing | The next asks the port again. It may refuse again, or book, if money has come in since. The answer that is written first is the one. |
| After the answer is written | The answer, and the return debit `booked` or `refused` | The debit, for `accepted` | A request is given the answer. Another is rejected with `FF12` after `booked`, and is free to ask after `refused`. |

### Recalls

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R21 | **What a recall is.** In simulated clearing an operator stands for the payer's bank, and asks for an inward payment back. This is a fourth thing that an operator does, beside the three of CH5 R7. The bank answers the recall itself, by one question: does the account hold the money. It does not ask its customer. A recall is for the whole amount of one inward payment, by its inward payment id. Clearing still does nothing by itself: no inward payment is recalled unless an operator said so. This adds to CH5 R7. | CH roadmap, item CH6; ADR 0007 points 5 and 6; CH5 R7 | Tests; review |
| R22 | **The form of a recall.** The request has a request id and an inward payment id. A request id outside the form of CH5 R8, and an inward payment id that is not 1 to 35 letters, digits and hyphens, are refused with `invalidRequest`, and a `detail` that names the field, before anything is read. The content that CH5 R8 compares is the inward payment id. | ADR 0007 points 22, 24 and 31; CH5 R8 | Tests |
| R23 | **Recording a recall.** `Payments` has a use case that is given the request of R22 and the operator's name. In one transaction it first makes the read of CH5 R8: with a recall under the request id and the same inward payment id it goes on as R25 says, and with another inward payment id it answers "request id reused". With no recall under the request id, it answers the first of these that holds, and writes nothing for any of them. **Unknown inward payment**: no inward payment has the id. **Already recalled**, with the state of that recall's return debit: a recall is recorded for the inward payment, under another request id. **Not arrived**, with the state: the clearing booking of the inward payment's credit is `waiting` or `settling`, or from CH10 on `refused`, so the money is not on the account. **Already returned**: a return debit of the inward payment is `booked`, so the customer has sent the payment back. **Try again later**: a return debit of the inward payment is `asking`. Otherwise it writes three rows: the recall, with the inward payment id, the request id, the operator's name and the system time; the booking of its debit, for the inward payment, with a new booking reference; and the return debit of that reference, `asking`. The primary key of a recall is the inward payment id, so an inward payment is recalled once, whatever the recall ends as. Each no uses up no request id (CH5 R8). Of two requests at once for one inward payment, one writes, and the other is answered already recalled. With no backend the use case gives "try again later" before it reads anything, and so it does with a closed booking gate ([CO2](co2-the-change-of-backend.md) R17). | ADR 0005 points 2, 6 and 47; ADR 0007 points 23, 31 to 33 and 38; CH5 R8 and R12, as the pattern | The database; tests |
| R24 | **Asking the backend, and the outcome.** After the transaction of R23 has committed, the use case takes the recall lock: an exclusive application lock (`sp_getapplock`) named for the inward payment id, owned by the session, without waiting, as CH4 R20 has the instruction lock. When the lock is not free it gives "try again later". Under the lock: (1) it reads the state of the recall's return debit, and when that is not `asking` it gives the outcome that the state says. (2) It asks the port to book a debit on the account and for the amount of the inward payment, under the booking reference of the recall, with no transaction open. (3) When the port answers **booked**, one transaction moves the return debit to `booked`, and the outcome is **recalled**. When it answers **refused**, one transaction moves the return debit to `refused`, with the port's reason, and the outcome is **not covered** for lack of money and **refused**, with the reason, for any other ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R12): the bank has answered the recall, for good, and has booked nothing. When it answers **try again later**, the return debit stays `asking`, one entry of level `Warning` is logged, from CH10 on what the port said is kept ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R16), and the use case gives "try again later". When the return debit is no longer `asking` as the outcome is to be written, nothing is written, one entry of level `Error` is logged with the booking reference, and the use case gives "try again later" ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R15). (4) It releases the lock. The outcome is written before it is given. Once a recall has an outcome, nothing asks a backend for its debit again. The outcome is the state of the return debit: the recall itself is written once. | ADR 0005 points 47 and 48; ADR 0003 point 35; ADR 0007 points 23, 28 and 33; CH4 R20 and R21, as the pattern; CH roadmap, section 7, row 25 | Tests |
| R25 | **A repeat.** A request with the request id and the inward payment id of a recall that is recorded gets the recall's outcome: recalled, not covered, or refused with its reason, however often it is sent. While the recall has no outcome, the repeat goes on from the record, as (1) to (4) of R24 say: it books nothing twice. The same request id with another inward payment id is "request id reused". This is how an operator learns what became of a recall. | ADR 0007 points 29, 31, 32 and 36; CH5 R8 | Tests |
| R26 | **A stop after each step leaves nothing half done.** The table "A recall that stops" below says what the store and the backend hold after a stop at each place, and what comes next. | CH roadmap, principle 3; ADR 0002 point 38 | Tests |
| R27 | **Completion takes up a recall.** At a tick, after the instructions of CH4 R24, and with them only when the booking gate is open ([CO2](co2-the-change-of-backend.md) R17), completion reads the recalls whose return debit is `asking` and has been so for at least one interval of completion, and takes up at most 100 of them. Their order is the time since which the return debit is so, and then the inward payment id. They have a round of their own, as the instructions have ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R8). For each, one after the other, it does what (1) to (4) of R24 say. A recall that the backend does not answer for is taken up again in each round, for as long as it takes. So an inward payment is never left asked for because an operator did not come again. A failure on one recall ends neither the tick nor the host. This adds to CH4 R24. | ADR 0005 point 48; ADR 0001 points 23 and 25; CH4 R24 | Tests |
| R28 | **What is logged and counted.** One entry of level `Information` when a recall is recorded, with the inward payment id and the operator's name, and one when its outcome is written, with the inward payment id, the outcome, and whether a request or completion wrote it. The meter `MyBank.Payments` has one counter more, `mybank.payments.recalls.answered`, which goes up by 1 with each outcome that is written, with the outcome, `recalled`, `notCovered` or `refused`, as its attribute. No log entry holds a payer's name, a payer's account or a reference. | CH4 R25; CH5 R23; ADR 0007 point 39 | Tests |

A recall that stops (R26). "The next" is a request with the same request id, or completion, whichever comes first. "Another" is a return instruction for the entry of the same inward payment.

| The work stops | The store then holds | The backend holds | The next, and another |
|---|---|---|---|
| Before the transaction of R23 has committed | No recall | Nothing | A request is a first request. Another is free to ask. |
| After it, and before the port is asked | The recall, its booking, and the return debit `asking` | Nothing | The next takes the lock and asks the port. Another is told "try again later". |
| While the port is asked, or after its answer was lost | The same | The debit, or nothing | The next asks the port with the same booking reference. A debit that was made is found and is not made again (CH4 R33). |
| After the port has answered booked, and before `booked` is written | The same | The debit | The next asks the port, which answers booked, and writes `booked`. |
| After the port has answered refused, and before `refused` is written | The same | Nothing | The next asks the port again. It may refuse again, or book. The outcome that is written first is the one. |
| After the outcome is written | The return debit `booked` or `refused` | The debit, for `booked` | A request is given the outcome. Another is rejected with `FF12` after `booked`, and is free to ask after `refused`. |

### What the payments module says of a booking

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **What is known of a return debit.** What the payments module says of a booking reference (CH4 R26, CH5 R22) now covers the two debits of this spec. For both: the account number and the amount of the inward payment, and the direction debit; the payer's name and account as the counterparty; the reference of the inward payment, or none; and the booking reference of the inward payment's credit as the booking it returns. For the debit of a return instruction: the instruction id as the end-to-end id, and the return reason `MS02`. For the debit of a recall: no end-to-end id, and the return reason `FOCR`. Each is known from the transaction that records it, whatever its state, and what is said of it never changes: a return debit that is `refused` is still known, and no movement ever carries its reference. It is still read in one statement, with no lock. This changes CH4 R26 and CH5 R22. | ADR 0005 points 4, 5, 8 and 25; CH4 R26; CH5 R22 | Tests |

### The operator route

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **The route of a recall** is `POST /operator/payments/recalls`, in the table of `Payments` (CH5 R24). It is given the operator's name by the frame, calls the use case of R23 to R25, and writes what that answers, as "Routes and wire shapes" says. It has a request id, and is harmless to repeat by it. An answer about the bank's business is a result, also when it is a no. A response holds no booking reference. It is the first operator route whose use case asks a backend. `docs/operator-routes.md` gets a row and a `curl` request for it, in the commit that adds the route (CH2 R63). The route of CH5 that says that an outward payment comes back gets the answer of R19. | ADR 0007 points 7, 22 to 26, 28 to 33, 41, 43, 46 and 48; CH5 R24 and R25 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R31 | **The script.** `database/schema/0008_inward_payment_returns.sql`, owned by `Payments`, changes one table and creates two. On `payments.PaymentInstruction` the amount, the currency and the payee's name and account may be null, and there are two columns more, the entry id that a return instruction names and the booking reference that the channel layer gave. One check says which columns each kind of instruction has. It creates `payments.Recall` and `payments.ReturnDebit`, with the key of R14. It changes no row: every instruction that CH4 wrote stays as it is, with null in the two new columns. `payments.Booking` is as CH5 left it: the debit of a return instruction is a booking of its instruction, and the debit of a recall is the debit of its inward payment, of which the table lets an inward payment have one. The `DbContext` of `Payments` maps the ten tables. | ADR 0002 points 14 to 17 and 22; ADR 0005 point 2 | Script tests (SK2 R31 to R39; CH2 R12 and R13) |
| R32 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on `payments.Recall` to `payments_module`, and `DELETE` on `payments.ReturnDebit`. So the module login can record a recall and can never change or remove one, and can never remove a return debit. The denials of CH4 R28 stand: what was received of a return instruction and what was answered are written once, and the database refuses a second answer. | ADR 0002 point 13; ADR 0005 points 2 and 50 | The database; tests |

### Intake and the feed

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **Intake as it is.** The movement that a return debit booked carries its booking reference, and intake takes it in by CH4 R43 to R45 and CH5 R29 to R31, with no rule of its own. Its entry is a debit entry made from a movement, with the booking reference; the end-to-end id, when the debit is a return instruction's; the payer as the counterparty; the reference, when the inward payment had one; the entry id of the inward payment's credit entry as its return of; and the return reason. A movement whose booking returns a credit that the feed has no entry for, or has a debit entry for, cannot be taken in (`itemReturnsUnknown`, CH5 R30). A backend gives an account's activity in the order in which it recorded it, and a recall is recorded only when the credit is booked (R23), so the credit entry is there before the debit is read. An undoing of the debit, and one of the credit after the debit, are taken in as CH5 R31 says. No script of `Channels` and no code of intake changes. | ADR 0005 points 21, 23 and 25; CH4 R43 to R45; CH5 R29 to R31 | Tests |
| R34 | **Serving it.** The feed route writes the entry of R33 as it writes every entry, from its columns (CH4 R46, CH5 R32). No code of the feed route changes. | CH3 R4 and R25; CH5 R32 | Tests; contract tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **Composing.** `bank-api` composes the taking of a return instruction and the use case of a recall, and gives each the booking side of the backend that `Backend:Name` names (CH9 R1). `bank-worker` composes completion as before, which now also takes up recalls. There is no new setting: `Payments:Completion:Interval` holds for both. Neither host calls the payments module itself. | ADR 0001 points 5 and 23 to 25; ADR 0007 points 33 and 45; CH4 R47 | Architecture test (SK1 R7); tests |
| R36 | **A host with no backend.** A `bank-api` that has no backend answers the return route `unavailable` for every instruction that passes (1) and (2) of R9, and the route of a recall `unavailable` for every request that passes R22. The payments module records nothing for either. The one entry of CH4 R48 says that the host takes no return instruction either. A `bank-worker` that has no backend runs no tick of completion, as before. | CH4 R48; CH5 R34 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R37 | **The bank under test** needs nothing new. A contract test recalls an inward payment through the operator route of R30, at the operator listener, and learns the outcome from its answer. The test backend's count of the movements that the bank asked for (CH4 R52) now also counts the debits of return instructions and of recalls, and its hooks do to such a debit what they do to any. | CH3 R29 to R32; CH4 R52; CH5 R35 | Contract tests |
| R38 | **The reference consumer sends return instructions.** It sends one for an entry that it holds, and stores the answer together with the instruction, as CH4 R53 says of a payment instruction. With an error or a failure it stores nothing, and can send the same instruction again, byte for byte. It refuses, which fails the test, a second answer that differs from the one it holds, and a payment id that it holds for another instruction of either kind. | CH4 R53; ADR 0005 point 58; ADR 0006 point 23 | Contract tests |
| R39 | **The reference consumer knows an inward payment that went back.** The rules of CH5 R36 change in one place: an entry with a `returnReason` may now be a debit entry. It refuses a page, which fails the test, when: a credit entry with a `returnReason` has a `returnOf` that names an entry that is not a debit entry with an `endToEndId` and no `returnOf`; a debit entry with a `returnReason` has a `returnOf` that names an entry that is not a credit entry with a `counterparty` and no `returnOf`; such a debit entry differs from the credit entry it returns in the amount, the `counterparty` or the `reference`; such a debit entry has an `endToEndId` that is not a return instruction it sent, or one whose `returnOf` is another entry; a debit entry carries the `endToEndId` of an instruction it holds as rejected (one with no answer yet is taken, as CH4 R53 has it: completion may have answered it); two entries with a `returnReason` name one entry; or two debit entries carry one `endToEndId`. It can say which of the inward payments it holds have gone back, each with its reason and with the return instruction that sent it, or none. The other rules of CH3 R34, CH4 R53 and CH5 R36 stand. This changes CH5 R36. | CH3 R34; CH4 R53; CH5 R36; ADR 0005 point 58 | Contract tests |
| R40 | **The run against a bank that is already running** (CH3 R35) stays a run of reads. It holds every entry to the rules of R39 that need no instruction. | CH3 R35; CH4 R54; CH5 R37 | Contract tests; by hand |
| R41 | **The test that counted the examples.** The test of CH3's list "Each of the five examples of `listEntries` is valid under `EntryPage` in the closed reading" asserted that there are five. It becomes: `listEntries` has examples, and each is valid under `EntryPage` in the closed reading. It counts none, so a later contract change leaves it standing. The example `listEntries/inwardPaymentsSentBack.response.json` is added in the commit after it, and the entry `0.5.0` of the changelog names it: it holds the credit entries of two inward payments, and the two debit entries of "Routes and wire shapes". No check changes, and no rule of CH3 but its test list. | CH4 R55, as the pattern; ADR 0006 points 6 and 14 | Contract tests |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R42 | **The local run.** The AppHost does not change. An operator reaches the route of R30 at the local operator listener (CH2 R64). A legacy bank that the bank has booked a return debit on is not the baseline, as after any booking of the bank (CH4 R56). | CH2 R64; CH4 R56; CH9 R41 and R42 | By hand |
| R43 | **Documents.** The root `README.md` says: the return route, with one request by hand and its answers; that an inward payment goes back once and in whole; the recall, by hand, and its answers; and that neither waits for a settlement window. `docs/operator-routes.md` gets what R30 says. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9; ADR 0007 point 48 | Review; tests (CH2 R61) |

What these rules do not see:

- **A wrong entry.** A client that names another inward payment than it meant sends that one back, in whole. Nothing in a return instruction says what the client believes the amount or the payer to be, so nothing can be held against the entry.
- **An inward payment that a hand took back.** A hand in Fineract can undo the credit of an inward payment. The feed then has an entry that takes the credit back, and the payments module is not told (CH5, "What these rules do not see"). A return instruction or a recall for it is still carried out when the account holds the money, and the account is then debited twice for one payment. The feed says so: two entries have the credit entry as their `returnOf`, one with a `returnReason` and one without.
- **Whether the customer agrees to a recall.** The bank gives the money back whenever it is there (R21). A customer learns of a recall from its feed and from nowhere else.
- **A recall that could be covered a minute later.** `notCovered` is the bank's answer for good (R24), and an inward payment is recalled once (R23). An operator who asks at a moment when the account is short cannot ask again. The customer can still send the payment back.
- **What is recalled, and why.** The operator chooses the inward payment. The bank knows no reason for a recall, and gives `FOCR` for every one.
- **A return debit that never gets an answer.** A backend that stays out of reach, and a refusal that the adapter has no rule for, leave a return debit `asking`. The inward payment then stays asked for: every other return instruction for it and a recall of it get `unavailable`, and completion logs a warning at each tick. Nothing gives it up. The health check `payments:waiting` shows that something waits too long and since when, and not which payment ([CH7](ch7-credentials-and-what-the-bank-reports.md) R32).
- **A debit that lands after a refusal was recorded.** As for a payment instruction (CH4, "What these rules do not see"). The inward payment would then be free to be asked for again, with the money already gone. Nothing was seen that makes this happen, and the other order is safe (CH4 R39).
- **An inward payment whose credit the backend will never book** (CH5, "What these rules do not see"). It has no entry, so no return instruction names it, and a recall of it is told `notArrived` for good: with `refused`, from CH10 on ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R14).
- **An inward payment for an account with no feed.** No client can name its entry. A recall of it is carried out, and no entry is made until a feed is started (CH2 R27).
- **How long an inward payment can go back.** For as long as the bank exists. A real clearing has a time limit.
- **Where the money goes.** A return debit is a debit of the account, and the other side is the settlement account of the backend (CH5 R19). Nothing delivers the money to a payer: the payer is at a bank that an operator stands for.
- **A tick that is long.** A hundred recalls that are never answered keep no later one from being taken up ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R8). A tick that asks for 100 in vain is as long as for instructions (CH4, "What these rules do not see").
- **What a client does with a rejection.** That a consumer maps `AG09` to a reason of its own, and takes a code it does not know as "refused", is its own to keep.
- **Whether an ISO code is the right one for a case.** That each exists was read in one copy ("What was found while this spec was written"). The name of `FF12` was not found in a second source.

## Domain types

### In `Payments`

In the namespace `Domain` of `Payments`. They are given values and give values back, and reach no database and no port (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| A return instruction | The corporate customer id, the instruction id, the account number, the entry id | The forms of R8. Two have the same content when the account number and the entry id are the same (R13). A return instruction and a payment instruction never have the same content. |
| The code of a rejection | A reason of the port, or one of "no inward payment" and "gone back" | The code of CH4 R5, or `AG09`, or `FF12` (R4). A reason with no code is a fault. |
| What may follow a state | A state of a return debit, and the next | R14: `asking` to `booked`, `asking` to `refused`, and no other. For an instruction, what CH5 R13 says, and for a return instruction never `sent` to `returned` (R19). |
| The return reason of a return debit | Whether the debit is a return instruction's or a recall's | `MS02`, or `FOCR` (R6). Neither is a code that an operator may give (CH5 R5). |
| What is known of a booking | What CH4 and CH5 list | R29 |

The use cases that reach the database or the port are not domain code: taking a return instruction, recalling, completion, and what is known of a booking. Each is tested against a database, with the canned booking backend where it asks one (ADR 0001 point 15).

### In `Channels`

`Channels` gets no domain type. Finding the entry (R10) is a read of the store, and the form of the two ids is the one that `Payments` holds for both modules.

## Tables

All text is matched exactly, in the binary collation. No column has a default. A text of n code points is a column of `nvarchar(2n)` (ADR 0002 point 8).

### `payments.PaymentInstruction`

Changed (R31). One row for each instruction that was recorded, of either kind: what was received. Written once (CH4 R28). Every row that CH4 wrote has null in the two new columns.

| Column | Type | Null | Holds |
|---|---|---|---|
| `Amount` | `decimal(19,4)` | Yes, from CH6 | The amount of a payment instruction, above zero. Null for a return instruction: its amount is that of the inward payment. |
| `Currency` | `char(3)` | Yes, from CH6 | The currency of `Amount`. Null exactly when `Amount` is. |
| `PayeeName` | `nvarchar(280)` | Yes, from CH6 | The payee's name. Null for a return instruction. |
| `PayeeAccount` | `nvarchar(68)` | Yes, from CH6 | The payee's account. Null for a return instruction. |
| `Reference` | `nvarchar(280)` | Yes | The reference of a payment instruction. Null for a return instruction. |
| `ReturnOf` | `nvarchar(35)` | Yes | The entry id that a return instruction names, as it came. Null for a payment instruction. It is a plain value: no key ties it to an entry (ADR 0001 point 34). |
| `ReturnOfBooking` | `nvarchar(35)` | Yes | The booking reference that the channel layer found on that entry. Null when it found none, and for a payment instruction. It is kept as it was given, with no key to `payments.Booking`. |

`CK_PaymentInstruction_Kind`: a row has no `ReturnOf`, and then an amount, a currency, a payee's name and a payee's account; or it has a `ReturnOf`, and then none of those and no reference. `CK_PaymentInstruction_Amount` and `CK_PaymentInstruction_Texts` stand as CH4 wrote them: each passes a null, and still refuses an amount of zero and an empty text. `UQ_PaymentInstruction_Instruction` is over both kinds.

### `payments.Recall`

One row for each recall that an operator asked for. Written once (R32).

| Column | Type | Null | Holds |
|---|---|---|---|
| `InwardPaymentId` | `nvarchar(35)` | No | The inward payment that is recalled. The primary key, `PK_Recall`, so an inward payment is recalled once. `FK_Recall_InwardPayment`. |
| `RequestId` | `nvarchar(35)` | No | The request id. Unique, `UQ_Recall_RequestId`. |
| `RequestedBy` | `nvarchar(35)` | No | The operator's name. |
| `RequestedAt` | `datetimeoffset` | No | The system time at which the row was written. |

A recall has no column for its outcome: that is the state of its return debit.

### `payments.ReturnDebit`

One row for each booking that would send an inward payment back. Its rows change (R14).

| Column | Type | Null | Holds |
|---|---|---|---|
| `BookingReference` | `nvarchar(35)` | No | The booking. The primary key, `PK_ReturnDebit`. `FK_ReturnDebit_Booking`. |
| `InwardPaymentId` | `nvarchar(35)` | No | The inward payment that the booking would send back. `FK_ReturnDebit_InwardPayment`. |
| `State` | `nvarchar(10)` | No | `asking`, `booked` or `refused`. |
| `Since` | `datetimeoffset` | No | The system time at which the booking came into this state. |
| `RefusalReason` | `nvarchar(20)` | Yes | Why the backend refused the booking, on a row that is `refused` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R11 and R41). A `refused` row with none was refused before CH10, for lack of money. |

`IX_ReturnDebit_InwardPaymentId` is a unique index over `InwardPaymentId`, among the rows whose state is `asking` or `booked`: the key of R14. `IX_ReturnDebit_State` is over `State` and `Since`, for the recalls that completion takes up.

### `payments.Booking`

Not changed. What its rows are, from CH6 on:

| `PaymentId` | `InwardPaymentId` | `Direction` | The booking is |
|---|---|---|---|
| There | Null | `debit` | The debit of a payment instruction, or the debit of a return instruction, which is a return debit. |
| There | Null | `credit` | The credit that sends an outward payment back. A return instruction has none. |
| Null | There | `credit` | The credit of an inward payment. |
| Null | There | `debit` | The debit of the recall of an inward payment, which is a return debit. |

### The script

```sql
-- owner: Payments
-- The return of an inward payment: return instructions, recalls, and the debits that send an inward
-- payment back (CH6).

ALTER TABLE payments.PaymentInstruction ALTER COLUMN Amount decimal(19,4) NULL;
ALTER TABLE payments.PaymentInstruction ALTER COLUMN Currency char(3) COLLATE Latin1_General_100_BIN2 NULL;
ALTER TABLE payments.PaymentInstruction ALTER COLUMN PayeeName nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL;
ALTER TABLE payments.PaymentInstruction ALTER COLUMN PayeeAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NULL;

ALTER TABLE payments.PaymentInstruction ADD
    ReturnOf nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    ReturnOfBooking nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_PaymentInstruction_Kind CHECK (
        (ReturnOf IS NULL AND ReturnOfBooking IS NULL AND Amount IS NOT NULL AND Currency IS NOT NULL
            AND PayeeName IS NOT NULL AND PayeeAccount IS NOT NULL)
        OR (ReturnOf IS NOT NULL AND DATALENGTH(ReturnOf) > 0
            AND (ReturnOfBooking IS NULL OR DATALENGTH(ReturnOfBooking) > 0)
            AND Amount IS NULL AND Currency IS NULL
            AND PayeeName IS NULL AND PayeeAccount IS NULL AND Reference IS NULL));

CREATE TABLE payments.Recall
(
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_Recall PRIMARY KEY (InwardPaymentId),
    CONSTRAINT FK_Recall_InwardPayment FOREIGN KEY (InwardPaymentId)
        REFERENCES payments.InwardPayment (InwardPaymentId),
    CONSTRAINT UQ_Recall_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_Recall_Texts CHECK (DATALENGTH(RequestId) > 0)
);

CREATE TABLE payments.ReturnDebit
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Since datetimeoffset NOT NULL,
    CONSTRAINT PK_ReturnDebit PRIMARY KEY (BookingReference),
    CONSTRAINT FK_ReturnDebit_Booking FOREIGN KEY (BookingReference)
        REFERENCES payments.Booking (BookingReference),
    CONSTRAINT FK_ReturnDebit_InwardPayment FOREIGN KEY (InwardPaymentId)
        REFERENCES payments.InwardPayment (InwardPaymentId),
    CONSTRAINT CK_ReturnDebit_State CHECK (State IN (N'asking', N'booked', N'refused'))
);

CREATE UNIQUE INDEX IX_ReturnDebit_InwardPaymentId
    ON payments.ReturnDebit (InwardPaymentId)
    WHERE State IN (N'asking', N'booked');

CREATE INDEX IX_ReturnDebit_State ON payments.ReturnDebit (State, Since);

DENY UPDATE, DELETE ON payments.Recall TO payments_module;
DENY DELETE ON payments.ReturnDebit TO payments_module;
```

The script has no `GO` line. The scripts of CH4 and CH5 needed one because each makes an index over a column that the same batch adds. This one makes its indexes over tables that the batch creates, which SQL Server takes.

`CK_PaymentInstruction_Texts` asks for the length of a payee's name. For a return instruction the name is null, the length is null, and the check passes: a check refuses a row only when its condition is false. `CK_PaymentInstruction_Kind` is what says that a payment instruction has a payee.

No key of the database ties the state of an instruction to the state of its return debit, or a return debit to the kind of its booking: each pair is in two tables. The tests assert both. No key ties `ReturnOf` to an entry: that crosses two module schemas (ADR 0001 point 34).

## Routes and wire shapes

### The return route

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. This section says what version `0.5.0` adds to it, and what the description leaves to this spec.

```
POST /v1/accounts/99-0001-0000002-000/return-instructions
  Authorization: Bearer <the secret of a credential>
  Content-Type: application/json

  {
    "instructionId": "7b1d4e9c2a5f4d3e8c6b0a1f9e2d3c4b",
    "returnOf": "1678360789cf84139e88815b3e10fd19"
  }
```

```json
{ "paymentId": "e41b7c9d02a64f1f9b3c5d6e7f8091a2", "answer": "accepted" }
```

```json
{ "paymentId": "0c9a8b7d6e5f4a3b9c2d1e0f7a6b5c4d", "answer": "rejected", "rejectionReason": "FF12" }
```

The fields of a return instruction (R3). Both are the bank's own.

| Field | Must be there | Form | Kept in |
|---|---|---|---|
| `instructionId` | Yes | An id: 1 to 35 letters, digits and hyphens | `InstructionId` |
| `returnOf` | Yes | An id: the `entryId` of the credit entry, as the feed gave it | `ReturnOf` |

The answer is that of CH4, "Routes and wire shapes". The codes of `rejectionReason` that a return instruction gets (R4):

| Code | ISO's meaning | The bank gives it when |
|---|---|---|
| `AG09` | Original payment never received | `returnOf` names no inward payment of this account. |
| `FF12` | Original payment is not eligible to be returned given its current status | The inward payment has gone back already. |
| `AM04` | Amount of funds available to cover specified message amount is insufficient | The account does not hold the money. |

What the return route answers:

| Request | Status | Kind | `detail` | Rule |
|---|---|---|---|---|
| With no good credential | `401` | `unauthenticated` | No | CH1 R19 |
| Another method than `POST` | `405` | `unknownRoute` | No | R12 |
| A query parameter | `400` | `invalidRequest` | Names the parameter | CH3 R14 |
| No `Content-Type`, or one that is not JSON in UTF-8 | `415` | `invalidRequest` | No | CH4 R9 |
| A body of more than 65,536 bytes | `413` | `invalidRequest` | No | CH4 R9 |
| A body that is not one JSON object, or has a field that is unknown, missing, twice, `null` or of another type | `400` | `invalidRequest` | Names the field | CH4 R9 |
| A value outside its form | `400` | `invalidRequest` | Names the field | R8 |
| An account that the caller may not use, or that has no feed | `404` | `unknownAccount` | No | R9 |
| An instruction id that the corporate customer used with other content, or for a payment instruction | `409` | `instructionIdReused` | No | R11, R13 |
| The backend gave no answer, another is at work on the instruction or on the inward payment, or the host has no backend | `503` | `unavailable` | No | R11, R15, R16, R36 |
| A fault | `500` | `internalError` | No | CH1 R22 |
| Everything else, a rejection included | `200` | | | R11 |

Every response carries `MyBank-Contract-Version` and `Cache-Control: no-store` (CH1 R17). The version is `0.4.0` until the commit that maps the route, and `0.5.0` from then on (CH1 R16).

### The feed

Version `0.5.0` adds no shape to the feed. This section shows the two sorts of entry (R5). The inward payment is the one of CH5, "Routes and wire shapes", with the `entryId` `1678360789cf84139e88815b3e10fd19`.

An inward payment that the customer sent back:

```json
{
  "entryId": "9c0d3b6f51e24a7d8b1f2e3a4c5d6e7f",
  "direction": "DBIT",
  "amount": { "amount": "250.00", "currency": "NZD" },
  "bookingDate": "2026-12-08",
  "valueDate": "2026-12-08",
  "kind": "ordinary",
  "endToEndId": "7b1d4e9c2a5f4d3e8c6b0a1f9e2d3c4b",
  "counterparty": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
  "reference": "INV 20417",
  "returnOf": "1678360789cf84139e88815b3e10fd19",
  "returnReason": "MS02"
}
```

An inward payment that was recalled. The payment came with no reference, so the entry has none:

```json
{
  "entryId": "2f6e8a1c4b7d4e0f9a3b5c6d7e8f9012",
  "direction": "DBIT",
  "amount": { "amount": "80.00", "currency": "NZD" },
  "bookingDate": "2026-12-08",
  "valueDate": "2026-12-08",
  "kind": "ordinary",
  "counterparty": { "name": "Kauri Freight Ltd", "account": "03-0123-0456789-000" },
  "returnOf": "5d4c3b2a19084f7e8d6c5b4a39281706",
  "returnReason": "FOCR"
}
```

What an entry of the feed is, by its fields, from `0.5.0` on:

| The entry has | It is | Since |
|---|---|---|
| `CRDT`, no `returnOf`, a `counterparty` | An inward payment | CH5 |
| `DBIT`, no `returnOf`, an `endToEndId` | The debit of a payment instruction | CH4 |
| `CRDT`, a `returnOf` and a `returnReason` | A payment that came back | CH5 |
| `DBIT`, a `returnOf`, a `returnReason` and an `endToEndId` | An inward payment that the customer sent back | CH6 |
| `DBIT`, a `returnOf` and a `returnReason`, no `endToEndId` | An inward payment that was recalled | CH6 |
| A `returnOf` and no `returnReason` | An entry by which the bank took an earlier one back | CH2 |
| None of these | A movement that no payment through the bank stands behind: the generator's, interest, tax, a hand's | CH2 |

### Operator routes

Not part of the outward contract. This section is their description (ADR 0007 point 46). The errors that every operator route shares are in CH2, "Routes and wire shapes".

**Recalling an inward payment.**

```
POST /operator/payments/recalls
  Authorization: Bearer <the secret of an operator credential>
  Content-Type: application/json

  { "requestId": "2026-12-23-recall-1", "inwardPaymentId": "7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a" }
```

| Field | Holds |
|---|---|
| `requestId` | A string that must be there: the request id, in the form of CH5 R8. |
| `inwardPaymentId` | A string that must be there: the inward payment id that the bank gave when the payment was injected. |

| The use case answers | The route answers |
|---|---|
| Recalled | `200`, `{ "outcome": "recalled" }`. The debit is booked. A repeat gets the same. |
| Not covered | `200`, `{ "outcome": "notCovered" }`. The account does not hold the money, and nothing was booked. A repeat gets the same, also when money has come in since. |
| Refused | `200`, `{ "outcome": "refused", "reason": "accountClosed" }`. The backend refused the debit for another reason than lack of money: `accountClosed`, `accountBlocked`, `unknownAccount` or `currencyDiffers` (CH10 R12). Nothing was booked, and a repeat gets the same. |
| Unknown inward payment | `200`, `{ "outcome": "unknownInwardPayment" }` |
| Already recalled | `200`, `{ "outcome": "alreadyRecalled", "state": "booked" }`, with the state of that recall's return debit: `asking`, `booked` or `refused` |
| Not arrived | `200`, `{ "outcome": "notArrived", "state": "waiting" }`, with the state of the credit: `waiting`, `settling` or `refused` |
| Already returned | `200`, `{ "outcome": "alreadyReturned" }`. The customer has sent the payment back. |
| Request id reused | `409`, `requestIdReused` |
| Try again later: the backend gave no answer, a return instruction is at work on the inward payment, another request is at work on the recall, the host has no backend, or the store did not answer (CH2 R9) | `503`, `unavailable`. The same request, sent again, leads to the one outcome. |
| A value outside its form (R22) | `400`, `invalidRequest`, with a `detail` that names the field |

**Saying that an outward payment comes back** (CH5 R12) gets one answer more (R19):

| The use case answers | The route answers |
|---|---|
| Not an outward payment | `200`, `{ "outcome": "notAnOutwardPayment" }`. The payment id is a return instruction's. |

So an operator recalls an inward payment in one request, once the window that brought it has settled.

### Configuration

CH6 adds no setting. `Payments:Completion:Interval` (CH4) is also how long a recall has been without an outcome before completion takes it up (R27).

### What the first consumer needs, and what meets it

For each need in sections 1, 4, 5 and 8 of [../consumers/mywealth.md](../consumers/mywealth.md) that is about an inward payment that goes back. "Its adapter" is the consumer's own adapter for this bank, which is not in this repository. Nothing here is built for that consumer: each row is a rule that holds for every client.

| Need | Met by | Left to its adapter |
|---|---|---|
| It returns an inward payment that it cannot identify, by the id of the line and with no payee. It keeps only a masked payer account, so the bank must find the payer (sections 1, 5 and 8). | The return route, with `returnOf` (R2, R3). The bank finds the payer in the payments module's record of the inward payment (R15, R29). | To call the return route, not the payment route. To leave out the amount, the currency and the reference that its port has for a return: a return is of the whole amount, and carries the text of the payment it sends back. |
| A return carries an instruction id, and the same id with the same content gets the first answer (section 2, rule 5). | R13. The record is kept for ever. | To send the 32-character form of its GUID, as for a payment. |
| Accepted, with the bank's payment id. | `PaymentAnswer` (R4). | |
| Rejected, with a reason. It knows "return target not found" and "insufficient funds", and treats any other as "refused". | `AG09`, `FF12` and `AM04` (R4). | To map `AG09` to "return target not found" and `AM04` to "insufficient funds". `FF12` is then "refused". |
| The outcome of a payment comes from the statement: a debit whose end-to-end id is an instruction id it sent (sections 2 and 4). | The debit entry of an accepted return instruction has the instruction id as `endToEndId` (R5). | That entry also has a `returnOf` and a `returnReason`. To class a debit by its end-to-end id first. |
| A debit whose return of points to the credit line of an inward payment, with no end-to-end id, means that the payment was recalled or dishonoured (section 4). | The entry of a recall (R5): a `returnOf`, no `endToEndId`, and `FOCR`. | |
| A return reason, as text. | `returnReason`, a code of four characters (R6). | To take a code as its text, or to map it. |

## Test list

Tests are in these projects.

- `Payments.Tests`: the domain code, with no database; the taking of a return instruction, the recall and completion, against a test database and the canned booking backend, with a `TimeProvider` that the test controls; and the operator route, with the table of `Payments` in the operator frame. A test of completion or of clearing asks for a fresh database.
- `Channels.Tests`: the return route, against a test database, with a payments module that is given the canned booking backend; and intake and the feed route, against the canned backend of CH2 and a payments module on the same test database.
- `Contract.Tests`: the checks of the contract's files, with no bank; the reference consumer, against made-up banks; and the contract tests, against the bank under test, once for each backend.
- `SchemaApplicator.Tests`, `Architecture.Tests`, `Hosts.Tests`: the script and the model, the references, and what the hosts compose.

Unless a test says otherwise: "the customer" and "the account" are those of CH4's test list; "the inward payment" is the one of CH5's test list, of 250.00 NZD from the payer `Aroha Ngāta`, account `12-3456-0123456-000`, with the reference `INV 20417`, whose credit a window has booked; "its credit" is the booking reference of that credit; "the return instruction" is one of the customer for the account, under an instruction id drawn for the test, with an entry id drawn for the test, given its credit; and "the recall" is one of the inward payment under a request id drawn for the test. A test of a rule about amounts uses JPY and KWD as well as NZD (ADR 0004 point 41).

### R1, R7 The contract's files

In `Contract.Tests`, with no bank:

- Every check of CH1 R1 to R11 runs on the real files and finds nothing.
- The description has the operation `sendReturnInstruction`, `POST /v1/accounts/{accountNumber}/return-instructions`, with the body `ReturnInstruction` and the result `PaymentAnswer`. It still has `listEntries` and `sendPaymentInstruction`. The test names no version and counts no operation.
- The request example of `sendReturnInstruction` is valid under `ReturnInstruction`, and each response example under `PaymentAnswer`, in the closed reading.
- The example `listEntries/inwardPaymentsSentBack.response.json` is valid under `EntryPage`, in the closed reading. Each of its entries with a `returnReason` is a debit entry, and has the amount and the `counterparty` of the entry that its `returnOf` names, and its `reference` when that entry has one. One of them has an `endToEndId` and `MS02`, and one has no `endToEndId` and `FOCR`.
- The description's introduction has a section "Return instructions" that lists `AG09`, `FF12` and `AM04`, and its section "Payments in the feed" lists `MS02` and `FOCR` beside the six codes of CH5 R5.
- **Values that must pass and values that must not.** `ReturnInstruction` takes the instruction of "Routes and wire shapes". It refuses one without `instructionId` and one without `returnOf`; a `returnOf` of 36 characters, an empty one, and one with `_`; and a field `payee`, a field `amount` and a field `reference`.

### R8 to R12 The return route

In `Channels.Tests`, against a test database, with an inward payment that the test recorded through the payments module and whose entry intake took in:

- The return instruction that names the entry is answered `200`, with a `paymentId` of 32 hexadecimal digits and `answer` `accepted`. The canned booking backend was asked for one debit of 250.00 NZD on the account.
- **The form.** Each answers `400`, `invalidRequest`, with a `detail` that names the field, and the store of the payments module holds nothing for it: the path `/v1/accounts/9900010000002000/return-instructions`; an `instructionId` that is empty, has 36 characters, or holds `_`; and a `returnOf` that is empty, has 36 characters, or holds a space. A body with `payee`, with `amount`, and without `returnOf` is refused by the frame, with a `detail` that names the field.
- **The account.** For an account with no feed, a feed given to nobody and a feed given to another corporate customer: `404`, `unknownAccount`, the three bodies the same but for the `traceId`, and nothing recorded.
- **Finding the entry** (R10). The payments module that the test gives the route records what it was handed. For the entry of the inward payment: its credit. For an entry id that no entry has: none. For an entry of the account that carries no booking reference, made from a movement of the canned backend: none. For the entry of the inward payment on the caller's other account, named on this account: none. For an entry above the serving limit, on a feed that the test has stopped before the page was checked: none. For a debit entry of a payment instruction: the booking reference of that debit.
- It was handed the entry id as it came, and the entry id is in no query of the payments module: the test's payments module is given the five things of R11 and no more.
- **The three outcomes** (R11). With an inward payment that has gone back: `200`, `rejected`, `FF12`. With an instruction id that was used with another `returnOf`: `409`, `instructionIdReused`, no `detail`. With a backend that says "try again later": `503`, `unavailable`, no `detail`.
- **A stopped feed.** The return instruction for an entry at or below the serving limit of a stopped feed is answered `accepted`.
- `GET` to the path answers `405`, `unknownRoute`, with `Allow: POST`.
- No response of this list holds a booking reference or an inward payment id.

### R13 to R15 Recording a return instruction

In `Payments.Tests`, with a canned booking backend that books:

- **A first instruction.** The store holds one record with the customer, the instruction id, the account number, the entry id, its credit as `ReturnOfBooking`, a payment id and the test's system time, and with no amount, no currency, no payee and no reference; one booking of the direction `debit` for the payment id; one return debit of that booking, for the inward payment; and, when the work has ended, an answer `accepted`, the state `accepted` and the return debit `booked`.
- **Recorded before the backend is asked.** The canned booking backend, when it is called, reads the store from a connection of its own: the record, the booking, the return debit `asking` and the state `received` are there, and no transaction holds a lock on them.
- **The same again** is given the same payment id and the same answer. The canned booking backend was asked once, and the store holds one record, one booking and one return debit.
- **Other content.** After the instruction, each is answered "used with other content", and the store is as it was: another account of the customer; another entry id; and a payment instruction of the customer under the same instruction id. A return instruction under the instruction id of a payment instruction is answered so too. One entry of level `Warning` for each.
- **The booking reference is not content.** The same instruction a second time, given no booking reference, is given the first answer.
- **No inward payment** (a). Each is answered `rejected` with `AG09`, written by `request`; the store holds the record, the state `rejected` and no booking for it; and the canned booking backend was not asked: no booking reference; `MB-` and 32 zeros; the booking reference of the debit of a payment instruction; that of the credit that sends a payment back; that of a return debit; and the credit of an inward payment for another account than the instruction's.
- **Gone back** (b). After the return instruction was accepted, a second one for the same inward payment, under another instruction id, is answered `rejected` with `FF12`. The store holds its record with no booking, and the backend was not asked. The same after a recall that was booked.
- **Asked for** (c). While a first return instruction waits inside the canned booking backend, a second for the same inward payment gives "try again later", and the store holds nothing of it. When the first has its answer, the second, sent again, is answered `rejected` with `FF12`.
- **After a rejection.** With a backend that refuses, the instruction is rejected with `AM04`, and its return debit is `refused`. A second return instruction for the same inward payment, with a backend that books, is accepted: the store holds two bookings and two return debits for the inward payment, one `refused` and one `booked`.
- **A rejection stands.** The instruction that was rejected with `AM04`, sent again with a backend that would book, is rejected again, with the same payment id, and the backend was not asked.
- **Another corporate customer.** The same instruction id from a second customer is another instruction.
- **Two at once.** Twenty calls at once with twenty instruction ids for one inward payment: the canned booking backend was asked for one booking reference; one call is given `accepted`; every other is given `rejected` with `FF12`, or "try again later" and no record. The same twenty again: one `accepted` and nineteen `FF12`.
- **The log.** One entry of level `Information` for the record, with the payment id and the entry id, and none that holds `Aroha` or `INV 20417`.

### R16 to R18 The debit, the answer, a stop after each step, and completion

In `Payments.Tests`:

- **The debit** is asked for on the account of the instruction, for 250.00 NZD, under the booking reference of the record. For an inward payment of `1050` JPY and one of `1.234` KWD: those amounts.
- **Refused.** The answer is `rejected` with `AM04`, the state is `rejected`, and the return debit is `refused`.
- **Try again later.** Nothing is written but the four rows of R15, and the return debit is `asking`. The next call asks the backend again, with the same booking reference.
- **One transaction.** The test reads the store the moment the call gives its answer: the answer, the state and the state of the return debit are there together. With a store that fails when the return debit is written, no answer is written.
- **Stopped after each step** (R17). The test ends the work at each row of the table "A return instruction that stops", by cancelling it or by an exception from the canned booking backend. After each, the store holds what the table says, and another return instruction for the inward payment, and a recall of it, get what the table says. The next call then brings the instruction to the answer that the table says, and the canned booking backend was never asked for a second booking reference of the instruction.
- **Completion.** The backend says "try again later" to a call. The time is moved on by one interval: completion asks the backend, which now books, and the store holds the answer `accepted`, written by `completion`, and the return debit `booked`. A call with the same instruction is then given that answer.
- **A doubt keeps the inward payment.** With a backend that says "try again later" for ten ticks, a second return instruction and a recall are told "try again later" after each. At the eleventh the backend books, and both are then told that the payment has gone back.
- **No backend.** Nothing is recorded, also for an instruction that was given no booking reference.
- **The invariants**, asserted after every test of this spec's list that writes to the store of the payments module: every return debit has a booking, which is the debit of a return instruction or the debit of an inward payment; of the return debits of one inward payment at most one is not `refused`; a return instruction that is `received` has a return debit that is `asking`; one that is `accepted` or `sent` has one that is `booked`; one that is `rejected` has one that is `refused`, or no booking at all; no return instruction is `returned`; a recall has exactly one booking and one return debit; and the invariants of CH4's and CH5's lists hold, where "every record has exactly one booking of the direction `debit`" is now said of every payment instruction.
- **The states never go back.** The calculation of R14 says yes to `asking` to `booked` and to `asking` to `refused`, and no to every other pair, among them `refused` to `asking` and `booked` to `refused`.

### R19 Sent, and never returned

In `Payments.Tests`, on a fresh database, with clearing composed as in CH5's list:

- An accepted return instruction and an accepted payment instruction are both `sent` after a window and one tick, with the window's number, and the read of the window gives two payments sent.
- **Not an outward payment.** For the payment id of a return instruction that is `accepted`, and of one that is `sent`: the use case of CH5 R12 answers not an outward payment, and the store holds no return and no new booking. For one that is `rejected`: the same. The request id is not used up: the same request id with the payment id of a sent payment instruction is recorded.
- A tick of clearing with a return debit that is `asking`, and with one that is `refused`, asks the backend for neither: the canned booking backend was asked for credits only.

### R21 to R28 Recalls

In `Payments.Tests`, with a canned booking backend that books:

- **A first request.** The store holds one recall with the inward payment id, the request id, the operator's name and the test's system time; one booking of the direction `debit` for the inward payment; and one return debit of it, `booked`. The answer is recalled. The canned booking backend was asked for one debit of 250.00 NZD on the account of the inward payment, under that booking reference.
- **Recorded before the backend is asked.** The canned booking backend, when it is called, reads the three rows from a connection of its own, with the return debit `asking`.
- **The same again** is answered recalled, and the backend was asked once.
- **Other content.** The same request id with another inward payment id: "request id reused", and the store is as it was.
- **Not covered.** With a backend that refuses: not covered, and the return debit is `refused`. The same request again, with a backend that would book: not covered, and the backend was not asked.
- **Unknown inward payment.** For an id that no inward payment has.
- **Not arrived.** For an inward payment whose clearing booking is `waiting`: not arrived, with `waiting`. After a cut-off and with a backend that says "try again later" for the credit: not arrived, with `settling`. The store holds no recall for either.
- **Already returned.** After a return instruction for the inward payment was accepted: already returned, and the store holds no recall.
- **Already recalled.** Another request id for the inward payment, after a recall that was booked: already recalled, with `booked`. After one that was not covered: already recalled, with `refused`. So with twenty calls at once under twenty request ids: one is answered recalled, and every other already recalled.
- **A no uses up nothing.** A request that was answered not arrived is sent again, under the same request id, after the window has settled: recalled.
- **After a recall that was not covered,** a return instruction for the inward payment, with a backend that books, is accepted.
- **After a return instruction that was rejected with `AM04`,** the recall, with a backend that books, is recalled.
- **Try again later.** While a return instruction for the inward payment waits inside the canned booking backend, the recall gives "try again later", and the store holds no recall. With a backend that says "try again later": the recall is recorded, its return debit is `asking`, and the log has one entry of level `Warning`.
- **The recall lock.** While the test holds the lock, a repeat gives "try again later" at once. A call whose connection the test closes leaves a lock that the next call gets.
- **Stopped after each step** (R26). The test ends the work at each row of the table "A recall that stops". After each, the store holds what the table says. The next request then brings the recall to the outcome that the table says, and the canned booking backend was never asked for a second booking reference of the recall.
- **Completion** (R27), on a fresh database. The backend says "try again later" to a recall. The time is moved on by one interval: completion asks the backend, which now books, and the return debit is `booked`. The repeat of the request is then answered recalled. A recall that has been `asking` for less than one interval is not taken up. With 120 recalls without an outcome, 100 are asked for at the first tick and 20 at the next. A failure on one does not end the tick. With no backend no tick comes.
- **JPY and KWD.** A recall of an inward payment of `1050` JPY, and of one of `1.234` KWD, asks the backend for those amounts.
- **The form.** A request id of 36 characters, and an inward payment id with `_`, are refused before anything is read.
- **The counter** `mybank.payments.recalls.answered` went up by 1 for each outcome that was written, with its attribute, and not for a no.
- **The log** has an entry of level `Information` for the recall and for its outcome, and none holds a payer's name, a payer's account or a reference.

### R29 What is known of a booking

In `Payments.Tests`:

- For the booking reference of a return instruction's debit: the account number, `debit`, 250.00 NZD, the instruction id as the end-to-end id, the payer's name and account, `INV 20417`, its credit as the booking it returns, and `MS02`.
- For the booking reference of a recall's debit: the same, with no end-to-end id and with `FOCR`.
- For an inward payment with no reference: no reference, for both.
- Each is known while its return debit is `asking`, and the same when it is `booked` and when it is `refused`.
- For the credit of the inward payment, after it went back: what CH5 says, unchanged. For the debit of a payment instruction: what CH4 says.
- For three references, of a return instruction's debit, of a recall's debit and one that is not known: three answers, in the order asked.

### R30 The operator route

In `Payments.Tests`, with the table of `Payments` in the operator frame and a test database:

- `POST /operator/payments/recalls` with the body of "Routes and wire shapes" answers `200`, with `recalled`, and again the same. `RequestedBy` is the name of the credential.
- It answers `notCovered`, `unknownInwardPayment`, `notArrived` with the `state`, `alreadyReturned` and `alreadyRecalled` with the `state`, each as R23 and R24 say.
- With another inward payment id under the same request id it answers `409`, `requestIdReused`, with no `detail`. With a backend that says "try again later" it answers `503`, `unavailable`.
- Without `inwardPaymentId`, with a field `amount`, and with a request id of 36 characters, it answers `400`, `invalidRequest`, with a `detail` that names what was wrong, and the store holds no recall.
- With no good credential it answers `401`, and nothing is written. `GET /operator/payments/recalls` answers `405`, `unknownRoute`, with `Allow: POST`.
- `POST /operator/payments/returned-outward-payments` with the payment id of a return instruction answers `200`, `notAnOutwardPayment`.
- No response of this list holds the text of a booking reference.
- The test of the tables (CH2 R61) passes: the route is under `/operator/payments/`, and has its row in `docs/operator-routes.md`.

In `Hosts.Tests`: at the contract's address the path answers `404` with no body.

### R31, R32 The script

In `SchemaApplicator.Tests`, by the tests that are there: the script keeps SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the model of `Payments` agrees with the database (CH2 R13).

In `Payments.Tests`, as `mybank_payments`:

- A return instruction, a recall and a return debit are inserted. An `UPDATE` of the recall is refused with SQL Server's error 229, and so is a `DELETE` of it. A `DELETE` of the return debit is refused, and an `UPDATE` of its state succeeds. An `UPDATE` of the return instruction is refused.
- A payment instruction, its debit, its state and its answer, written as CH4 writes them, are still taken.
- The database refuses: a return instruction with an amount, with a payee, and with a reference; one with an empty `ReturnOf`; a payment instruction with no payee, with an empty payee's name, with an amount of zero, and with a `ReturnOfBooking`; a return instruction under an instruction id that the corporate customer has a payment instruction under; a second recall of one inward payment; a second recall under one request id; a second debit booking for one inward payment; a return debit for a booking reference that no booking has; one in the state `done`; and a second return debit of one inward payment that is `asking` while the first is `asking` or `booked`.
- After the first return debit of an inward payment is `refused`, a second is taken. The first then cannot be made `asking` again.

### R33, R34 Intake, and the feed

In `Channels.Tests`, with the canned backend, a payments module on the same test database, and inward payments, return instructions and recalls that the test recorded through it:

- **An inward payment that the customer sent back.** After the entry of the inward payment's credit, a debit movement that carries the booking reference of the return instruction's debit becomes an entry whose return of is the credit entry's entry id, with the return reason `MS02`, the instruction id as the end-to-end id, the payer as the counterparty and `INV 20417`. The statement balance after it is the one before the credit.
- **An inward payment that was recalled.** The same for the debit of a recall, with no end-to-end id and with `FOCR`.
- **No reference.** For an inward payment with no reference, the debit entry has none.
- **In one page.** The credit and the debit that sends it back, in one page: both are taken in.
- **`itemReturnsUnknown`.** The debit of a recall on a feed that has no entry for the credit: nothing of the page is taken in, the position has not moved, and the feed is stopped with that reason.
- **The booking still has to fit.** The debit of a return instruction as a movement of 250.01, and as a credit: `itemBookingDiffers`.
- **Undone.** After the credit and the debit that sends it back, an undoing of the debit is taken in: a credit entry whose return of is the debit entry, with no return reason and none of the payment's details. An undoing of the credit is taken in too.
- **Each piece of activity once.** The same page again appends nothing.
- **The page of the feed** (R34). The two debit entries are written as "Routes and wire shapes" shows them. No field is `null`, and no response holds a booking reference. A page with these entries is valid under `EntryPage` in the closed reading.

These tests need no change of `Channels`. Each is shown to assert, by one expected value changed and not committed.

### R35, R36 The hosts

In `Hosts.Tests`, with a stand-in as Fineract:

- **End to end.** With a corporate customer, a feed and the account given: an inward payment is injected and a window is asked for, and the feed route gives its credit entry. The return instruction that names that entry, sent to `bank-api`, is answered `accepted`. The stand-in holds one withdrawal of 250.00 whose external id has the form of a booking reference. Within a few ticks of `bank-worker` the feed route gives a debit entry whose `returnOf` is the credit entry, with the instruction id as `endToEndId` and `MS02`.
- **A recall, end to end.** A second inward payment is injected and a window settles. The recall at the operator listener answers `recalled`, the stand-in holds one more withdrawal, and the feed route gives a debit entry with `FOCR` and no `endToEndId`.
- **Completion in the host.** The stand-in gives no response, and a recall answers `503`, `unavailable`. The stand-in answers again: within a few intervals of one second the stand-in holds one withdrawal for the recall, and the same request answers `recalled`.
- **No backend.** `bank-api` with no `Backend__Name` answers a return instruction `503`, `unavailable`, and `payments.PaymentInstruction` holds no row. The recall answers `503`, `unavailable`, and `payments.Recall` holds no row.

### R38, R39 The reference consumer

In `Contract.Tests`, with a made-up bank, as in CH3 to CH5:

- It sends a return instruction as JSON by the description, and after a result holds the answer with the instruction. After an error it holds no answer, and sends the same bytes again.
- **It refuses** a second answer with another `paymentId`, and a `paymentId` that it holds for a payment instruction.
- It takes a page with an inward payment and the debit entry by which the customer sent it back, and one with an inward payment and the debit entry of a recall.
- **It refuses**: a debit entry with a `returnReason` whose `returnOf` names a debit entry; one whose `returnOf` names a credit entry that has a `returnOf`; one whose `returnOf` names a credit entry with no `counterparty`; the debit of an inward payment of 250.00 with the amount 249.99, with another counterparty's account, and without the `reference` that the credit entry has; such a debit entry with an `endToEndId` that it never sent; one with the `endToEndId` of a return instruction that it holds for another entry; one with the `endToEndId` of a return instruction that it holds as rejected; two debit entries with a `returnReason` that name one credit entry; two debit entries with one `endToEndId`; and a credit entry with a `returnReason` whose `returnOf` names a debit entry that has a `returnOf`.
- It takes an entry with a `returnOf` and no `returnReason` that names a credit entry which another entry returns with a `returnReason`.
- It takes a `returnReason` and a `rejectionReason` that it does not know.
- It names the inward payments that have gone back, each with its reason and with the return instruction that sent it or none.

### R2 to R7, R37 An inward payment that goes back, as a client sees it

In `Contract.Tests`, against the bank under test. Each test makes its accounts in the test backend with a credit of 1,000.00, starts their feeds and gives them to `first` through the operator routes, injects its inward payments and asks for its windows through the operator routes, and sends and pulls with the reference consumer.

- **Accepted.** The inward payment's credit entry has come. The return instruction that names it is answered `accepted`, with a payment id. The feed gains a debit entry of 250.00 whose `returnOf` is the credit entry, with the instruction id as `endToEndId`, the payer as `counterparty`, `INV 20417` as `reference` and `MS02` as `returnReason`, repeated as CH3 R32 says. The statement balance after it is 1,000.00, which is the balance the test backend tells. The reference consumer names the inward payment as gone back, with `MS02` and the instruction.
- **No window is needed.** No window is asked for after the return instruction, and the debit entry comes.
- **The same again.** The same bytes a second time, and a tenth: the same answer, with the same payment id. The count of CH4 R52 is two, the credit and one debit, and the feed has one debit entry for the instruction.
- **`instructionIdReused`.** The same instruction id with the entry id of a second inward payment; on the caller's other account; and as a payment instruction. A return instruction under the instruction id of a payment instruction that was sent before. Each answers `409`. After each, the first instruction, sent again, still gets its answer.
- **`AG09`.** A return instruction is answered `rejected`, with `AG09` and a payment id, for each of: an entry id that no entry has; the entry of the credit that the test backend made; the debit entry of a payment instruction; the credit entry by which a payment came back; the debit entry by which an inward payment went back; and the credit entry of an inward payment on the caller's other account. Sent again, each gets the same answer with the same payment id. The count of CH4 R52 does not move, and no entry ever carries one of their instruction ids: the test pulls to an empty page after a later instruction's entry has come.
- **Once.** A second return instruction for the same credit entry, under another instruction id, is answered `rejected` with `FF12`. The feed has one debit entry that names the credit entry.
- **`AM04`.** On an account with 100.00, after an inward payment of 250.00 and a payment instruction of 300.00, a return instruction for the inward payment is answered `rejected` with `AM04`. Sent again, the same. After a second inward payment of 250.00 has arrived, a return instruction for the first under a new instruction id is answered `accepted`.
- **A recall.** After a second inward payment has arrived, with no reference, the recall is answered `recalled`. The feed gains a debit entry whose `returnOf` is its credit entry, with the payer as `counterparty`, no `reference`, no `endToEndId`, and `FOCR`. The same request again is answered `recalled`, and the count of CH4 R52 has moved by one. A return instruction for that credit entry is then answered `rejected` with `FF12`.
- **A recall after a return.** The recall of an inward payment that the client has sent back is answered `alreadyReturned`, and no entry comes for it.
- **A recall before the window** is answered `notArrived`. After the window has settled, the same request is answered `recalled`.
- **A recall that is not covered.** On an account with 100.00, after an inward payment of 250.00 and a payment instruction of 300.00, the recall is answered `notCovered`, and again the same. No entry comes for it. After more money has arrived, a return instruction for the inward payment is answered `accepted`.
- **`unknownAccount`.** With the credential `first`: an account that is given to `second`, and one that has no feed. The bodies differ in nothing but the `traceId`.
- **Another corporate customer** cannot send back what is not its own: `second` names, on its own account, the credit entry of an inward payment of `first`, and is answered `rejected` with `AG09`. The account of `first` has no new movement.
- **`invalidRequest`.** A body with a field `payee`; one with a field `amount`; one without `returnOf`; a `returnOf` of 36 characters; `"returnOf": null`; a `?force=true`; `Content-Type: text/plain`, which is `415`; and a body of 70,000 bytes, which is `413`. Each has the status of its case, and after each the same instruction id, sent well, is answered `accepted`: nothing was used up.
- **A stopped feed takes return instructions.** The hook of CH3 R30 stops the feed after the credit entry was pulled. The return instruction is answered `accepted`. The pull at the end of the feed gets `feedStopped` until the hook puts the balance right, and then the debit entry.
- **The other currency.** An inward payment in USD on the caller's USD account goes back: its debit entry is in USD, and the NZD account has no new entry.
- **A method the route does not have.** `GET` to the return route answers `405`, `unknownRoute`, with `Allow: POST`.
- **Sent, and never returned.** After a window has settled, the operator's request that the return instruction comes back is answered `notAnOutwardPayment`, and no credit entry ever comes for it.
- **Every answer is checked.** Each `200` of the return route is valid under `PaymentAnswer` in the closed reading, every page is valid under `EntryPage` (CH3 R33), and every response of the contract carried `MyBank-Contract-Version` with the landed version.
- **No backend's word.** No response of the contract in this list holds the text of a booking reference, an inward payment id, a window number or the name of a backend.

With a bank under test of its own:

- **An answer that is lost.** With the hook of CH4 R52, the return instruction gets `503`, `unavailable`. Sent again, it is answered `accepted`. The count has moved by one, and one debit entry comes.
- **The backend goes away.** The return instruction gets `unavailable`, and again a second time. The feed is served meanwhile. The backend comes back: the same instruction is answered `accepted`, and its debit entry comes.
- **Completion answers.** The backend is away, the return instruction gets `unavailable`, and the backend comes back. The test does not send again: the debit entry comes all the same.
- **A doubt keeps the inward payment.** The backend is away, and the recall gets `503`, `unavailable`. A return instruction for the same credit entry gets `unavailable` too. The backend comes back. Without another request of the operator, a debit entry with `FOCR` comes. The return instruction, sent again, is then answered `rejected` with `FF12`, the recall, sent again, is answered `recalled`, and the count has moved by one.
- **Both hosts stop and start.** After an accepted return instruction the hosts are stopped and started. The same instruction gets the same answer with the same payment id, and the reference consumer goes on from its cursor.

### R41

In `Contract.Tests`, with no bank:

- `listEntries` has examples, and each is valid under `EntryPage` in the closed reading. The test passes with five examples and with six.

### R40, R42, R43

No automated test of their own, beyond the run of CH3 R35 with the rules of R39. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The four `curl` requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, give it the account, and issue a credential for it.
2. The requests of CH5, "Injecting an inward payment" and "Asking for a settlement window", make the inward payment of 250.00 arrive. The feed ends with its credit entry, and the statement balance of the last page is 390,859.25.
3. The request of "The return route", with the `entryId` of that credit entry as `returnOf`, answers `200`, `accepted`, with a payment id. Sent again, it answers the same, with the same payment id.
4. Within a minute, and with no window asked for, the feed ends with a debit entry of 250.00 whose `returnOf` is the credit entry, with the instruction id as `endToEndId`, `Aroha Ngāta` and her account as `counterparty`, `INV 20417` as `reference` and `MS02` as `returnReason`. The statement balance is 390,609.25, which is what Fineract gives for the account.
5. The same instruction id with another `returnOf` answers `409`, `instructionIdReused`. A new instruction id with the same `returnOf` answers `200`, `rejected`, `FF12`. A new instruction id whose `returnOf` is the debit entry of step 4 answers `rejected`, `AG09`.
6. The request of "Recalling an inward payment", with the `inwardPaymentId` of step 2, answers `alreadyReturned`.
7. A second inward payment, of 80.00, is injected. Its recall answers `notArrived`, with `waiting`. A window is asked for and read until it is `settled`. The same recall now answers `recalled`, and again the same.
8. Within a minute the feed ends with a credit entry of 80.00 and a debit entry of 80.00 whose `returnOf` is that credit entry, with `FOCR` and no `endToEndId`. The statement balance is 390,609.25 again. A return instruction for that credit entry answers `rejected`, `FF12`.
9. The search of the account's transactions, by a request of `legacy/README.md`, shows two withdrawals, of 250.00 and of 80.00, each with an external id that begins with `MB-`, beside the two deposits.
10. A third inward payment arrives, by a window. `stop`, by the legacy tooling. A return instruction for its credit entry answers `503`, `unavailable`. `start`. Within two minutes, with no request sent, the feed has the debit entry, and the instruction sent again answers `accepted`. Fineract holds one withdrawal for it.
11. `git status` shows no new file, and no file of the repository holds a secret.
12. The legacy bank is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root, after every commit but a red one. No step changes anything under `legacy/`.

Done before this spec was accepted, in the change that brings it to `master`: R41. It is a change to one test under `tests/Contract.Tests/`, and it changes no check and no production code. It has no red of its own: the test was shown to pass on the five examples of `0.4.0`, and then on the six. Without it the example of an inward payment that went back does not pass `build-and-test`. The spec was written as a docs task, which changes nothing outside `docs/`, and the user agreed on 2026-12-23 that this change carries the test.

1. **The tables of a return and their rights** (R31, R32). The red commit has the script without its two `DENY` lines and without the unique index of `payments.ReturnDebit`, the model, and the tests of the database, which fail because an update of a recall succeeds and a second return debit that is `asking` is taken. The green commit adds them.
2. **Recording a return instruction** (R13 to R15, and R20 for the record). The work of this step records, rejects with `AG09` and `FF12`, and gives "try again later" for an instruction with no answer. A payment instruction under the instruction id of a return instruction is "used with other content". CH4 R18 and R19 change here. Red, then green.
3. **The debit of a return instruction, its answer, and a stop after each step** (R16 to R18, and R20 for the answer). Completion needs no change, and its tests say so. CH4 R21 changes here. Red, then green.
4. **A return instruction is sent, and never returned** (R19). CH5 R12, R13 and R15 change here. Red, then green.
5. **A recall: recording it, its debit, its outcome and a repeat** (R21 to R26, and R28). Red, then green.
6. **Completion takes up a recall** (R27, and R35 for `bank-worker`). CH4 R24 changes here. Red, then green.
7. **What is known of a return debit** (R29). CH4 R26 and CH5 R22 change here. Red, then green.
8. **Intake and the feed, as they are** (R33, R34). No red: no production code changes. Each test is shown to assert, by one expected value changed and not committed.
9. **The operator route of a recall** (R30, and R35 and R36 for `bank-api`). The table, the answer `notAnOutwardPayment` of the route of CH5, and `docs/operator-routes.md`. Red, then green.
10. **The contract's files** (R1, R7). No red: the files they read came with this spec.
11. **The reference consumer sends return instructions, and knows an inward payment that went back** (R38, R39), against made-up banks. CH5 R36 changes here. Red, then green.
12. **The return route** (R2 to R12, R35 and R36 for `bank-api`, R37, and the contract tests). The route joins the route table, `bank-api` composes the taking of a return instruction, and the landed version becomes `0.5.0`, in `Channels` and in `docs/contracts/README.md` (CH1 R16). The red commit has the tests of the route in `Channels.Tests` and the contract tests, which fail on `404`, `unknownRoute`. This is the commit after which the description and the code agree (CH1 R28).
13. **Wiring: how to work** (R40, R42, R43). The root `README.md`, and the twelve steps shown by hand.

Packages used: none that the projects do not have.

CH6 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.5.0`, the changelog, the three examples of `sendReturnInstruction`, and "Described". "Landed" stays `0.4.0`. |
| Before this spec was accepted | `docs/contracts/`, [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | The example `listEntries/inwardPaymentsSentBack.response.json`, and its line in the changelog. CH3's test list, "R1, R6": the test counts no example (R41). |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Return instruction" and "Return debit". Changed rows: "Return of an inward payment", "Recall", "Return", "Return reason", "Rejection reason", "Instruction id", "Idempotency record", "Payment id", "Completion", "Inward payment", "Payer", "Sent", "Simulated clearing" and "Reference consumer". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, row 25: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec was accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Points 2 and 4: a return instruction is kept beside payment instructions, with the entry id as the client sent it and the booking reference that the channel layer found; a recall, and the debits that would send an inward payment back, each with a state. Points 44 and 46: a return instruction shares the instruction ids of payment instructions, and its content is the account and the entry id. Points 45 and 48: two rejections that need no backend; a recall is answered in `bank-api`, and completion finishes one that was left without an outcome. Point 50: the state of a return debit. |
| When this spec was accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 49: two more codes of a rejection and two more return reasons, which the bank gives itself. Point 48: the fields of a return instruction are the bank's own. |
| When this spec was accepted | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), Amendments | Points 23, 33 and 36, as first used: the route of a recall asks a backend in the request, and tells the outcome again when the request is sent again. |
| When this spec was accepted | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the row on returning an inward payment names the route, what it takes and what it answers, and the row on the five reasons names the three codes of R4. |
| When this spec was accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | Section 3, step 5 of the closing demo: the window that brings the second inward payment before it is recalled. Section 7, row 25, section 9 and the tracking table. "Current work". |
| Step 1 | [ch4-payment-instructions.md](ch4-payment-instructions.md) | The table `payments.PaymentInstruction`: the columns that may be null, the two new columns and the check (R31). |
| Step 2, step 3 | [ch4-payment-instructions.md](ch4-payment-instructions.md) | R18, R19 and R21: an instruction id is used by either kind of instruction; what the answer of a return instruction also writes (R13, R16). R5: the three codes of R4. |
| Step 4 | [ch5-simulated-clearing.md](ch5-simulated-clearing.md) | R12, R13 and R15, and the route's table of answers: a return instruction is sent, and is not an outward payment (R19). |
| Step 5, step 6 | [ch5-simulated-clearing.md](ch5-simulated-clearing.md), [ch4-payment-instructions.md](ch4-payment-instructions.md) | CH5 R7: the fourth thing an operator does (R21). CH4 R24: completion takes up a recall (R27). The table `payments.Booking`, in both: what the debit of an inward payment is (R31). |
| Step 7 | [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md) | CH4 R26 and CH5 R22: what is known of a return debit (R29). CH5 R5: the two return reasons that the bank gives itself (R6). |
| Step 8 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch4-payment-instructions.md](ch4-payment-instructions.md) | "The fields of a statement entry", and the table `channels.StatementEntry` of CH4: a debit entry may carry a payer as its counterparty, a return of and a return reason (R33). |
| Step 9 | [../operator-routes.md](../operator-routes.md) | The route of R30, with its `curl` request. |
| Step 11 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md), [ch4-payment-instructions.md](ch4-payment-instructions.md), [ch5-simulated-clearing.md](ch5-simulated-clearing.md) | CH3 R34, CH4 R53 and CH5 R36: what the reference consumer now sends and knows (R38, R39). |
| Step 12 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | R4, and the table "The fields of an entry": which entries carry `endToEndId`, `returnOf` and `returnReason` from CH6 on (R5). |
| Step 12 | `docs/contracts/README.md` | "Landed" is `0.5.0`. |
| Step 13 | Root `README.md` | What R43 lists. |
| When CH6 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
