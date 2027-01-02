---
title: "CH8: The end-of-day statement as camt.053"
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
  - docs/consumers/mywealth.md
  - docs/contracts/README.md
  - docs/overview.md
  - docs/features/sk4-code-checks-of-the-architecture-test.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch1-the-frame-of-the-outward-contract.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch6-return-of-an-inward-payment-and-recalls.md
  - docs/features/ch7-credentials-and-what-the-bank-reports.md
  - docs/features/ch9-the-fineract-adapter-reading.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/ch11-work-that-holds-up-other-work-and-small-corrections.md
  - docs/features/mg1-the-new-core-as-the-second-backend.md
  - docs/features/co2-the-change-of-backend.md
---

# CH8: The end-of-day statement as camt.053

The last item of the [CH roadmap](../roadmaps/ch-channel-layer.md). It relies on [ADR 0006](../adr/0006-form-of-the-outward-contract.md) for the route, its errors and its credential, and for the mapping from each field of an entry to ISO 20022; on [ADR 0005](../adr/0005-the-channel-layer-owns-its-store.md) for the feed, the backend balance check and the rule that a served record never changes; on [ADR 0003](../adr/0003-clock-and-business-date.md) for whose the business date is; on [CH1](ch1-the-frame-of-the-outward-contract.md) for the frame and the checks of the contract's files; on [CH2](ch2-the-channel-store-the-backend-port-and-intake.md) for the channel store, the backend port and intake; on [CH3](ch3-the-statement-feed.md) for the feed route, the accounts a corporate customer may use and the tools of the contract tests; and on [CH9](ch9-the-fineract-adapter-reading.md) for where a booking date comes from.

## Summary

CH8 gives a corporate customer's system the formal statement of one account for one business date: a `camt.053.001.08` document of ISO 20022, built from the channel store alone. A statement holds entries of the account's feed, between two statement balances of the feed, and it never changes once it is made.

It adds:

- the contract change to version `0.7.0`: the route of the statement, how the document is written, and two error kinds. It was written with this spec, in [../contracts/v1/](../contracts/v1/), and was accepted with it (ADR 0006 point 14);
- in the channel store: the statement day, a record that a business date has ended for a feed, with the place in the feed where it ends and the two balances; the business date that the backend gave, with each backend balance check; and, on a feed's row, the first date that has not ended;
- in intake: a tick asks the backend for its business date before it reads any activity, and the transaction of a check that agreed ends the dates that the backend had ended by then;
- in the frame of CH1: a route may give back a result that is a document and not a JSON object;
- in `Channels`: the use case that reads one statement from the `channels` module schema alone, the code that writes it as a `camt.053.001.08` document, and the route;
- in `Contract.Tests`: the checks of the contract's files know a result that is a document, every statement that a test gets is held to ISO's schema and to the list of elements that the description gives, and the reference consumer reads statements and holds each against the entries it pulled;
- in `Testing`: ISO's schema of `camt.053.001.08`, as a file, and one helper that validates a document under it.

When CH8 has landed, the repository has these new files:

```
database/schema/
  0010_statement_days.sql
docs/contracts/v1/examples/getStatement/
  *.response.xml
tests/Testing/Iso20022/
  camt.053.001.08.xsd
```

It adds no project and no package. Nothing of the Fineract adapter changes, and nothing of the payments module. The backend port gets no new member: intake becomes a second caller of the one that gives the business date.

It leaves these to later items:

