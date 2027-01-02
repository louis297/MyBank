---
title: "CH4: Payment instructions"
status: accepted
language: en
created: 2026-12-22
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
  - docs/consumers/mywealth.md
  - docs/contracts/README.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/co2-the-change-of-backend.md
---

# CH4: Payment instructions

The fifth item of the [CH roadmap](../roadmaps/ch-channel-layer.md) in the order of building. It relies on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for what an instruction id, an idempotency record and a booking reference are, on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for how a route and its fields are written, on [ADR 0003](../adr/0003-clock-and-business-date.md) for what the backend port tells a caller, on [CH3](ch3-the-statement-feed.md) for the corporate customer, the route's frame and the contract tests, on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) for the port and intake, on [CH9](ch9-the-fineract-adapter-reading.md) for the Fineract adapter, and on [LG6](lg6-verifying-fineracts-behaviour.md) for what Fineract does with a write.

## Summary

CH4 gives the outward contract its first route that takes an instruction, and the payments module its first code: a corporate customer's system sends a payment instruction, and is answered accepted or rejected in the same request. With it the bank writes to a backend for the first time.

It adds:

- the contract change to version `0.3.0`: the route that takes a payment instruction, the instruction, the answer, and the reasons of a rejection. It is written with this spec, in [../contracts/v1/](../contracts/v1/), and is accepted with it (ADR 0006 point 14);
- in `Primitives`: the reading of an amount from text;
- in the frame of CH1: a route with the method `POST`, whose body the frame reads;
- in `Payments`: the first tables of the `payments` module schema, the idempotency record, the booking reference, the answer given in the request, and completion, the work of `bank-worker` that brings an instruction left without an answer to one;
- the booking side of the backend port, in `Backends.Port`, and the booking reference on a movement;
- in `Backends.Fineract`: a booking as a deposit or a withdrawal that carries the booking reference as its external id, and the reading of that reference back;
- in `Channels`: the route, which checks the account and hands the instruction to the payments module; and in intake, the asking of the payments module for what it knows of a booking, which is copied onto the entry;
- five columns on a statement entry: the booking reference, the end-to-end id, the counterparty's name and account, and the reference;
- under `tests/`: `Payments.Tests`, the stand-in's bookings, the legacy-bank checks that write, the sending of instructions by the reference consumer, and the contract tests of what a consumer relies on of an instruction.

When CH4 has landed, the repository has these new files and projects, and `Payments` has its first code:

```
database/schema/
  0004_payment_instructions.sql
  0005_entry_payment_details.sql
docs/contracts/v1/examples/sendPaymentInstruction/
  *.request.json
  *.response.json
tests/
  Payments.Tests/MyBank.Payments.Tests.csproj
```

After CH4 an accepted instruction is debited and has its debit entry. It goes nowhere yet: that is CH5.

It leaves these to later items:

- sending an accepted payment on through clearing, the states of a payment after it was accepted, a returned outward payment, an inward payment, and a payee at this bank: CH5;
- the return of an inward payment, which names an entry and no payee, and a recall: CH6. Its instruction id is unique in the same way, and it finds the idempotency record here;
- the mechanism of a credential: CH7;
- what the bank reports of instructions that have no answer, beyond a log entry and a counter: CH7;
- a rejection because the account is closed or blocked, is not in the backend, or has another currency: CH10 ([CH roadmap](../roadmaps/ch-channel-layer.md), section 5). The corporate accounts of the legacy bank are never closed (LG3 R6);
- the new-core adapter's booking: [MG1](mg1-the-new-core-as-the-second-backend.md) R22 to R26;
- a limit on how often a client may call, and a limit on an amount: when one is needed.

### The choices the roadmap left

The CH roadmap left these to this spec (item CH4, and section 7, rows 20 and 21).

| Choice | Decided | Rule |
|---|---|---|
| The route | `POST /v1/accounts/{accountNumber}/payment-instructions`. The account is in the path, as it is for the feed. | R2 |
| The fields of an instruction | `instructionId`, `amount` and `payee` with `name` and `account`, which must be there, and `reference`, which may be left out. No date: an accepted instruction is debited at once. | R3 |
| The answer | `paymentId`, and `answer`, a closed enumeration of the bank's own words `accepted` and `rejected`. With `rejected`, `rejectionReason`. | R4 |
| The reasons of a rejection | ISO 20022's codes for status reasons, as an open set. CH4 gives one: `AM04`, the account does not hold the money. | R5 |
| The checks of a payee (row 21) | None, beyond the form of its two texts. The bank does not look at the spelling or the check digits of a payee's account, and does not ask whether it exists. A payee that cannot be paid is found in clearing, and the money comes back as a return (CH5). | R11 |
| What "the same content" compares | The account, the amount as money, the payee's name, the payee's account, and the reference. | R18 |
| How the Fineract adapter carries a booking reference (row 20) | As the external id of the savings transaction, and in no other place. No `Idempotency-Key`. The adapter looks for the reference before every write. | R35, R36 |
| The form of a booking reference | `MB-` and 32 hexadecimal digits in lower case. An external id in that form is the bank's own. Any other, a generator reference among them, is none. | R16, R40 |
| Where the adapter reads a booking reference back | From the transaction itself, read by its id: one read more for each deposit and each withdrawal of a page. | R40 |
| The booking side of the port | One operation: a debit or a credit of one account, for an amount, under a booking reference. Three answers: booked, refused with a reason, try again later. It carries no date and no text. | R30 to R33 |
| Which refusals the Fineract adapter knows | One: a withdrawal that the account does not cover. Every other refusal of Fineract is "try again later", and is logged as an error. | R39 |
| After how long `bank-worker` takes up an instruction with no answer | One interval of completion after it was received: one minute, unless the configuration says otherwise. It is asked again at every tick until the backend answers. | R24 |
| Two requests at once | One writes the record. Only one request, or completion, is at work on an instruction at a time, under an application lock. The other gets `unavailable`, and the answer when it comes again. | R17, R20 |
| The state of an instruction | A row of its own, apart from what was received and what was answered: `received`, `accepted` or `rejected`. Completion finds its work by it. CH5 adds the states after `accepted`. | R23 |
| What stops a feed | Three more items cannot be taken in: a booking reference the payments module does not know, one whose booking is not the movement's, and one that another entry carries. | R45 |

### What was found while this spec was written

Fineract was read on 2026-12-22, through its API, on a legacy bank whose business date was 2026-12-06. Only `GET` requests were sent, and Fineract's own description of its API was read for the fields of one request.

