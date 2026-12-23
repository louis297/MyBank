---
title: The channel layer owns its store
status: accepted
language: en
created: 2026-12-17
updated: 2026-12-23
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/consumers/mywealth.md
  - docs/roadmaps/README.md
  - docs/adr/0006-form-of-the-outward-contract.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
---

# The channel layer owns its store

## Context

The channel layer stands between the bank's corporate customers and a core. A corporate customer pulls the statement feed of its accounts and sends payment instructions. The core behind the channel layer is Fineract at first and the new core after cutover. The channel layer and the payments module stay when the core is replaced (ADR 0001, Context).

Three things were agreed before this ADR (see [../overview.md](../overview.md), section 4.5). Entry ids, sequence numbers, cursors, statement balances, payment ids and idempotency records are kept by the channel layer and the payments module, not by a backend. A record that was served to a client never changes, and a backend's change of history becomes new entries at the end of the feed. And the statement balance is added up in the channel layer's own order and compared with the backend's balance after each intake; on a difference the account's feed stops and an alert is raised.

Nine facts shape the decision:

- **A consumer keeps what it was given, and the bank cannot take it back.** It stores every statement entry under its entry id, the cursor of every page, and the instruction id of every payment. The first consumer refuses an entry id it has seen before, refuses a whole page for one malformed entry, and takes the balance on a page as the bank's word without adding it up ([../consumers/mywealth.md](../consumers/mywealth.md), sections 2 and 3).
- **The core will be replaced, and two cores number nothing alike.** An id made from a backend's id changes at cutover. A place in one backend's history means nothing in the next.
- **A backend may change its history.** Fineract can undo a transaction and can take one dated in the past (LG6 verifies how). A feed can only add to its end.
- **Nothing spans the backend port, and no transaction spans two module schemas** (ADR 0001 points 32 and 35). Reading from a backend and writing to the channel store are two steps. So are recording a payment instruction and booking it. A host can stop between any two steps, a backend can be slow or unreachable, and the same answer can arrive twice.
- **A consumer retries blind.** When the answer to a payment instruction is lost, it sends the same instruction again with the same instruction id. Nothing says how much later that may be.
- **A consumer reads an empty page as "nothing happened".** It cannot tell a quiet account from a bank that is hiding a fault. An empty page given in error is silence that looks like calm.
- **The channel store is a second record of the same money.** The core has the postings, and the channel store has the statement entries. Two records can drift apart, and the bank must find a drift before a customer does. A comparison proves something only when its two sides came by two paths ([../overview.md](../overview.md), section 5).
- **The two hosts share only the database** (ADR 0001 point 25). `bank-api` answers requests and starts no background work. `bank-worker` runs intake. So a request for the feed cannot fetch from a backend what intake has not yet brought.
- **A database can be restored or reset.** Either takes back what the bank has said.

This ADR settles which module keeps which record; the ids the bank issues, and the one thing a backend is asked to keep for it; what a feed, a sequence number and a statement balance are, and that none of them ever changes; what intake guarantees; the backend balance check and what it lets out; what a client sees when a feed has stopped; what a cursor is and what a bad one gets; what an idempotency record is and how long it is kept; and what a change of backend changes.

It does not settle any table or the fields of a statement entry (CH2), the interfaces of the backend port (CH2, CH4), routes, wire shapes and the shape of an error (ADR 0006, CH1), the size of a page and the form of a cursor (CH3), the states of a payment instruction and the rules of clearing (CH4, CH5, CH6), credentials (CH7), how an alert reaches a person (CH2), how the channel store and the payments module's data are moved in a migration (CO2), routing by account in coexistence (CX2), or how Fineract behaves (LG6).

## Decision

### Who keeps what

1. Whatever the bank has told a client, and whatever a client has told the bank, is kept by the channel layer or by the payments module, in its own module schema, under ids that the bank issues. A backend is never the only place where any of it is kept. No id that a client sees is made from a backend's id.
2. The split follows what each module does. The channel layer keeps what a client reads, and who the client is. The payments module keeps what a client asks for, and what happens to the money on its way.

   | Record | Kept by | See |
   |---|---|---|
   | Statement entries, each with its entry id, its sequence number and its statement balance | Channel store | Points 9 to 15 |
   | For each feed: the intake position, the serving limit, and the result of every backend balance check | Channel store | Points 18 and 27 to 31 |
   | Source references | Channel store | Point 6 |
   | Corporate customers as the channel layer knows them, their credentials, and the accounts each may use | Channel store | CH7 |
   | Payment instructions as received, each with its instruction id, its payment id and its answer: the idempotency record | Payments module | Points 42 to 50 |
   | The state of an instruction on its way through clearing | Payments module | CH4, CH5 |
   | Inward payments, with the payer's name and full account number | Payments module | CH5. The return of an inward payment needs the payer (CH6). |
   | Which payment a return or a recall sends back | Payments module | By the payments module's own ids. CH5, CH6 |
   | Booking references | Payments module | Points 6 and 47. The channel store keeps a copy on each entry that has one. |
   | The settlement windows and batches of simulated clearing | Payments module | CH5 |