- version `1.0.0` of the outward contract. The user declares it (CH roadmap, section 7, row 27). This item is the first use of the mapping to camt.053 that the contract has carried since CH3, and it found no field wrong;
- a statement of more than one date, such as a month; the report of the open date, which ISO 20022 has as `camt.052`; and a notice of single entries, `camt.054`: later candidates, each a route of its own;
- a list of the dates that have a statement. A client asks date by date, and the answer says whether there is one;
- pages of one statement. One document is the whole statement of a date (R8);
- ISO's bank transaction codes, by domain, family and sub-family, in place of the bank's own code for a kind: when the bank knows enough of a movement to give one (see "What was found while this spec was written");
- totals of a statement (`TxsSummry`), and a running number of an account's statements (`ElctrncSeqNb`, `LglSeqNb`): when a consumer needs one. Either is a compatible change;
- the name of the account's owner, and an identification of the bank itself, in the document: the channel layer keeps no name of a corporate customer (CH3 R7), and the bank has no identifier that another bank would know;
- the statement in another form than camt.053: not planned;
- the correcting entry of CH2 R51 in a statement: the item that builds the correcting entry;
- how the new core keeps R18: [MG1](mg1-the-new-core-as-the-second-backend.md) R20;
- a guard against a backend whose business date jumps far ahead: [CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R31 to R34.

### The choices the roadmap left

The CH roadmap left these to this spec (item CH8, and section 7, rows 27 and 28). The last three rows are what CH3, CH5 and CH6 left to CH8 by name.

| Choice | Decided | Rule |
|---|---|---|
| The route | `GET /v1/accounts/{accountNumber}/statements/{statementDate}`. It has no query parameter. | R2 |
| The form of the result | An XML document, with the media type `application/xml`. It is the one result of the contract that is not JSON. An error of the route is the JSON of every error. | R3, R22 |
| Which version of the message | `camt.053.001.08`, the version that the contract description has named for every field of an entry since CH3. | R3 |
| How the description describes a document | By the name of the ISO 20022 message and a list of the elements that the bank writes, as two extensions of the media type. It gives no schema of its own: ISO's schema is the schema. | R3, R29 |
| What the statement of a business date holds (row 28) | The entries of one run of the feed: from the place where the date before ended to the place where its own date ends. In every case that is expected these are the entries whose booking date is the date, whatever their value dates, as the roadmap suggested. A statement is decided by places in the feed and not by a search for a date, so that it can be closed for good. | R9, R15 |
| When an entry with an earlier value date can still arrive (row 28) | Always, and it changes no statement. A value date decides nothing here. An entry is in the statement of the date on which it was booked, and a statement's balances are booked balances. | R8, R15 |
| An entry that reaches the feed after its booking date has ended | It is in the statement of the first date that had not ended when it came, with its own booking date. Nothing stops for it. The backend is asked never to cause one (R18), and Fineract cannot promise that. | R15, R18 |
| From when a statement is given (row 28) | Once the backend has ended the date and a backend balance check has agreed after that. Before then the request gets an error, `statementNotReady`, and no part of a statement. | R14, R25 |
| How the channel store knows that the backend has ended a date | A tick of intake asks the port for the backend's business date before it reads any activity, and the check that ends the run keeps that date. Every date before it has ended. | R12 to R14 |
| The first date that has a statement | The booking date of the feed's first entry. For a feed that had no entry when the bank first checked it, the business date that the backend had then. An earlier date gets `unknownStatement`. | R11, R25 |
| A date with no entry | It has a statement, with no entry and two equal balances. An account's statements have no gap. | R14, R16 |
| What a statement of a stopped feed gets | A statement that was made is given as always. One that is not made gets `feedStopped`, and never `statementNotReady`: that would be calm where the bank is in doubt. | R25 |
| The two balances | The opening booked balance and the closing booked balance, `OPBD` and `CLBD`. Each is a statement balance of the feed, and the opening balance of one statement is the closing balance of the one before. Both carry the statement's date. | R4, R5, R16 |
| A balance's sign (item CH8) | The amount without its sign, and ISO's credit or debit indicator: `CRDT` for zero or more, `DBIT` below zero. | R5 |
| The id of a statement | One that the bank makes when it ends the date, in the form of an entry id. It is the message's id and the statement's id. | R10 |
| Whether a statement is kept as a document | No. The store keeps the statement day, and the document is written from it and from the feed's entries at each request. Both never change, so neither does the document. | R9, R27, R28 |
| Version `1.0.0` (row 27) | Not declared here. It is the user's to declare. | |
| How a kind is written in camt.053 (CH3) | As a bank transaction code of the bank's own, `BkTxCd/Prtry/Cd`, in the feed's words: `ordinary`, `interest`, `tax`. | R6 |
| How an entry that takes another back is written (CH3) | With ISO's reversal indicator, `RvslInd`, and with the entry id of the earlier entry as a reference of the bank's own, `Refs/Prtry`. | R6 |
| How a payment that came back, and an inward payment that went back, are written (CH5, CH6) | As any entry with a `returnOf` and a `returnReason`: the reference of the bank's own, and the reason under `RtrInf/Rsn/Cd`. No reversal indicator: a return is a new movement of money. | R6 |
| What CH8 writes as an entry's `EntryReference` (CH3) | Nothing. The entry id is the account servicer reference, and an entry has no second id. | R4 |

### What was found while this spec was written

Nothing was sent to Fineract for this spec, and its script was not run on a SQL Server. `Contract.Tests` was run with the contract change in the tree, on 2026-12-23. What is said of ISO's own text of an element's meaning is from memory, and is marked so.

- **ISO's schema was read in three copies, and the examples were validated under it.** ISO's own site refuses an automated request (CH3, "What was found while this spec was written"), so the schema of `camt.053.001.08` was taken from three public repositories that keep it. Two copies are the same byte for byte. The third differs in one line, a comment that gives the moment at which ISO's tool wrote the file. The three examples of this contract change are valid under the schema, by `xmllint`. A copy of the first example with a balance below zero is not valid, nor one with an entry that has no `Sts`, nor one with an entry that has no `BkTxCd`.
- **What the schema asks for.** `GrpHdr` needs `MsgId` and `CreDtTm`. `Stmt` needs `Id`, `Acct` and at least one `Bal`. `Ntry` needs `Amt`, `CdtDbtInd`, `Sts` and `BkTxCd`, and nothing else. `Sts` is a choice of a code or a text of the bank's own, where earlier versions of the message had a plain code. `BkTxCd` must be there, and both of its children may be absent: an empty `BkTxCd` is valid. Every path that the contract description has named for a field since CH3 exists in the schema.
- **An amount of the schema is not below zero**, has at most 18 digits and at most 5 decimal places. `Money` has at most 15 digits before the point, and no currency of CH2 R1 has more than 3 decimal places. So every amount and every balance of the store fits, once the sign of a balance is taken off.
- **The schema's period of a statement is two instants** (`FrToDt`, with `FrDtTm` and `ToDtTm`). A business date has no time of day and no time zone, and nothing converts one (ADR 0003 points 12 and 19). So the document has no `FrToDt`: the statement's date is the date of its two balances.
- **The code sets are not in the schema.** The codes of a balance type, of an entry's status and of a return reason are of external code sets, and the schema says only that each is 1 to 4 characters. `OPBD`, `CLBD` and `BOOK` were read in a published usage guideline of this version of the message, which gives them the meanings used here. That a balance of zero is marked as a credit is ISO's usual reading, from memory, and no text was found for it.
- **The bank's own code for a kind, and not ISO's bank transaction codes.** ISO has an external code set that sorts a movement by domain, family and sub-family. The bank knows three kinds (CH2 R20), and of an `ordinary` movement it does not know whether it was cash, a transfer or a cheque. The set itself was not read. A code of the bank's own says exactly what the bank knows, and it is where ISO puts what it has no code for (ADR 0006 point 48). ISO's codes may be added beside it later, as a compatible change.
- **The reversal indicator fits an undoing and nothing else.** As ISO defines it, from memory, the indicator says that the entry is the result of a reversal, and a credit with the indicator stands against an earlier debit. An entry made from an undoing is that. An entry by which a payment came back or went back is not: it is a new movement of money, booked through clearing or asked for by an instruction, and it carries a return reason (glossary, "Return"). The guideline that was read says the same of the indicator in one line.
- **The entries of one booking date are not sure to follow each other.** The roadmap's suggestion rests on it (section 7, row 28). It holds as long as the backend dates an item with its business date and that date only moves on. Fineract dates a transaction and an undoing with its business date (LG6 R11 and R34), and the legacy tooling moves that date on by one day at a time (LG4 R13). But Fineract takes any business date it is told, an earlier one too (LG6 R46); a journal entry may become visible after one with a higher id, which was never seen and cannot be ruled out (LG6 R52); and the adapter then gives intake the journal from its start, so that the entry is appended at the feed's end (CH9 R22). So the store may hold an entry whose booking date is earlier than that of the entry before it. A statement that was "the entries whose booking date is the date" would then change after it was served. A statement of R15 cannot.
- **The channel store did not know the backend's business date.** The backend watch holds it in memory, for the health check, and nothing decides by it (CH9 R27). CH8 makes intake a caller of the same member of the port (CH2 R24), and keeps the answer with the check.
- **The business date is read before the activity, not after.** A date that was read after the last page could be the day after the one in which the last activity was booked, with activity of the earlier date not yet read. Read before, it is the other way round: what is read later was booked on that date or after it, as far as R18 is kept. So the date is asked first, and a date that is a little old only makes a statement come one run later.
- **ADR 0003 point 17 says that the channel layer keeps no business date of its own and never works one out.** It still keeps no current business date. What it keeps is what the backend said at a check, and for each feed which dates had ended by then. A request names its date, and those records decide the answer. The ADR was amended to say so.
- **ADR 0006 points 26 and 33 say that a body is JSON and that a result has the media type `application/json`.** Its "What is left open" already says that the end-of-day statement is an XML document whose route, errors and credential are the ADR's. The two points were amended.
- **A status of `503` for a date that has not ended.** That a date has not ended passes by itself, and ADR 0006 point 42 keeps `4xx` for what does not. So `statementNotReady` is a `5xx`, also for a date ten years ahead. A date before an account's first statement will never have one, and gets a `4xx`.
- **The OpenAPI reader takes a media type with no schema.** `Microsoft.OpenApi.YamlReader` 3.11.1 read the description of `0.7.0`, with `application/xml` and its two extensions, with no error and no warning, in a small program outside the repository. It still reports a `$ref` to a schema that is not there.
- **CH1's checks refuse the contract change, as they were written to.** CH1 R6 allows a `200` the one media type `application/json`, and CH1 R10 takes every file under `examples/` for a JSON object. With the contract change of this spec in the tree, 10 of the 438 tests of `Contract.Tests` fail, 427 pass, and the one that needs a running bank is skipped. Eight of the ten run the checks on the real files, or on a copy of them, and expect no failure: each now gets the same five failures, one for the media type of `getStatement`, three for its examples, which are not named `.json`, and one because it then has no response example. R29 changes the two rules. It is the first behaviour of this item, and its red is partly there already (see "Behaviour commits").
- **Two tests hold on to the files of an earlier version.** They are the other two of the ten. One test of CH1 says that the real description has the nine kinds of `0.1.0`, and those only. One test of CH7 says that the description has the three operations of `0.6.0`, and those only. Neither rule says "and no more": CH1 R9 says which kinds `0.1.0` had, and CH7 R1 that CH7 added no route. R29 frees both, as CH3 R37 and CH4 R55 freed the tests before them.
- **Nothing new is needed to write or to validate XML.** The base class library has the XML writer and the XML schema reader. `Channels` and `Testing` declare no package for either.
- **ISO's schema file is kept in the repository.** The user decided so on 2026-12-23, when this spec was accepted. The file is ISO's, unchanged, and R30 keeps it under `tests/`. ISO 20022's site gives its schemas to everyone at no charge. Its terms of use were seen only as a search engine quotes them, since the site refuses an automated request: they say that the material is intended to be used and reproduced freely by all interested users, under ISO 20022's policy on intellectual property, and that policy speaks of a non-exclusive, royalty-free licence to use what is published.
- **The first consumer asks for no end-of-day statement.** [../consumers/mywealth.md](../consumers/mywealth.md) names camt.053 only to say why a feed is needed beside it. So this spec has no table of what the first consumer needs.

## Rules

The words of CH1 to CH7 and CH9 hold here: a contract path, the frame, the route table, the closed reading, a problem; activity, an item, a run, a tick, the canned backend, the feed's last balance; a place, the caller, the bank under test, the test backend, the reference consumer. Words added below.

- The **statement route** is the route of R2. A **statement** is the end-of-day statement of the glossary: what the route gives for one account and one business date.
- A **statement day** is the record of R9. A business date has **ended for a feed** when the feed has a statement day of that date.
- A feed's **last cut** is the last sequence number of its latest statement day, or 0 while it has none.
- A feed's **next statement date** is the first business date that has not ended for it (R11).
- A **tick's business date** is the business date that the backend gave the tick (R12).
- A **document** is a result that is not a JSON object: a media type and the bytes of a whole body (R22).
- The **message's schema** is ISO's schema of `camt.053.001.08`, as a file (R30).
- The **element list** is `x-iso20022-elements` of the statement route in the contract description (R3).

### The contract change

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **Version `0.7.0`.** The contract change of this spec is four things in `docs/contracts/`: the description at `0.7.0`, the entry `0.7.0` of the changelog, the examples in `v1/examples/getStatement/` and of the two new error kinds, and `0.7.0` under "Described" in the table of versions. It adds a route and two error kinds, and widens no promise and no request of `0.6.0`, so it is a minor version (ADR 0006 point 16). The description is the source of truth for the route and for how a statement is written. This spec says what the description cannot: where each element comes from in the store, and how the bank answers. Where the two disagree on what is written, the description is right and this spec is corrected. | ADR 0006 points 11 to 16 and 69; CH roadmap, principle 1 | Contract tests (CH1 R1 to R11, as R29 changes them) |
| R2 | **The route** is `GET /v1/accounts/{accountNumber}/statements/{statementDate}`, with the `operationId` `getStatement`. `accountNumber` is the account, in the one spelling of the schema `AccountNumber`. `statementDate` is a business date, in the form of the schema `BusinessDate`. The route has no query parameter. It does not look at the header `Accept`: a request gets the document, or an error, whatever it says it takes (ADR 0006 point 24). `Channels` adds the route to the route table, and to nothing else (CH1 R25). | ADR 0006 points 3, 27, 30 and 53; CH roadmap, item CH8 | Contract tests |
| R3 | **The result is a document.** It has the status `200` and the media type `application/xml`. Its body is one XML 1.0 document in UTF-8, with no byte order mark, that begins with an XML declaration. The root is `Document`, in the namespace `urn:iso:std:iso:20022:tech:xsd:camt.053.001.08`, which is the default namespace: no element has a prefix. The document is valid under the message's schema. It has one `BkToCstmrStmt` with one `GrpHdr` and one `Stmt`. It has no document type declaration, no comment, no processing instruction and no attribute but `Ccy` on an amount. In the description, the `200` of the operation has the one media type `application/xml`, with no schema and with two extensions: `x-iso20022-message`, which is `camt.053.001.08`, and `x-iso20022-elements`, the element list. | ADR 0006 points 25 and 47, and "What is left open"; CH roadmap, item CH8 | Contract tests |
| R4 | **What a statement holds, element by element.** The table "The elements of a statement", under "Routes and wire shapes", gives for each element of the element list what it holds and where the store has it. The bank writes those elements, and the elements that contain them, and no other. An element that has no value is left out, as a field is (ADR 0006 point 60). There are two `Bal`, in this order: the opening balance, with the code `OPBD`, and the closing balance, with `CLBD`. Each has the statement's date. There is one `Ntry` for each entry of the statement, in the feed's order. An entry has no `NtryRef`: its entry id is its `AcctSvcrRef`, as the contract has said since CH3. The statement's date has no element of its own. | ADR 0006 points 25, 47, 48 and 60; CH3, "What was found while this spec was written" | Tests; contract tests |
| R5 | **Amounts, and the sign of a balance.** An amount is written by `Primitives`, in the form of CH2 R3, with its currency's code in the attribute `Ccy`. The amount of an entry is above zero, as the store has it. A balance is written without its sign, and `CdtDbtInd` beside it says the sign: `CRDT` when the balance is zero or more, `DBIT` when it is below zero. A balance of zero is `0.00` with `CRDT`. Turning a balance into an amount and an indicator is domain code of `Channels`. | ADR 0006 point 56 and "Alternatives considered"; ADR 0004 point 34; CH roadmap, item CH8 | Tests |
| R6 | **An entry in the document** is written from its row alone, by this rule and the table of R4. `CdtDbtInd` is `CRDT` for `credit` and `DBIT` for `debit`. `Sts/Cd` is always `BOOK`. `BkTxCd/Prtry/Cd` is the store's word for the kind, unchanged: it is a code of the bank's own, open as `kind` is, and there is no `BkTxCd/Domn`. `RvslInd` is `true` on an entry that was made from an undoing, and is absent on every other. An entry with a return of has one `Refs/Prtry`, whose `Tp` is the word `returnOf` and whose `Ref` is that entry id. A counterparty is `Dbtr` and `DbtrAcct` on a credit entry, and `Cdtr` and `CdtrAcct` on a debit entry, each with the name under `Pty/Nm` and the account under `Id/Othr/Id`. A return reason is under `RtrInf/Rsn/Cd`. `NtryDtls`, with one `TxDtls`, is there only when the entry has an end-to-end id, a return of, a counterparty, a reference or a return reason. So an entry of the document says what the same entry says in the feed, and nothing more: the source reference, the booking reference, the sequence number and the time of appending are not written. | ADR 0006 points 47 to 49; CH3 R4 and R5; CH5 R32; CH6 R5 | Tests; contract tests |
| R7 | **Two error kinds, and one that is widened.** `unknownStatement`, with the status `404`: the account has no statement of the date and will have none. `statementNotReady`, with the status `503`: the bank has not made the statement of the date yet. `feedStopped` is also what a request gets for a statement that is not made, while the feed is stopped. The description has the two new kinds in `x-error-kinds`, in the `x-extensible-enum` of `kind`, and in the table of its introduction, and an example of each. No request that `0.6.0` described gets another status or kind. | ADR 0006 points 42 to 44; ADR 0005 point 34 | Contract tests |
| R8 | **What the description says in prose.** The section "End-of-day statements" of the description's introduction holds the rules that no schema can express. Each but the last is kept by a contract test: a statement holds entries of the account's feed, each with the entry id it has there, in the feed's order; no entry of a statement has a booking date after the statement's date; an account's statements have no gap, and a date with no entry has one; the opening balance of a statement is the closing balance of the one before, and the closing balance is the opening balance plus its credits and less its debits; both are statement balances of the feed; an entry that is booked later with a value date in the past changes no statement; a statement never changes, and asked for again it has the same id, the same moment of making, the same balances and the same entries; one document is the whole statement; a statement is made only after its date has ended and a check has agreed; the open date gets `statementNotReady`; a stopped feed gets `feedStopped` for what is not made and its statements for what is; a date before the first statement gets `unknownStatement`; the bank writes no element outside the element list; and a client ignores an element that it does not know. | ADR 0006 points 4, 23 and 25; ADR 0005 point 58 | Contract tests; review for what a client does |

### Statement days

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **A statement day** is one row of the channel store, for one feed and one business date: the statement id (R10); the two sequence numbers between which the date's entries lie, which are the feed's last cut before the date and the feed's last cut with it; the opening balance and the closing balance, in the feed's currency; and the system time at which the row was written. It is what the bank has to say of that date for that account, and everything else of a statement is in the feed's entries. It is written once, by intake, in the transaction of a backend balance check that agreed (R14). It never changes and is never removed, served or not. No request writes one. | ADR 0005 points 1, 11 and 13; CH roadmap, section 7, row 28 | The database; tests |
| R10 | **The statement id** is 32 hexadecimal digits in lower case, made from 16 bytes of the operating system's random number generator when the statement day is written, as an entry id is made (CH2 R30). It is made from nothing else: not from the account, the date or a sequence number. A unique key over all feeds keeps it unique. It is an id that the bank issues, in the form of ADR 0006 point 50, and the document carries it twice: as `GrpHdr/MsgId` and as `Stmt/Id`. No route takes one. | ADR 0005 points 1 and 6; ADR 0006 point 50 | The database; tests |
| R11 | **The next statement date.** A feed's row holds its next statement date, or none until the feed's first check that agreed in a tick that had a business date. That check sets it: to the booking date of the feed's first entry, when the feed has an entry and that date is before the tick's business date, and otherwise to the tick's business date. From then on it only moves forward, by R14, and only R14 writes it. So a feed's statements begin with the date of its first entry, or with the date that was open when the bank first checked a feed that had no entry. | CH roadmap, item CH8 and section 7, row 28; CH2 R27 | Tests |
| R12 | **The business date of a tick.** At a tick, before it starts a run, intake asks the port for the backend's business date, once (CH2 R24). While a live feed is in another backend than the host's it asks for none, and its runs are given none ([CO2](co2-the-change-of-backend.md) R4). With a date that the bank takes as right, every run of the tick is given it. A date that is a jump is given to no run, until an operator confirms it or the backend's date is back ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R31 to R34). With the answer unreachable, or an exception from the port, the tick logs one entry, of level `Warning` or `Error`, and goes on: its runs are given no date. They take activity in and make their checks as before (CH2 R34), and end no date. The date is asked before any run of the tick reads activity, and never after: a statement may then come one tick late, and never too early. A run that waits for a slot keeps the date of the tick that asked for it, however long it waits ([CH11](ch11-work-that-holds-up-other-work-and-small-corrections.md) R4). An older date ends fewer dates, and the feed's next run ends the rest. A run does not ask for a date itself. This adds to CH2 R32 and R34. | ADR 0003 points 16 and 17; CH2 R24 and R25; CH roadmap, section 7, row 28 | Tests |
| R13 | **The check keeps the business date.** The row that a backend balance check writes (CH2 R42) has one column more: the tick's business date, or null when the tick had none. It is written whether the check agreed or not. A row that was written before the script of R20 ran has null there. Nothing reads the column to decide anything: it is the record of what the backend said when the bank compared, and R14 uses the date that the run was given. This adds to CH2 R42. | ADR 0005 point 30; CH roadmap, section 7, row 28 | Tests |
| R14 | **Ending dates.** The transaction of a check that agreed (CH2 R43), after it has moved the serving limit, ends dates when the run has a business date `B`. Let `N` be the feed's next statement date, or the date that R11 gives when the row has none. While `N` is before `B`, it writes the statement day of `N` (R15) and moves `N` on by one day. Then it writes `N` to the feed's row. When `N` is not before `B` at the start, it writes no statement day, and writes `N` only if the row had none. Every calendar day is a business date (ADR 0003 point 15), so no date is passed over: a date with no entry gets a statement day too. The transaction holds the update lock on the feed's row that every append takes (CH2 R31), so no entry is appended while it ends dates. All of it commits with the check, or none of it does. This adds to CH2 R43. | ADR 0005 points 27 to 29; ADR 0003 points 15 to 17; CH roadmap, section 7, row 28 | Tests |
| R15 | **Where a date ends.** To end the date `N` for a feed whose last cut is `c`: the date's entries are the entries after `c`, in the feed's order, up to and not including the first whose booking date is after `N`. When none of them has a booking date after `N`, they are all the entries after `c`. The statement day's two sequence numbers are `c` and the sequence number of the last of those entries, or `c` twice when there is none. Its opening balance is the statement balance of the entry at `c`, or zero in the feed's currency when `c` is 0. Its closing balance is the statement balance of its last entry, or the opening balance when it has none. A value date is not looked at. This is domain code of `Channels`: it is given the entries after the last cut, each by its sequence number, its booking date and its statement balance, and gives back the statement days. | CH roadmap, section 7, row 28; ADR 0005 points 12, 15 and 23 | Tests |
| R16 | **What follows.** For every feed, at all times: its statement days are of dates that follow each other with no gap; the first has 0 as its first sequence number and zero as its opening balance; each of the others has the last sequence number of the day before as its first, and the closing balance of the day before as its opening balance; the closing balance of a day is the statement balance that the store holds for the entry at its last sequence number; no entry of a day has a booking date after the day's date; every entry of the feed at or below the feed's last cut is in exactly one day; and the last cut is never above the serving limit, so a statement holds only entries that the feed serves. These need no code of their own beyond R14 and R15. They have tests of their own. | ADR 0005 points 12, 13 and 29; CH roadmap, section 3, steps 9 and 13 | Tests; contract tests |
| R17 | **What ends no date.** A check that does not agree; a run that stops the feed, or ends before its check; a run with no business date, which is also every run while the bank is held at a jump ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R32); and a business date that is not after the feed's next statement date, which is every run but the first after the backend's date has moved. A stopped feed ends no date until a check agrees, and the run of that check ends every date that the backend ended meanwhile, at once. A business date that is earlier than one the backend gave before ends none and takes none back: the next statement date never moves back. | ADR 0005 points 29 to 31; LG6 R46 | Tests |
| R18 | **What every adapter keeps, more.** One duty joins those of CH2 R26: a backend's business date never moves back, and the booking date of an item is the business date that the backend had when it recorded the item. So an item that the backend records after it gave a business date has a booking date not before that date. The Fineract adapter keeps it as far as Fineract does: a transaction and an undoing carry the business date at which Fineract recorded them (LG6 R11 and R34; CH9 R16 and R17), and the legacy tooling moves that date on by one day and never back (LG4 R13). Fineract itself would take an earlier date (LG6 R46), and may show a journal entry late (LG6 R52; CH9 R22). When the duty is broken, nothing stops and nothing served changes. R15 cuts the feed in the feed's own order, so the entry is in the statement of the first date that had not ended when it came, or, when an entry before it in the feed has a later booking date, in no earlier statement than that entry. It keeps its own booking date. The contract description says both cases from version `0.7.1` on. The adapter gets no code for this rule. The new core keeps the duty by itself: it books a posting on its business date, and EOD on the date that it is closing, and nothing moves that date back ([MG1](mg1-the-new-core-as-the-second-backend.md) R20). | ADR 0005 points 22 and 24; ADR 0003 point 17; CH2 R26; CH9 R25 | Review; tests of R15 for what happens when it is broken |
| R19 | **What is logged.** A run that ends one or more dates logs one entry of level `Information`, after its transaction has committed: the account number, the first and the last date that it ended, and how many. CH8 adds no metric and changes no health check: a statement that is late is a feed that is behind, which the bank already reports (CH7 R28 and R29). | CH2 R46; CH7 R28 and R29 | Tests |