- **A transaction read by its id shows its external id.** `GET /savingsaccounts/1/transactions/1` gave the first deposit of the account `99-0001-0000002-000` with `"externalId":"GEN-20261101-00105"`. `GET /savingsaccounts/8/transactions/1279`, an interest posting, gave a transaction with no member `externalId` at all. What a journal entry says of its transaction has no external id (CH9 R15), so this is where the adapter reads a booking reference back (R40). LG6 gives the route and the shape, and has no rule for the member that is absent: it gains one, with its behaviour check, in the first step of the build (R42).
- **A journal entry could carry the reference, and this spec does not use it.** Read with `transactionDetails=true`, the entry of a deposit carries `paymentDetails` with `accountNumber`, `checkNumber`, `routingCode`, `receiptNumber` and `bankNumber`, each an empty text in the baseline, and Fineract's description lists `receiptNumber` among the fields of a deposit. A booking reference sent as the receipt number as well might come back with the journal, at no read more. It was not seen to come back, since that takes a write. Fineract keeps no receipt number unique. And the reference would then be kept in two fields that can differ. So the external id is the one carrier, and R40 pays one read for each movement. A later item may change that by a rule of LG6 and a change to R40.
- **A refusal is not remembered behind the port.** ADR 0005 point 47 says that a repeated request gets the outcome of the first. That holds for a booking that was made: its external id is there for good (LG6 R24, R26). A refused withdrawal leaves nothing (LG6 R30), and the same request can be booked a minute later, when money has come in. Only an `Idempotency-Key` would remember the refusal, and the roadmap's row 20 keeps the key out for good reasons (LG6 R29, R57). So the payments module is what remembers a refusal: its recorded answer. For that to be safe, nothing may ask the backend for a booking after a rejection was recorded, and no two may ask for the same booking at once. R20 keeps both with one application lock. ADR 0005 is amended.
- **A resend while the first request is still at work gets `unavailable`.** ADR 0005 point 46 says that the bank "goes on from the record and answers". It does, unless another request or completion holds the lock of R20 at that moment. The resend is then told to come again, and it gets the first answer then.
- **The currency of a booking has to be the account's.** Fineract takes a number and books it in the currency of the account's product. An amount of USD sent to an account in NZD would be booked as NZD. The route refuses an instruction in another currency than the feed's (R12), and the adapter reads the account's currency before it writes (R37), so that neither guard is the only one.
- **Fineract asks for a payment type with every deposit and withdrawal** (LG6 R44). The image brings one named `Money Transfer` (LG3 R22), and the adapter finds its id by that name, as the generator does.
- **No rule of LG6 says what Fineract answers to a booking on a closed account.** The baseline has closed accounts, and a read cannot try one. The corporate accounts are never closed (LG3 R6). So the adapter has no rule for it: such a refusal is "try again later", like every refusal it does not know, and the instruction stays without an answer until a person acts (R39, and "What these rules do not see"). [CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R7 and R8 gave it one: LG6 R71.
- **`Payments` cannot check an account number.** It may not reference `Core.Accounts` (ADR 0001 point 5), where the rules of an account number will live, and a payee's account may be at any bank. The contract already says that a counterparty's account "has no fixed spelling" (`0.2.0`). So there is no check, and no reason `AC01` at the door.
- **A GUID with hyphens is no instruction id.** It has 36 characters, and an id has at most 35 (ADR 0006 point 51). The first draft of an example had one, and the checks of CH1 refused the file. [../consumers/mywealth.md](../consumers/mywealth.md) already says that the first consumer sends the 32-character form.
- **One test of CH3 names the version `0.2.0`.** "The described version is `0.2.0`, and the description has one operation" was true when CH3 landed. With the contract change of this spec in the tree that test failed, and no other: every check of CH1 R1 to R11 passes on the new files, and so does every proof of them. R55 changed the test before this spec was accepted (see "Behaviour commits").
- **Intake asks the payments module outside its transaction.** A transaction of `channels` cannot read `payments` (ADR 0002 point 32), and nothing inside a transaction waits for another connection (ADR 0002 point 38). What the payments module says of a booking reference never changes, so it can be asked before the page's transaction begins (R43).
- **The state of an instruction is small in CH4.** Whether an instruction has an answer could be read from the two append-only tables. Finding the few without an answer among all that ever were is a read that grows with the bank, so a row of its own holds the state, and an index finds the work (R23). ADR 0005 point 50 asked for the state to be kept apart in any case.
- **The names of ISO's elements were held against copies of ISO's schemas.** ISO's own site answers an automated request with `403`, as it did for CH3, so ISO's files themselves were not read. Two copies of the schema of `pain.001.001.09`, kept in two repositories, give one structure: below `PaymentInformation/CreditTransferTransactionInformation` there are `PaymentIdentification/EndToEndIdentification`, of 35 characters; `Amount/InstructedAmount`, which is an `ActiveOrHistoricCurrencyAndAmount`; `Creditor/Name`, of 140; `CreditorAccount/Identification/Other/Identification`, of 34; and `RemittanceInformation/Unstructured`, of 140. Each path of the contract change exists, with the greatest length the contract gives, and none had to be corrected. A schema has only ISO's short tags, and the names in words were read from an annotated copy of a usage guideline. For `pain.002.001.10` one text of the schema was found, in three repositories: below `OriginalPaymentInformationAndStatus/TransactionInformationAndStatus` there are `StatusReasonInformation/Reason/Code`, of 1 to 4 characters, and `AccountServicerReference`, of 35. The code `AM04` is `InsufficientFunds` in a copy of ISO's external code sets of the third quarter of 2025: "Amount of funds available to cover specified message amount is insufficient".
- **The payment id takes ISO's account servicer reference.** In `pain.002.001.10` that element is the reference "as assigned by the account servicing institution, to unambiguously identify the instruction", which is what a payment id is. The entry id took the element of the same name in `camt.053.001.08` (CH3). The definition was read in one copy that is not ISO's own. The user accepted the element with this spec.
- **ISO has a status for an instruction, and the answer does not use it.** `TransactionStatus` of `pain.002.001.10` holds codes such as `ACCP`, `ACSP` and `RJCT`. None of the accepted ones means "the account has been debited", which is what the bank's `accepted` promises (ADR 0005 point 48). So `answer` holds the bank's own two words, as ADR 0006 point 59 already writes them.
- **Two codes of ISO say "account closed" for the payer's side**, `AC04` and `AC05`. CH4 gives neither. CH10, which first rejects for a closed account, chooses.

## Rules

The words of CH1, CH2, CH3 and CH9 hold here: a contract path, the frame, the route table, a problem; activity, an item, a movement, a page, a run, a tick, the canned backend; the caller, the bank under test, the test backend, the reference consumer; the adapter, a read, a refusal, an error code, the stand-in, a canned response, a legacy-bank check. Words added below.

- The **payment route** is the route of R2. An **instruction** is a payment instruction, as R3 has it.
- The **content** of an instruction is what R18 compares.
- The **record** of an instruction is the row that says what was received (R17).
- An **answer** is accepted, or rejected with a reason. An error is not an answer.
- A **booking** is one debit or one credit of one account that the payments module asks a backend to make, under a booking reference.
- A **write** is one `POST` request that the adapter sends to Fineract. A **look** is the read of R36.
- The **instruction lock** is the lock of R20.
- **Completion** is the work of R24.
- The **canned booking backend** is an implementation of the booking side of the port that lives in `Payments.Tests`. A test says what it answers, and reads what it was asked.

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.3.0`.** The contract change of this spec is four things in `docs/contracts/`: the description at `0.3.0`, the entry `0.3.0` of the changelog, the examples in `v1/examples/sendPaymentInstruction/`, and `0.3.0` under "Described" in the table of versions. They are written with this spec and are a build contract when this spec is accepted. The description is the source of truth for the route and its shapes. Where the two disagree on a shape, the description is right and this spec is corrected. | ADR 0006 points 14 and 69; CH roadmap, principle 1 | Contract tests (CH1 R1 to R11) |
| R2 | **The route** is `POST /v1/accounts/{accountNumber}/payment-instructions`, with the `operationId` `sendPaymentInstruction`. `accountNumber` is the account to pay out of, in the one spelling of the schema `AccountNumber`. It has no query parameter. Its body is the schema `PaymentInstruction`. `Channels` adds the route to the route table, and to nothing else (CH1 R25). | ADR 0006 points 27, 28 and 30; ADR 0005 point 3; CH roadmap, item CH4 | Contract tests |
| R3 | **An instruction on the wire** is the schema `PaymentInstruction`: `instructionId`, `amount` and `payee`, which must be there, and `reference`, which may be left out. `payee` is the schema `Payee`: `name` and `account`, which must both be there. The table "The fields of an instruction", under "Routes and wire shapes", says for each field its form, which ISO 20022 element it takes its meaning from, and where the bank keeps it. An instruction has no date, no field for the corporate customer and no field for the account: the bank knows the first from the credential and the second from the path. | ADR 0006 points 24, 46 to 48, 51, 55, 58 and 63; ADR 0005 points 8 and 48 | Contract tests |
| R4 | **The answer on the wire** is the schema `PaymentAnswer`: `paymentId` and `answer`, which are always there, and `rejectionReason`, which is there exactly when the answer is `rejected`. `answer` is a closed enumeration of the bank's own words, `accepted` and `rejected`. An answer is a result, with the status `200`, also when it is a rejection. | ADR 0005 point 45; ADR 0006 points 35, 50, 59 and 60 | Contract tests |
| R5 | **The reasons of a rejection.** `rejectionReason` is a code of ISO 20022's external code set for status reasons, 1 to 4 letters and digits, as ISO writes it. It is not an enumeration of the description: the description lists the codes the bank gives today, and says that the list grows and what a client does with a code it does not know. CH4 gives one code: `AM04`, when the backend refuses the debit because the account does not hold the money. The payments module keeps the code with the answer, and holds the table from a reason of the port to a code once. From CH6 on it holds two more codes, which only a return instruction gets, and which the bank gives with no backend asked: `AG09` and `FF12` ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R4 and R15). A return instruction gets `AM04` too. From CH10 on a backend can refuse a debit for four reasons more, and each has its code, for an instruction of either kind: `AC04`, `AC06`, `AC01` and `AM03` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R3 and R10). | ADR 0006 point 49; CH roadmap, section 7, row 21 | Tests; contract tests |
| R6 | **What the description says in prose.** The section "Payment instructions" of the description's introduction holds the rules that no schema can express. Each is kept by a contract test: an instruction id is unique for the corporate customer; the same id with the same content gets the first answer, with the same payment id; the same id with other content gets `instructionIdReused`, and the first instruction is untouched; a rejection uses up its id; an accepted instruction shows in the feed as a debit entry with its `endToEndId`, and a rejected one never does; an error is not an answer, and the same instruction sent again leads to the one answer; a stopped feed does not stop an instruction. | ADR 0006 point 4; ADR 0005 point 58 | Contract tests |
| R7 | **What an entry now carries.** An entry that the debit of an instruction led to has `endToEndId`, `counterparty` and, when the instruction had one, `reference`, in the forms that `0.2.0` gave them. CH4 changes no schema of the feed. `returnReason` stays CH5's. | CH3 R4; ADR 0005 points 8 and 25 | Contract tests |

### `Primitives`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R8 | **Reading an amount from text.** `Primitives` reads the text of an amount and a `Currency` into a `Money`, or reads none. The text is an optional minus sign, digits with no leading zero other than a single one before the point, and optionally a point with one digit or more. It may have fewer decimal places than the currency, or more when the extra digits are zeros: `10.5` and `10.5000` of NZD are `10.50`. It is refused, never rounded, when it is finer than the currency, when it has more than 15 digits before the point, and in every other form: an exponent, a plus sign, a space, a separator, an empty text. None is read from a text of more than 21 characters, whatever they are: a minus sign, 15 digits, a point and four decimal places, which is the `maxLength` of the contract description ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R11). The reading is in the invariant culture. This is the half of CH2 R3 that was left to the first item that reads an amount. | ADR 0004 points 11, 16, 34 and 36 | Tests |

### The frame

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **Reading a body.** A route with the method `POST` names the fields of its body as a tree: for each field its name, whether it must be there, and whether it is a string or an object with fields of its own. After the frame has checked the credential and found the route (CH1 R15), and before it calls the route, it answers `invalidRequest` and reads nothing from the database: with the status `415`, for a request with no `Content-Type`, with a media type other than `application/json`, or with a `charset` other than `utf-8`; with the status `413`, for a body of more than 65,536 bytes, which is decided from `Content-Length` when the request has one, and otherwise when the first byte too many arrives; with the status `400`, for a body that is not one JSON object in UTF-8, a body that cannot be read to its end, such as one sent in chunks that are not well formed, a field that the route did not name, a field that is there twice, a field that must be there and is not, a `null`, and a value of another JSON type than the route named. With `400` the `detail` names the field by its path, such as `payee.account`. A route is given the strings as they were sent, and refuses a value outside its form itself. The body of a `GET` is not read. This changes how a route is declared in `Channels`, and adds to CH1 R25. | ADR 0006 points 24, 26, 43 and 60; CH1, the amendment of ADR 0006 point 43 | Tests |
| R10 | **A method the route does not have.** `GET`, and every other method but `POST`, to the path of the payment route is answered `405`, `unknownRoute`, with the header `Allow: POST`. | CH1 R21 | Contract tests |

### The route

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R11 | **The form of an instruction.** The route refuses with `400`, `invalidRequest`, and a `detail` that names the field, before anything is read from the database: an account number outside its one spelling; an `instructionId` that is not 1 to 35 characters, each a letter, a digit or a hyphen; an `amount.currency` that is no currency of CH2 R1; an `amount.amount` that R8 does not read in that currency, one of more than 21 characters among them, or that is zero or below; and a `payee.name` of more than 140 characters, a `payee.account` of more than 34, or a `reference` of more than 140, or any of the three that is empty or holds a character the schema `Text` does not allow. A length is counted in Unicode code points. Nothing is trimmed, cut or changed. The bank makes no other check of a payee: not the spelling of its account, not a check digit, not whether the account exists. | ADR 0006 points 43, 51 and 58; ADR 0004 points 7 and 16; CH roadmap, section 7, row 21 | Tests |
| R12 | **The order.** After the frame (R9), the payment route does these in order and stops at the first that answers. (1) The form of the instruction (R11). (2) The account: the request is answered `404`, `unknownAccount`, in each of the three cases of CH3 R17 and as that rule says, by the same read. That a feed is stopped changes nothing here. (3) The currency: an amount in another currency than the feed's is answered `400`, `invalidRequest`, with a `detail` that names `amount.currency`. (4) The instruction is handed to the payments module (R13), which first asks the booking gate whether the bank may ask its backend for a booking now. With a closed gate it reads and records nothing and gives "try again later", also for an instruction id that has an answer ([CO2](co2-the-change-of-backend.md) R17). Nothing of an instruction is kept by the channel layer. | ADR 0005 points 3 and 34; ADR 0006 points 43, 45 and 65; ADR 0004 point 16 | Tests; contract tests |
| R13 | **Handing over, and what the route answers.** The route gives the payments module the caller's corporate customer id, the account number, and the instruction: its id, its amount as a `Money`, the payee's name and account, and the reference or none. The payments module gives back one of three. **An answer** is written as a result: `paymentId`, `answer`, and the code of R5 when it is a rejection. **Used with other content** is answered `409`, `instructionIdReused`. **Try again later** is answered `503`, `unavailable`. None of the three has a `detail`. An exception is a fault (CH1 R22). | ADR 0005 points 3, 45, 46 and 48; ADR 0006 points 35, 36 and 43 | Tests; contract tests |

### The payments module

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R14 | **The project.** `Payments` references `Backends.Port`, `Primitives` and `Platform`, and no other project. It declares no package, and uses the ASP.NET Core framework for its hosted work and its logging alone. It maps no route itself: its operator routes are a table that `bank-api` hands to the operator frame ([CH5](ch5-simulated-clearing.md) R24). It has one `DbContext`, made through `Platform` from `ConnectionStrings:Payments`, which maps every table of the module: the four of R27, four that CH5 adds, and two that [CH6](ch6-return-of-an-inward-payment-and-recalls.md) adds. `Channels` references `Payments` and calls it through its public interface, which for `Channels` is three things: taking an instruction (R17 to R22), taking a return instruction (CH6 R11), and what is known of a booking (R26). The hosts use what they compose (R47) and the table of operator routes. `Payments` names no type of `Channels` and no table of `channels`. | ADR 0001 points 5, 8, 34 and 38; ADR 0002 points 22 and 24 | Architecture test (SK1 R7; CH2 R14); review |
| R15 | **The clock and the ids.** The payments module reads the system time from the `TimeProvider` that the host registered. It reads no business date and works none out: a booking is dated by the backend (R31). | ADR 0003 points 6 and 17 | Architecture test (SK4); tests |
| R16 | **The payment id and the booking reference.** A payment id is 32 hexadecimal digits in lower case, made from 16 bytes of the operating system's random number generator when the instruction is first recorded. A booking reference is the text `MB-` and 32 hexadecimal digits in lower case, made the same way, one for each booking. Each is made from nothing else, and a key of the database keeps each unique. The form of a payment id is within ADR 0006 point 50, and no client may rely on it. A booking reference is never shown to a client, and is in no response, of the contract or of an operator route. | ADR 0005 point 6; ADR 0006 points 18 and 50 | The database; tests |
| R17 | **Recording.** Taking an instruction begins with one transaction of the `payments` module schema. It reads the record that the corporate customer has under the instruction id. When there is none it writes three rows and nothing else: the record, with the corporate customer id, the instruction id, the content, a new payment id and the system time; the booking of the debit, with a new booking reference; and the state `received`. Only after that transaction has committed is anything asked of a backend. Of two requests at once for one corporate customer and one instruction id, one writes the rows. The other is refused by the unique key, reads the record, and goes on as R19 says. A request that was refused before this point left no record (R9, R11, R12). | ADR 0005 points 42, 43 and 47; ADR 0002 point 38 | The database; tests |
| R18 | **The same content.** Two instructions of one corporate customer with one instruction id have the same content when all five agree: the account number; the amount, as money, so that `600.5` and `600.50` of NZD are the same; the payee's name; the payee's account; and the reference, which both have or both lack. A text is compared exactly, code point for code point: nothing is trimmed, and neither letter case nor a normal form is looked at. From CH6 on this is what a payment instruction compares. The content of a return instruction is the account number and the entry id, and the two kinds never have the same content ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R13). | ADR 0005 point 46; ADR 0004 point 36; ADR 0006 point 58 | Tests |
| R19 | **An instruction id that was used.** When the corporate customer has a record under the instruction id: with other content, the payments module answers "used with other content", changes nothing, and logs one entry of level `Warning`. With the same content and an answer, it gives that answer, with the same payment id, and asks nothing of a backend. With the same content and no answer, it goes on from the record, with the booking reference that the record has (R20, R21): it starts no second payment and makes no second booking reference. The same instruction id from another corporate customer is another instruction. From CH6 on an instruction id is used by an instruction of either kind: a payment instruction under the instruction id of a return instruction has other content, and so has a return instruction under that of a payment instruction ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R13). | ADR 0005 points 42 and 44 to 46 | Tests; contract tests |
| R20 | **One at work on an instruction.** Whoever asks a backend for the booking of an instruction first takes the instruction lock: an exclusive application lock (`sp_getapplock`) named for the payment id, owned by the session, without waiting. It holds one connection from the lock to the release, and every transaction of R21 is made on that connection. When the lock is not free, a request gives "try again later" at once, and completion passes the instruction over until its next tick. The lock is released when the work ends, and SQL Server releases it when the connection ends, however that happens. Two instructions share no lock. | ADR 0005 points 46 and 48; ADR 0001 point 26; ADR 0002 points 23 and 38 | Tests |
| R21 | **Asking the backend, and the answer.** Under the instruction lock: (1) the payments module reads the answer of the instruction. When there is one it gives it, and asks nothing. (2) It asks the port to book the debit: the account, the amount, and the booking reference of the record, with no transaction open. (3) When the port answers **booked**, one transaction writes the answer `accepted` and the state `accepted`. When it answers **refused**, one transaction writes the answer `rejected`, with the code of R5 for the port's reason, and the state `rejected`. When it answers **try again later**, no answer and no state is written, the payments module logs one entry of level `Warning` with the payment id and the port's reason, from CH10 on keeps what the port said ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R16), and gives "try again later". (4) It releases the lock. The answer is written before it is given: a response never carries an answer that the store does not hold. Once an instruction has an answer, nothing asks a backend for its debit again. With no backend the payments module gives "try again later" before it records anything (R48). From CH6 on the same is done for a return instruction: the debit is for the amount of the inward payment, and the transaction that writes the answer also writes what became of the return debit ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R16). From CH10 on, a debit that was refused because the backend does not have the account, or has it in another currency, also gives one log entry of level `Error`, once the answer is written ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R10). | ADR 0005 points 45, 47, 48 and 50; ADR 0003 point 35; ADR 0002 point 38 | Tests |
| R22 | **A stop after each step leaves nothing half done.** The table "An instruction that stops" below says what the store and the backend hold after a stop at each place, and what the next request with the same instruction, or completion, then does. There is no step that undoes anything. | ADR 0005 point 48; CH roadmap, principle 3 | Tests |
| R23 | **The state.** An instruction has one row of state, which is `received` from the transaction of R17, and `accepted` or `rejected` from the transaction that writes its answer. The row holds the state and the system time since which it is. From `accepted` it goes on to `sent`, when a settlement window takes it, and from `sent` to `returned`, when the credit that sends it back is booked; the row then holds the number of the window that sent it ([CH5](ch5-simulated-clearing.md) R13). It never goes back to `received`, and never from `accepted` to `rejected` or the other way. Of the rows that CH4 writes it is the only one that changes. CH5 has two more that do: a settlement window, and a booking that waits for one. Nothing reads an answer from it: the answer is the row of the answer. Completion finds its work by it, and so does a settlement window. | ADR 0005 points 2 and 50; CH5 R13; CH roadmap, items CH4 and CH5 | The database; tests |
| R24 | **Completion** runs in `bank-worker` and nowhere else. The first tick is when the host has started, and the next begins one interval after the one before it has ended. The interval is `Payments:Completion:Interval`, and is one minute when the configuration gives none. A tick that finds the booking gate closed ends at once and has changed nothing ([CO2](co2-the-change-of-backend.md) R17). Otherwise, at a tick, completion reads the instructions whose state is `received` and has been so for at least one interval, and takes up at most 100 of them. Their order is the time since which they are so, and then the payment id. A tick goes on after the instruction that was taken up last, and from the oldest again when fewer than 100 stand after it ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R7). A worker's first tick begins at the oldest. For each, one after the other, it does what R20 and R21 say, and so brings it to an answer when the backend gives one. An instruction that the backend does not answer for stays `received`, and is taken up again in each round, which is the next tick when no more than 100 wait, for as long as it takes: an instruction is never given up and never answered without the backend. A failure on one instruction ends neither the tick nor the host. Every wait goes through the `TimeProvider`. When the host is asked to stop, completion takes up no other instruction, and brings the one it is at to its end. It gives that 20 seconds from when the host was asked, which is less than the 30 that .NET gives a host, and then cuts it off: the instruction stays `received`, and what the table of R22 says holds. A failure once the host was asked to stop, which is not the cancellation itself, is logged at level `Error` as it is at any other time, and completion ends as a stop ends it, with no fault of its own: a read of the store that the stop cuts off is such a failure, and so is a backend that throws as it is cut off. With no backend, completion runs no tick (R48). From CH6 on it does the same, after the instructions, for the recalls that have no outcome, at most 100 of them ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R27). | ADR 0005 point 48; ADR 0001 points 23, 25 and 26; ADR 0003 point 6; LG6 R59 | Tests |
| R25 | **What is logged and counted.** One entry of level `Information` when an instruction is recorded, with the payment id, the corporate customer id, the instruction id, the account number and the amount as `600.00 NZD`. One of level `Information` when an answer is written, with the payment id, the answer, the code when there is one, and whether a request or completion wrote it. The meter `MyBank.Payments` has the counter `mybank.payments.instructions.answered`, which goes up by 1 with each answer written, with the answer and the writer as attributes. No log entry holds a payee's name, a payee's account or a reference. | ADR 0005, Consequences; CH2 R46 | Tests |
| R26 | **What the payments module knows of a booking.** Given booking references, the payments module says for each whether it knows it, and when it does: the account number, the direction and the amount of the booking; the end-to-end id, which is the instruction id of its instruction, unchanged, and is absent for the credit of an inward payment; the counterparty's name and account, which are the payee's, or for the credit of an inward payment the payer's; the reference, or none; and the booking it returns and the return reason, which only the credit that sends a payment back has. [CH5](ch5-simulated-clearing.md) R22 says what is known of the credits of clearing, and [CH6](ch6-return-of-an-inward-payment-and-recalls.md) R29 what is known of a debit that sends an inward payment back. It reads its own module schema, in one statement, with no lock. A booking reference is known from the transaction that records it, which for a debit is that of R17, whatever the state of its instruction, and what is said of it never changes. | ADR 0005 points 4, 5, 8 and 25; CH5 R22 | Tests |

An instruction that stops (R22). "The next" is a request with the same instruction, or completion, whichever comes first.

| The work stops | The store then holds | The backend holds | The next |
|---|---|---|---|
| Before the transaction of R17 has committed | Nothing of the instruction | Nothing | A request is a first request. Completion finds nothing. |
| After it, and before the port is asked | The record, the booking reference and the state `received` | Nothing | Takes the lock, which is free once the connection has ended, and asks the port. The booking is made, and the answer is written. |
| While the port is asked, or after its answer was lost | The same | The booking, or nothing | Asks the port with the same booking reference. A booking that was made is found and is not made again (R33). |
| After the port has answered booked, and before the answer is written | The same | The booking | Asks the port, which answers booked, and writes `accepted`. |
| After the port has answered refused, and before the answer is written | The same | Nothing | Asks the port again. It may refuse again, or book, if money has come in since. The answer that is written first is the one. Nobody was given another. |
| After the answer is written, and before the response is | The answer | The booking, for `accepted` | A request is given the answer. Completion finds nothing. |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R27 | **The script of the payments module.** `database/schema/0004_payment_instructions.sql`, owned by `Payments`, creates the four tables under "Tables": `payments.PaymentInstruction`, `payments.Booking`, `payments.PaymentAnswer` and `payments.PaymentState`. They are the first tables of the `payments` module schema. | ADR 0002 points 14 to 17 and 22; ADR 0005 point 2 | Script tests (SK2 R31 to R39; CH2 R12 and R13) |
| R28 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on `payments.PaymentInstruction`, `payments.Booking` and `payments.PaymentAnswer` to `payments_module`, and `DELETE` on `payments.PaymentState`. So the module login can record an instruction, a booking reference and an answer, and can never change or remove one. The primary key of `payments.PaymentAnswer` is the payment id, so the database itself refuses a second answer. Idempotency records are kept for ever. | ADR 0002 point 13; ADR 0005 points 49, 50 and 58 | The database; tests |
| R29 | **The script of the channel layer.** `database/schema/0005_entry_payment_details.sql`, owned by `Channels`, adds five columns to `channels.StatementEntry`, each of which may be null: `BookingReference`, `EndToEndId`, `CounterpartyName`, `CounterpartyAccount` and `Reference`. It changes no row, and an entry that is in the store keeps null in all five for ever. A booking reference is on one entry at most of a feed, and an index keeps it so. As this spec wrote the script it was over all feeds: `0012_withdrawals_and_business_dates.sql` makes the index anew, so that a feed that replaces a withdrawn one can take the same bookings in ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R26 and R42). The `DbContext` of `Channels` maps the five. | ADR 0002 points 14 to 17; ADR 0005 points 2 and 11; CH2, "The fields of a statement entry" | Script tests; the database; tests |

### The backend port: booking

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **Where it is.** The booking side of the port is one interface in `Backends.Port`, `IBackendBooking`, and the types it carries, which are domain code of `Backends.Port` as those of CH2 R16 are. No name on it is Fineract's. Every backend implements it beside the two interfaces of the reading side. | ADR 0001 points 29 to 32 | Architecture test (SK1 R7, SK4 R3); review |
| R31 | **A booking** is asked for with four things: the account, by its account number; the direction, credit or debit; the amount, a `Money` greater than zero; and the booking reference, in the form of R16, which the type keeps. It carries no date: the backend books it on its own business date, with that date as its value date. It carries no text, no counterparty and no instruction id: a backend is asked to keep the booking reference and nothing else. CH4 asks for debits only. The credit is built and tested with it, and its first caller is CH5. | ADR 0005 points 5, 6 and 47; ADR 0003 point 17; ADR 0004 point 10 | Tests |
| R32 | **The three answers.** **Booked**: the backend holds one movement on the account for this booking reference, with this direction and this amount, made by this call or by an earlier one. **Refused**, with a reason: the backend will not make the booking, for a reason of the bank's business, and it holds nothing for the reference. CH4 has one reason, `insufficientFunds`: the account does not hold the money. CH10 adds four, for a debit and for a credit: `accountClosed`, `accountBlocked`, `unknownAccount` and `currencyDiffers` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R5). **Try again later**, with a reason as text for a log entry: the backend could not be reached, cannot take a change for a while, or gave an answer that the adapter has no rule for. Whether the booking was made is then not known, and the same booking may be asked for again, with the same booking reference. An exception that leaves a call is a fault of the adapter, not an answer. | ADR 0003 point 35; ADR 0005 point 48; ADR 0001 point 32 | Tests |
| R33 | **What every adapter keeps.** One booking for one booking reference, however often it is asked for and by however many at once: a repeat of a booking that was made answers booked, and nothing is booked again. A booking reference that the backend holds for another account, direction or amount is never answered booked. A refusal need not be remembered behind the port: the payments module remembers it (R21). An adapter that cannot tell why a backend said no answers try again later, and never a refusal that it guessed ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R6). The movement that a booking makes gives the booking reference back when it is read (R34). How an adapter gets these from its backend is its own spec's: R35 to R41 for Fineract, and [MG1](mg1-the-new-core-as-the-second-backend.md) R22 to R25 for the new core. | ADR 0005 points 47 and 55 | Each adapter's own tests |
| R34 | **A movement carries its booking reference.** A movement of the reading side has one more thing: the booking reference of the booking that made it, or none. An undoing has none of its own. The booking reference is part of the content of a movement, so a movement that is given again with another one cannot be taken in (`itemChanged`). This changes CH2 R20 and R38. | ADR 0005 points 25 and 47; CH2 R20 | Tests |

### The Fineract adapter: booking

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **How a booking reference is carried.** A booking is a savings transaction of Fineract, a withdrawal for a debit and a deposit for a credit, whose `externalId` is the booking reference. The reference is in no other field. No request of the adapter carries an `Idempotency-Key`. A transfer between accounts is never asked for. | ADR 0005 point 47 and "What is left open"; LG6 R24, R26, R29, R30, R45 and R57; CH roadmap, section 7, row 20 | Tests |
| R36 | **The look.** A call for a booking begins with one read: `GET /savingsaccounts/external-id/{account number}/transactions/external-id/{booking reference}`. When it gives a transaction, the booking was made before. The answer is booked when the transaction is of the direction's type, its amount is the amount and its currency the amount's, whether or not it is marked reversed: the booking was made, and its undoing is activity of its own. With another type, amount or currency the answer is "try again later", and the adapter hands the host one line for the log at level `Error`. The refusal `error.msg.resource.not.found` with the entry `error.msg.saving.account.trasaction.external.id.invalid` says that the reference is not there, and the call goes on. Every other outcome of the read is "try again later". When that outcome is another refusal, the adapter also hands the host one line for the log at level `Error`, with the status and the error codes: nothing of it gets better by itself. From CH10 on the refusal of an account that Fineract does not have is not one of these: the answer is refused, with `unknownAccount`, and gives no such line ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R7). A read that got no answer gives no such line. | LG6 R25, R26 and R56; ADR 0005 point 47 | Tests |
| R37 | **Before the write, three reads more.** The account, as CH9 R12 reads it: when Fineract has no such account, the answer is refused with `unknownAccount`, and when its currency is not the amount's, with `currencyDiffers` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R7; until then either was "try again later", with one line for the log at level `Error`). The business date, as CH9 R26 reads it. And `GET /paymenttypes`, for the id of the payment type named `Money Transfer`. A read that does not give what it is for makes the answer "try again later". The adapter keeps none of the three from one call to the next (CH9 R5). | LG6 R11, R44 and R58; LG3 R22; ADR 0003 point 17; ADR 0004 point 16 | Tests |
| R38 | **The write.** `POST /savingsaccounts/external-id/{account number}/transactions?command=withdrawal`, or `deposit`, with the headers of CH9 R7 and `Content-Type: application/json`. The body has `transactionDate`, which is the business date just read, as `yyyy-MM-dd`; `transactionAmount`, a JSON number written from the amount's decimal in the invariant culture, with exactly the decimal places of its currency; `paymentTypeId`; `externalId`, the booking reference; `dateFormat` `yyyy-MM-dd`; and `locale` `en`. It has no other member. The amount comes out of a `Money`, so Fineract is sent nothing it would round. | LG3 R26; LG6 R11, R14 and R58 | Tests |
| R39 | **Reading the answer of a write.** The table "The answer of a write" below. A conflict has booked nothing (LG6 R10), so the write is sent again at once, and a call sends at most three writes. A refusal for lack of money does not say that nothing was booked under the reference: an earlier write of the same booking, whose caller did not wait for its answer, may have been booked since the look, and may be what took the money. So the adapter looks once more before it answers refused (R32). It does the same for an account that is closed or blocked ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R7). A write that got no answer may have been booked, so it is not sent again in the same call: the next call looks first. A refusal that the table does not name is "try again later", and the adapter hands the host one line for the log at level `Error` with the status and the error codes: it is not turned into a rejection, which would be for ever. The time limit of a request is that of CH9 R9. | LG6 R9, R10, R24, R56 and R59; ADR 0003 point 35 | Tests |
| R40 | **The booking reference on a movement.** For each journal entry that becomes a movement of a deposit or of a withdrawal (CH9 R15), the adapter reads the transaction, `GET /savingsaccounts/{id}/transactions/{transaction id}`, and takes its `externalId`. When that text has the form of a booking reference (R16), the movement carries it. In every other case it carries none: no such member, an empty text, a generator reference, a `CHK-` id, anything a hand wrote. The adapter reads no transaction for an interest posting, for a tax or for an undoing. A read that is not answered makes the call unreachable (CH9 R24). The external id of a transaction never changes, an undone one included (LG6 R33 and R26), so this read does not disturb the one picture of CH9 R23. This changes CH9 R7, R14 and R16. | ADR 0005 point 47; CH9, "It leaves these to later items"; LG6 R25, R26 and R69; LG3 R17 | Tests |
| R41 | **What the adapter keeps of R33 and of LG6.** The table "LG6 R54 to R60" below says how. From CH4 on the adapter sends two requests that write, and no other: it opens no customer and no account, moves no business date, starts no job, undoes nothing, and sends no `PUT` and no `DELETE`. This changes CH9 R11. | CH roadmap, principle 12 and section 7, row 5; LG6 R54 to R60 | Tests; review |
| R42 | **What LG6 gains.** One rule is added to LG6 for this spec, with a behaviour check, in the form of LG6 R1 to R8: **R69, a transaction read by its id shows its external id**. `GET /savingsaccounts/{id}/transactions/{transaction id}` gives the transaction with the `externalId` it was sent with, an undone one included, and with no member `externalId` when it was sent with none or is one that Fineract made itself. It is added, and its check is run against a baseline, in the first step of the build, in a change under `legacy/`, before any code of the bank relies on it. LG6 then holds its text, and this spec cites it. Two reads of 2026-12-22 saw both halves ("What was found while this spec was written"): what a check adds is a deposit that was sent with no external id, and an undone transaction. If the check sees anything else than this rule says, R40 is corrected in the same change, and the user is told. | CH roadmap, principle 6 | Behaviour checks |

The answer of a write (R39):

| Fineract answers | The adapter |
|---|---|
| A status from `200` to `299` with a JSON body | Booked. |
| A refusal with the entry `error.msg.savingsaccount.transaction.insufficient.account.balance`, to a withdrawal | An earlier write of the same booking may have been booked since the look, and have taken the money. It looks once more (R36): found, booked; not found, refused with `insufficientFunds`; no answer to the look, try again later. |
| A refusal with the entry `error.msg.savingsaccount.transaction.account.is.not.active` | The same, with `accountClosed` ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R7). |
| A refusal with the entry `error.msg.saving.account.blocked.transaction.not.allowed`; with `error.msg.savings.account.debit.transaction.not.allowed`, to a withdrawal; or with `error.msg.savings.account.credit.transaction.not.allowed`, to a deposit | The same, with `accountBlocked` (CH10 R7). |
| A refusal with the entry `error.msg.saving.account.id.invalid` | The account went between the read and the write. Refused, `unknownAccount` (CH10 R7). |
| The refusal `error.msg.platform.service.query.conflict` | Sends the write again, up to three writes in all. After the third: try again later. |
| The refusal `error.msg.data.integrity.issue` | The reference may have been booked since the look, by another call. It looks once more (R36): found, booked; not found, try again later. |
| No answer within the time limit, or a connection that broke | Try again later. The booking may have been made. |
| Any other refusal, a credential refused, or a response it cannot read | Try again later, with a line for the log at level `Error`. |

LG6 R54 to R60, for a writer (R41):

| Rule of LG6 | What the adapter does |
|---|---|
| R54: undo, never reverse | It sends neither. An undoing in Fineract is the work of a hand, and reaches the bank as activity (CH9 R17). |
| R55: an interest posting, a tax and a hold are never undone | It posts no interest and no tax, and places no hold. |
| R56: an external id is used once, and a booking is looked for before it is sent again | A booking reference is drawn at random, once, for one booking (R16). The adapter looks before every write (R36), and after a refusal that says the external id is in use (R39). |
| R57: a key, if one is used | None is used (R35). |
| R58: no amount is sent that Fineract would round | The amount is a `Money` of the account's own currency, above zero, written with that currency's decimal places (R37, R38). |
| R59: one write to an account at a time | A conflict is sent again (R39). Completion works one instruction after the other (R24). Two requests for two instructions on one account may still meet: one is then sent again. |
| R60: interest is posted by `postInterest` | The bank posts no interest in Fineract. |

### Intake

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R43 | **Asking the payments module.** A run gets one step more, between the port's answer and the transaction of the page (CH2 R34, steps 3 and 4): when the page has a movement that carries a booking reference, intake asks the payments module what it knows of each such reference (R26), in one call, with no transaction open. When the payments module cannot answer, the run ends and has changed nothing, as with a backend that is out of reach (CH2 R40): it logs one entry of level `Warning`, and the feed is not stopped. `bank-worker` gives intake the payments module when it composes. This changes CH2 R34. | ADR 0005 point 25 and Consequences; ADR 0002 points 32 and 38; ADR 0001 points 36 and 38 | Tests |
| R44 | **What is copied onto the entry.** The entry made from a movement that carries a booking reference which the payments module knows gets, beside what CH2 R36 gives it: the booking reference; the end-to-end id; the counterparty's name and account; and the reference, when there is one. They are copied in when the entry is appended, and are never read from the payments module again (ADR 0005 point 11). The entry of an inward payment has no end-to-end id. When the booking returns another, the entry also gets its return of and its return reason ([CH5](ch5-simulated-clearing.md) R29). An entry made from a movement with no booking reference has none of the five, and neither has an entry made from an undoing, whatever the entry it returns carries. | ADR 0005 points 8, 11, 23 and 25; CH5 R29 | Tests |
| R45 | **Three more items that cannot be taken in.** A movement that carries a booking reference which the payments module does not know (`itemBookingUnknown`). One whose booking, as the payments module has it, is for another account than the feed's, or for another direction or amount than the movement's (`itemBookingDiffers`). And one whose booking reference an entry of the feed already carries, under another source reference (`itemBookingTwice`). An entry of a withdrawn feed of the account is no reason: the feed that replaces it takes the same bookings in anew ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R26). Each stops the feed as CH2 R39 says: nothing of the page is taken in, and the position does not move. The payments module records a booking reference before it asks for the booking (R17), so the first of the three is the sign of a booking reference that this bank's store did not make: a legacy bank that the bank's database was reset beside (CH9 R41), or a hand. [CH5](ch5-simulated-clearing.md) R30 adds a fourth, on what a booking returns (`itemReturnsUnknown`). This adds to CH2 R39. | ADR 0005 points 21 and 25; CH2 R39; CH5 R30 | Tests |
| R46 | **Serving them.** The feed route writes `endToEndId`, `counterparty` with `name` and `account`, and `reference`, for an entry whose columns hold them, in the forms of the description, and leaves each out when its column is null. The booking reference is not on the wire. This changes CH3 R4 and its table "The fields of an entry". | CH3 R4 and R25; ADR 0006 point 60 | Tests; contract tests |

### The hosts

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R47 | **Composing.** `BankApi` and `BankWorker` reference `Payments`. `bank-api` composes its store and the taking of an instruction, and gives it the booking side of the backend that `Backend:Name` names (CH9 R1). `bank-worker` composes its store, completion with the same booking side, and what intake asks (R43). Neither host calls the payments module itself. `Payments:Completion:Interval` is a time span as .NET reads one, from 1 second to 1 hour, in the configuration of `bank-worker`. A value outside that form is a problem that names the variable, and with a problem `bank-worker` does not start, as CH2 R50 says. `bank-api` does not read it. Each host that composes the store also has the health check `payments:waiting`, and reads its limit, `Payments:Waiting:Limit` ([CH7](ch7-credentials-and-what-the-bank-reports.md) R31 and R32). | ADR 0001 points 5, 23 to 25 and 28; SK3 R13 | Architecture test (SK1 R7); tests |
| R48 | **A host with no backend.** A `bank-api` that has no backend starts, and logs one entry of level `Warning` that says it takes no payment instruction. The payment route then answers `unavailable` for every instruction that passes R12, and the payments module records nothing. A `bank-worker` that has no backend runs no tick of completion, and its one entry of CH2 R49 says so too. | CH2 R49; CH roadmap, item CH2 | Tests |

### The tests' own tools

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R49 | **The stand-in takes bookings.** The Fineract stand-in serves four routes more, over HTTP, as the table "The stand-in's bookings" below says, and nothing else. Each row names the rule of LG that says Fineract does so. It gets three hooks more: answer the next write with the conflict of LG6 R10, having booked nothing; book the next write and give no response; and hold every write back until the test lets it go. | CH roadmap, section 7, row 15 and principle 6; CH9 R31 to R33 | Tests |
| R50 | **Canned responses of the writes and of the look.** `Backends.Fineract.Tests` gets the bodies of: a deposit and a withdrawal that were booked; the refusal for lack of money; the refusal of an external id in use; the conflict; a transaction read by its external id, one that is marked reversed, and the two refusals of LG6 R25; a transaction read by its id, with an external id and without; and `GET /paymenttypes`. Those that a read gives were taken on 2026-12-22. The others are taken by hand in step 1, from a legacy bank that the behaviour checks of LG6 have just been run against, which is then put back as `legacy/README.md` says. The stand-in is held to each (CH9 R34). | CH roadmap, principle 7; CH9 R30 and R34 | Review; tests |
| R51 | **Legacy-bank checks that write.** A legacy-bank check that asks the adapter for a booking runs only when a third variable, `MYBANK_TEST_FINERACT_WRITES`, holds `yes`, beside the two of CH9 R36. Without it the check is skipped with a reason that names the variable and says that the check writes to Fineract. The checks book on the corporate account `99-0001-0000002-000`, small amounts, under booking references drawn for the purpose, and leave its balance as it was. After a run the legacy bank is not the baseline: the way back is `restore` or `rebuild`, with a reset of the bank's database (CH9 R41). CI sets none of the three. This changes CH9 R37. | CH roadmap, section 7, row 16; CH9 R36 and R37; LG6 R2 and R7 | Legacy-bank checks; by hand |
| R52 | **The test backend learns of bookings.** The interface of CH3 R30 gets two things, in the bank's words: how many movements the backend holds for an account that the bank asked for, which is what "one debit, not two" is held against; and a hook, **the next booking is made and its answer is lost**. A backend that goes out of reach (CH3 R30) now also takes no booking. For Fineract: the count is of the stand-in's transactions whose external id is a booking reference, and the hook is the second of R49. Not every backend has the state of a lost answer, or of being out of reach: the tests that need one of the two run for the backends that have it, and those that show that an instruction waits and is completed use the hook "the backend takes no booking for a while" ([MG1](mg1-the-new-core-as-the-second-backend.md) R30 and R32). | CH3 R30; ADR 0006 point 67 | Contract tests |
| R53 | **The reference consumer sends instructions.** It sends an instruction for its account, and stores the answer together with the instruction. With an error or a failure it stores nothing, and can send the same instruction again, byte for byte. It refuses, which fails the test: a second answer to an instruction that differs from the one it holds in `paymentId`, in `answer` or in `rejectionReason`; a payment id that it holds for another instruction, of any account of the run; an answer `rejected` without a `rejectionReason`, or `accepted` with one; a debit entry whose `endToEndId` is an instruction it holds as rejected, or one it never sent; a debit entry whose `endToEndId` is an instruction it holds, with another amount, another counterparty or another reference than the instruction's; and two debit entries that carry one `endToEndId` (until CH6, two entries with no `returnOf`). It can say which accepted instructions have no entry yet, so a test waits for them as CH3 R32 says. [CH5](ch5-simulated-clearing.md) R36 adds what it knows of an inward payment and of a payment that came back. [CH6](ch6-return-of-an-inward-payment-and-recalls.md) R38 and R39 add the return instructions that it sends, whose ids it holds beside these, and what it knows of an inward payment that went back. | CH roadmap, section 7, row 6; CH3 R34; ADR 0005 point 58; ADR 0006 point 23 | Contract tests |
| R54 | **The run against a bank that is already running** (CH3 R35) stays a run of reads: it sends no instruction. For each entry with an `endToEndId` it holds the entry to the rules of R53 that need no instruction. | CH3 R35 | Contract tests; by hand |
| R55 | **The test that named a version.** The test of CH3's list "The described version is `0.2.0`, and the description has one operation" becomes: the description has the operation `listEntries`, `GET /v1/accounts/{accountNumber}/entries`, with the result `EntryPage`. It names no version and counts no operation. The tests of this spec's "R1, R6" are written the same way. No check changes, and no rule of CH3 but its test list. | CH1 R12; ADR 0006 point 14; CH3 R37, as the pattern | Contract tests |

The stand-in's bookings (R49):

| Request | What it then holds and answers | Rule |
|---|---|---|
| `GET /paymenttypes` | A list with the payment type `Money Transfer`, under an id that the test may choose. | LG3 R22 |
| `POST /savingsaccounts/external-id/{account}/transactions?command=deposit`, and `withdrawal`, with the body of R38 | What the library's deposit and withdrawal make (CH9, "The stand-in"), with the `externalId` kept on the transaction. The answer has `officeId`, `clientId`, `savingsId`, `resourceId`, which is the transaction's id, and `changes`. | LG3, "Routes and wire shapes"; LG6 R11, R27 and R41 |
| A withdrawal of more than the account's available balance | The refusal `validation.msg.domain.rule.violation`, with the status `403` and the entry of R39. Nothing is booked. | LG6 R9 and R40 |
| A write whose `externalId` a transaction of any account has, an undone one included | The refusal `error.msg.data.integrity.issue`, with the status `403`. Nothing is booked, and an id of the series is used up. | LG6 R24, R26 and R27 |
| A write dated after the business date; with an amount of zero or below; without a `paymentTypeId`; to an account number that no account has | The refusals of LG6 R11, R14 and R44, and `error.msg.resource.not.found`. | LG6 R11, R14 and R44; LG2 R24 |
| An amount with more decimal places than the product has | Booked, rounded half to even. No test of the adapter sends one. | LG6 R14 |
| `GET /savingsaccounts/external-id/{account}/transactions/external-id/{id}` | The transaction, with `reversed`; or one of the two refusals of LG6 R25. | LG6 R25 and R26 |
| `GET /savingsaccounts/{id}/transactions/{transaction id}` | The transaction, with its `externalId`, or with no such member when it has none. | LG6 R69 |

### The local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R56 | **The local run.** The AppHost does not change: it gives both hosts the module connection strings already, and the backend with `--fineract` (CH9 R40). From the first instruction that a local bank is sent, the legacy bank beside it is not the baseline, and is advanced and never booked (CH9 R42). The bank's database is then not reset by itself either: a database that does not know the bookings of the legacy bank beside it stops their feeds (R45). The legacy bank is put back first, and the reset follows (CH9 R41). | CH9 R40 to R42 | By hand |
| R57 | **Documents.** The root `README.md` says: the payment route, with one request by hand and its two answers; that the same request sent again gets the same answer; the setting of R47; what a `bank-api` with no backend does with an instruction; the third variable of R51; and that a legacy bank the bank has paid out of is no longer the baseline. `legacy/README.md` says what R51 says of the way back. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9 | Review |

What these rules do not see:

- **A wrong payee.** The bank keeps the payee as it was given and pays whoever clearing finds there. In CH4 nothing leaves the bank at all: the debit is on the account, and the money stands on the settlement side of the backend until CH5 sends it on or back.
- **An instruction that never gets an answer.** A backend that stays out of reach, and a refusal the adapter has no rule for, leave an instruction `received`. Until CH10 a closed account did too ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R7). Its client gets `unavailable` each time, and completion logs a warning at each tick. Nothing gives it up. The health check `payments:waiting` shows that something waits too long and since when, and not which payment ([CH7](ch7-credentials-and-what-the-bank-reports.md) R32).
- **A tick that is long.** A hundred instructions that never get an answer keep none that came after them from being taken up: the round of [CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R7 goes past them. But a tick asks for its 100 one after the other, and when the backend answers none, each may take the time limit of a request. The round makes no tick shorter.
- **A booking that lands after a rejection was recorded.** A request that died while its write was on the way cannot call the write back. If Fineract refuses a later write of the same booking for lack of money, the rejection is recorded, and the first write is then booked after all, the account has a debit for an instruction that was answered rejected. Fineract writes to one account one request at a time (LG6 R10), so the first write would have to wait inside Fineract while money came in. Nothing was seen that makes this happen. The other order is safe: when the first write is booked before the later one is refused, the adapter finds it (R39). The entry would be taken in with the instruction's details, and the reference consumer of R53 refuses exactly that entry.
- **An undoing of a booking the bank asked for.** Only a hand in Fineract makes one. It reaches the feed as an entry that takes the debit back (CH2 R37), and the payments module is not told: the instruction stays accepted. CH5 says what a payment is that has come back.
- **A wrong counterparty that adds up.** R45 holds a movement to the account, the direction and the amount of its booking. A payments module that gave the wrong payee for the right booking would be seen by nobody but the customer.
- **The time an answer takes.** A request waits for up to eight requests to the backend, each with a time limit of 30 seconds: the look, the account, the business date, the payment types, three writes, and a second look (R36 to R39). A client may give up sooner. The bank then stops its own work on the request, and does not know whether a write that was on its way has been booked. The instruction stays `received`. Sent again, it is looked for in the backend before anything is written, and the client is told the answer. When the client does not come again, completion does the same. A client gets `unavailable` while completion, or another request of its own, is at work on the instruction.
- **An instruction that is paid late.** An instruction that got `unavailable` is recorded, unless the host had no backend. Completion books it when the backend is back, which may be hours later, whether or not the client came again. The description says so: an error does not say that nothing happened.
- **Many instructions at once on one account.** Fineract refuses all but one of several writes to one account at the same moment (LG6 R10). The adapter sends a write three times and then says "try again later", so under a burst some instructions are answered by completion, a minute later.
- **The cost of R40.** One read for each deposit and withdrawal of a page: 65 for the first run of the account `99-0001-0000002-000`, up to 200 for a full page, and all of them again when a position no longer holds (CH9 R22). At six feeds that is nothing.
- **A reason the bank does not give.** CH4 gave `AM04` and no other code. CH10 adds four, each about the account that pays ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R3): a client that waits for a reason about the payee's account from this route waits in vain.
- **What a client does with an answer.** That a consumer stores the instruction id before it sends, and sends the same content again, is its own to keep. The reference consumer does.
- **Whether an ISO element is the right one** (CH1 R8). That is for review. That each exists was checked ("What was found while this spec was written").

## Domain types

### In `Primitives`

| Type or calculation | Given | Gives back |
|---|---|---|
| Reading an amount | Text and a `Currency` | A `Money`, or none (R8). Reading what `Primitives` wrote gives the same money. |

### In `Backends.Port`

The interface is in the namespace `MyBank.Backends.Port`. The types it carries are in `MyBank.Backends.Port.Domain`.

| Type | Holds | Keeps |
|---|---|---|
| `IBackendBooking` | One operation: book a debit or a credit of an account, for an amount, under a booking reference. Its answer is a `BookingAnswer`. | R31, R32 |
| `BookingReference` | The text of a booking reference | The form of R16. Text in another form makes none. Two are equal when their texts are. |
| `BookingAnswer` | Booked; refused with a `RefusalReason`; or try again later, with a reason as text | R32 |
| `RefusalReason` | `InsufficientFunds` | |
| `Movement` | What CH2 R20 lists, and a `BookingReference` or none | R34 |

A booking is asked for with a `Money` above zero: the port refuses to be asked for less, as `Movement` refuses to be made of less.

### In `Payments`

In the namespace `Domain` of `Payments`. They are given values and give values back, and reach no database and no port (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The instruction id | Text | 1 to 35 characters, each a letter, a digit or a hyphen. Matched exactly. |
| A text of a payment | Text and its greatest length | The characters of the schema `Text`, at least one, at most the length, counted in code points. |
| The content | The account number, the amount, the payee's name and account, the reference or none | R18: when two contents are the same. |
| The code of a refusal | A `RefusalReason` | The code of R5. A reason with no code is a fault. |

The use cases that reach the database or the port are not domain code: taking an instruction, completion, and what is known of a booking. Each is tested against a database, with the canned booking backend (ADR 0001 point 15).

### In `Channels`

| Calculation | Given, beside what CH2 lists | Gives back, beside what CH2 lists |
|---|---|---|
| Taking a page in | For each booking reference the page names: what the payments module knows of it, or that it knows none; and whether an entry of the store carries it, with that entry's source reference | For each entry, the five things of R44 or none. Or the first item that cannot be taken in, with one of the three reasons of R45 |

## Tables

All text is matched exactly, in the binary collation. No column has a default. A text of n code points is a column of `nvarchar(2n)` (ADR 0002 point 8).

### `payments.PaymentInstruction`

One row for each instruction that was recorded: what was received. Written once (R28). With the row of its answer it is the idempotency record. From CH6 on an instruction is a payment instruction or a return instruction ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R31), and `0008_inward_payment_returns.sql` changes the table: a payment instruction has everything below but the last two columns, as before, and a return instruction has `ReturnOf`, and no amount, no payee and no reference. `CK_PaymentInstruction_Kind` keeps each to its kind.

| Column | Type | Null | Holds |
|---|---|---|---|
| `PaymentId` | `nvarchar(35)` | No | The payment id (R16). The primary key, `PK_PaymentInstruction`. |
| `CorporateCustomerId` | `nvarchar(35)` | No | The channel layer's id for the corporate customer, as a plain value (ADR 0001 point 34). |
| `InstructionId` | `nvarchar(35)` | No | The instruction id, as it came. Unique with `CorporateCustomerId`, `UQ_PaymentInstruction_Instruction`. |
| `AccountNumber` | `nvarchar(19)` | No | The account to pay out of. |
| `Amount` | `decimal(19,4)` | Yes, from CH6 | The amount, above zero. Null for a return instruction. |
| `Currency` | `char(3)` | Yes, from CH6 | The currency of `Amount`. Null exactly when `Amount` is. |
| `PayeeName` | `nvarchar(280)` | Yes, from CH6 | The payee's name, as it came. Null for a return instruction. |
| `PayeeAccount` | `nvarchar(68)` | Yes, from CH6 | The payee's account, as it came. Null for a return instruction. |
| `Reference` | `nvarchar(280)` | Yes | The reference, as it came. Null when the instruction had none. |
| `ReturnOf` | `nvarchar(35)` | Yes | From CH6: the entry id that a return instruction names, as it came. |
| `ReturnOfBooking` | `nvarchar(35)` | Yes | From CH6: the booking reference that the channel layer found on that entry, or null when it found none. |
| `ReceivedAt` | `datetimeoffset` | No | The system time at which the row was written. It decides nothing. |

### `payments.Booking`

One row for each booking that the payments module asks a backend to make. Written once (R28), before the backend is asked.

| Column | Type | Null | Holds |
|---|---|---|---|
| `BookingReference` | `nvarchar(35)` | No | The booking reference (R16). The primary key, `PK_Booking`. |
| `PaymentId` | `nvarchar(35)` | Yes, from CH5 | The instruction the booking is for. `FK_Booking_PaymentInstruction`. Null for the booking of an inward payment. |
| `InwardPaymentId` | `nvarchar(35)` | Yes | From CH5: the inward payment the booking is for. Exactly one of the two is there ([CH5](ch5-simulated-clearing.md) R26). |
| `Direction` | `nvarchar(6)` | No | `debit` or `credit`. CH4 writes `debit`, and CH5 `credit`. Unique with each parent that is there: an instruction has one debit and one credit at most. CH4 kept that by `UQ_Booking_PaymentId_Direction`, which CH5 replaced by two filtered unique indexes. From CH6 on the debit of a return instruction is a booking of its instruction, and the debit of an inward payment is the debit of its recall ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R31). |
| `RecordedAt` | `datetimeoffset` | No | The system time at which the row was written. |

The account and the amount of a booking are those of its instruction, or of its inward payment. A return instruction has no amount: that of its debit is the amount of the inward payment that it sends back.

### `payments.PaymentAnswer`

One row for each instruction that has an answer. Written once (R28).

| Column | Type | Null | Holds |
|---|---|---|---|
| `PaymentId` | `nvarchar(35)` | No | The instruction. The primary key, `PK_PaymentAnswer`, so there is one answer at most. `FK_PaymentAnswer_PaymentInstruction`. |
| `Answer` | `nvarchar(8)` | No | `accepted` or `rejected`. |
| `RejectionReason` | `nvarchar(4)` | Yes | The code of R5. `CK_PaymentAnswer_RejectionReason`: there exactly when the answer is `rejected`. |
| `AnsweredAt` | `datetimeoffset` | No | The system time at which the row was written. |
| `AnsweredBy` | `nvarchar(10)` | No | `request` or `completion`: which wrote it. |

### `payments.PaymentState`

One row for each instruction. The only table of the four of CH4 whose rows change (R23).

| Column | Type | Null | Holds |
|---|---|---|---|
| `PaymentId` | `nvarchar(35)` | No | The instruction. The primary key, `PK_PaymentState`. `FK_PaymentState_PaymentInstruction`. |
| `State` | `nvarchar(10)` | No | `received`, `accepted` or `rejected`, and from CH5 on `sent` or `returned`. |
| `Since` | `datetimeoffset` | No | The system time at which the instruction came into this state. |
| `WindowNumber` | `int` | Yes | From CH5: the settlement window that sent the payment. There exactly when the state is `sent` or `returned`. |

`IX_PaymentState_State` is over `State` and `Since`, for the instructions that completion takes up.

### `channels.StatementEntry`

Five columns more (R29). Every row that CH2 and CH3 wrote has null in each.

| Column | Type | Null | Holds |
|---|---|---|---|
| `BookingReference` | `nvarchar(35)` | Yes | The booking reference that the movement carried, when the payments module knew it. One entry at most of a feed carries a reference, `IX_StatementEntry_FeedId_BookingReference` (CH10 R42). |
| `EndToEndId` | `nvarchar(35)` | Yes | The instruction id of the instruction behind the booking. |
| `CounterpartyName` | `nvarchar(280)` | Yes | The payee's name on a debit. CH5 writes a payer's on a credit, and CH6 a payer's on the debit that sends an inward payment back, with a return of and a return reason ([CH6](ch6-return-of-an-inward-payment-and-recalls.md) R33). |
| `CounterpartyAccount` | `nvarchar(68)` | Yes | The counterparty's account. There exactly when the name is. |
| `Reference` | `nvarchar(280)` | Yes | The reference that travelled with the payment. |

### The scripts

```sql
-- owner: Payments
-- Payment instructions: what was received, the bookings asked for, the answers, and the state (CH4).

CREATE TABLE payments.PaymentInstruction
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    InstructionId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayeeName nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayeeAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    ReceivedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_PaymentInstruction PRIMARY KEY (PaymentId),
    CONSTRAINT UQ_PaymentInstruction_Instruction UNIQUE (CorporateCustomerId, InstructionId),
    CONSTRAINT CK_PaymentInstruction_Amount CHECK (Amount > 0),
    CONSTRAINT CK_PaymentInstruction_Texts CHECK (
        DATALENGTH(InstructionId) > 0 AND DATALENGTH(PayeeName) > 0 AND DATALENGTH(PayeeAccount) > 0
        AND (Reference IS NULL OR DATALENGTH(Reference) > 0))
);