3. Every route of the outward contract is in the channel layer (ADR 0001 point 24), so a payment instruction passes through it. The channel layer checks the credential and the account, and hands the instruction to the payments module together with its own id for the corporate customer. It keeps nothing of the instruction itself.
4. Links between the two stores follow the references between the two modules (ADR 0001 point 5). The channel store holds ids that the payments module issued, as plain values (ADR 0001 point 34). The payments module never looks anything up by an entry id. Where a client names an entry, as in the return of an inward payment, the channel layer finds the entry and tells the payments module which booking reference it carries. The entry id stays in the instruction only as part of what the client sent.
5. A backend keeps accounts, their activity and their balances. For the rest of the bank it is asked to keep one thing only: the booking reference (point 6). What else the bank knows about a movement of money is kept by the payments module and copied onto the entry (point 25): the end-to-end id, the counterparty, the reference text, what the movement returns. None of it is entrusted to a backend. What a backend can hold differs from one backend to the next, and whatever was put there would have to be migrated. Activity that did not come through the payments module, such as interest that the core paid, has only what the backend says about it.

### Ids

6. The bank's two stores use four kinds of id. Each is unique, and a unique key in the database keeps it so.

   | Id | Issued by | When | Rules |
   |---|---|---|---|
   | Entry id | The channel layer | When the entry is appended | Unique among all entries of all accounts, for ever. It carries no meaning: it is not made from the sequence number, from the source reference, or from anything else a client could work out. |
   | Payment id | The payments module | When an instruction is first recorded, before it has an answer | Unique for ever. A rejected instruction has one too. |
   | Booking reference | The payments module | Before each booking it asks a backend to make | One for each booking: an instruction that is debited and later comes back has two. Never shown to a client. |
   | Source reference | The backend's adapter | With each piece of activity it gives to intake | It names the backend, and that backend's own id for the activity. Only the adapter of that backend can read the second part. Unique within a feed. Never shown to a client. |

7. An entry id, a payment id and an instruction id are matched exactly and as a whole (ADR 0002 point 8). Their form and greatest length are in ADR 0006 points 50 and 51.
8. The end-to-end id on a statement entry is the instruction id as the client sent it, unchanged.

### The feed

9. Each account that the channel layer serves has one **feed**: its statement entries, in the order of their sequence numbers. A feed has a starting balance. It is zero when the feed starts with the account's first activity, which is the usual case. Which accounts have a feed, and how one is started, is for CH2 and CH7.
10. The first sequence number of a feed is 1. Each entry takes the last one plus one, so there are no gaps. It is taken under an explicit lock on the feed (ADR 0002 point 8), in the transaction that appends the entry, and never from `IDENTITY` or a `SEQUENCE` (ADR 0002 point 17). A sequence number is never shown to a client as a number.
11. An entry holds everything that is served about it, copied in when it is appended. So the feed is answered from the `channels` module schema alone. A request for the feed calls neither a backend nor the payments module.
12. The **statement balance** of an entry is the feed's starting balance, plus every credit and less every debit of the feed's entries up to and including that one. It is money (ADR 0004 point 6) and may be negative. It is stored with the entry when the entry is appended, and is never worked out again.
13. An entry never changes and is never deleted, from the moment it is in the store, whether or not it has been served. The database refuses an update or a delete (ADR 0002 point 13). Entries are kept for ever: a feed can be read from its start at any time.
14. Whatever is wrong in a feed is put right by a new entry at its end. That holds for a change of history in the backend (points 22 and 23), and it holds for a fault of the store itself.
15. The order of a feed is the order in which intake appended its entries. It is not the order of value dates, of booking dates or of system time (ADR 0003 point 4).

### Intake

16. Only intake appends statement entries, and every entry comes from one piece of a backend's activity, read through the backend port. The one exception is an entry that corrects a fault of the store itself (point 14). CH2 says who may append one, and how.
17. Intake runs in `bank-worker`, feed by feed. A feed has at most one run at a time, and a lock in the database makes sure of it (ADR 0001 point 26). Runs for different feeds do not wait for each other.
18. For each feed the channel store keeps an **intake position**: how far intake has read in the backend's activity. The adapter makes it and the channel store keeps it without reading it. A run asks the port for the activity after the position. The port answers in pages, in the order in which the backend recorded the activity, and each page comes with the position after it.
19. A page is taken in by one transaction in the `channels` module schema: the entries are appended and the position is moved. A page is taken in whole or not at all.
20. **Each piece of activity becomes exactly one entry.** A read may be repeated: after a failure, or because an answer arrived twice. The source reference is unique within a feed, and intake does not append activity whose source reference the feed already has.
21. **Intake never skips.** Activity that cannot be turned into an entry stops the run at that item. The position stays before it, and nothing after it is taken in. Such an item is one whose amount is refused by ADR 0004 point 16, one that carries a booking reference the payments module does not know, or one that undoes activity the feed does not have. The feed is then stopped (point 30).
22. The port gives a backend's history as activity that only grows. Each item is either a movement, or the undoing of an earlier movement, which it names by its source reference. A backend changes its history in its own way, and its adapter turns that into items of these two kinds. How the Fineract adapter does so is for CH2.
23. An undoing becomes a new entry in the opposite direction, for the same amount, whose return of is the entry made from the movement that was undone. A back-dated movement becomes a new last entry with a value date in the past. No earlier entry, sequence number or statement balance changes.
24. The booking date and the value date of an entry are the ones the backend recorded, unchanged (ADR 0003 point 17). An entry also records the system time at which it was appended. That time decides nothing.
25. When activity carries a booking reference, intake asks the payments module what it knows about that booking: the end-to-end id, the counterparty, the reference text, and which earlier booking it returns, if any. Intake copies these into the entry. The return of is then the entry, in the same feed, that carries the earlier booking reference. The payments module records a booking reference before it asks a backend to book (point 47), so intake always finds what it asks for.
26. A run that stops partway leaves nothing to undo. The pages already taken in stay, and the next run goes on from the stored position. When the backend cannot be reached, the run ends and has changed nothing. The next run tries again.