### The database

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R20 | **The script.** `database/schema/0010_statement_days.sql`, owned by `Channels`, creates `channels.StatementDay`, adds the column `NextStatementDate` to `channels.Feed`, and adds the column `BusinessDate` to `channels.BackendBalanceCheck`. It changes no row: both columns are null in every row that is there. The `DbContext` of `Channels` maps the table and the two columns. | ADR 0002 points 14 to 17 and 22 | Script tests (SK2 R31 to R39; CH2 R12 and R13) |
| R21 | **Written once, by rights.** The script denies `UPDATE` and `DELETE` on `channels.StatementDay` to `channels_module`. So the module login can end a date for a feed, and can never change or take back what it wrote. The primary key keeps a feed to one statement day for a date. | ADR 0002 point 13; ADR 0005 points 13 and 58 | The database; tests |

### The frame

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **A result that is a document.** A route gives back a result, a document or an error. A document is a media type and the bytes of a whole body. The frame writes it with the status `200`, that media type, and the two headers of CH1 R17, and adds nothing to the body and takes nothing from it. Everything else of the frame is as it was: the credential first, the route, the reading of the query, a fault as `internalError`. A route hands the frame its document whole, so a fault while a document is made is answered as an error (CH1 R22), and no client is left with half a statement under a `200`. This changes CH1 R23 and R25, and CH3 R13. | ADR 0006 points 26, 33, 34 and 38; CH1 R23 | Tests |