CREATE TABLE payments.Booking
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Direction nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RecordedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_Booking PRIMARY KEY (BookingReference),
    CONSTRAINT FK_Booking_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT UQ_Booking_PaymentId_Direction UNIQUE (PaymentId, Direction),
    CONSTRAINT CK_Booking_Direction CHECK (Direction IN (N'credit', N'debit'))
);

CREATE TABLE payments.PaymentAnswer
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Answer nvarchar(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RejectionReason nvarchar(4) COLLATE Latin1_General_100_BIN2 NULL,
    AnsweredAt datetimeoffset NOT NULL,
    AnsweredBy nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_PaymentAnswer PRIMARY KEY (PaymentId),
    CONSTRAINT FK_PaymentAnswer_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT CK_PaymentAnswer_Answer CHECK (Answer IN (N'accepted', N'rejected')),
    CONSTRAINT CK_PaymentAnswer_RejectionReason CHECK (
        (Answer = N'accepted' AND RejectionReason IS NULL)
        OR (Answer = N'rejected' AND RejectionReason IS NOT NULL AND RejectionReason <> N'')),
    CONSTRAINT CK_PaymentAnswer_AnsweredBy CHECK (AnsweredBy IN (N'request', N'completion'))
);

CREATE TABLE payments.PaymentState
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Since datetimeoffset NOT NULL,
    CONSTRAINT PK_PaymentState PRIMARY KEY (PaymentId),
    CONSTRAINT FK_PaymentState_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT CK_PaymentState_State CHECK (State IN (N'received', N'accepted', N'rejected'))
);