### The backend balance check and the serving limit

27. A run that has read to the end of the backend's activity ends with the **backend balance check**, whether or not it appended anything. The check compares the statement balance of the feed's last entry with the backend's balance for the account: the sum of everything the backend has recorded for it, whatever the value date. A hold does not count. The two are equal or they are not. There is no tolerance (ADR 0004, Consequences).
28. The two sides of the check must describe the same moment. So the last page of a read comes with the backend's balance as at that page, and the two are one consistent picture. CH2 says how each adapter gets one from its backend.
29. Each feed has a **serving limit**: the highest sequence number that may be served. It only moves forward. It moves only to the feed's last sequence number, in a run whose check agreed, and in the transaction that records the check's result. Entries after the serving limit are in the store and are not served. So an entry goes out only when its feed has agreed with the backend at or after it.
30. A feed is **stopped** from the run that finds a difference, or that stops at an item it cannot take in (point 21), until a run whose check agrees. When a feed stops, an alert is raised. The store keeps the result of every check: the two balances and the system time.
31. Nobody declares a stopped feed sound. It starts again by the rule that lets any entry out: a check agrees. So whatever made it stop has to be put right first: in the backend, in the adapter, or by a new entry (point 14). Intake keeps running for a stopped feed. That is how the bank learns that it agrees again.

### What a client sees

32. A page holds the entries after the client's cursor, in the order of their sequence numbers, with none left out, as far as the serving limit and the size of a page allow. It comes with a new cursor (point 36) and the statement balance as at that cursor. The balance is always the store's. It is never the backend's balance.
33. When there is no entry between the cursor and the serving limit, and the feed is not stopped, the client gets an empty page: a cursor for the same place, and the balance there. This is all an empty page ever means: nothing more has been taken in and checked.
34. When the feed is stopped, the entries up to the serving limit are served as always. A request that starts at the serving limit gets an error that means "the bank cannot answer for this account now; try again later" (`feedStopped`, ADR 0006 point 43). It never gets an empty page, and its cursor does not move. A stopped feed is the feed of one account. Every other feed is served as usual. A stopped feed does not stop payment instructions on its account: it is about what the bank reports, not about the money.
35. Intake that is behind, or a backend that cannot be reached, is not an error. The client gets what the store has. Every feed is always a little behind its backend, by the interval between two runs.

### Cursors

36. A cursor stands for a place in one feed: just after one entry, or the start. It names the feed, the sequence number of that entry and its entry id. Only the channel layer makes cursors and reads them. A client sends one back as it received it.
37. A request with no cursor starts at the start of the feed.
38. A cursor never expires. Any cursor the bank has issued for a feed is good for as long as the feed exists. It survives a change of backend. It also survives a change in the form of a cursor: code that reads cursors reads every earlier form.
39. A cursor grants nothing. The right to read a feed comes from the credential (CH7), and a cursor is checked only after that right. So a cursor needs no secret and no signature. A client that made one up would get entries it may read anyway, or the error of point 40.
40. A cursor is **unknown** when the bank cannot read it, when it is for another feed than the one asked for, or when the store does not hold, within the serving limit, the entry it names at the sequence number it names. An unknown cursor gets an error that says so (`unknownCursor`, ADR 0006 point 43), and that is not worth sending again: the same request will get the same error. The bank does not guess. It does not start from the beginning, it does not treat the cursor as the end of the feed, and it does not return an empty page.
41. The same cursor always leads to the same entries in the same order. A later request may be given more of them, never other ones. So a page can be asked for again.

### Payment instructions and the idempotency record