### The statement route

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **The order.** After the frame has checked the credential and found the route (CH1 R15), the statement route does these in order and stops at the first that answers. (1) The form of the request: an account number outside its one spelling; a `statementDate` that is not four digits, a hyphen, two digits, a hyphen and two digits, or that is no date of the calendar from `0001-01-01` to `9999-12-31`. Each is `400`, `invalidRequest`, with a `detail` that names the parameter and says its form, and nothing was read from the database. A query parameter is refused by the frame before this (CH3 R14). (2) The account (R24). (3) The date (R25). | ADR 0006 points 24, 43 and 45; CH3 R14 and R16 | Tests |
| R24 | **`unknownAccount`** is what CH3 R17 says, for the same three cases and with the same answer: the account has no feed; the feed is given to nobody; the feed is given to another corporate customer than the caller. Nothing about the date is read or told before this. | ADR 0006 points 41, 43 and 65; CH3 R17 | Tests; contract tests |
| R25 | **The answer for a date.** Let `D` be the date of the request and `N` the feed's next statement date. When the feed has no `N`, or `D` is not before `N`, the statement is not made: the request is answered `503`, `feedStopped`, when the feed is stopped (CH2 R44), and `503`, `statementNotReady`, when it is not. When `D` is before `N` and the feed has a statement day of `D`, the request is answered with the document of that day (R27), whether the feed is stopped or not. When `D` is before `N` and the feed has no statement day of `D`, `D` is before the feed's first statement: the request is answered `404`, `unknownStatement`. None of the three errors has a `detail`: not why a feed is stopped, not which date is open, and not from which date there are statements. | ADR 0005 points 33 and 34; ADR 0006 points 36, 41 and 42; CH roadmap, section 3, step 9 | Tests; contract tests |
| R26 | **Answered from the channel store alone.** The use case of the statement route reads the `channels` module schema and nothing else: no backend, no call to `Payments`, no other schema. It is given no implementation of the backend port. It makes at most three reads and no write: the feed's row with the row of CH3 R8, by the account number, in one statement; the statement day, by the feed and the date; and the entries between the day's two sequence numbers, in the order of their sequence numbers. It opens no transaction and takes no lock. A statement day that the first read lets it look for was committed with the next statement date that the read saw, and neither the day nor its entries can change. So `bank-api` gives a statement while the backend is out of reach and while `bank-worker` is stopped. | ADR 0005 points 11 and 35; ADR 0001 points 25 and 36; CH3 R24 | Tests; contract tests |
| R27 | **Writing the document.** The document is written by hand, in `Channels`, with the XML writer of the base class library, from the statement day, the feed's account number and currency, and the entries. `GrpHdr/CreDtTm` is the system time at which the statement day was written, in UTC, as `yyyy-MM-ddTHH:mm:ssZ`, with the part of a second cut off (CH3 R25). A date is written as `yyyy-MM-dd`, as the store has it. A text is written as the store has it, with the escapes that XML asks for and no other change. The elements are written in the order that the message's schema gives. The writing is a function of what it is given: it reads no clock, makes no id, and gives the same bytes for the same statement. It writes the document whole into memory, and the route gives the frame those bytes. It is not domain code and it reaches nothing. Every character that the schema `Text` of the contract allows can be written in XML 1.0. A text that cannot, which is one with half of a surrogate pair, is a fault (CH1 R22). | ADR 0006 points 2, 53, 54 and 58; ADR 0003 points 4 and 19; CH3 R25 | Tests; contract tests |
| R28 | **The same statement again.** Two requests for the same account and the same date that both get a document get the same statement: the same statement id, the same `CreDtTm`, the same two balances, and the same entries in the same order, each element the same. This needs no code of its own: a statement day never changes (R21), an entry never changes (CH2 R11), and R27 is a function of the two. It has tests of its own. The contract promises the statement and not its bytes: white space between elements may change without a new version (ADR 0006 point 18). | ADR 0005 points 13 and 41; ADR 0006 point 18; CH roadmap, section 3, step 9 | Tests; contract tests |

### The contract tests

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R29 | **The checks know a result that is a document.** Two rules of CH1 change, and the checks with them. **CH1 R6:** the `200` of an operation has one media type. It is `application/json`, whose schema is a `$ref` to an object schema, as before. Or it is `application/xml`, with no `schema`, with `x-iso20022-message`, which names a message whose schema `Testing` holds (R30), and with `x-iso20022-elements`: a list of at least one path, none of them twice, each a row of tags with `/` between them, each tag letters and digits. An `application/xml` without either extension, with a `schema`, or beside another media type is a failure that names the operation. A request body is JSON, as before. **CH1 R10:** a file under `examples/` is a JSON object, as before, or the body of a document: `examples/<operationId>/<case>.response.xml`, for an operation whose result is a document, and for no other. Such a file is an XML document in UTF-8 that is valid under the schema of the operation's message and has the form of R3, and every element of it that has no child element is at a path of the element list, counted below `Document/BkToCstmrStmt`. Every path of the element list is in at least one example of the operation. An operation whose result is a document has at least one such example and no `.response.json`. Each new failure is proved against a copy of the real files with one thing changed (CH1 R12). No other rule of CH1 changes: a schema, a field and an error are written as they were. **Two tests let go of an earlier version.** The test of CH1 R9 that lists the nine kinds of `0.1.0` holds that those nine are there, with their statuses and in their order among themselves, and counts no kind. The test of CH7 R1 that lists three operations holds that those three are there, and counts no operation. No check changes for either. | CH1 R6, R10 and R12; ADR 0006 points 6, 25 and 67 | Contract tests |
| R30 | **ISO's schema, in the repository.** `Testing` gets the file `Iso20022/camt.053.001.08.xsd`: the schema that ISO 20022 publishes for the message, unchanged. With it, it gets one helper: given the name of a message and the bytes of a document, it says whether the document is valid under that message's schema, and gives every reason why it is not. The helper uses the XML schema reader of the base class library, refuses a document type declaration, and reads nothing from outside the file. A message whose schema `Testing` does not hold is a failure, not a pass. Nothing under `src/` reads the schema: the bank writes its document by hand (R27), and the tests hold it to the schema. `Testing` is then more than a database for tests, which is a change to ADR 0001 point 46. | ADR 0001 point 46; ADR 0006 point 67 and "What is left open"; CH roadmap, section 3, step 9 | Tests of `Testing`; review for where the file came from |
| R31 | **Every statement is checked.** The check of CH1 R27 and CH3 R33 gets one case more. A response with the status `200` has the media type that the description gives for the `200` of the operation that was called. When that is `application/xml`, the body is a document in the form of R3, valid under the schema of the operation's message, and every element of it that has no child element is at a path of the element list: that is the closed reading of a document. The check is proved against documents that a test builds: one that is not well formed; one in another namespace; one with a document type declaration; one that lacks `Sts`; one with a balance below zero; one with an element that the schema has and the element list has not, such as `Stmt/ElctrncSeqNb`; and a statement sent as `application/json`. | ADR 0006 points 25 and 67; CH1 R27; CH3 R33 | Contract tests |
| R32 | **The reference consumer reads statements.** It can ask for the statement of its account for a date. With an error or a failure it stores nothing. With a document it reads the elements of the element list by their tags, takes no offence at another element, and stores the statement under its date. It refuses a statement, which fails the test, when: an entry of it is not an entry that the consumer holds for the account, under the same entry id; an entry differs from the one it holds in its amount, direction, booking date, value date, kind, end-to-end id, counterparty, reference, return of or return reason; the entries are not in the order of the feed, or leave out an entry that the consumer holds between two of them; an entry has a booking date after the statement's date; an entry has the reversal indicator and a return reason, or has it and no return of, or lacks it with a return of and no return reason; the closing balance is not the opening balance plus the statement's credits and less its debits; the closing balance is not the feed's statement balance just after the statement's last entry, as the consumer works it out from its pages; the consumer holds the statement of the date before, and that one's closing balance is not this one's opening balance, or its last entry is not the entry just before this one's first; the currency of a balance or of an entry is not that of the feed; or a statement id is one it holds for another account or another date. Asked again for a date it holds, it refuses an answer that differs from what it stored in any element. This adds to CH3 R34. | CH3 R34; ADR 0005 point 58; ADR 0006 point 23; CH roadmap, section 3, steps 9 and 13 | Contract tests |
| R33 | **Against a bank that is already running.** The test of CH3 R35 does one thing more for each account, after its pull: for each booking date among the entries it pulled, in order, the reference consumer asks for the statement. `statementNotReady` and `feedStopped` are no failure there: the date is counted as not made. Every other error is a failure, and so is a statement that R32 refuses. The line that the test writes for the account also says how many statements it read and how many dates were not made. It still sends nothing but `GET` requests, and needs no new variable. | CH3 R35; CH roadmap, section 3, steps 9 and 13 | Contract tests; by hand |
| R34 | **The test backend needs nothing new.** It can be given a new business date, and books a movement and an undoing on the business date it has (CH3 R30). A contract test ends a date by giving the test backend the day after, and waits for the statement as CH3 R32 says: it asks until the statement is there, at most 30 seconds, with a short pause between two requests, and fails with what it last got. | CH3 R30 and R32 | Contract tests |

### The hosts, the local run and the documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R35 | **Composing.** `bank-api` composes the use case of R26 and serves the statement route, with no backend given to either. `bank-worker` gives intake the port's reading of the business date, beside the port's reading of activity (CH2 R48), and serves no route. A `bank-worker` with no backend runs no tick, as before (CH2 R49), and ends no date. CH8 adds no setting. | ADR 0001 points 5 and 23 to 25; CH2 R48 and R49 | Architecture test (SK1 R7); tests |
| R36 | **The local run** changes in nothing. A statement of the legacy bank's dates is there once the bank has taken the baseline in: the feed's first check ends every date from the account's first entry to the day before Fineract's business date. | CH roadmap, section 3; CH9 R40 | By hand |
| R37 | **Documents.** The root `README.md` says: the statement route, with one request by hand; when a statement is there and what a request gets before; that a statement holds the feed's entries and never changes; and where ISO's schema is kept for the tests. The documents in the table at the end of this spec are changed when it says. | CH roadmap, section 9 | Review |

What these rules do not see:

- **A business date that is wrong by a few days, or that an operator confirmed wrongly.** Fineract moves its date wherever it is told (LG6 R46). A move of more than the limit is held ([CH10](ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md) R31 and R32). A smaller one is taken as right, and so is one that an operator confirms: the next check that agrees then ends every date up to the day before, for good, one row for each, and none can be taken back. Entries that are booked after the date has come back wait in the feed until the backend's date passes the feed's next statement date again. The legacy tooling moves the date one day at a time (LG4 R13), and the backend watch logs every move. On a local machine the way out is a reset.
- **A feed with a long history at its first check.** That check ends every date from the feed's first entry on, in one transaction: about 365 rows for each year, and one read of every entry of the feed, by its sequence number, its booking date and its statement balance. The baseline has 35 dates.
- **An entry booked on a date that has ended.** The bank does not refuse it, alert on it or mark it: it is in a later statement, with its own booking date (R18). A reader of statements who adds up "everything booked on the 5th" from the statement of the 5th alone may miss it.
- **A balance by value date.** The two balances of a statement count every entry that was booked by the end of the date. The balance of an account as at a value date is the core's to give, and no route of the outward contract gives it.
- **A statement day that a hand removed.** The module login cannot remove one (R21). A hole in a feed's statement days, made by a hand with other rights, reads as `unknownStatement` for that date.
- **Two feeds that end the same date at different times.** Each feed ends a date at its own check. For a minute one account of a corporate customer may have the statement of a date and another not.
- **A statement with very many entries.** The document is made whole in memory (R27) and has no pages. An account with a hundred thousand entries on one date gives a document of tens of megabytes.
- **How long an answer takes**, and that the three cases of R24 cannot be told apart by it: as for the feed (CH3, "What these rules do not see").
- **Whether an ISO element is the right one.** That each path exists, and that the document is valid, is checked. Whether a reader's software finds a return of under a reference of the bank's own, or a kind under a code of the bank's own, is for review and for the first consumer that reads one.
- **A text with half of a surrogate pair.** It would be a fault at every request for that date (R27). JSON can carry one, as an escape such as `\ud800`. The frame and the operator frame refuse a body that does (CH4 R9; CH2 R58), so none is expected in the store.
- **A change of backend.** A statement day is a record of the channel store and stays as it is (ADR 0005 point 51). That the new backend's business date is the feed's next statement date is a condition of a carry-over ([CO2](co2-the-change-of-backend.md) R8, R9 and R15): if it were an earlier one, no date would end until it has caught up (R17).
- **Whether anybody reads a statement.** Nothing records that a statement was asked for.