CREATE INDEX IX_PaymentState_State ON payments.PaymentState (State, Since);

DENY UPDATE, DELETE ON payments.PaymentInstruction TO payments_module;
DENY UPDATE, DELETE ON payments.Booking TO payments_module;
DENY UPDATE, DELETE ON payments.PaymentAnswer TO payments_module;
DENY DELETE ON payments.PaymentState TO payments_module;
```

```sql
-- owner: Channels
-- What a statement entry carries of the payment behind it (CH4).

ALTER TABLE channels.StatementEntry ADD
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    EndToEndId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CounterpartyName nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    CounterpartyAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_StatementEntry_Counterparty CHECK (
        (CounterpartyName IS NULL AND CounterpartyAccount IS NULL)
        OR (CounterpartyName IS NOT NULL AND CounterpartyAccount IS NOT NULL)),
    CONSTRAINT CK_StatementEntry_PaymentDetails CHECK (
        BookingReference IS NOT NULL
        OR (EndToEndId IS NULL AND CounterpartyName IS NULL AND Reference IS NULL));

GO

CREATE UNIQUE INDEX IX_StatementEntry_BookingReference
    ON channels.StatementEntry (BookingReference)
    WHERE BookingReference IS NOT NULL;
```

The `GO` line is needed: SQL Server reads a whole batch before it runs it, and an index over a column that the same batch adds is refused.

No key of the database ties a state to an answer, or an entry to a booking of the payments module: the first is in two tables of one module, and the second crosses two module schemas (ADR 0001 point 34). The tests assert both. The index of the second script is unique only among the rows that have a booking reference, which a unique constraint cannot say.

`CK_PaymentInstruction_Texts` asks for the length of a text and does not compare it with an empty one: T-SQL ignores the spaces at the end of a text it compares, so a payee's name of spaces alone, which the contract takes and R11 does not trim, would count as empty.

## Routes and wire shapes

### The payment route

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. This section says what version `0.3.0` adds to it, and what the description leaves to this spec.

```
POST /v1/accounts/99-0001-0000002-000/payment-instructions
  Authorization: Bearer <the secret of a credential>
  Content-Type: application/json

  {
    "instructionId": "5f0c2b9e7a4d4c1f8e3a6b7d9c0e1f2a",
    "amount": { "amount": "600.00", "currency": "NZD" },
    "payee": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" },
    "reference": "Order 88"
  }