42. An instruction id is unique for one corporate customer. It is not unique for one account or one credential. The same id from another corporate customer is another instruction.
43. The payments module records an instruction before it acts on it. One transaction in the `payments` module schema writes the corporate customer, the instruction id, the content as received and a new payment id. Only after that is anything asked of a backend. A request that is refused with an error before this point, a malformed one for example, leaves no record.
44. The **idempotency record** is that record together with the instruction's first answer. It is part of the payment instruction. It is not a cache beside it, and it is not a stored copy of a response. It is one of several ways in which the bank makes a repeat harmless, each for its own kind of repeat:

    | A repeat of | Made harmless by | Where |
    |---|---|---|
    | A payment instruction, or a return of an inward payment, that a client sends again | The idempotency record, found by the instruction id | Payments module (points 42 to 50) |
    | A booking that the payments module asks of a backend again | The booking reference, booked once behind the port | Payments module and the backend (point 47) |
    | Activity that intake reads again | The source reference, unique within a feed | Channel store (point 20) |
    | An internal event delivered again | A handler that is idempotent | Each module (ADR 0001 point 40) |
    | A page of EOD that runs again | A unique key on what the page writes | New core (ADR 0002 point 43) |
    | A migration batch loaded again | Its batch number, refused once seen | Migration tool ([../overview.md](../overview.md), section 4.7) |
45. An answer is accepted, or rejected with a reason. It is recorded once and never changes. Either answer uses up the instruction id. After a rejection the same instruction id gets the same rejection, whatever has changed since, and a customer who wants to try again sends a new instruction id. An error is not an answer, and it is not recorded as one.
46. When an instruction id arrives that the corporate customer has used before:

    | The record has | The content is | The client gets |
    |---|---|---|
    | An answer | The same | The first answer, with the same payment id. Nothing is done again. |
    | No answer yet | The same | The bank goes on from the record and answers. It does not start a second payment. |
    | Anything | Different | An error (`instructionIdReused`, ADR 0006 point 43). The record does not change. |

    "The same content" compares what the fields mean, not their text (ADR 0004 point 36). CH4 lists the fields. When two requests with the same instruction id arrive at once, only one of them writes the record, and the other is handled as a resend.
47. Each booking that the payments module asks of a backend carries a booking reference, which is recorded in the `payments` module schema before the call. Behind the port, a booking reference is booked once, however many times it is asked for: a repeated request gets the outcome of the first. So a booking whose outcome is unknown is simply asked for again. The activity that intake later reads gives the booking reference back.
48. The answer is given in the request that brings the instruction, in `bank-api`. After the record of point 43, the payments module asks the backend to book the debit, with its booking reference (point 47), and answers by the outcome: accepted when the debit is booked, rejected with a reason when the backend refuses it for a business reason, such as a lack of funds. An accepted instruction is debited at once; no hold is placed first. When the backend cannot be reached, or cannot take a change for a while (ADR 0003 point 35), the request gets an error that means "try again later" (`unavailable`, ADR 0006 point 43), and the record stays without an answer. A resend goes on from the record (point 46). `bank-worker` sends accepted payments on through clearing (CH5), and brings to an answer an instruction that has been left without one; CH4 says after how long. An instruction is never left half done, and never done twice.
49. **Idempotency records are kept for ever.** They are never deleted and never expire. The bank cannot know when a customer has stopped retrying, and a record that has expired turns a late retry into a second payment.
50. What was received and what was answered are written once. They are two records, each inserted once: an answer is never a change to the record of what was received. An answer is keyed by its payment id, so that the database itself refuses a second answer. The tables that hold them are append-only by rights, like statement entries (ADR 0002 point 13). The state of an instruction as it moves through clearing is kept apart from them (CH4).

### A change of backend

51. A change of backend changes nothing that a client holds: no entry id, no cursor, no statement balance, no payment id, no answer. The two stores are not converted, and there is no table that maps old ids to new ones.
52. For each feed, two things change. The intake position becomes a position in the new backend, and later entries have source references that name the new backend. Earlier source references stay as they were written.
53. CO2 says how the position in the new backend is set, so that what the migration loaded is not taken in as new entries. The first backend balance check against the new backend compares the statement balance that was carried over with the new backend's balance. Nothing from the new backend is served until it agrees. That is the rule of point 29, not a new one.
54. Business in flight needs nothing from the old backend. An instruction accepted before the change and settled after it is in the payments module. An instruction sent again after the change finds its idempotency record. A return, after the change, of an entry served before it finds the entry in the channel store and the payer in the payments module.
55. A booking whose outcome is unknown cannot be carried across: the new backend does not know its booking reference. CO2 and CO3 make sure that none is open when the backend changes.

### Restore and reset

56. A restore or a reset of the bank's database (ADR 0002 points 35 to 37) takes back what the two stores have said. On the VPS that is why a consumer's first pull from the new core is the point of no return ([../overview.md](../overview.md), section 4.7). On the local machine, a consumer that was connected to a database that is then reset is connected again as new.
57. A consumer that is ahead of the store holds a cursor that names an entry the store does not have. It gets the error of point 40. It is not given other entries under old sequence numbers.

### Checks and building

58. The rules above are kept by tests of three kinds.
    - Tests against the database, connected as the module logins, are refused an update or a delete of a statement entry and of the records of point 50.
    - Intake is tested against canned activity in the port's terms: a page that arrives twice, a run stopped after each of its steps, an undoing, a back-dated movement, an item that cannot be taken in, a balance that differs.
    - The contract tests, which run against every backend, check what a consumer relies on: no entry id repeats or changes; the statement balance of a page is that of the page before it plus the entries between; a page asked for again is the same page; an unknown cursor gets its error; a stopped feed gets its error and no empty page; the same instruction id gets the same answer.