## Domain types

In `Channels`, in the namespace `Domain`. They are given values and give values back, and reach no database and no clock (ADR 0001 point 14).

| Type or calculation | Holds, or is given | Keeps, or gives back |
|---|---|---|
| The first statement date | The booking date of the feed's first entry, or none; the tick's business date | The date of R11. |
| Ending dates | The feed's next statement date; the tick's business date; the feed's currency; the last cut and the balance there; the entries after the last cut, each by its sequence number, its booking date and its statement balance, in order; a new statement id for each date; the system time | The statement days to write, in the order of their dates, and the new next statement date (R14, R15). No day when the next statement date is not before the business date. |
| A balance as ISO writes it | A `Money` | The same amount without its sign, and credit or debit (R5). Zero is credit. |
| A statement | A statement day; the account number; the entries between its two sequence numbers | What the document holds, and no more: the id, the time of making, the account and its currency, the two balances, and each entry as R6 has it. It refuses entries that are not exactly those between the two sequence numbers, in order. |

Writing a statement as XML is not domain code: it is wire code of `Channels`, beside the wire types of the feed (CH3 R25). It reaches no database and no clock all the same, and is tested with no database.

The use cases that reach the database are not domain code: the transaction of R14 and the read of R26. Each is tested against a database (ADR 0001 point 15).

## Tables

`0010_statement_days.sql` creates one table in `channels` and adds two columns. All text is matched exactly, in the binary collation. No column has a default.

### `channels.StatementDay`

One row for each feed and each business date that has ended for it. Written once (R21). The primary key, `PK_StatementDay`, is `FeedId` and `StatementDate`.

| Column | Type | Null | Holds |
|---|---|---|---|
| `FeedId` | `int` | No | The feed. `FK_StatementDay_Feed`. |
| `StatementDate` | `date` | No | The business date that has ended. |
| `StatementId` | `nvarchar(35)` | No | The statement id (R10). Unique over all feeds, `UQ_StatementDay_StatementId`. |
| `AfterSequenceNumber` | `bigint` | No | The feed's last cut before this date, or 0. The date's entries have sequence numbers above it. |
| `LastSequenceNumber` | `bigint` | No | The sequence number of the date's last entry. Equal to `AfterSequenceNumber` when the date has no entry. `CK_StatementDay_SequenceNumbers`: `AfterSequenceNumber` is 0 or more, and `LastSequenceNumber` is not below it. |
| `OpeningBalance` | `decimal(19,4)` | No | The statement balance at `AfterSequenceNumber`, or zero at the start of the feed. |
| `ClosingBalance` | `decimal(19,4)` | No | The statement balance at `LastSequenceNumber`. |
| `Currency` | `char(3)` | No | The currency of both balances. It is the feed's. |
| `EndedAt` | `datetimeoffset` | No | The system time at which the row was written: that of the check that ended the date. It is the statement's `CreDtTm`, and decides nothing. |

No key keeps a feed's days in a row with no gap, or one day's first sequence number equal to the last of the day before. R14 writes them under the update lock on the feed's row, and the tests of R16 hold them.

### `channels.Feed`

One column more.

| Column | Type | Null | Holds |
|---|---|---|---|
| `NextStatementDate` | `date` | Yes | The first business date that has not ended for the feed (R11). Null until the feed's first check that agreed in a tick that had a business date. |

### `channels.BackendBalanceCheck`

One column more.

| Column | Type | Null | Holds |
|---|---|---|---|
| `BusinessDate` | `date` | Yes | The business date that the backend gave the tick of the check's run (R13). Null when it gave none, and in every row that was written before this script. |

### The script

```sql
-- owner: Channels
-- Statement days: the business dates that have ended for each feed, and the business date that the backend gave at a check (CH8).

CREATE TABLE channels.StatementDay
(
    FeedId int NOT NULL,
    StatementDate date NOT NULL,
    StatementId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AfterSequenceNumber bigint NOT NULL,
    LastSequenceNumber bigint NOT NULL,
    OpeningBalance decimal(19,4) NOT NULL,
    ClosingBalance decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    EndedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_StatementDay PRIMARY KEY (FeedId, StatementDate),
    CONSTRAINT FK_StatementDay_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT UQ_StatementDay_StatementId UNIQUE (StatementId),
    CONSTRAINT CK_StatementDay_StatementId CHECK (DATALENGTH(StatementId) > 0),
    CONSTRAINT CK_StatementDay_SequenceNumbers CHECK (
        AfterSequenceNumber >= 0 AND LastSequenceNumber >= AfterSequenceNumber)
);

ALTER TABLE channels.Feed ADD NextStatementDate date NULL;

ALTER TABLE channels.BackendBalanceCheck ADD BusinessDate date NULL;

DENY UPDATE, DELETE ON channels.StatementDay TO channels_module;
```

The script was not run while this spec was written. Step 4 of "Behaviour commits" runs it first. `channels_module` is denied an update of `channels.BackendBalanceCheck` since CH2 R11. That keeps the owner's `ALTER TABLE` from nothing, and the new column is written with the row.

## Routes and wire shapes

### The statement route

The contract is in [../contracts/v1/openapi.yaml](../contracts/v1/openapi.yaml), and that file is the source of truth. This section says what version `0.7.0` adds to it, and what the description leaves to this spec.

```
GET /v1/accounts/99-0001-0000002-000/statements/2026-12-06
  Authorization: Bearer <the secret of a credential>
```

```xml
<?xml version="1.0" encoding="UTF-8"?>
<Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08">
  <BkToCstmrStmt>
    <GrpHdr>
      <MsgId>5d0c4e8a9b7f4c12a3e6d1f08b29c7a4</MsgId>
      <CreDtTm>2026-12-23T03:14:15Z</CreDtTm>
    </GrpHdr>
    <Stmt>
      <Id>5d0c4e8a9b7f4c12a3e6d1f08b29c7a4</Id>
      <Acct>
        <Id><Othr><Id>99-0001-0000002-000</Id></Othr></Id>
        <Ccy>NZD</Ccy>
      </Acct>
      <Bal>
        <Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp>
        <Amt Ccy="NZD">390609.25</Amt>
        <CdtDbtInd>CRDT</CdtDbtInd>
        <Dt><Dt>2026-12-06</Dt></Dt>
      </Bal>
      <Bal>
        <Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp>
        <Amt Ccy="NZD">390008.75</Amt>
        <CdtDbtInd>CRDT</CdtDbtInd>
        <Dt><Dt>2026-12-06</Dt></Dt>
      </Bal>
      <Ntry>
        <Amt Ccy="NZD">600.50</Amt>
        <CdtDbtInd>DBIT</CdtDbtInd>
        <Sts><Cd>BOOK</Cd></Sts>
        <BookgDt><Dt>2026-12-06</Dt></BookgDt>
        <ValDt><Dt>2026-12-06</Dt></ValDt>
        <AcctSvcrRef>7b2e4d6f8a1c4e3b9d5f7a2c4e6b8d0f</AcctSvcrRef>
        <BkTxCd><Prtry><Cd>ordinary</Cd></Prtry></BkTxCd>
        <NtryDtls>
          <TxDtls>
            <Refs><EndToEndId>PAY-2026-0042</EndToEndId></Refs>
            <RltdPties>
              <Cdtr><Pty><Nm>Kauri Timber Limited</Nm></Pty></Cdtr>
              <CdtrAcct><Id><Othr><Id>02-0500-0987654-001</Id></Othr></Id></CdtrAcct>
            </RltdPties>
            <RmtInf><Ustrd>December timber</Ustrd></RmtInf>
          </TxDtls>
        </NtryDtls>
      </Ntry>
    </Stmt>
  </BkToCstmrStmt>
</Document>
```

The white space of this example is the reader's: none of it is promised (R28). The examples in `v1/examples/getStatement/` show every element of the element list: a date with an inward payment, a payment, the payment that came back, an entry that the bank took back and a deposit dated in the past; a date with no entry; and a date that ends below zero.

The elements of a statement (R4). A path is below `Document/BkToCstmrStmt`, and "Details" stands for `Stmt/Ntry/NtryDtls/TxDtls`. "Day" is the row of `channels.StatementDay`, "Feed" that of `channels.Feed`, and "Entry" that of `channels.StatementEntry`.

| Element | Always there | Holds | Comes from |
|---|---|---|---|
| `GrpHdr/MsgId` | Yes | The statement id. | Day: `StatementId` |
| `GrpHdr/CreDtTm` | Yes | The moment at which the statement was made, as R27 writes it. | Day: `EndedAt` |
| `Stmt/Id` | Yes | The statement id, again. | Day: `StatementId` |
| `Stmt/Acct/Id/Othr/Id` | Yes | The account number. | Feed: `AccountNumber` |
| `Stmt/Acct/Ccy` | Yes | The account's currency. | Feed: `Currency` |
| `Stmt/Bal/Tp/CdOrPrtry/Cd` | Yes, twice | `OPBD`, then `CLBD`. | Fixed |
| `Stmt/Bal/Amt`, with `Ccy` | Yes, twice | The balance without its sign (R5). | Day: `OpeningBalance`, then `ClosingBalance`, with `Currency` |
| `Stmt/Bal/CdtDbtInd` | Yes, twice | `CRDT` for zero or more, `DBIT` below zero. | The sign of the same balance |
| `Stmt/Bal/Dt/Dt` | Yes, twice | The statement's date. | Day: `StatementDate` |
| `Stmt/Ntry/Amt`, with `Ccy` | On every entry | `amount`. | Entry: `Amount` and `Currency` |
| `Stmt/Ntry/CdtDbtInd` | On every entry | `direction`. | Entry: `Direction` |
| `Stmt/Ntry/RvslInd` | No | `true`, on an entry that the bank took back. | Entry: `MadeFrom` is `undoing` |
| `Stmt/Ntry/Sts/Cd` | On every entry | `BOOK`. | Fixed |
| `Stmt/Ntry/BookgDt/Dt` | On every entry | `bookingDate`. | Entry: `BookingDate` |
| `Stmt/Ntry/ValDt/Dt` | On every entry | `valueDate`. | Entry: `ValueDate` |
| `Stmt/Ntry/AcctSvcrRef` | On every entry | `entryId`. | Entry: `EntryId` |
| `Stmt/Ntry/BkTxCd/Prtry/Cd` | On every entry | `kind`. | Entry: `Kind`, unchanged |
| `Details/Refs/EndToEndId` | No | `endToEndId`. | Entry: `EndToEndId` |
| `Details/Refs/Prtry/Tp` | No | The word `returnOf`. | Fixed, when the entry has a `ReturnOf` |
| `Details/Refs/Prtry/Ref` | No | `returnOf`. | Entry: `ReturnOf` |
| `Details/RltdPties/Dbtr/Pty/Nm` | No | The name of the `counterparty`, on a credit entry. | Entry: `CounterpartyName` |
| `Details/RltdPties/DbtrAcct/Id/Othr/Id` | No | The account of the `counterparty`, on a credit entry. | Entry: `CounterpartyAccount` |
| `Details/RltdPties/Cdtr/Pty/Nm` | No | The name of the `counterparty`, on a debit entry. | Entry: `CounterpartyName` |
| `Details/RltdPties/CdtrAcct/Id/Othr/Id` | No | The account of the `counterparty`, on a debit entry. | Entry: `CounterpartyAccount` |
| `Details/RmtInf/Ustrd` | No | `reference`. | Entry: `Reference` |
| `Details/RtrInf/Rsn/Cd` | No | `returnReason`. | Entry: `ReturnReason` |