```

```json
{ "paymentId": "9d2f6c1e0b7a4e53a1c8d4f2b6e09a37", "answer": "accepted" }
```

```json
{ "paymentId": "c07e5a9134bd4f6282d1e9f0a3b56c48", "answer": "rejected", "rejectionReason": "AM04" }
```

The fields of an instruction (R3). "ISO" is the element of `pain.001.001.09` that the field takes its meaning from, below the message's `PaymentInformation`; "Transaction" stands for `CreditTransferTransactionInformation`.

| Field | Must be there | Form | ISO | Kept in |
|---|---|---|---|---|
| `instructionId` | Yes | An id: 1 to 35 letters, digits and hyphens | `Transaction/PaymentIdentification/EndToEndIdentification` | `InstructionId` |
| `amount` | Yes | The object of the schema `Money`, above zero, in the account's currency | `Transaction/Amount/InstructedAmount` | `Amount` and `Currency` |
| `payee.name` | Yes | A text of at most 140 | `Transaction/Creditor/Name` | `PayeeName` |
| `payee.account` | Yes | A text of at most 34 | `Transaction/CreditorAccount/Identification/Other/Identification` | `PayeeAccount` |
| `reference` | No | A text of at most 140 | `Transaction/RemittanceInformation/Unstructured` | `Reference` |

The answer (R4):

| Field | Always there | Holds | Comes from |
|---|---|---|---|
| `paymentId` | Yes | The payment id: `AccountServicerReference` of `pain.002.001.10`, below `OriginalPaymentInformationAndStatus/TransactionInformationAndStatus`. | `PaymentId` |
| `answer` | Yes | `accepted` or `rejected`. The bank's own words, closed. | `Answer` |
| `rejectionReason` | With `rejected` | A code of ISO's status reasons: `StatusReasonInformation/Reason/Code`, below the same element. | `RejectionReason` |

What the payment route answers:

| Request | Status | Kind | `detail` | Rule |
|---|---|---|---|---|
| With no good credential | `401` | `unauthenticated` | No | CH1 R19 |
| Another method than `POST` | `405` | `unknownRoute` | No | R10 |
| A query parameter | `400` | `invalidRequest` | Names the parameter | CH3 R14 |
| No `Content-Type`, or one that is not JSON in UTF-8 | `415` | `invalidRequest` | No | R9 |
| A body of more than 65,536 bytes | `413` | `invalidRequest` | No | R9 |
| A body that is not one JSON object, or has a field that is unknown, missing, twice, `null` or of another type | `400` | `invalidRequest` | Names the field | R9 |
| A value outside its form, or an amount of zero | `400` | `invalidRequest` | Names the field | R11 |
| An account that the caller may not use, or that has no feed | `404` | `unknownAccount` | No | R12 |
| An amount in another currency than the account's | `400` | `invalidRequest` | Names `amount.currency` | R12 |
| An instruction id that the corporate customer used with other content | `409` | `instructionIdReused` | No | R13, R19 |
| The backend gave no answer, another is at work on the instruction, or the host has no backend | `503` | `unavailable` | No | R13, R20, R21, R48 |
| A fault | `500` | `internalError` | No | CH1 R22 |
| Everything else | `200` | | | R13 |

Every response carries `MyBank-Contract-Version` and `Cache-Control: no-store` (CH1 R17). The version is `0.2.0` until the commit that maps the route, and `0.3.0` from then on (CH1 R16).

### What the adapter asks of Fineract for a booking

These are Fineract's routes and shapes, not the bank's. Paths are below the base address. The reads were sent on 2026-12-22. The body and the answer of a write are as LG3 gives them.

| Request | The adapter reads |
|---|---|
| `GET /savingsaccounts/external-id/{account number}/transactions/external-id/{booking reference}` | `transactionType.code`, `amount`, `currency.code`. |
| `GET /savingsaccounts/external-id/{account number}` | As CH9 R12: `id`, `currency.code`. |
| `GET /businessdate` | As CH9 R26. |
| `GET /paymenttypes` | An array. Of the entry whose `name` is `Money Transfer`: `id`. |
| `POST /savingsaccounts/external-id/{account number}/transactions?command=withdrawal`, or `deposit` | That the status is from `200` to `299` and the body is JSON. Nothing of the body. |
| `GET /savingsaccounts/{id}/transactions/{transaction id}`, for R40 | `externalId`, when it is there. |

The body of a write (R38):

```json
{
  "transactionDate": "2026-12-06",
  "transactionAmount": 600.00,
  "paymentTypeId": 1,
  "externalId": "MB-5f7a0c1d2e3b4a5968778695a4b3c2d1",
  "dateFormat": "yyyy-MM-dd",
  "locale": "en"
}
```

A transaction read by its id, as far as the adapter reads it. The first deposit of the account `99-0001-0000002-000`, which the generator booked:

```json
{
  "id": 1,
  "transactionType": { "id": 1, "code": "savingsAccountTransactionType.deposit", "value": "Deposit" },
  "entryType": "CREDIT", "accountId": 1, "externalId": "GEN-20261101-00105",
  "date": [2026, 11, 1], "submittedOnDate": [2026, 11, 1],
  "currency": { "code": "NZD" },
  "amount": 250000.000000, "reversed": false
}
```

An interest posting read the same way has no `externalId`. The refusals are those of LG6, "Routes and wire shapes".

### Configuration

What CH4 adds to `bank-worker`:

| Name | As an environment variable | Holds | When absent |
|---|---|---|---|
| `Payments:Completion:Interval` | `Payments__Completion__Interval` | The wait between two ticks of completion, and how long an instruction has been without an answer before completion takes it up (R24, R47). | `00:01:00` |

Both hosts already hold `ConnectionStrings:Payments` (SK3). With CH4 it is first used for more than the start-up check and a health check.

What CH4 adds for a test run:

| Variable | Holds | When absent |
|---|---|---|
| `MYBANK_TEST_FINERACT_WRITES` | `yes`, to let the legacy-bank checks that write run (R51). | Those checks are skipped. |

### What the first consumer needs, and what meets it

For each need in sections 2, 5 and 6 of [../consumers/mywealth.md](../consumers/mywealth.md) that is about a payment. "Its adapter" is the consumer's own adapter for this bank, which is not in this repository. Nothing here is built for that consumer: each row is a rule that holds for every client.

| Need | Met by | Left to its adapter |
|---|---|---|
| A payment carries an instruction id, and the same id with the same content gets the first answer and pays once (section 2, rule 5). | R17 to R21. The record is kept for ever (R28). | To send the 32-character form of its GUID: an id has at most 35 characters. |
| The same id with other content is an error. | `409`, `instructionIdReused` (R19). | |
| The outcome comes from the feed, and there is no status query (rule 6). | An accepted instruction is debited at once, and its debit entry has the instruction id as `endToEndId` (R21, R44). | |
| A bank that cannot be reached is a normal state (rule 7). | `503`, `unavailable`, which is not an answer. The same instruction sent again leads to the one answer (R21, R22). | To send again with the same id, which it does. |
| A request names the account, the amount, the currency, a reference and a payee with a full account number and a name (section 5). | The path, `amount`, `payee` and `reference` (R3). Its reference of at most 18 characters is within 140. | To write the amount as the object, with whole cents. |
| A request with a return of and no payee. | CH6. | |
| Accepted, with the bank's payment id. | `paymentId` and `answer` (R4). | Nothing: 32 characters are within its 100. |
| Rejected, with one of five reasons, any other being "refused". | `rejectionReason`, a code of ISO's. CH4 gives `AM04`. | To map `AM04` to "insufficient funds", and every code it does not know to "refused". |
| The call fails, and it sends again. | An error or a failure is no answer (ADR 0006 point 38). | |
| The classes of failure (section 6). | `401`; `404` with `unknownAccount`; `503` with `unavailable`; `409` for an id used with other content. | By status alone it cannot tell `invalidRequest` from a cursor it cannot use. The kind tells. |

## Test list

Tests are in these projects.

- `Primitives.Tests`: the reading of an amount.
- `Backends.Port.Tests`: the port's new types.
- `Payments.Tests`: the domain code, with no database; and the use cases, against a test database and the canned booking backend, with a `TimeProvider` that the test controls. Each test uses corporate customer ids and instruction ids that no other test uses (ADR 0002 point 28). A test of completion, which reads every instruction of the store, asks for a fresh database.
- `Channels.Tests`: the frame's reading of a body, against routes that the test makes up; the payment route, against a test database, with a payments module that is given the canned booking backend; and intake, against the canned backend of CH2, whose movements may now carry a booking reference.
- `Backends.Fineract.Tests`: the adapter's booking, against canned responses and against the stand-in; and the legacy-bank checks.
- `FineractStandIn.Tests`: the stand-in's bookings, against the canned responses.
- `Contract.Tests`: the checks of the contract's files, with no bank; the reference consumer, against made-up banks; and the contract tests, against the bank under test (CH3 R29), once for each backend.
- `SchemaApplicator.Tests`, `Architecture.Tests`, `Hosts.Tests`: the scripts and the models, the references, and what the hosts compose.

Unless a test says otherwise: "the customer" is a corporate customer of the test's; "the account" is an account in NZD that has a feed given to the customer; and "the instruction" is one for 600.00 NZD to the payee `Harbour Supplies Ltd`, account `06-0501-0987654-001`, with the reference `Order 88`, under an instruction id drawn for the test. A test of a rule about amounts uses JPY and KWD as well as NZD (ADR 0004 point 41).

### R1, R6, R55 The contract's files

In `Contract.Tests`, with no bank:

- Every check of CH1 R1 to R11 runs on the real files and finds nothing.
- The description has the operation `sendPaymentInstruction`, `POST /v1/accounts/{accountNumber}/payment-instructions`, with the body `PaymentInstruction` and the result `PaymentAnswer`. It still has `listEntries` (R55). Neither test names a version or counts the operations.
- Each request example of `sendPaymentInstruction` is valid under `PaymentInstruction`, and each response example under `PaymentAnswer`, in the closed reading.
- **Values that must pass and values that must not.** `PaymentInstruction` takes the instruction with and without `reference`. It refuses one without `instructionId`, without `amount` and without `payee`; an `instructionId` of 36 characters; an `amount` that is a number; a `payee` without `account`; a `payee.name` of 141 characters and a `payee.account` of 35; a `reference` that is empty; and a field `executionDate`. `PaymentAnswer` takes both answers. It refuses one without `paymentId`; an `answer` of `pending`; and a `rejectionReason` of five characters. In the closed reading it refuses a field `note`, and in the open reading it takes it.

### R8 Reading an amount

- `10.50`, `10.5`, `10.5000`, `10` and `0.01` of NZD are read, and the first three are the same money. `1050` of JPY and `1.234` of KWD are read.
- `-0.01` and `0` are read: the reading does not judge a sign. The route does (R11).
- Not read: `10.505` of NZD; `10.5` of JPY; `1.2345` of KWD; `1e2`; `+10.50`; `10,50`; ` 10.50` with a space; `010.50`; `.50`; `10.`; an empty text; `1000000000000000.00`.
- Every amount that `Primitives` writes (CH2 R3) is read back as the same money. Under a culture with a decimal comma the same texts are read the same.

### R9, R10 The frame reads a body

In `Channels.Tests`, with a made-up route `POST /v1/things` that names a string `name` that must be there, a string `note` that may be left out, and an object `owner` with a string `id` that must be there:

- `{ "name": "a", "owner": { "id": "x" } }` reaches the route, which is given the three values. So with white space, in another order, and with `Content-Type: application/json; charset=utf-8`.
- Each answers `415`, `invalidRequest`, and the route was not called: no `Content-Type`; `text/plain`; `application/json; charset=iso-8859-1`.
- A body of 65,537 bytes answers `413`, with a `Content-Length` and without one. One of 65,536 bytes that is a good object reaches the route.
- Each answers `400`, `invalidRequest`, with a `detail`, and the route was not called: no body; `[]`; `"a"`; JSON that breaks off; an object followed by more text; bytes that are not UTF-8; a body sent in chunks, the first of which has a length that is no number; `{ "name": "a", "nmae": "b", "owner": { "id": "x" } }`, whose `detail` names `nmae`; `name` twice; no `owner`, whose `detail` names `owner`; `"owner": { }`, whose `detail` names `owner.id`; `"owner": { "id": "x", "more": 1 }`, whose `detail` names `owner.more`; `"name": null`; `"name": 7`; `"owner": "x"`.
- A request with no good credential and a body of ten megabytes answers `401`, and the test saw no byte of the body read.
- `GET /v1/things` answers `405`, `unknownRoute`, with `Allow: POST`. A `GET` route with a body is given no body.

### R11 to R13 The payment route

In `Channels.Tests`, against a test database:

- The instruction is answered `200`, with a `paymentId` of 32 hexadecimal digits and `answer` `accepted`. The canned booking backend was asked for one debit of 600.00 NZD on the account.
- **The form.** Each answers `400`, `invalidRequest`, with a `detail` that names the field, and the store of the payments module holds nothing for it: the path `/v1/accounts/9900010000002000/payment-instructions`; an `instructionId` that is empty, has 36 characters, or holds `_`; `amount.currency` of `XXX` and of `nzd`; `amount.amount` of `0`, `0.00`, `-1.00`, `10.505`, `1e2` and an empty text; a `payee.name` of 141 characters; a `payee.account` of 35; a `reference` of 141; a `payee.name` with a line feed.
- A `payee.name` of 140 characters outside the basic plane, which is 280 UTF-16 units, is taken, and the store holds it code point for code point. `Te Whānau Trading Company` is kept as it came.
- **The account.** For an account with no feed, a feed given to nobody and a feed given to another corporate customer: `404`, `unknownAccount`, the three bodies the same but for the `traceId`, and nothing recorded. An unknown account with an amount in USD is `unknownAccount`: the account comes before the currency.
- **The currency.** 600.00 USD to the account in NZD answers `400`, `invalidRequest`, with a `detail` that names `amount.currency`, and nothing is recorded. `1050` JPY to an account in JPY is taken.
- **A stopped feed.** The instruction on an account whose feed is stopped is answered `accepted`.
- **The three outcomes** (R13). With a canned booking backend that refuses: `200`, `rejected`, `AM04`. With an instruction id that was used with another amount: `409`, `instructionIdReused`, no `detail`. With a backend that says "try again later": `503`, `unavailable`, no `detail`.
- No response of this list holds a booking reference.

### R14 to R16 The project and the ids

- The architecture test passes with `Payments` referencing `Backends.Port`, `Primitives` and `Platform`, and `Channels` referencing `Payments`. A case project `Payments` with the literal `channels.Feed` is a failure (CH2 R14).
- A thousand payment ids are a thousand different ones, each 32 hexadecimal digits in lower case. A thousand booking references are a thousand different ones, each `MB-` and 32 such digits.
- No public member of `Payments` takes or gives a `BusinessDate`: read by reflection.

### R17 to R19 Recording, and an instruction id that was used

In `Payments.Tests`, with a canned booking backend that books:

- **A first instruction.** The store holds one record with the customer, the instruction id, the five things of the content, a payment id and the test's system time; one booking of the direction `debit`; and, when the work has ended, an answer `accepted` and the state `accepted`.
- **Recorded before the backend is asked.** The canned booking backend, when it is called, reads the store from a connection of its own: the record, the booking with the reference it was asked for, and the state `received` are there, and no transaction holds a lock on them.
- **The same again.** The instruction a second time is given the same payment id and the same answer. The canned booking backend was asked once. The store holds one record, one booking and one answer.
- **The same content, written another way.** An amount of `600.5` first and `600.50` then is the same instruction.
- **Other content.** After the instruction, each is answered "used with other content", and the store is as it was: another account of the customer; 600.01; `Harbour Supplies Ltd.` with a full stop; the payee's account with its last digit changed; the reference `order 88`; no reference; and the first instruction without a reference followed by one with it.
- **After a rejection.** With a backend that refuses, the instruction is rejected. Sent again with a backend that would book, it is rejected again, with the same payment id, and the backend was not asked.
- **Another corporate customer.** The same instruction id from a second customer, on its own account, is a new instruction with another payment id.
- **Two at once.** Twenty calls at once with one instruction: the store holds one record and one booking, and the canned booking backend was asked for one booking reference. Every call is given the one answer or "try again later", and at least one is given the answer. The same twenty again are all given the answer.
- **The log.** One entry of level `Information` for the record, with the payment id and `600.00 NZD`, and none that holds `Harbour` or `Order 88`. One of level `Warning` for "used with other content".

### R20 to R22 The lock, the answer, and a stop after each step

In `Payments.Tests`:

- **The lock is not free.** While a first call waits inside the canned booking backend, a second call with the same instruction gives "try again later" at once, and the backend was asked once. A call for another instruction goes to its end meanwhile.
- **The lock ends with the connection.** A call whose connection the test closes leaves a lock that the next call gets.
- **Refused.** The answer is `rejected` with `AM04`, the state is `rejected`, and `AnsweredBy` is `request`.
- **Try again later.** Nothing is written but the three rows of R17. The log has one entry of level `Warning` with the payment id and the canned backend's reason. The next call asks the backend again, with the same booking reference.
- **The answer is in the store before it is given.** The test reads the store the moment the call gives its answer: the answer is there.
- **Stopped after each step** (R22). The test ends the work at each row of the table "An instruction that stops", by cancelling it or by an exception from the canned booking backend. After each, the store holds what the table says. The next call then brings the instruction to the answer the table says, and the canned booking backend was never asked for a second booking reference.
- **Refused, then booked.** The backend refuses, and the work stops before the answer is written. The next call, with a backend that now books, is given `accepted`, and that is the one answer in the store.
- **The invariants**, asserted after every test of this project that writes: every record has exactly one state and exactly one booking of the direction `debit`; the state is `received` exactly when there is no answer, and is otherwise the answer's word; no payment id and no booking reference occurs twice.
- **The counter** `mybank.payments.instructions.answered` went up by 1 for each answer written, with its two attributes. The test listens to the meter `MyBank.Payments`.

### R23, R24 The state, and completion

In `Payments.Tests`, on a fresh database, with the work composed into a small host of the test's:

- **The first tick** comes when the host has started, and the next when the test has moved the time on by the interval, and not before.
- **An instruction left without an answer.** The backend says "try again later" to a call. The time is moved on by one interval: completion asks the backend, which now books, and the store holds the answer `accepted`, written by `completion`. A call with the same instruction is then given that answer.
- **Not too soon.** An instruction that was recorded less than one interval ago is not taken up at a tick.
- **For as long as it takes.** With a backend that says "try again later" for ten ticks, the instruction is asked for at each, is `received` after each, and the log has a `Warning` for each. At the eleventh the backend books, and the answer is written.
- **A refusal.** Completion writes `rejected` with `AM04`.
- **A booking that was made and not answered.** The backend books and the work stops before the answer is written. Completion asks, is told booked, and writes `accepted`. The backend holds one booking.
- **The lock.** An instruction whose lock the test holds is passed over at a tick, and taken up at the next.
- **One after the other.** With five instructions on one account, the canned booking backend is never inside two calls at once.
- **At most 100 a tick**, the oldest first: with 120 instructions without an answer, 100 calls are made at the first tick and 20 at the next.
- **A failure on one** does not end the tick: the others are brought to their answers.
- **Stopping.** With two instructions without an answer, the host is asked to stop while completion waits inside the canned booking backend for the first. The backend then books: the first gets its answer, the host stops, and the backend was not asked for the second.
- **A failure as the host stops.** The host is asked to stop while completion waits inside the canned booking backend, which throws an exception that is no cancellation when it is cut off after 20 seconds: the host stops, the work of completion ended with no fault, the log has one entry of level `Error`, and the instruction stays `received`. The same when the host is asked to stop while completion waits where it reads the instructions, at a table that the test holds: the log has the one entry of a read that failed.
- **Stopping, and a backend that does not answer.** The host asked to stop waits for as long as the time is not moved on. When the test has moved it on by 20 seconds the host stops, and the instruction is `received`.
- **No backend.** No tick comes, and nothing is asked.
- **The configuration.** No problem: no value; `00:00:01`; `01:00:00`. A problem that names the variable: `00:00:00`; `01:00:01`; `soon`.

### R26 What is known of a booking

In `Payments.Tests`:

- For the booking reference of the instruction: the account number, `debit`, 600.00 NZD, the instruction id as the end-to-end id, the payee's name and account, `Order 88`, and no booking returned.
- For an instruction with no reference: no reference.
- It is known while the instruction is `received`, and when it is `rejected`.
- For `MB-` and 32 zeros: not known. For three references of which the second is not known: three answers, in the order asked.
- The read waits for no lock: it is answered while another connection holds the instruction lock and an open transaction on the state's row.

### R27 to R29 The scripts

In `SchemaApplicator.Tests`, by the tests that are there: both scripts keep SK2 R32 to R38 and CH2 R12; the carried set builds a database and changes nothing when it is applied again; and the models of `Payments` and of `Channels` agree with the database (CH2 R13). The test finds the `DbContext` of `Payments` by itself.

In `Payments.Tests`, as `mybank_payments`:

- A record, a booking, an answer and a state are inserted. An `UPDATE` of the record is refused with SQL Server's error 229, and so is a `DELETE` of it. The same for the booking and for the answer. A `DELETE` of the state is refused, and an `UPDATE` of its `State` succeeds.
- A payee's name, a payee's account and a reference of spaces alone are inserted. An empty one is refused.
- The database refuses: a second record with the same corporate customer and instruction id; a second answer for one payment id; a second booking of the direction `debit` for one payment id; an answer `rejected` with no reason; an answer `accepted` with one; an amount of zero; a state `pending`; a booking for a payment id that no record has.
- A `SELECT` from `channels.StatementEntry` is refused.

In `Channels.Tests`, as `mybank_channels`:

- An entry is inserted with the five columns, and one with none. A second entry of the feed with the same booking reference is refused, and one of another feed is not (CH10 R26). Two entries with no booking reference are not.
- The database refuses: a counterparty's name with no account; an end-to-end id with no booking reference.
- An `UPDATE` of an entry's `EndToEndId` is refused, as every update of an entry is (CH2 R11).

### R30 to R34 The port's types

In `Backends.Port.Tests`:

- `MB-5f7a0c1d2e3b4a5968778695a4b3c2d1` makes a booking reference. None is made of: `GEN-20261101-00105`; `CHK-T-bdc4a3e9-2`; `MB-` and 31 digits; `MB-` and 32 digits with a capital `A`; `mb-` and 32 digits; an empty text.
- Two booking references are equal when their texts are.
- A movement with a booking reference and one without are made. Two movements that differ in the booking reference alone are not the same content.
- The canned booking backend gives each of the three answers, and tells the test what it was asked. Asked for an amount of zero, the port throws.

### R35 to R39, R41 The adapter's booking

In `Backends.Fineract.Tests`. A test of one response uses a canned response. A test of several requests uses the stand-in, which holds the account with a balance of 1,000.00 NZD and the business date 2026-12-06.

- **A debit.** The answer is booked. The stand-in was sent, in order: the look, the account, the business date, the payment types, and one `POST` with `command=withdrawal`. The body of the write has the six members of R38 and no other, with `"transactionDate":"2026-12-06"`, `"transactionAmount":600.00` and the booking reference as `externalId`. The stand-in holds one withdrawal of 600.00 with that external id, and a balance of 400.00.
- **A credit** is a deposit, the same way.
- **JPY and KWD.** An amount of `1050` JPY is written `1050`, and `1.234` KWD is written `1.234`.
- **No key.** No request of this project carries an `Idempotency-Key`. The fixture asserts it when a test ends, and that every request was a `GET` or one of the two writes.
- **Asked again.** The same booking a second time answers booked. The stand-in was sent the look and nothing else, and holds one withdrawal.
- **Refused.** A debit of 1,000.01 answers refused, `insufficientFunds`, after a second look that does not find the reference. The stand-in holds no transaction with the reference. The same booking after a deposit of 1.00 answers booked: a refusal is not remembered behind the port.
- **A hold counts.** With 500.00 on hold, a debit of 600.00 is refused.
- **A conflict.** By a hook the first write is answered with the conflict: the adapter sends it again, the answer is booked, and the stand-in holds one withdrawal. With three conflicts: try again later, three writes were sent, and the stand-in holds none.
- **An answer that is lost.** By a hook the write is booked and gets no response. When the test has moved the time on by 30 seconds, the answer is "try again later", and one write was sent. The next call looks, finds the withdrawal, and answers booked. The stand-in holds one.
- **The reference is booked between the look and the write.** A hook books the same reference just before the write. With a debit of 400.00, which the account still covers a second time, the write is refused as an external id in use. With one of 600.00, which it does not, the write is refused for lack of money. Either way the adapter looks once more, and answers booked. The stand-in holds one.
- **The reference is booked after a conflict.** The first write is answered with the conflict, and a hook books the same reference before the second, which is refused for lack of money. The answer is booked, and the stand-in holds one.
- **The second look gets no answer** that can be used, after a refusal for lack of money: try again later, and not refused.
- **The reference with other content.** The stand-in holds a deposit under the reference, and a debit is asked for: try again later, a line for the log at level `Error`, and no write was sent. The same for a withdrawal of another amount.
- **A booking that was undone.** The stand-in holds the withdrawal, marked reversed: the answer is booked, and no write was sent.
- **The account.** An account number that the stand-in does not have: try again later, a line at level `Error`, no write. An amount in USD for the account in NZD: the same.
- **No payment type** named `Money Transfer`, and no business date: try again later, no write.
- **A refusal the adapter has no rule for.** By a hook the write is answered `400` with the entry `error.msg.savingsaccount.transaction.in.the.future`: try again later, and the line for the log names the status and the error codes and holds no text of Fineract's.
- **Out of reach.** The stand-in stopped before the look, and before the write: try again later, with nothing thrown.
- No reason and no line of any test holds the password, a header or a `defaultUserMessage`.

### R40, R42 The booking reference on a movement

In `Backends.Fineract.Tests`:

- **From canned responses.** The transaction of the deposit `GEN-20261101-00105` gives a movement with no booking reference. The canned transaction of a withdrawal that the adapter booked gives a movement with its reference. The canned interest posting, which has no `externalId`, gives none.
- **With the stand-in.** After a deposit by the test, with no external id, a debit by the adapter, a deposit with the external id `CHK-T-1a2b3c4d`, an interest posting and a tax: the page has five movements, and only the debit carries a booking reference, which is the one it was booked under.
- The stand-in was asked for one transaction for each of the three deposits and withdrawals, and for none for the interest and the tax.
- **An undoing.** After an undo of the adapter's debit: the page gains an undoing, no transaction is read for it, and the movement, read again from the start, still carries its reference.
- **A read that fails.** With the stand-in stopped before the second read of a transaction, the call answers unreachable, and no page is given.
- **The same again.** Every page, asked for a second time after the same position, has the same items with the same booking references.
- **Intake against the adapter**, with a test database, the use cases of `Channels` and of `Payments`, and the stand-in: the instruction is taken by the payments module, which books through the adapter. A run of intake then appends one debit entry of 600.00 with the instruction id as its end-to-end id, the payee and `Order 88`. The feed's last balance is the stand-in's, and the check agrees.

R42 is kept by the behaviour check of LG6 R69, in `legacy/`.

### R43 to R46 Intake, and the feed

In `Channels.Tests`, with the canned backend, a payments module on the same test database, and instructions that the test recorded through it:

- **A movement with a booking reference** that the payments module knows becomes an entry with the booking reference, the end-to-end id, the counterparty's name and account, and the reference. A movement with none becomes an entry with none of the five. Both in one page.
- **No reference.** An instruction with no reference gives an entry with a counterparty and no reference.
- **Asked once for a page**, with no transaction open: the test's payments module, when it is called, reads the feed's row from a connection of its own with an update lock, and is not kept waiting. A page with no booking reference asks nothing.
- **The payments module cannot answer.** The run ends and has changed nothing: no entry, the same position, no stop, and one entry of level `Warning`. The next run takes the page in.
- **An undoing of the debit** gives a credit entry whose return of is the debit entry, with none of the five.
- **Each piece of activity once.** The same page again appends nothing. The same movement again with another booking reference, and with none, cannot be taken in: `itemChanged`.
- **`itemBookingUnknown`.** A movement with the reference `MB-` and 32 zeros: nothing of the page is taken in, the position has not moved, and the feed is stopped with that reason and the item's source reference.
- **`itemBookingDiffers`.** A movement that carries the reference of the instruction and is a credit; one of 600.01; and one on the feed of another account.
- **`itemBookingTwice`.** A second movement, with a source reference of its own, that carries a reference an entry already has. So when the first of the two is earlier in the same page.
- **It is put right.** The canned backend then gives the item with no booking reference: the next run takes the page in, and when its check agrees the feed is no longer stopped.
- **The page of the feed** (R46). The debit entry is written with `endToEndId`, `counterparty` with `name` and `account`, and `reference`. An entry with no reference has no `reference`. No entry has `returnReason`, no field is `null`, and no response holds a booking reference. A page with such an entry is valid under `EntryPage` in the closed reading.

### R47, R48 The hosts

In `Hosts.Tests`, with a stand-in as Fineract:

- `bank-api` and `bank-worker` start, and `/health` of each answers `200`.
- `bank-worker` with `Payments__Completion__Interval` of `soon` exits with `2`, and what it wrote names the variable.
- **End to end.** With a corporate customer, a feed and the account given, the instruction sent to `bank-api` is answered `accepted`. The stand-in holds one withdrawal whose external id has the form of a booking reference. Within a few ticks of `bank-worker` the feed route gives a debit entry with the instruction id as `endToEndId`.
- **No backend.** `bank-api` with no `Backend__Name` starts, and what it wrote says at level `Warning` that it takes no payment instruction. The instruction answers `503`, `unavailable`, and `payments.PaymentInstruction` holds no row. `bank-worker` with no backend says that it runs no completion.
- **Completion in the host.** The stand-in gives no response, and the instruction answers `unavailable`. The stand-in answers again: within a few intervals of one second the store holds the answer `accepted`, written by `completion`, and the stand-in holds one withdrawal.

### R49, R50 The stand-in's bookings

In `FineractStandIn.Tests`:

- **Held to the canned responses** (CH9 R34). One test for each canned response of R50.
- Each row of the table "The stand-in's bookings": what the stand-in holds and answers after the request.
- A write over HTTP makes what the library's deposit makes: the journal of the account has one entry more, and the balance has moved.
- A refused write uses up an id of the series, and books nothing.
- A write with an external id that an undone transaction has is refused.
- **The hooks**, one test each: the conflict, after which the stand-in holds nothing new; a write that is booked with no response; and writes held back until the test lets them go.
- `PUT` and `DELETE` to the path of a transaction answer `404`: the stand-in takes the two writes of R38 and no other.

### R51 The legacy-bank checks that write

In `Backends.Fineract.Tests`. Each is skipped as R51 says.

- Without `MYBANK_TEST_FINERACT_WRITES` every check of this list is reported as skipped, with a reason that names it and says that the check writes. The checks of CH9 still run.
- **A credit and a debit.** A credit of 1.00 NZD and then a debit of 1.00 NZD on `99-0001-0000002-000`, each under a new booking reference, answer booked. The check reads each transaction by its external id itself: a deposit and a withdrawal of 1.00, dated Fineract's business date. Each asked again answers booked, and the account's journal has two entries more, not four.
- **Refused.** A debit of the account's balance plus 1.00 answers refused, `insufficientFunds`, and no transaction has its reference.
- **Read back.** The pages of the account, read through the port to the end, have a movement for each of the two with its booking reference, and no movement of the generator carries one.
- **The balance** of the last page is what it was before the checks.
- **The shapes.** Each canned response of R50, made again on the real Fineract, has every member the adapter reads, of the same JSON type.

### R52, R53 The test backend, and the reference consumer

In `Contract.Tests`. The reference consumer is given a made-up bank, as in CH3:

- It sends the instruction as JSON by the description, and after a result holds the answer with the instruction. After an error, and after a response with no body, it holds no answer, and sends the same bytes again.
- **It refuses**: a second answer with another `paymentId`; a second answer `rejected` after `accepted`; another `rejectionReason`; a `paymentId` that another reference consumer of the run holds; `rejected` with no `rejectionReason`; `accepted` with one; a debit entry with the `endToEndId` of an instruction it holds as rejected; a debit entry with an `endToEndId` it never sent; a debit entry for an instruction of 600.00 with the amount 600.01, with another counterparty's account, and with another reference; and two debit entries with one `endToEndId`.
- It takes an answer with a field it does not know, and a `rejectionReason` it does not know.
- It names the accepted instructions that have no entry yet.

The test backend, for each implementation: after an instruction the count of R52 is one higher, and after the same instruction again it is the same; and with the hook, the booking is made, the bank's request gets `unavailable`, and the count is one higher.

### R2 to R7, R10 to R13 An instruction, as a client sees it

In `Contract.Tests`, against the bank under test. Each test makes its accounts in the test backend with a credit of 1,000.00, starts their feeds and gives them to `first` through the operator routes, and sends and pulls with the reference consumer.

- **Accepted.** The instruction is answered `accepted`, with a payment id. The feed gains a debit entry of 600.00 whose `endToEndId` is the instruction id, with the payee as `counterparty` and `Order 88` as `reference`, repeated as CH3 R32 says. The statement balance after it is 400.00, which is the balance the test backend tells.
- **The same again.** The same bytes a second time, and a tenth: the same answer, with the same payment id. The count of R52 is one, and the feed has one debit entry for the instruction.
- **Written another way.** The same instruction with the amount `600.0000`, and with the members in another order, gets the same answer.
- **`instructionIdReused`.** The same instruction id with 600.01; with another payee's account; without the reference; and on the caller's other account. Each answers `409`. After each, the first instruction, sent again, still gets its answer.
- **Rejected.** An instruction for 1,000.01 is answered `rejected`, with `AM04` and a payment id. After a credit of 500.00 the same instruction is answered `rejected` again, with the same payment id. No entry ever carries its instruction id: the test pulls to an empty page after a later instruction's entry has come. The same amount under a new instruction id is then answered `accepted`.
- **Another corporate customer.** `second` sends an instruction with the instruction id that `first` used, on its own account: a new answer with another payment id.
- **`unknownAccount`.** With the credential `first`: an account that is given to `second`, and one that has no feed. The bodies differ in nothing but the `traceId`, and `second`'s account has no new movement.
- **`invalidRequest`.** A body with a field `executionDate`; one without `payee`; an amount of `0`; an amount of `10.505`; an amount as a JSON number; `"reference": null`; an amount in USD for an account in NZD; a `?force=true`; `Content-Type: text/plain`, which is `415`; and a body of 70,000 bytes, which is `413`. Each has the status of its case, and after each the same instruction id, sent well, is answered `accepted`: nothing was used up.
- **A stopped feed takes instructions.** The hook of CH3 R30 stops the feed. The instruction is answered `accepted`. The pull at the end of the feed gets `feedStopped` until the hook puts the balance right, and then the debit entry.
- **The other currency.** An instruction in USD on the caller's USD account: its debit entry is in USD, and the NZD account has no new entry.
- **A method the route does not have.** `GET` to the payment route answers `405`, `unknownRoute`, with `Allow: POST`.
- **Every answer is checked.** Each `200` of this list is valid under `PaymentAnswer` in the closed reading (CH3 R33), and every response carried `MyBank-Contract-Version` with the landed version.
- **No backend's word.** No response of this list holds the text of a booking reference or the name of a backend.

With a bank under test of its own:

- **An answer that is lost.** With the hook of R52, the instruction gets `503`, `unavailable`. Sent again, it is answered `accepted`. The count of R52 is one, and one debit entry comes.
- **The backend goes away.** The instruction gets `unavailable`, and again a second time. The feed is served meanwhile. The backend comes back: the same instruction is answered `accepted`, the count is one, and its debit entry comes.
- **Completion answers.** The backend is away, the instruction gets `unavailable`, and the backend comes back. The test does not send again: the debit entry comes all the same, and the instruction sent afterwards is answered `accepted` with the count still one.
- **Both hosts stop and start.** After an accepted instruction the hosts are stopped and started. The same instruction gets the same answer with the same payment id, and the reference consumer goes on from its cursor.

### R54 to R57

No automated test of their own, beyond the run of CH3 R35 with the rule of R54. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The four `curl` requests of `docs/operator-routes.md` make the corporate customer `local`, start a feed for `99-0001-0000002-000` in `NZD`, give it the account, and issue a credential for it.
2. With the secret of that credential, the request of "Routes and wire shapes" answers `200`, `accepted`, with a payment id. Sent again, it answers the same, with the same payment id.
3. Within a minute the feed of the account ends with a debit entry of 600.00 whose `endToEndId` is the instruction id, and the statement balance of the last page is 390,009.25, which is what Fineract gives for the account.
4. The search of the account's transactions, by a request of `legacy/README.md`, shows one withdrawal of 600.00, with an external id that begins with `MB-`.
5. The same instruction id with the amount `600.01` answers `409`, `instructionIdReused`.
6. An instruction for 500,000.00 answers `200`, `rejected`, `AM04`. Sent again, the same. No entry comes for it.
7. `stop`, by the legacy tooling. A new instruction answers `503`, `unavailable`. `start`. Within two minutes, with no request sent, the feed has the debit entry of that instruction, and the instruction sent again answers `accepted`. Fineract holds one withdrawal for it.
8. On a baseline, so before step 1 or after a `restore`, and with no bank running: without the third variable of R51 the legacy-bank checks that write are skipped, and those of CH9 pass. Then, with all three set, those that write pass. After step 2 the check of CH9 that starts `bank-worker` on a fresh database cannot pass: that database does not know the bank's bookings, and the feed stops as R45 says.
9. `git status` shows no new file, and no file of the repository holds a secret.
10. The legacy bank is no longer the baseline. The way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. The tree builds, and `dotnet test` passes at the root and in `legacy/`, after every commit but a red one.

Done before this spec was accepted, in the change that brings it to `master`: R55. It is a change to one test under `tests/Contract.Tests/`, and it changes no check and no production code. It has no red of its own: the test was shown to pass on the files of `0.2.0` and on those of `0.3.0`. Without it the contract change of R1 does not pass `build-and-test`. The user agreed on 2026-12-22 that this change carries it.

Not done before this spec was accepted: the rule that LG6 gains (R42). The user accepted the spec on 2026-12-22 with that rule seen by two reads and not yet kept by a behaviour check. It is the first commit of step 1.

1. **What LG6 gains, and the projects.** First, in a commit of its own under `legacy/`: the behaviour check of LG6 R69, and the rule in LG6 (R42). The check is run against a baseline, and is shown to assert by one expected value changed and not committed, as LG6 does. Then wiring: `Payments.Tests`, with no test, and the solution. `Channels`, `BankApi` and `BankWorker` reference `Payments`. The canned responses of R50 that a write gives are taken by hand, from the legacy bank that the checks have just run against, which is then put back.
2. **Reading an amount** (R8). Red, then green.
3. **The port's booking** (R30 to R34). The interface, its types, the booking reference on a movement, and the canned booking backend. CH2 R20 changes here. Red, then green.
4. **The stand-in takes bookings** (R49, R50). Red, then green: the tests fail against a stand-in that answers `404` to a write.
5. **The adapter's booking** (R35 to R39, R41). `FineractBackend` implements `IBackendBooking`. CH9 R11 changes here. Red, then green.
6. **The booking reference on a movement** (R40). CH9 R7, R14 and R16 change here. Red, then green.
7. **The tables of the payments module and their rights** (R27, R28). The red commit has the script without its four `DENY` lines, the model, and the tests of R28, which fail because an update succeeds. The green commit adds the lines.
8. **Recording, and an instruction id that was used** (R14 to R19, R23, and R25 for the record). The work of this step records, and gives "try again later" for an instruction with no answer. Red, then green.
9. **The lock, the answer, and a stop after each step** (R20 to R22, and R25 for the answer). Red, then green.
10. **Completion** (R24, and R47 for `bank-worker`). `bank-worker` composes the payments module. Red, then green.
11. **What is known of a booking** (R26). Red, then green.
12. **The entry's columns** (R29). The red commit has the script without its two check constraints and its index, the model, and the tests of the database, which fail because a second entry with one booking reference is taken. The green commit adds them.
13. **Intake copies what the payments module knows** (R43 to R45). `bank-worker` gives intake the payments module. CH2 R34, R38 and R39 change here. Red, then green.
14. **The feed writes them** (R46). CH3 R4 changes here. Red, then green.
15. **The frame reads a body** (R9). The declaration of a route changes here, with CH1 R25. Red, then green.
16. **The contract's files** (R1, R6). No red: the files they read came with this spec.
17. **The reference consumer sends instructions** (R53), against made-up banks. Red, then green.
18. **The payment route** (R2 to R7, R10 to R13, R47 for `bank-api`, R48, R52, and the contract tests). The route joins the route table, `bank-api` composes the payments module, and the landed version becomes `0.3.0`, in `Channels` and in `docs/contracts/README.md` (CH1 R16). The red commit has the tests of the route in `Channels.Tests`, the two gains of the test backend, and the contract tests, which fail on `404`, `unknownRoute`. This is the commit after which the description and the code agree (CH1 R28).
19. **The legacy-bank checks that write** (R51). No red: each is shown to assert, by one expected value changed and not committed, against a baseline, and to be skipped without the third variable. CH9 R37 changes here.
20. **Wiring: how to work** (R54, R56, R57). The root `README.md`, `legacy/README.md`, and the ten steps shown by hand.

Packages used: the four test packages of SK1 in `Payments.Tests`, and `Microsoft.Extensions.TimeProvider.Testing` there. `Payments`, `Backends.Port` and `Primitives` declare none.

CH4 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.3.0`, the changelog, the four examples of `sendPaymentInstruction`, and "Described". "Landed" stays `0.2.0`. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Payee", "Rejection reason", "Booking" and "Completion". Changed rows: "Booking reference", "Accepted", "Rejected", "Fineract stand-in", "Legacy-bank check", "Reference consumer" and "Test backend". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, rows 20 and 21: what this spec decides. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| Before this spec was accepted | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | Test list, "R1, R6": the test names no version and counts no operation (R55). |
| Step 1 | [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md) | R69, with its check in the test list and its request under "Routes and wire shapes" (R42). Made in the commit under `legacy/` that adds the check. |
| When this spec was accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 46: the five things that "the same content" compares; a resend that meets another at work gets `unavailable`. Point 47 and "What is left open": the Fineract adapter carries a booking reference as the external id alone, with no key, and looks before every write; a refusal is not remembered behind the port, and the payments module's recorded answer, under one lock, is what remembers it. Point 48: completion takes an instruction up one interval after it was received, a minute, and at every tick after. Points 21 and 25: three more items that cannot be taken in. Point 50: the state is a row of its own. |
| When this spec was accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Point 49: the reason of a rejection is the third field that holds ISO's codes, and the answer holds the bank's own words. Point 43: `unavailable`, `instructionIdReused`, `413` and `415` are served. Point 50: the payment id takes ISO's account servicer reference. |
| When this spec was accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 35: the three answers of a booking, and that a booking carries no date. |
| When this spec was accepted | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Points 11 and 36: `Primitives` reads an amount from text, built by CH4. |
| When this spec was accepted | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the rows on the one send call, on the end-to-end id, and on the five reasons name what the contract now has. |
| When this spec was accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | The tracking table, and "Current work". |
| Step 2 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R3, and "It leaves these to later items": the reading of an amount is CH4 R8. |
| Step 3 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R20, and "Domain types": a movement carries a booking reference or none (R34). |
| Step 5, step 6 | [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md) | R7, R11, R14 and R16, and "Routes and wire shapes": the adapter sends the two writes of R38, and reads a transaction for its external id (R40, R41). The stand-in's table: its bookings (R49). |
| Step 10 | [sk3-hosts-and-the-local-run.md](sk3-hosts-and-the-local-run.md) | R10: both hosts reference `Payments`. |
| Step 12, step 13 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | The table `channels.StatementEntry`, and "The fields of a statement entry": the five columns (R29). R34, R38 and R39: the step that asks the payments module, the booking reference in the content of a movement, and the three reasons of R45. |
| Step 14 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | R4, and the table "The fields of an entry": the three fields are written, from their columns (R46). |
| Step 15 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md) | R25, and "It leaves these to later items": a route with the method `POST` names the fields of its body, and the frame reads it (R9). |
| Step 18 | `docs/contracts/README.md` | "Landed" is `0.3.0`. |
| Step 19 | [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md) | R37: a legacy-bank check that writes needs the third variable (R51). |
| Step 20 | Root `README.md`, `legacy/README.md` | What R57 lists. |
| When CH4 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