59. CH2 builds the channel store, intake, the backend balance check and the serving limit. CH3 builds the feed and its cursors. CH4 builds payment instructions, the idempotency record and the booking reference. CO2 builds the change of backend.

## Consequences

What this gives:

- A change of backend is invisible in everything a consumer holds. Entry ids, cursors, balances, payment ids and answers are the same before and after, and nothing is converted.
- A consumer can stay away for a year and come back with the cursor it has.
- A drift between the two records stops one account's feed before a doubtful entry goes out. The consumer learns of it from an error, not from silence.
- The feed is answered when the backend is down, from one module schema, without a call to anything else.
- Intake can be stopped at any step and run again. There is no repair step and nothing to clean up.
- A retry cannot pay twice, however late it comes, across a restart and across a change of backend.
- One rule lets entries out: the serving limit moves when a check agrees. Starting a stopped feed again and the first intake after a cutover are both that rule.
- A store that was restored or rebuilt cannot quietly serve other entries to a consumer that is ahead of it.
- The database itself keeps "a served record never changes": it refuses an update or a delete of an entry, and of what was received and answered.

What it costs:

- Every movement on a served account is recorded twice in the bank: as activity in the core and as an entry in the channel store. There are two records to keep in step, to back up and to migrate.
- The feed is behind the core by up to the interval of intake and the length of a run. A payment that was accepted a moment ago is not yet in the feed.
- A stopped feed needs a person. Until the cause is put right, the consumer gets an error at the end of that account's feed. One cent of difference is enough to stop it.
- A fault in the store cannot be deleted. The consumer sees the wrong entry and the entry that corrects it.
- Entries and idempotency records are kept for ever, and the two stores only grow. At this bank's size that costs nothing.
- A rejection uses up its instruction id. A customer who is refused for lack of funds and tries again with the same id is refused again.
- Counterparty names and account numbers are held twice: by the payments module and on the entry. There are two places to protect.
- Intake depends on the payments module for every entry that came from a booking. If the payments module cannot answer, that feed's run stops.
- Much is asked of a backend's adapter: one consistent picture of activity and balance, a history that only grows, and a booking that is made once for one booking reference. The Fineract adapter has to get all three from a system the bank does not control.
- A restore or a reset makes everything a connected consumer holds worthless.

What is left open or is weaker than it looks:

- The backend balance check compares amounts. It cannot see a wrong counterparty or a wrong reference text, and two faults that cancel pass it. It says that something is wrong, not what.
- What Fineract offers for points 22, 28 and 47 was seen on Fineract 1.16.1, through its API, in an informal check. It is not yet verified on the legacy bank's own data: LG6 repeats each observation. The four points after this one say what was seen.
- For point 47, Fineract can carry a booking reference in two ways, and the Fineract adapter can use both. A savings transaction carries an external id, which is unique among all savings transactions, of every account. A second transaction with the same external id is refused with an error. It does not get the outcome of the first, but the first can be read by its external id. The API also takes an `Idempotency-Key`: a repeat with the same key gets the first response, a refusal included, and nothing is booked again. Fineract does not compare the content of the two requests, and it has a job, off by default, that forgets keys after a number of days. A booking that was refused leaves no transaction, so only the key remembers a refusal. CH4 fixes how the adapter uses the two.
- For point 22, Fineract marks an undone transaction as reversed, in place. It adds no transaction and shows no time for the undoing, and it works out the running balances of the later transactions again. A back-dated transaction, or an undoing, that falls before an interest posting makes Fineract undo that interest posting in the same way and post the interest anew. So the adapter cannot see an undoing by reading what comes after the intake position, and no stretch of recent history is sure to hold every transaction that can still be undone. CH2 decides how an undoing is found: by reading history again, or by intake telling the adapter what the feed holds. Whatever it decides, the check catches an undoing that was missed: the feed stops.
- An intake position that is a point in a backend's numbering can miss activity that the backend numbered early and committed late. The check would catch that too, and the feed would stop. Fineract numbers the savings transactions of all accounts in one series, with gaps. Under concurrent writes to one account, no transaction was seen to appear after one with a higher id, which is not proof that none can. CH2 makes the Fineract adapter's position safe against it.
- For point 28, Fineract does not give activity and balance as one consistent picture. One response carries an account's balance and its transactions, and while the account was being written to, the two were seen to disagree. An adapter that took them as they come would sometimes report a difference that is not there. The feed would then stop, and start again by itself at the next run that agrees. CH2 says how the Fineract adapter gets a consistent picture: by reading the balance before and after the activity, for example, and using the activity only when nothing changed in between.
- The form of an entry that corrects a fault of the store, and who may append one, is for CH2. It is the only entry with no backend activity behind it, so it has to be rare and plain to see.
- Whether a feed may start partway through an account's history, with a starting balance that is not zero, is for CH2.
- A client cannot tell a quiet account from a backend that has been out of reach for an hour (point 35). Suggestion: a page also carries the system time of the feed's last check that agreed. To be decided in CH3, with ADR 0006.
- In coexistence, some feeds are fed by one backend and some by the other. A feed has one backend at a time, so points 51 to 55 apply to each feed alone. Routing is for CX2.
- How an alert reaches a person, and what the bank reports about its feeds (how many are stopped, the time of the last agreed check), is for CH2 and CH7.
- The reference consumer proposed in [../roadmaps/README.md](../roadmaps/README.md), section 7, would check the invariants of point 58 from outside, over a long run. It is still undecided.