The greatest lengths agree: an id of 35 characters is ISO's `Max35Text`, a name and a reference of 140 are `Max140Text`, an account of 34 is `Max34Text`, and a return reason of 4 is the length of ISO's code (CH3, "Routes and wire shapes").

What the statement route answers:

| Request | Status | Kind | `detail` | Rule |
|---|---|---|---|---|
| With no good credential | `401` | `unauthenticated` | No | CH1 R19 |
| Another method than `GET` | `405` | `unknownRoute` | No | CH1 R21 |
| A query parameter | `400` | `invalidRequest` | Names the parameter | CH3 R14 |
| An account number or a date outside its form, or a date that is no date | `400` | `invalidRequest` | Names the parameter | R23 |
| An account that the caller may not use, or that has no feed | `404` | `unknownAccount` | No | R24 |
| A date before the feed's first statement | `404` | `unknownStatement` | No | R25 |
| A date that has not ended for the feed, while the feed is stopped | `503` | `feedStopped` | No | R25 |
| A date that has not ended for the feed | `503` | `statementNotReady` | No | R25 |
| A fault | `500` | `internalError` | No | CH1 R22 |
| A date that has ended for the feed | `200` | | | R25 to R28 |

Every response carries `MyBank-Contract-Version` and `Cache-Control: no-store` (CH1 R17). The version is `0.6.0` until the commit that adds the route, and `0.7.0` from then on (CH1 R16).

The titles of the two new kinds, written once in `Channels` (CH1 R18): "The account has no statement of this date." and "The statement of this date is not made yet."

In the description, the `200` of the operation (R3):

```yaml
content:
  application/xml:
    x-iso20022-message: camt.053.001.08
    x-iso20022-elements:
      - GrpHdr/MsgId
      - GrpHdr/CreDtTm
      - Stmt/Id
      # and the 23 others of the table above
```

### What a date gets, by the state of its feed

| The feed | The date asked | The answer |
|---|---|---|
| Has had no check that agreed with a business date | Any | `statementNotReady`, or `feedStopped` when the feed is stopped |
| Next statement date 2026-12-07, first statement 2026-11-02 | 2026-12-06 | The statement |
| The same | 2026-11-02 | The statement |
| The same | 2026-11-01 | `unknownStatement` |
| The same | 2026-12-07, and 2030-01-01 | `statementNotReady` |
| The same, and stopped | 2026-12-06 | The statement |
| The same, and stopped | 2026-12-07 | `feedStopped` |

### Configuration

CH8 adds no setting to a host and no variable for a test run.

## Test list

Tests are in these projects.

- `Channels.Tests`: the domain code and the writing of a document, with no database; intake and the statement's use case, against a test database, with the canned backend and a `TimeProvider` that the test controls; and the frame, against routes that the test makes up.
- `Testing.Tests`: the helper of R30.
- `Contract.Tests`: the checks of the contract's files, with no bank; the check of a response and the reference consumer, against responses and banks that a test makes up; and the contract tests, against the bank under test, once for each backend.
- `SchemaApplicator.Tests`: the script, by the script tests.
- `Hosts.Tests`: what the hosts compose.

Unless a test says otherwise, "the feed" is a feed of an account in NZD that is given to the caller, whose canned backend has the business date 2026-12-08 and five movements: on 2026-12-05 a credit of 100.00; on 2026-12-06 a debit of 30.00 and a credit of 50.00; nothing on 2026-12-07; and on 2026-12-08 a debit of 20.00 and a credit of 25.00. So its statement balances are 100.00, 70.00, 120.00, 100.00 and 125.00.

### R29, R30 The checks, and ISO's schema

In `Testing.Tests`:

- Each example of `getStatement` is valid under `camt.053.001.08`.
- The first example with a balance of `-1.00` is not, nor with an entry that has no `Sts`, nor with an element `Stmt/Nonsense`, nor cut off in the middle. Each gives a reason that names the element.
- A document with a document type declaration is refused, and nothing was read from outside.
- A message named `camt.999.001.01` is a failure that names the message.

In `Contract.Tests`, with no bank. A test that needs a route adds one to its copy: `GET /v1/accounts/{accountNumber}/papers/{paperDate}`, with a document as its result, written as R29 says, with an example.

- The real files pass every check of CH1 R1 to R11, with the contract change of this spec in them. So does the copy with the made-up route.
- Each of these is a failure that names the operation: `application/xml` with no `x-iso20022-message`; with no `x-iso20022-elements`; with an empty list; with one path twice; with a path `Stmt//Id`, and one with a space; with a `schema`; beside `application/json`; and a message `camt.999.001.01`.
- A `200` with `text/plain` is still a failure, and so is a request body of `application/xml`.
- Each of these is a failure that names the file: a `.response.xml` under an operation whose result is JSON; a `.response.json` under one whose result is a document; an example that is not well formed; one that is not valid under the schema; one with an element that the element list lacks; one with a comment.
- With the example taken away that alone has `Stmt/Ntry/RvslInd`: a failure that names the path, which no example has.
- With no example at all under the made-up route: a failure.
- Two things wrong at once give two failures.
- **The two tests that let go.** With a tenth kind after `unknownRoute` and an eleventh at the end, the nine kinds of `0.1.0` are found, each with its statuses, in their order. With `unknownCursor` and `invalidRequest` exchanged, the test fails. With a fourth operation, the three operations of `0.6.0` are found. With `listEntries` taken away, the test fails.

### R1, R7, R8 The contract's files

In `Contract.Tests`, with no bank:

- The description has the operation `getStatement`, `GET /v1/accounts/{accountNumber}/statements/{statementDate}`, whose `200` is `application/xml` with the message `camt.053.001.08`. The test names no version and counts no operation (CH4 R55).
- `getStatement` has examples, and each passes the checks of R29. The test counts none (CH6 R41).
- The kinds `unknownStatement` and `statementNotReady` are in `x-error-kinds`, with `404` and `503`, and each has its example.
- The element list has the 26 paths of the table "The elements of a statement", and each is a path of the message's schema: the test walks the schema.

### R5, R15 and the domain types

In `Channels.Tests`, with no database:

- **A balance as ISO writes it.** 125.00 is `125.00` and credit. -10.00 is `10.00` and debit. Zero is `0.00` and credit. 1050 JPY is `1050` and credit.
- **The first statement date.** A first entry booked on 2026-12-05, with the business date 2026-12-08: 2026-12-05. No entry: 2026-12-08. A first entry booked on 2026-12-08: 2026-12-08. A first entry booked on 2026-12-09: 2026-12-08.
- **Ending dates, for the feed.** With no next statement date and the business date 2026-12-08: three days. 2026-12-05: sequence numbers 0 and 1, balances 0.00 and 100.00. 2026-12-06: 1 and 3, 100.00 and 120.00. 2026-12-07: 3 and 3, 120.00 and 120.00. The new next statement date is 2026-12-08, and the two entries of that date are in no day.
- With the next statement date 2026-12-08 and the business date 2026-12-08: no day, and the same next statement date. With the business date 2026-12-07: the same.
- With the next statement date 2026-12-08 and the business date 2026-12-10, and no entry after the fifth: 2026-12-08 with 3 and 5, 120.00 and 125.00; and 2026-12-09 with 5 and 5.
- **An entry that came late.** After the three days above, the feed gets a sixth entry, a credit of 5.00 booked on 2026-12-06, and the business date is 2026-12-09: the day of 2026-12-08 has the sequence numbers 3 and 6, and holds it.
- **A booking date that falls.** Entries booked on 2026-12-05, 2026-12-07 and 2026-12-06, in that order, with the business date 2026-12-08: the first is in the day of 2026-12-05, the day of 2026-12-06 has no entry, and the second and third are in the day of 2026-12-07.
- **A booking date ahead of the business date.** An entry booked on 2026-12-09, with the business date 2026-12-08: no day holds it.
- **A feed with no entry**, with the next statement date 2026-12-06 and the business date 2026-12-08: two days, each with 0 and 0, and 0.00 twice.
- Each day has the statement id it was given and the system time, and the days come in the order of their dates.
- **A statement** refuses entries that do not begin just after its first sequence number, that leave one out, or that go past its last.

### R27 Writing the document

In `Channels.Tests`, with no database. Each document is held to the message's schema with the helper of R30.

- The statement of 2026-12-06 of the feed: the document is valid. It has the statement id as `MsgId` and as `Stmt/Id`, a `CreDtTm` of whole seconds with `Z`, `OPBD` 100.00 `CRDT` and `CLBD` 120.00 `CRDT`, both dated 2026-12-06, and two `Ntry` in the feed's order, each with `BOOK`, its two dates, its entry id as `AcctSvcrRef` and `ordinary` under `BkTxCd/Prtry/Cd`. Neither has `NtryDtls`, `RvslInd` or `NtryRef`.
- A time of making of 03:14:15.900 is written `03:14:15Z`: cut down, not rounded up.
- **A date with no entry:** two `Bal` and no `Ntry`, and valid.
- **A balance below zero:** `Amt` has no sign and `CdtDbtInd` is `DBIT`.
- **Each sort of entry.** An inward payment: `Dbtr` and `DbtrAcct`, `RmtInf/Ustrd`, and no `Refs`. A payment: `Refs/EndToEndId`, `Cdtr` and `CdtrAcct`. A payment that came back: `Refs/EndToEndId`, `Refs/Prtry` with `returnOf` and the entry id, `Dbtr`, and `RtrInf/Rsn/Cd`, and no `RvslInd`. An inward payment that was recalled: a debit with `Refs/Prtry`, `Cdtr`, `RtrInf/Rsn/Cd` `FOCR`, no `EndToEndId`. An entry made from an undoing: `RvslInd` `true`, `Refs/Prtry`, and no `RtrInf`. An entry of the kind `interest`, and one of the kind `tax`: the word under `BkTxCd/Prtry/Cd`.
- **The order of the elements** is the schema's in each of them: the documents are valid.
- **A text** with `&`, `<`, a macron, kanji and a character outside the basic plane is read back from the document as it was given.
- **JPY** is written with no decimal places, in `Amt` and with `Ccy="JPY"`.
- **The same bytes.** Written twice from the same statement, the two documents are the same byte for byte. They begin with the XML declaration and have no byte order mark.
- The document has no comment, no processing instruction, no prefix and no attribute but `Ccy`.

### R9 to R11, R20, R21 The table and its rights

In `Channels.Tests`, against a database that the carried set built, as the module login:

- A statement day is inserted, and is read back with each column as it was written.
- An update of a statement day is refused, and so is a delete. The row is as it was.
- A second day for the same feed and date is refused. Two days with one statement id are refused. A day whose last sequence number is below its first is refused.
- A check is inserted with a business date and read back with it, and one with none.
- The script tests pass on the carried set with `0010_statement_days.sql` in it, and the model of `Channels` maps the table and the two columns as the database has them (CH2 R13).

### R12, R13 The business date of a tick

In `Channels.Tests`, against a database, with the canned backend:

- A tick asks the port for the business date once, before any read of activity, with three feeds.
- Every check of the tick has that date in its row, the one that did not agree too.
- **Unreachable.** With a canned backend that answers the date unreachable and the activity as always: the runs take their pages in, the checks agree, the serving limits move, each check has no business date, no statement day is written, and the log has one entry of level `Warning` for the tick.
- **An exception** from the port for the date: the same, with one entry of level `Error`.
- A run that is given no date writes a check with null, and leaves the feed's next statement date as it was.

### R14, R16, R17, R19 Ending dates in intake

In `Channels.Tests`, against a database, with the canned backend and the test's `TimeProvider`:

- **The first check of the feed.** One run: the store has the three statement days of the domain test, each with a statement id of 32 hexadecimal digits and the time of the check, and the feed's next statement date is 2026-12-08. The log has one entry of level `Information` with the account number, 2026-12-05, 2026-12-07 and 3.
- **Nothing more to end.** A second run with the same business date: no new day, and no such entry.
- **The date moves.** The canned backend gets the business date 2026-12-09: the next run writes the day of 2026-12-08, with the sequence numbers 3 and 5.
- **Several dates at once.** The business date moves from 2026-12-09 to 2026-12-12 with nothing booked: one run writes three days with no entry, each with 125.00 twice.
- **A check that does not agree** ends no date. The canned backend's balance differs, and the business date moves on: the feed stops, no day is written, and the next statement date stays. The balance is put right: the next run writes every day that was due.
- **A run that stops at an item** ends no date.
- **A business date that falls back** to 2026-12-06, after 2026-12-09: no day is written, none is changed, and the next statement date is still 2026-12-09.
- **A feed with no entry**, first checked with the business date 2026-12-08: no day, and the next statement date 2026-12-08. With the date at 2026-12-09: one day, of 2026-12-08, with 0 and 0. A credit that is then booked on 2026-12-09 is in the day of 2026-12-09.
- **A feed that was there before the script**, with entries and checks and no next statement date: its next check that agrees ends its dates as a first check does.
- **All or nothing.** A transaction of the check that fails after it wrote two days leaves no day, no check and the serving limit as it was.
- **The invariants of R16**, asserted after every test above by one helper: no gap between a feed's days; each first sequence number and opening balance as R16 says; each closing balance the statement balance of the entry there; no entry of a day booked after the day's date; and no last cut above the serving limit.
- **An entry that came late.** After the day of 2026-12-08 is written, the canned backend gives a movement booked on 2026-12-06: it is in the day of 2026-12-09 when that date ends, the days before are as they were, and the feed is not stopped.

### R22 The frame

In `Channels.Tests`, with routes that the test makes up:

- A route that gives back a document of `application/xml` with given bytes is answered `200`, with that media type, exactly those bytes, the version header and `Cache-Control: no-store`.
- A route that gives back a result is answered as JSON, as before, and one that gives back an error as before.
- A route that throws while it makes its document is answered `500`, `internalError`, as `application/problem+json`, and no byte of a document was sent.
- With no good credential, the route that gives a document answers `401`.

### R23 to R26, R28 Reading a statement

The use case and the route, against a test database, with the feed after one run of intake:

- **A statement.** For 2026-12-06: a document with the two entries of that date and the balances 100.00 and 120.00. For 2026-12-05: one entry, 0.00 and 100.00. For 2026-12-07: no entry, 120.00 twice.
- **Not made.** For 2026-12-08, the open date, whose two entries the feed serves: `503`, `statementNotReady`, with no `detail`, and the body holds no entry and no balance. For 2026-12-09 and for 9999-12-31: the same.
- **Before the first.** For 2026-12-04, and for 0001-01-01: `404`, `unknownStatement`, with no `detail`.
- **A feed that has had no check with a business date:** `statementNotReady` for every date.
- **A stopped feed.** The feed is stopped by a run after its three days were written. For 2026-12-06: the document, as before. For 2026-12-08: `503`, `feedStopped`, and never `statementNotReady`. A feed that stopped at its first run: `feedStopped` for every date. After a run whose check agrees, with the date moved on: the statement of 2026-12-08.
- **The order.** An account number of `9900010000002000` answers `invalidRequest`, with a `detail` that names `accountNumber`. Each of these answers `invalidRequest`, with a `detail` that names `statementDate`: `2026-02-30`; `2026-13-01`; `20261206`; `2026-12-6`; `2026-12-06T00:00:00Z`; `today`; `0000-01-01`. An unknown account with a date that is no date is `invalidRequest`: the form comes first. An unknown account with a date before the first statement is `unknownAccount`: the account comes before the date.
- **`unknownAccount`.** For an account with no feed, for a feed that is given to nobody, and for a feed that is given to another: the three responses differ in nothing but the `traceId`, and each is the response that the feed route gives for the same account.
- **A query parameter.** `?format=json` answers `400`, `invalidRequest`, with a `detail` that names `format`.
- **`Accept`.** With `Accept: application/json` the request gets the document, as `application/xml`.
- **The same again.** Each request above that got a document, made twice, gets the same bytes. After a run has appended two entries and ended one more date, the statement of 2026-12-06 is the same bytes as before.
- **From the store alone.** The use case is made without an implementation of the port. A statement is read while another connection holds the update lock on the feed's row inside an open transaction, and the read does not wait. Connected as `mybank_channels`, the reads succeed.
- **A method the route does not have.** `POST` to the path answers `405`, `unknownRoute`, with `Allow: GET`.

### R31 Every statement is checked

In `Contract.Tests`, with no bank: the seven documents of R31, each a failure that says what is wrong; and each example of `getStatement`, which is none.

### R32 The reference consumer

In `Contract.Tests`, against made-up banks:

- It asks for a statement with the path of R2, and reads the document that a made-up bank gives.
- After an error, and after a body that is no document, it holds no statement of the date.
- **It refuses** a statement, each in a test of its own: with an entry id it does not hold; with an amount that differs by one cent from the entry it holds; with two entries in the other order; that leaves out the middle one of three entries it holds; with an entry booked the day after the statement's date; whose closing balance is off by one cent from its entries; whose closing balance is not the feed's balance there; whose opening balance is not the closing balance of the day before, which it holds; whose first entry is not the one after the last of the day before; with `RvslInd` on an entry that has a return reason; with no `RvslInd` on an entry with a return of and no return reason; in USD for a feed in NZD; and with the statement id of another date.
- It takes a statement with an element it does not know, one with no entry, and one whose entries have no `NtryDtls`.
- **Asked again:** a made-up bank that gives the same document passes, and so does one that gives it with other white space. One that changes a balance, an entry or the statement id is refused.

### R2 to R8, R24, R25, R28 A statement, as a client sees it

In `Contract.Tests`, against the bank under test, for each backend. Each test makes its accounts in the test backend, starts their feeds and gives them to `first` through the operator routes, pulls with the reference consumer, and reads every statement through it. "The date ends" means that the test gives the test backend the day after, and waits for the statement (R34).

- **A date with entries.** Five movements on the business date. Before the date ends, the request answers `503`, `statementNotReady`. The date ends: the statement has the five entries, in the feed's order, each with the entry id, the amount, the direction and the two dates that the feed gave, an opening balance of zero and a closing balance that is the balance the test backend tells.
- **The open date** answers `statementNotReady` while the feed already serves its entries, and so does the day after it.
- **A date with no entry.** The date ends twice with nothing booked between: the second statement has no entry, and its two balances are the closing balance of the first.
- **A row of dates.** Movements on three dates, with a date of nothing between: the reference consumer reads the four statements in order and refuses none. So each opening balance is the closing balance before it, and every entry it pulled is in exactly one statement.
- **A movement dated in the past.** After a date has ended and its statement was read, a credit is booked on the next date with a value date three days back. It is in the statement of the date on which it was booked, with that value date. The earlier statement, asked for again, is the same bytes.
- **An undoing.** A credit of one date is undone on the next. The undoing is in the statement of the next date, with `RvslInd` `true` and a `Refs/Prtry` that names the credit's entry id, and with no `RtrInf`. The statement of the first date, asked for again, is the same bytes and still holds the credit.
- **Interest and tax.** An interest credit and a tax debit have `interest` and `tax` under `BkTxCd/Prtry/Cd`.
- **Payments.** On one date: an operator injects an inward payment and asks for a settlement window; the client sends a payment instruction that is accepted; an operator asks for a window, says that the payment comes back, and asks for another; and the client sends the inward payment back. The date ends. The statement has the four entries, and each says what the feed says of it: the payer under `Dbtr`; the instruction id under `EndToEndId` and the payee under `Cdtr`; the credit with `Refs/Prtry`, `EndToEndId` and `RtrInf/Rsn/Cd`; and the debit with `Refs/Prtry`, the payer under `Cdtr` and `MS02`. None has `RvslInd`.
- **The other currency.** An account in USD: its statement is in USD, in both balances and in every entry.
- **The same again.** A statement asked for twice, and once more after two more dates have ended: the same bytes each time.
- **`unknownStatement`.** Once the feed has had its first check, which a page with a `checkedDateTime` shows, the day before the account's first movement answers `404`, `unknownStatement`. It answers so again after the first date has ended, and after the next.
- **`unknownAccount`.** With the credential `first`: an account number that the test backend never had; an account with a feed that is given to nobody; an account that is given to `second`. The three bodies differ in nothing but the `traceId`. `second` reads the statement of its own account.
- **`invalidRequest`.** `2026-02-30`; `20261206`; `?format=json`; and the path `/v1/accounts/9900010000002000/statements/2026-12-06`. Each has a `detail`.
- **A stopped feed.** A date ends and its statement is read. The hook makes the balance differ, a movement is booked, and the date ends in the test backend. The request for that date, repeated as CH3 R32 says, gets `503`, `feedStopped`, and never `statementNotReady`. The statement of the date before is given as before. The hook puts the balance right: the request then gets the statement, with the movement.
- **No credential, and a method the route does not have.** `401`, `unauthenticated`. `POST` answers `405`, `unknownRoute`, with `Allow: GET`.
- **Another credential.** A second credential of the same corporate customer gets the same bytes for a statement that the first one read.
- Every response above passed the check of CH1 R27, as R31 has it, and carried `MyBank-Contract-Version` with the landed version.