## Alternatives considered

- **A stateless channel layer**: pass each request through to the backend, with the backend's ids. Nothing to store and nothing to reconcile. Every id and every cursor would change at cutover, a backend's change of history would change entries already served, and no backend gives a balance as at a cursor. Ruled out before this ADR.
- **A table that maps backend ids to stable ids, with no store of entries.** Ids would survive a cutover. Entries would still be read from the backend on every request, so they would change when the backend changes its history, and the feed would be down whenever the backend is. Rejected.
- **An entry id made from the source reference, or from the account and the sequence number.** Nothing to issue. The first changes with the backend. The second shows a client the sequence number and invites it to work out its neighbours. Rejected.
- **The statement balance taken from the backend's running balance.** No adding up. A backend that takes a back-dated transaction recomputes its running balances, so a balance already served would change. Ruled out before this ADR.
- **Serving an entry as soon as it is taken in, and checking afterwards.** The feed would be a little fresher. An entry that went out before a check failed cannot be taken back. Rejected in favour of the serving limit.
- **Deleting the entries of a run whose check failed.** The consumer would never see a doubtful entry. It needs the right to delete from an append-only table, and the next run would append the same activity again. Rejected.
- **A tolerance in the backend balance check.** Fewer stops. The ledger has none (ADR 0004), and a difference of one cent is as much a sign of a fault as a difference of a thousand dollars. Rejected.
- **The check once a day, as a reconciliation at EOD.** One comparison for each account each day. A difference would have been served for a day before anyone knew. Rejected.
- **A stopped feed that an operator starts again by hand.** A person would sign off each restart. The flag could be set without the cause being put right, and a check that agrees says everything the flag could. Rejected.
- **A stopped feed that returns an empty page.** The simplest for a client to handle. It is the silence that looks like calm: the consumer's own reconciliation would stay clean while the bank holds entries back. Rejected.
- **A stopped feed that refuses every request for its account.** One answer for the whole feed. The entries up to the serving limit were checked, and a consumer that is behind has every right to them. Rejected.
- **An error whenever intake is behind or the backend cannot be reached.** A consumer would know that the feed is not fresh. Every feed is always a little behind, so the line between late and too late would be arbitrary, and the store can vouch for everything it has. Rejected. The suggestion above gives a consumer the time of the last agreed check instead.
- **Intake started by the request for the feed.** The feed would be as fresh as the backend. `bank-api` starts no background work (ADR 0001 point 23), every request would wait for the backend, and the feed would be down when the backend is. Rejected.
- **Intake driven by events from the backend**: Fineract's hooks, or the new core's internal events. Less delay. An event that is lost is an entry that is lost, the two backends have nothing of the kind in common, and the channel layer may not listen to the new core (ADR 0001 point 8). A pull by position works for both. Rejected. An event could later prompt a run sooner, without being what the feed relies on.
- **The payments module writes the entries for its own payments.** They would be in the feed at once, with every detail. A feed would then have two sources, an entry could exist for a booking that the backend never made, and the backend balance check would no longer compare two paths. Rejected: every entry comes from the backend's activity.
- **Payment details kept in the backend**, in a transaction's note and reference fields. Intake would need nothing from the payments module. What fits depends on the backend, the details would have to be migrated, and the full account number of a payer would sit in a system the bank does not control. Rejected in favour of the booking reference.
- **A cursor that is only the sequence number**, in an opaque form. The smallest thing that works. A store that was restored or rebuilt would accept it and serve other entries from that number on. Rejected: the cursor also names the entry.
- **A signed cursor.** A client could not make one up. A cursor grants nothing (point 39), and since a cursor never expires, the signing key could never be retired. Rejected.
- **A cursor that is a backend's own position**, such as a transaction id. No sequence numbers to keep. It dies at cutover. Rejected.
- **A cursor that is a time**: "the entries since T". System time never decides order (ADR 0003 point 4). Two entries can share an instant, and a clock can be set back. Rejected.
- **An unknown cursor starts the feed from the beginning, or counts as its end.** No error to handle. The first sends a consumer everything again, and the second hides a gap for good. Rejected.
- **Idempotency records in the channel layer**, as stored responses keyed by a header. This is the usual way for an HTTP API, and it works for any route. The instruction id is not a header: it is the customer's own id for the payment, and it goes on to become the end-to-end id. The record has to exist before the payment starts, not after the response is written. The payments module would need its own guard in any case. Rejected.
- **Idempotency records that expire**, after a day, a week or a number of business dates. Less to keep, and common in public APIs. A retry that comes later than the period is a second payment. Rejected.
- **Not remembering a rejection**, so that the same instruction id can be tried again. Friendlier after a rejection for lack of funds. A copy of the request that arrives late would then be accepted after the customer was told "rejected". Rejected.
- **Instruction ids unique for one account, or for one credential.** Either is nearer to the route a request arrives on. A credential is replaced from time to time, and its instruction ids must not become free again. An id that is unique for one account lets the same id pay from two accounts. Rejected.