With a bank under test of its own:

- **The backend goes away.** After two dates have ended, the hook takes the backend out of reach. Both statements are given, the same bytes as before. The open date answers `statementNotReady`. The backend comes back with its date moved on: the statement of the date that ended meanwhile comes.
- **`bank-worker` is stopped.** The statements that were made are given as before.
- **Both hosts stop and start.** A statement that was read before is the same bytes after.

### R33 Against a bank that is already running

- Without the variables of CH3 R35 the test is skipped, as before.
- With them: by hand, in step 6 of the list below.

### R35 The hosts

In `Hosts.Tests`:

- `bank-worker` answers the path of the statement route with `404` and no body.
- With the stand-in and an intake interval of one second, a `bank-worker` with a backend writes statement days for a feed, and a `bank-worker` with no backend writes none and starts.
- `bank-api` with no backend answers the statement route from a store that a `bank-worker` filled.

### R36, R37

No automated test. Shown by hand, once, on a developer's machine with a legacy bank that is the baseline, rebuilt or restored, and running:

1. `dotnet run --project src/AppHost -- --reset --fineract` starts the bank beside the legacy bank. The four `curl` requests of `docs/operator-routes.md` let the client `local` read `99-0001-0000002-000`.
2. Within two minutes, `curl -i -H "Authorization: Bearer <secret>" http://localhost:14410/v1/accounts/99-0001-0000002-000/statements/2026-12-05` answers `200`, with `Content-Type: application/xml`, and a document whose closing balance is 390,609.25 `CRDT`, which is what Fineract gives for the account (CH9, test list). Saved to a file, `xmllint --noout --schema tests/Testing/Iso20022/camt.053.001.08.xsd` says that it validates.
3. The same request for `2026-12-06`, Fineract's business date, answers `503`, `statementNotReady`. For the day before the account's first deposit it answers `404`, `unknownStatement`.
4. A payment instruction is sent and accepted. Its debit entry comes in the feed. The request for `2026-12-06` still answers `statementNotReady`.
5. `advance 2026-12-06`, by the legacy tooling. Within two minutes the request for `2026-12-06` answers `200`: the opening balance is 390,609.25, the document has the debit entry with the instruction id under `EndToEndId`, and the closing balance is the `statementBalance` of the feed's last page. Asked for again, the two files are the same, by `cmp`. The request for `2026-12-07` answers `statementNotReady`. The log of `bank-worker` has one entry that says which dates it ended for the account.
6. With `MYBANK_TEST_BANK`, `MYBANK_TEST_BANK_CREDENTIAL` and `MYBANK_TEST_BANK_ACCOUNTS` set, the test of CH3 R35 passes, and its line for the account says how many statements it read, and 0 dates not made: by then every booking date in the feed has ended. With an entry booked on the open date, it would say 1.
7. `stop`, by the legacy tooling. The request for `2026-12-06` answers as in step 5, the same bytes.
8. `git status` shows no new file. The legacy bank is no longer the baseline: the way back is `restore` or `rebuild`, and then the AppHost with `--reset` (CH9 R41).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. No step changes anything under `legacy/`, in `Backends.Fineract` or in `Payments`.

The contract change of R1 was committed with this spec, as ADR 0006 point 14 asks. From that commit until the green commit of step 1, 10 tests of `Contract.Tests` fail: the checks of CH1 R6 and R10 report the real files, as they were written to, and two tests count the kinds and the operations of an earlier version ("What was found while this spec was written"). That is the first half of the red of step 1. From the green commit of step 1 on, the tree builds and `dotnet test` passes at the root after every commit but a red one. Nothing reaches `master` before the whole item does, through its pull request.

1. **The checks know a result that is a document, and ISO's schema** (R29, R30). The red commit adds the schema file, the signature of the helper, and the tests of "R29, R30 The checks, and ISO's schema". They fail on their assertions, beside the tests that fail since the contract change. The green commit changes the two checks, frees the two tests and builds the helper. CH1 R6 and R10 change here, and ADR 0001 point 46.
2. **Every statement is checked** (R31), against documents that a test builds. Red, then green. CH1 R27 and CH3 R33 change here.
3. **The frame: a result that is a document** (R22). Red, then green. CH1 R23 and R25, and CH3 R13, change here.
4. **The table of statement days and its rights** (R9, R20, R21). The red commit has the script without its `DENY` line, the model, and the tests of the database, which fail because an update of a statement day succeeds. The green commit adds the line.
5. **Where a date ends** (R5, R11, R15, and the domain types). Red, then green.
6. **The business date of a tick, and the check that keeps it** (R12, R13). Red, then green. CH2 R32, R34 and R42 change here.
7. **Ending dates in intake** (R10, R14, R16, R17, R19, and R35 for `bank-worker`). Red, then green. CH2 R43 changes here.
8. **Writing the document** (R3 to R6, R27). Red, then green.
9. **Reading a statement** (R23 to R26, R28): the use case, and the route as a value that no table holds yet. Red, then green.
10. **The contract's files** (R1, R7, R8). No red: the files they read came with this spec.
11. **The reference consumer reads statements** (R32), against made-up banks. Red, then green.
12. **The statement route** (R2, and R35 for `bank-api`, and the contract tests). The route joins the route table, the two kinds get their titles, and the landed version becomes `0.7.0`, in `Channels` and in `docs/contracts/README.md` (CH1 R16). The red commit has the contract tests, which fail on `404`, `unknownRoute`. This is the commit after which the description and the code agree (CH1 R28).
13. **Against a bank that is already running** (R33). No red: the test is shown to be skipped without each variable, and to assert, by one expected value changed and not committed, against the bank of the steps shown by hand.
14. **Wiring: how to work** (R36, R37). The root `README.md`, and the eight steps shown by hand.

Packages used: none that the projects do not have. The XML writer, the XML schema reader and the random number generator are of the base class library.

CH8 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | `docs/contracts/` | The contract change of R1: the description at `0.7.0`, the changelog, the three examples of `getStatement`, the examples of the two error kinds, and "Described". "Landed" stays `0.6.0`. `docs/contracts/README.md` says that an example may be an XML document. |
| With this spec | [../glossary.md](../glossary.md) | New rows: "Statement day" and "Statement id". Changed rows: "End-of-day statement", "Backend balance check", "Result", "Contract example" and "Reference consumer". |
| With this spec | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | Section 7, row 28: what this spec decides. Section 9: the documents that CH8 changes. The tracking table. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec was accepted | This spec | "What was found while this spec was written": under which terms ISO's schema file is kept, as the user settled it. |
| When this spec was accepted | [../adr/0006-form-of-the-outward-contract.md](../adr/0006-form-of-the-outward-contract.md), Amendments | Points 26 and 33: one result is an XML document, with the media type `application/xml`, and every error is still JSON. Points 43 and 44: the kinds `unknownStatement` and `statementNotReady`, and `feedStopped` for a statement that is not made. Point 47: the mapping, as first used, with the bank's own code for a kind, the reference of the bank's own for a return of, and the reversal indicator. Point 56: the sign of a balance becomes ISO's indicator inside the document. Point 67: a document is held to ISO's schema and to the element list. "What is left open": the end-of-day statement, as built. |
| When this spec was accepted | [../adr/0005-the-channel-layer-owns-its-store.md](../adr/0005-the-channel-layer-owns-its-store.md), Amendments | Point 2: the channel store keeps the statement day. Points 27 to 30: a check keeps the business date that the backend gave before the run read, and a check that agreed ends the dates before it. Point 22: what an adapter keeps of a booking date. Point 58: what a consumer relies on of a statement. |
| When this spec was accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 17: the channel store records what the backend said its business date was, at a check, and which dates had ended for a feed by then. It still keeps no current business date and works none out. |
| When this spec was accepted | [../overview.md](../overview.md) | Section 4.3: the end-of-day statement, as decided. |
| When this spec was accepted | [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md), [../README.md](../README.md) | Section 7, row 28, and the tracking table. "Current work". |
| Step 1 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md), [ch7-credentials-and-what-the-bank-reports.md](ch7-credentials-and-what-the-bank-reports.md) | CH1 R6 and R10, and their test lists: a result that is a document, and its examples (R29). The test lists of CH1 R9 and of CH7 R1: the kinds and the operations of an earlier version are there, and are not counted. |
| Step 1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), Amendments | Point 46: `Testing` also holds ISO's schema, and validates a document under it. |
| Step 2 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md), [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | CH1 R27 and CH3 R33: the media type of a result is the one the description gives, and a document is checked (R31). |
| Step 3 | [ch1-the-frame-of-the-outward-contract.md](ch1-the-frame-of-the-outward-contract.md), [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | CH1 R23 and R25, and CH3 R13: a route may give back a document (R22). |
| Step 6 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md) | R24: intake is a caller of the business date. R32 and R34: a tick asks for it first. R42, and the table `channels.BackendBalanceCheck`: the check keeps it. |
| Step 7 | [ch2-the-channel-store-the-backend-port-and-intake.md](ch2-the-channel-store-the-backend-port-and-intake.md), [ch9-the-fineract-adapter-reading.md](ch9-the-fineract-adapter-reading.md) | CH2 R43, and the table `channels.Feed`: a check that agreed ends dates. CH2 R26, and the table of CH9 R25: what an adapter keeps of a booking date (R18). |
| Step 11 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | R34: the reference consumer reads statements (R32). |
| Step 12 | `docs/contracts/README.md` | "Landed" is `0.7.0`. |
| Step 13 | [ch3-the-statement-feed.md](ch3-the-statement-feed.md) | R35: the run against a running bank reads statements too (R33). |
| Step 14 | Root `README.md` | What R37 lists. |
| When CH8 lands | [../consumers/mywealth.md](../consumers/mywealth.md) | Section 8, in what it says of the bank: the row on the incremental pull names the route by which camt.053 is offered. |
| When CH8 lands | [../README.md](../README.md), [../roadmaps/ch-channel-layer.md](../roadmaps/ch-channel-layer.md) | "Current work", and the tracking table. |