## Amendments

- **2026-12-20, "What is left open"** ([LG6](../features/lg6-verifying-fineracts-behaviour.md), verified on Fineract 1.16.1 on the legacy bank). Verified: of concurrent writes to one account Fineract answers some and refuses the others with `409`, and a refused one booked nothing (LG6 R10); the external id of a savings transaction is unique among all accounts, a second use is refused, and a transaction is read by its external id through its account (LG6 R24, R25); a repeat with the same `Idempotency-Key` gets the first response from the cache and books nothing, a refusal included (LG6 R28, R30); an undo marks the transaction in place, and a change before an interest posting makes the posting anew with new ids (LG6 R33 to R35). Added: an undone transaction keeps its external id, which can never be used again (LG6 R26); a key is kept with the kind of request and not with the account, so the same key on another account gets the first answer (LG6 R29); the journal shows an undoing, as two journal entries with new ids and the sides exchanged, while no journal entry is marked reversed (LG6 R34); the running balance beside a transaction has every hold in place taken off (LG6 R40). Still seen by hand only: that one response of an account and its transactions may not agree with itself (LG6 R51), and that no transaction was seen to become visible after one with a higher id (LG6 R52). What the Fineract adapter does with these is CH2's and CH4's, within LG6 R54 to R64.
- **2026-12-22, point 9 and "What is left open"** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R27 and R28). An account has a feed when an operator has started one for it, through an operator route. A feed always starts at the account's first activity, with a starting balance of zero. A feed that starts partway is not built, and the store keeps no starting balance. A feed is never removed.
- **2026-12-22, points 16 and 17, and "What is left open"** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R31, R33 and R51). The entry that corrects a fault of the store is appended by an operator, through an operator route, only to a stopped feed, with a reason and the operator's name. It does not start the feed again. None is built yet. The lock of point 17 is an application lock of the run's session. The lock of point 10 is an update lock on the feed's row, which whoever appends an entry takes.
- **2026-12-22, points 18 to 21** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R18, R35, R38 and R39). A page has at most 200 items, and an intake position is text of at most 200 characters. The transaction of a page writes nothing when the feed's position is no longer the one the page was asked after. When a page has an item that cannot be taken in, nothing of that page is taken in, the items before that one included: point 19 and point 21 are read together. An item whose source reference the feed has is passed over only when its content is the same. More items cannot be taken in than point 21 lists: an unreadable item of any cause, a movement in another currency than the feed's, an undoing of an undoing, a second undoing of one movement, a source reference that comes again with other content, and a movement that takes the statement balance past what `Money` holds.
- **2026-12-22, points 27 to 30, and "What is left open"** ([CH2](../features/ch2-the-channel-store-the-backend-port-and-intake.md) R40, R42 to R47). The check is made in the transaction that takes the last page in. A backend balance in another currency than the feed's is no comparison: no result is kept, and the feed stops. A feed also stops when the backend does not have its account. Of a stop the store keeps the instant, the reason, and the source reference of the item when an item was the reason. The alert is a log entry of level `Error`, the counter `mybank.channels.feed.stops`, and the health check `channels:feeds`, which is `degraded` for as long as a feed is stopped. `/health` still answers `200` then. No message is sent to anyone.
- **2026-12-22, points 22, 28 and 59, and "What is left open"** ([CH9](../features/ch9-the-fineract-adapter-reading.md) R14 to R23; [LG6](../features/lg6-verifying-fineracts-behaviour.md) R67 and R68). What this ADR leaves to CH2 about the Fineract adapter is CH9's, which builds the adapter's reading. The adapter reads an account's journal: the journal entries that name the account on the GL account its product books customers' deposits on, in the order of their ids. A transaction's first entry there is a movement, and an entry on the other side is its undoing, an item of its own. So neither way that this ADR named to find an undoing is needed: history is not read again for it, and intake tells the adapter nothing of what the feed holds. The intake position is a place in that journal and the id of the entry at that place, and every read checks that the place still holds that entry. When it does not, the adapter reads from the start, and intake passes over what the feed has (point 20). The balance is read between two looks at the end of the journal, and a page is the last one only when both looks show the same end.
- **2026-12-22, points 2, 36 and 40, and "What is left open"** ([CH3](../features/ch3-the-statement-feed.md) R7 to R12, R18, R19, R26 and R34). The corporate customer's record and the accounts it may use are built by CH3, not by CH7: a corporate customer is an id that an operator gives, and an account that has a feed is given to one corporate customer, once. The credential stays CH7's; until then a stand-in credential belongs to the corporate customer whose id is its name. A cursor is the number of its form, the feed, the sequence number and the entry id, as bytes written in the URL-safe base 64 alphabet. One place has one text, and a text that is not the one its place is written as cannot be read. A cursor is unknown when it cannot be read, names another feed, is above the serving limit, or names an entry id that is not the one at its sequence number. A page carries the system time of the feed's last check that agreed, so a client can tell a quiet account from a bank that has not been able to check. The reference consumer is built by CH3, as code of `Contract.Tests`.
- **2026-12-22, points 21, 25, 46 to 48 and 50, and "What is left open"** ([CH4](../features/ch4-payment-instructions.md) R16 to R24, R33, R35, R36, R40 and R45). "The same content" compares five things: the account, the amount as money, the payee's name, the payee's account, and the reference. Only one request, or completion in `bank-worker`, is at work on an instruction at a time, under an application lock named for the payment id. A resend that meets another at work gets `unavailable`, and the first answer when it comes again. A booking reference is the text `MB-` and 32 hexadecimal digits. The Fineract adapter carries it as the external id of the savings transaction and in no other place, sends no `Idempotency-Key`, looks for the reference before every write, and reads it back from the transaction itself. Point 47 holds for a booking that was made: a repeat answers booked, and nothing is booked again. A refusal is not remembered behind the port: Fineract keeps nothing of a refused withdrawal (LG6 R30), and the same booking could be made a minute later. So the payments module's recorded answer is what remembers a refusal, and once an instruction has an answer nothing asks a backend for its debit again. `bank-worker` takes an instruction up one interval of completion after it was received, which is a minute unless the configuration says otherwise, and again at every tick until the backend answers. Three more items cannot be taken in: a movement whose booking reference the payments module does not know, one whose booking is for another account, direction or amount, and one whose booking reference another entry carries. The state of an instruction is a row of its own, `received`, `accepted` or `rejected`, and it is the only row of the payments module that changes.
- **2026-12-23, points 2, 21, 25, 48 and 50** ([CH5](../features/ch5-simulated-clearing.md) R7, R10 to R17, R22 and R29 to R31). Simulated clearing is built in the payments module, and an operator stands for the other banks. The payments module keeps: inward payments, each with its payer's name and full account, as an operator injected them; settlement windows, each with the batch it took; and, for an outward payment that comes back, the return with its return reason. The credit that sends a payment back is a booking of the same instruction as its debit, so which payment a return sends back needs no id beside the payment id. `bank-worker` sends an accepted payment on when a settlement window takes it: the instruction is then `sent`, and it is `returned` when the credit of its return is booked. Both states are in the row of state, with the window, and from CH5 on that row is no longer the only one of the payments module that changes: a window and a booking that waits for one have a state too. The credits of clearing are booked by `bank-worker` alone, at a window, under one application lock, and each is asked for again until the backend has made it. For point 25: an inward payment has no end-to-end id, and what the payments module says of a booking has a return reason when the booking sends a payment back. An entry made from a movement may now have a return of, so a movement of a feed counts as undone only when an entry made from an undoing returns it. One more item cannot be taken in: a movement whose booking returns a booking that no entry of the feed carries.
- **2026-12-23, points 2, 4, 44 to 46, 48 and 50** ([CH6](../features/ch6-return-of-an-inward-payment-and-recalls.md) R10, R13 to R16, R18 and R21 to R27). The payments module keeps a return instruction beside the payment instructions, with the entry id as the client sent it and the booking reference that the channel layer found on that entry, or none. The channel layer judges nothing: the payments module says whether that booking is the credit of an inward payment for the instruction's account. It also keeps a recall, as an operator asked for it, and a row for each booking that would send an inward payment back. That row has a state, `asking`, `booked` or `refused`, and a key of the database lets an inward payment have one that is not `refused`, so it goes back once. A return instruction shares the instruction ids of payment instructions, and its idempotency record is its row together with its answer. Its content is the account and the entry id: the same instruction id for an instruction of the other kind is other content. Two rejections need no backend, since the payments module knows them from its own store: the entry is no inward payment of the account, and the inward payment has gone back already. While one debit of an inward payment has no answer, everybody else who asks for that payment is told to try again later. A recall is answered in `bank-api`, in the request, and `bank-worker` finishes one that was left without an outcome, as it finishes an instruction. A return instruction that is accepted becomes `sent` at a settlement window like any other, and is never `returned`.
- **2026-12-23, point 2 and "What is left open"** ([CH7](../features/ch7-credentials-and-what-the-bank-reports.md) R6 to R9, R23, R24, R28 and R29). The channel store keeps a credential as a record of its own: its id, the corporate customer it belongs to, the SHA-256 of its secret and never the secret, the request id it was issued under, and who issued and who withdrew it, and when. It is never removed, and changes once, when it is withdrawn. A corporate customer has at most two that are not withdrawn, and a key of the database keeps it so. What the bank reports about its feeds: the health check `channels:feeds` says how many feeds there are, how many are stopped, how many have had no check that agreed, and the oldest of the last checks that agreed, and names no account. Two gauges of `bank-worker` say for each feed whether it is stopped and how long ago its check last agreed. A feed that is far behind is reported and not judged.
