---
title: Postings, value dates and balances
status: accepted
language: en
created: 2026-12-24
updated: 2026-12-25
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0005-the-channel-layer-owns-its-store.md
  - docs/adr/0007-operator-routes.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch4-payment-instructions.md
  - docs/features/ch5-simulated-clearing.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
---

# Postings, value dates and balances

## Context

The new core's books are postings. Everything else that the new core says about money is read from them or is kept beside them: the balance of an account, the balance of a GL account, the trial balance, the balance that interest is worked out from. The CL roadmap builds the ledger, and three later pieces of work stand on it. PE2 works out interest from an account's balance on each value date. MG1 gives the channel layer an account's postings as activity, through an adapter. MG5 loads a migration through postings, and MG8 compares what two cores then hold.

The foundation ADRs settle much of the ledger, and leave three things to CL by name. ADR 0004 leaves the shape of a posting, and whether a GL account holds one currency or a balance for each (its Context and "What is left open"). ADR 0003 point 22 leaves the rules for a posting's value date. And nothing says how a balance is kept: the glossary says that balances are derived from postings, and ADR 0001 point 19 checks an available balance under an update lock. ADR 0001 says that the public interface of `Core.Ledger` is costly to change once other core projects are built on it. The CL roadmap asked whether the three become one ADR before the CL3 spec is written ([../roadmaps/cl-core-ledger.md](../roadmaps/cl-core-ledger.md), section 7, row 2), and the user decided that they do.

Nine facts shape the decision:

- **The ledger only appends, and the database keeps it so** (ADR 0002 point 13). So nothing about a posting can be a mark that is set later: not "reversed", not a state, not a balance that is worked out again.
- **The database cannot keep a posting balanced.** A key and a constraint see one row, and that debits equal credits is a fact about several. So one piece of code writes every posting (ADR 0001 point 18), and what it is given has to be narrow enough for it to check.
- **The new core has a wall inside it.** `Core.Ledger` knows an account by its id alone, and refuses a posting only for a reason of bookkeeping. `Core.Accounts` decides whether a posting to an account is allowed (ADR 0001 points 18 and 19). A foreign key may point from a table of `Core.Accounts` to a table of `Core.Ledger`, and never the other way (ADR 0002 point 17). So the ledger cannot ask whether an account exists.
- **Postings do not wait for each other** (ADR 0003 point 22). Only postings to one account do (ADR 0002 point 39). A figure that every posting updates, such as a stored balance of the GL account for customer deposits, would make every posting to a customer's account wait for every other.
- **A comparison needs two paths** ([../overview.md](../overview.md), section 5). A posting line names its GL account and its account. So the sum of the accounts' lines under a GL account is that GL account's own lines, and to compare the two is to compare a thing with itself.
- **A posting has two dates.** The booking date is the business date on which it was recorded, and the value date is the business date from which it counts. A back-dated posting changes what an account's balance was on days that have closed, and interest was worked out for those days from what the books said then. Fineract answers this by marking the interest posting as reversed and making it anew (LG6 R35). The new core never remakes a posting.
- **A caller does not always know whether its posting was made.** An answer is lost, a request is typed twice (ADR 0007 point 29), a run of EOD is taken up again, a migration batch must load once. Fineract gives one booking for one reference only to a caller that looks before every write (LG6 R24 to R26 and R56).
- **Every backend owes the channel layer the same things**: activity that only grows, in one order; an undoing that names its movement; activity and balance as one picture; and one booking for one booking reference (ADR 0005 points 18, 22, 28 and 47; CH2 R26). The new core may not know that a backend port exists (ADR 0001 point 7). It has to be able to give all four in its own words, so that MG1 writes an adapter and changes no table of the ledger.
- **The legacy bank's chart of accounts has GL accounts of its own for each currency** (LG2 R3 and R4), and MG5 will set the trial balances of the two cores beside each other.

This ADR settles what a GL account holds; the shape of a posting and of a posting line; the order of an account's lines; the reference that a caller gives a posting, and what a repeat is answered; what a reversal is; the rules of a value date; how the balance of an account and of a GL account are kept and answered, on a date and as the books stood at the close of a date; what the comparison of the subledger with the GL compares; the other side of a customer's money; and which refusals are the ledger's and which are `Core.Accounts`'.

It does not settle any table, column or route (the specs of CL3, CL7, CL4 and CL6); how a GL account is opened and numbered, and which currencies the new core keeps accounts in (CL3; CL roadmap, section 7, row 12); customers, account numbers, and what stands where a product will be (CL2); holds, account freezes and account states, and what each does to a posting (CL5); which date the trial balance is by, and what the bank does when its books do not agree (CL6); what interest does about a back-dated posting (PE2); how the new-core adapter turns postings into activity (MG1); or opening postings and the migration transit account (MG5).

## Decision

### The chart of accounts

1. A GL account is in one currency, from the moment it is opened and for good. What the bank keeps in two currencies it keeps in two GL accounts: customer deposits in NZD, and customer deposits in USD. The amount of a posting line is in the currency of the line's GL account, and the ledger refuses a line whose amount is in another.
2. A GL account has a type: asset, liability, equity, income or expense. The type says which side raises the balance: a debit for an asset and an expense, a credit for the other three. The balance of a GL account is one `Money` in its currency: its lines on the side that raises it, less its lines on the other side. It may be negative (ADR 0004 point 7).
3. A GL account says, from the moment it is opened and for good, whether accounts stand under it. An account stands under one GL account, of the account's own currency, and CL gives it no way to another. Every line against a GL account that accounts stand under names one account, which stands under it. A line against any other GL account names no account. So customer deposits has no line that belongs to no customer, and the figure that the subledger is compared with (point 40) has nothing in it but the lines of accounts.
4. An account is money that the bank owes a customer. A credit raises its balance and a debit lowers it, and the GL accounts that accounts stand under are liabilities.
5. A GL account is never deleted, and its currency, its type and the answer of point 3 never change. How a GL account is opened and numbered, and what else it holds, is CL3's.

### A posting

6. A **posting** is a set of posting lines that is recorded whole or not at all, in one transaction. It has at least two lines. A **posting line** is one debit or one credit of a `Money` greater than zero (ADR 0004 point 7), against one GL account, and it names an account where point 3 says so. A line is a debit or a credit by a side that is written beside the amount, never by a sign.
7. A posting balances for each currency: for each currency among its lines, the debits add up to the credits. A posting may hold lines in more than one currency when each currency balances alone. Nothing converts (ADR 0004 point 5), so lines that balance only when two currencies are added together are refused.
8. A posting carries, as a whole:
   - an id, which the core gives it;
   - its booking date, which is the business date and which the ledger reads itself (ADR 0003 point 22);
   - its value date (point 28);
   - the system time at which it was recorded, from the clock that the host hands in, which decides no order and no date (ADR 0003 point 2);
   - its posting kind (point 10);
   - its posting reference (point 14);
   - who asked for it (point 11);
   - a text for a person, which may be absent, and by which nothing decides;
   - and, when it is a reversal, the posting that it reverses (point 21).
9. A posting carries nothing that changes. It has no state, no mark that says "reversed" and no balance. Whether a posting has been reversed is told by the posting that reverses it.
10. The **posting kind** says what a posting is, so that a reader can later tell an ordinary movement of money from interest and from tax (CH2 R20 asks this of every backend). It is one of a closed list in the ledger's code, in the core's own words. The caller gives it, and a spec that books a new kind of thing adds a value to the list. The ledger decides nothing by it: no rule of bookkeeping reads the kind.
11. A posting says who asked for it: the operator's name when an operator did (ADR 0007 point 38), and otherwise the name of the part of the bank that did, such as EOD or a migration load. It is a text that the caller gives, and nothing decides by it.
12. The lines that name one account have an order of recording. Each carries a **line number**: the first line of an account has 1, each later line has the last number plus one, and there are no gaps. `Core.Accounts` takes the number under the update lock on the account (point 37), in the transaction of the posting, and never from `IDENTITY` or a `SEQUENCE`, as the channel store takes a sequence number (ADR 0005 point 10). A key keeps a number to one line of its account. An account's lines are read in this order, and a reader's place among them is one number. No id and no system time orders them. A back-dated posting and a reversal take the next numbers like any other posting, so what a reader has read never changes and never gains a line in its middle.
13. Only `Core.Ledger` writes a posting and a posting line (ADR 0001 point 18). Both are inserted once, and the database denies the module login an update and a delete of either (ADR 0002 point 13).

### The posting reference

14. Every posting carries a **posting reference**, which its caller gives. It is unique among all postings, for good, and a key keeps it so. There is no posting without one.
15. The form of a posting reference is the core's own, and CL3 fixes it. It is wide enough for 35 characters, so that MG1 can hand a booking reference on unchanged (CH4 R16). The new core does not know what a booking reference is. Each kind of caller makes its references in a form of its own, which the spec that adds the caller names, so that two callers never meet on one reference.
16. **A repeat.** A posting that is asked for under the reference of an earlier posting, with the same content, is answered as the first was: with the posting that exists, its id and its dates. Nothing is posted. The content is what the caller gave of the posting: its lines, its kind, its value date, and the posting it reverses. A caller that gave no value date, and comes again on a later business date with none, has given the same content.
17. A repeat is answered from the posting that exists, whatever has changed since. The account may hold less by now, or be closed. The posting was made, and that is the answer.
18. A posting that is asked for under the reference of an earlier posting, with other content, is refused for a reason of bookkeeping. The first posting is untouched.
19. A refusal records nothing, so it uses no reference up (CL roadmap, principle 7). The same posting, asked for again when the account holds the money, is made. A refusal of the new core is therefore not an answer for good. A caller that needs one keeps it itself, as the payments module keeps the answer to an instruction (ADR 0005 point 50).
20. Of two requests that arrive at once under one reference, the key lets one be recorded. The other is answered as a repeat, or is refused by point 18. It never gets a fault. CL3 and CL7 say how.

### A reversal

21. A **reversal** is a new posting that names one earlier posting and has that posting's lines, line for line and in the same order, with the sides exchanged: the same GL accounts, the same accounts, the same amounts. Its caller names the posting and gives a posting reference, and gives no lines. A reversal balances because the posting it reverses did.
22. A posting is reversed whole, and at most once. A key keeps it to once. There is no reversal of a part of a posting or of one of its lines.
23. A reversal is never reversed. What a wrong reversal took away is booked again, as a new posting.
24. The booking date of a reversal is the business date, as for every posting. Its value date is the value date of the posting it reverses. So the balance on every value date, as the books stand afterwards, is what it would be if neither posting had been made. Its posting kind is the kind of the posting it reverses.
25. A reversal with a line that names an account goes through `Core.Accounts`, like every posting to an account: it takes the lock, its lines take line numbers, and the kept balance moves (points 36 and 37). It is not checked against the available balance, and it is not refused for lack of money. It corrects the bank's own books, and a balance may go below zero by it (ADR 0004 point 7). It is refused on a closed account. What an account freeze does to a reversal is CL5's.
26. A reversal of a posting that touches only GL accounts may go to `Core.Ledger` directly (ADR 0001 point 19).
27. A reversal is the bank's correction of its own books. It is not how money goes back to someone: a payment that is sent back is a new posting. Who may ask for a reversal is CL7's.

### Value dates

28. A posting has one value date, for all of its lines. The caller gives it. When the caller gives none, it is the booking date.
29. A value date is never after the business date. The ledger refuses one that is, for a reason of bookkeeping. A posting that counts from a day in the future is not built.
30. A value date is never before the core's first business date, and the ledger refuses one that is: the books have no such day. It is never before the date on which an account that the posting names was opened, and `Core.Accounts` refuses one that is.
31. CL sets no other limit on how far back a value date may lie. PE2 may set one, by the interest that has been paid.
32. A back-dated posting is appended like any other. Its booking date is the business date, its lines take the next line numbers, and no earlier posting is changed or made anew.
33. A back-dated debit is checked against the available balance as it is now, like every debit. The balance on a past value date may go below zero by it. What that means for interest is PE2's.

### Balances

34. The **balance** of an account on a value date is the credits less the debits of all its lines whose posting has a value date on or before that date. The balance with no date named is the balance on the business date, and by point 29 that is the sum over all of the account's lines.
35. The ledger answers a balance on a value date in two forms. **As the books stand**: over every line that has been recorded. **As the books stood at the close of a business date**: over the lines whose booking date is on or before that date. The first changes with each back-dated posting, as it should. The second never changes once the business date has closed, because no later posting gets a booking date that has closed (ADR 0003 point 22). The difference between the two is what back-dated postings have changed since that close. It is what PE2 needs in order to book the interest that a back-dated posting changes as a new posting, and never by remaking an old one.
36. `Core.Accounts` keeps, for each account, a **kept balance**: one figure, the balance of point 34 with no date named. It moves the figure in the transaction of every posting that names the account, under the update lock on the account (ADR 0001 point 19). The kept balance is what that lock is taken on, and what the available balance is worked out from. It is not part of the ledger. It is updated in place, and it is the only record of this ADR that is. It holds nothing that the posting lines do not say.
37. Every posting that names an account takes the update lock on that account: a credit and a reversal too, though neither is checked against the available balance. Each needs a line number and moves the kept balance. So postings to one account are made one after the other, and postings to different accounts do not wait for each other (ADR 0002 point 39). A posting that names two accounts takes its locks in ascending order of their ids (ADR 0002 point 41).
38. `Core.Ledger` answers the balance of a GL account from its posting lines: as the books stand, or as they stood at the close of a business date, by booking date. It keeps no figure that every posting to a GL account updates.
39. The ledger may keep totals for a business date that has closed: for each GL account, what its lines of that booking date add up to, written once after the close and never changed. A read that uses such totals gives what the lines give. None is built until a read is measured to need one.
40. **The comparison of the subledger with the GL** sets two figures beside each other, for each GL account that accounts stand under: the sum of the kept balances of the accounts under it, which `Core.Accounts` moved, and the balance of the GL account from its posting lines, which `Core.Ledger` wrote. They are kept by two projects in two tables, so the comparison has two paths. They are read as one picture (ADR 0002 point 40) and compared with no tolerance. An account's kept balance can also be set beside the sum of its own lines, which tells which account differs. CL6 says what is reported.
41. The new core gives an account's lines after a line number together with the account's balance, as one picture, from one statement or one `SNAPSHOT` transaction (ADR 0002 point 40).
42. The available balance is the kept balance less the holds. Holds are CL5's, and nothing here says more of them.

### The other side of a customer's money

43. Money that comes into an account from outside the bank, or leaves it, is booked against the **settlement account** of its currency: a GL account, an asset, with no accounts under it. A credit of an account from outside is a debit of the settlement account and a credit of the GL account that the account stands under, which names the account. A debit that sends money out is the same with the sides exchanged.
44. So the balance of a settlement account is what has come in through clearing less what has gone out. When a settlement window settles, the new core books nothing: there is no booking between GL accounts, and the backend port needs none. This is the new core's half of what CH5 R19 leaves open. MG1 has the other half.
45. Money that moves between two accounts of the bank is one posting: a debit of one account and a credit of the other, in one currency, with no settlement account between them.
46. The other GL accounts that a posting to an account may have on its other side, such as interest expense, tax payable and the migration transit account, come with the roadmap that books to them. Which GL accounts a use case of CL may name is CL7's.

### Refusals

47. The ledger's reasons for refusing a posting are reasons of bookkeeping. The posting has fewer than two lines. It does not balance for each currency. A line names a GL account that does not exist, or has an amount in another currency than its GL account. A line names an account against a GL account that has none under it, or names none against a GL account that has. The value date is after the business date or before the first business date. The posting reference is that of an earlier posting with other content. And for a reversal: the posting that it names does not exist, is itself a reversal, or has been reversed. This adds to ADR 0001 point 18. No reason on the list is about a customer.
48. The reasons of `Core.Accounts` are reasons of the bank's business. As far as this ADR goes, they are these: the account is not there; the amount is in another currency than the account's; the account does not hold the money; the value date is before the account was opened. CL5 adds the reasons of an account's state and of an account freeze.
49. "Try again later" is neither. It is the answer when the business date is not taking business or a lock was lost (ADR 0003 point 33, ADR 0002 point 42). Every refusal names its reason, and records nothing.

### Checks and building

50. One check is written once, for every test project of the new core, and every test that posts runs it after its own assertions (CL roadmap, principle 8). It asserts that each posting balances for each currency; that each line's amount is in the currency of its GL account; that the line numbers of each account run from 1 with no gap; that each kept balance is the sum of its account's lines; and that, for each GL account that accounts stand under, the sum of the kept balances is the balance of the GL account.
51. The script tests show that the database refuses the module login an update and a delete of a posting and of a posting line (ADR 0002 point 13).
52. CL3 builds the chart of accounts, the posting, the posting reference, the reversal of a posting that touches only GL accounts, and the balance of a GL account. CL7 builds the line number, the kept balance, a posting to an account, and a reversal through `Core.Accounts`. CL4 opens the past: points 30 to 33 and the two forms of point 35. CL6 builds the comparison of point 40. Until CL4 has landed, a value date is the business date.
53. With this ADR these were amended: ADR 0001 points 18 and 19 (the reasons of bookkeeping; that every posting to an account takes the lock, and that `Core.Accounts` keeps a balance); ADR 0003 point 22 (where the rules of a value date are); ADR 0004, Context and "What is left open" (the shape of a posting, and one currency for a GL account); the glossary's rows "Ledger", "Posting", "Posting line", "GL account", "Subledger", "Reversal", "Balance", "Value date", "Back-dated posting" and "Settlement account"; [../overview.md](../overview.md), section 4.4 (which document fixes the rows of the ledger); and the CL roadmap, section 7, rows 2, 11, 13 to 15 and 19 to 21. The specs of CL amend what they build "as built", as the CL roadmap's section 9 says.

## Consequences

What this gives:

- A posting is a fact that never changes. Whoever read one yesterday reads the same today, and a reader who holds a line number has missed nothing before it.
- The balance of an account is known in the row that the posting already locks. A check of the available balance adds up no history.
- The books check themselves. The comparison of the subledger with the GL has two paths, and the check of point 50 runs after every test that posts.
- A caller that does not know whether its posting was made asks again, under the same reference. No caller looks before it writes.
- A back-dated posting changes no record. What the books said at the close of any business date can be asked for at any later time, and the answer is the same.
- MG1 can write an adapter and change no table. The line number is a position that is one number. A reversal names what it reverses, line for line. The posting kind tells interest and tax from an ordinary movement. The posting reference is wide enough for a booking reference, and one reference makes one posting. Lines and balance come as one picture. And a booking date is the business date of recording.
- The two charts of accounts map account for account, and MG5 can compare two trial balances line by line.
- A settlement window needs nothing new of the core or of the port.

What it costs:

- The chart of accounts is as many times longer as the bank has currencies.
- Every posting to an account moves a second record, and every credit of an account waits for the account's lock. An account that takes many credits at once takes them one after the other.
- The balance of a GL account is a sum over its lines, and customer deposits has a line for every movement of every customer. The trial balance grows slower as the history grows. The totals of point 39 are the way out, and are not built yet.
- A balance on a past value date is a sum over an account's lines. PE2 asks it for many accounts at once, and needs a read that is built for that (ADR 0001 point 20).
- A posting has one value date. A posting whose lines count from different days cannot be made.
- A wrong amount is put right by two postings: a reversal, and the right posting. The account's history shows all three.
- A reversal can take an account below zero, though the bank has no overdraft. The account then holds a negative balance until someone puts it right.
- A posting reference is unique for good and among all callers, so every caller has to keep to a form of its own.
- A refusal is not remembered. A caller that needs the same answer twice has to keep it.

What is left open or is weaker than it looks:

- That a posting balances is kept by one piece of code and by the check of point 50, not by the database.
- The ledger cannot check that an account exists, or that it stands under the GL account of its line: `Core.Accounts` makes those lines, and no foreign key points that way. That nothing but `Core.Accounts` asks the ledger for a line that names an account is kept by review (ADR 0001, "What is left open").
- The comparison of point 40 proves that two figures agree, not that either is right. A posting of a wrong amount is in both.
- Point 30 and a migrated account. The new core has no books before its first business date, and an account that was opened in the legacy bank before that date is older than the books. What such an account's opening date is, and what a value date before the first business date would mean, is MG5's.
- Point 3 and products. If PE1 lets an account change its product, and products stand under different GL accounts, the account has to move from one GL account to another. That would be a posting, and an amendment of point 3.
- Point 25 and a closed account. A wrong posting that is found after its account was closed cannot be reversed. Whether a closed account can be opened again, or how such a posting is put right, is CL5's.
- Whether a repeat that arrives while the business date is not taking business is answered as point 17 says, or is told to try again later, is CL3's. Either keeps one posting for one reference.
- The list of posting kinds is in `Core.Ledger`, so a roadmap that books a new kind of thing changes the ledger's code by one value.
- Nothing settles a settlement account. Its balance is the bank's position against clearing, and in simulated clearing nobody pays it. A real clearing house would, by a booking between GL accounts, and point 44 would then be amended.
- A posting in two currencies is allowed and nothing makes one. A defect that glued two postings into one would not be found by the check that each currency balances.
- The bank does not close a year, so income and expense are never moved to equity (CL roadmap, section 6).

## Alternatives considered

- **No ADR: the rules stay in the specs of CL3, CL7 and CL4**, and a later spec cites them, as LG6's rules are cited (LG roadmap, section 7, row 2). That way suits what was observed of another system. These are directions that PE2, MG1 and MG5 build on, and what one spec decides about a reversal's value date binds what another may say about a balance. Rejected in favour of one document.
- **A balance for each currency on one GL account**, with the currency as a part of the key of a balance. The chart would be short, and a new currency would add no GL account. A GL account would then have no balance, only one for each currency; a line's currency could not be checked against its GL account; and the legacy bank's chart, which has an account for each currency, would not map account for account. Rejected.
- **Fineract's shape: a transaction on the account, and journal entries in the GL beside it.** Two records of one event, written by two parts of the code, which can differ, and of which only one shows an undoing (LG6 R33 and R34). The subledger would be a second set of books, which the glossary says it is not. Rejected.
- **A signed amount in place of a side.** One column less. A line of minus ten on the debit side and a line of ten on the credit side would then be two ways to write one thing, and ADR 0004 point 7 already says that a movement's amount is above zero. Rejected.
- **No kept balance: every balance is added up from posting lines.** Nothing could drift, because there would be one figure. The check of an available balance would add up an account's history under a lock, and the comparison of the subledger with the GL would compare the lines with themselves. Rejected.
- **A kept balance for every GL account, moved by each posting.** The trial balance would be one read of a few rows. Every posting to a customer's account would then wait for the row of customer deposits, and ADR 0003 point 22 says that postings do not wait for each other. Rejected in favour of a sum over lines, with the totals of point 39 for when it is slow.
- **A subledger with rows of its own**: `Core.Accounts` writes an entry for each line that names an account. The two paths would be apart down to each movement. Every movement would be written twice, and two histories that must agree line by line are harder to keep than two totals. Rejected in favour of the kept balance.
- **A running balance on each line**, as Fineract has. By value date it would have to be written again after every back-dated posting (LG6 R35), which an append-only table cannot do. By order of recording it would never change, and it would be a third figure to keep for a reader that can add. The channel layer adds up its own statement balance. Rejected.
- **A value date for each line.** A credit could count from a later day than its debit. A posting would then not balance on every value date, and nothing in the bank's scope needs it. Rejected.
- **A value date in the future.** Usual for a cheque that has not cleared. The balance with no date named would no longer be the sum of all lines, and the kept balance would need a second figure. Nothing in scope needs it. Not built.
- **Undoing by a mark on the posting**, as Fineract does. Ruled out before this ADR: the ledger only appends.
- **A reversal of a part, or of a reversal.** More can be put right in one step. A posting could then be half undone, and the question "does this posting count" would need a walk along a chain. Rejected: a posting counts unless one reversal names it.
- **A reversal that counts from the day it is booked.** No balance of a past value date would change, and PE2 would have nothing to work out again. The books would then say for good that the account held money which was never there, and interest would be owed on it. Rejected.
- **A reversal that is refused when the money is gone.** No balance would go below zero. The bank's books would then stay wrong because a customer spent what was booked by mistake. Rejected: the books are put right, and what the bank does about the customer is another matter.
- **Remaking postings after a back-dated posting**, as Fineract remakes an interest posting. The books would always show interest as if the history had been known. A posting would be marked and made again, and the ledger would no longer only append. Rejected.
- **A posting reference that is unique for each caller**, with the caller as a part of the key. No caller would have to mind another's form. The ledger would then keep a list of callers, and one mistake in naming the caller would make a second posting. Rejected.
- **An idempotency record beside the postings**, which would remember a refusal too. A caller would get the same answer for good. A refusal that is remembered behind the port was found to be a poor fit (CH4 R33; LG6 R30), and the posting is itself the record of what was made. Rejected.
- **No posting reference: a caller looks before it writes.** It is what Fineract leaves its callers to do. Two callers that look at once both find nothing. Rejected.
- **A booking between GL accounts at every settlement window**, from an account of what waits for clearing to the settlement account. It is closer to what a bank's books show. The port would need a new kind of booking, Fineract has none to give, and simulated clearing has nobody to settle with. Rejected for now.
- **A stored balance of each account for each day**, written at each close. A balance on a past date would be one row. A back-dated posting would make every stored day after its value date wrong, or need a second set of rows "as the books stood". The lines answer both forms of point 35. Not built; PE2 may keep what it worked interest out from.

## Amendments

- **2026-12-24, points 3 to 5** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R5 and R8). A GL account also holds a GL account number, which the operator who opens it gives and which no code reads anything from, a name, the business date on which it was opened, who opened it, and the system time. Nothing of it ever changes, its name included. Only a liability has accounts under it, and a check of the database keeps that. By one foreign key over the GL account, its currency and whether accounts stand under it, the database also keeps that a line's amount is in the currency of its GL account, and that a line names an account exactly when accounts stand under its GL account.
- **2026-12-24, point 10** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R12). The first posting kind is `movement`: an ordinary movement of money, which is whatever is neither interest nor tax. It is the only one until PE2. The database holds the word and not the list: the list is in the ledger's code.
- **2026-12-24, point 15** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R11 and R25). A posting reference is 1 to 35 characters, each a letter, a digit or a hyphen, matched exactly. A reference that an operator gives begins with `OP-`, and the operator routes refuse any other.
- **2026-12-24, points 16 to 18** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R15). The content that is compared is the kind and the lines, place by place: the GL account, the side, the money, and the account or none. The order of the lines counts. Who asks, the narrative and a line number are not content. For a reversal the content is the posting that it reverses. CL4 adds the value date. A repeat is told "already posted" in place of "posted", with the same id and the same dates, so that a caller which keeps a figure of its own can tell the two apart.
- **2026-12-24, point 20** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R1 and R16). The use case of the request that lost the key is run once more, from its start, in a fresh transaction. It then finds the posting that won, and is answered by point 16 or point 18.
- **2026-12-24, points 25 and 26** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R19). Until CL7, `Core.Ledger` answers the reversal of a posting with a line that names an account with "names an account", and writes nothing. That is no reason of bookkeeping. CL7 builds such a reversal in `Core.Accounts`, and the answer then goes.
- **2026-12-24, point 50** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R28). CL3 builds the part of the check that needs no account: the lines of a posting and their places, that each posting balances for each currency, each line against its GL account, the two dates, and each reversal against the posting it reverses. It reads the tables itself, in one `SNAPSHOT` transaction. CL7 adds the line numbers, the kept balances and the subledger.
- **2026-12-24, "What is left open"** ([CL3](../features/cl3-the-gl-and-the-posting-engine.md) R13 and R15). A repeat that arrives while the business date is not taking business is answered as point 17 says, from the posting that exists. The ledger looks up the posting reference before it looks at the state of the business date.
- **2026-12-24, point 3** ([CL2](../features/cl2-customers-and-accounts.md) R3 and R11). An account names its GL account by the GL account number. By one foreign key the database keeps that the GL account is in the account's currency and that accounts stand under it.
- **2026-12-24, point 30** ([CL2](../features/cl2-customers-and-accounts.md) R11). The date on which an account was opened is the business date of its opening. The account holds it. CL4 is the first to decide by it.
- **2026-12-24, point 36** ([CL2](../features/cl2-customers-and-accounts.md) R2 and R11). The row of an account is written once, and the database refuses to change it. What changes of an account, its kept balance among it, is kept beside that row.
- **2026-12-24, points 12 and 36** ([CL7](../features/cl7-postings-to-an-account.md) R8 and R10). The kept balance of an account and its last line number are in one row of their own for each account, the balance row, in a table of `Core.Accounts`. The opening of the account writes it, with a balance of zero and the last line number 0, and every posting that names the account updates it, in the same transaction. The next line number is the one after the last, under the lock that the posting holds.
- **2026-12-24, point 17** ([CL7](../features/cl7-postings-to-an-account.md) R13). `Core.Accounts` looks for a reason of the bank's business only when no posting holds the posting reference. A request under the reference of a posting is answered by the ledger, from that posting, whatever the account holds by then. When it names an account that is not there, its content is the content of no posting, and it is refused as a reference that is used.
- **2026-12-24, point 20** ([CL7](../features/cl7-postings-to-an-account.md) R17). Two requests at once under one reference and with one content name the same accounts: the lock on the account makes them one after the other, and the second finds the posting of the first. When they name different accounts the key lets one be written, and the use case of the other is run once more and finds that posting. The kept balance moves once.
- **2026-12-24, points 21 and 25** ([CL7](../features/cl7-postings-to-an-account.md) R5 and R16). The engine is given the line numbers of a reversal's lines by its caller, one for each line of the posting that names an account, and the answer "names an account" is gone. In CL7 a reversal has no reason of the bank's business. A kept balance may go below zero by it.
- **2026-12-24, points 26 and 27** ([CL7](../features/cl7-postings-to-an-account.md) R6 and R16). Every reversal is asked for at `Core.Accounts`, whose one use case reverses a posting whether or not it names an account. The ledger has no use case that reverses, though its engine still takes a posting of GL accounts alone from any caller. Whoever may call `Core.Accounts` may ask. In CL that is an operator, through a route.
- **2026-12-24, point 41** ([CL7](../features/cl7-postings-to-an-account.md) R19). `Core.Accounts` gives the lines of an account after a line number, 100 at most, with the kept balance, the available balance and the last line number, all as they were at one moment. The ledger reads the lines, in the same picture.
- **2026-12-24, point 46** ([CL7](../features/cl7-postings-to-an-account.md) R15). The other side of a credit or a debit is any GL account of the chart that has no subledger and is in the currency of the money. The caller names it, and the ledger refuses another. The core keeps no record that says which GL account is a settlement account.
- **2026-12-24, point 48** ([CL7](../features/cl7-postings-to-an-account.md) R14). The reasons of the bank's business as built, in the order in which they are looked for: `unknownAccount`, `sameAccount`, `wrongCurrency` and `insufficientFunds`, each with what it found. `sameAccount` is new: a transfer from an account to itself. CL4 adds a value date before the account was opened, and CL5 the reasons of a state and of an account freeze.
- **2026-12-24, point 50** ([CL7](../features/cl7-postings-to-an-account.md) R24). The part of the check that needs accounts is a check of its own beside the check of the ledger: the balance rows, the line numbers, the kept balances, and the sum of the kept balances against each GL account. Every test that posts runs both. A test that gives the engine a line for an account that it made up runs the first alone.
- **2026-12-25, point 16** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R4). The value date is content. A request that gives a value date has the content of a posting only when that posting has this value date. A request that gives none has the content of a posting only when the value date of that posting is its booking date. A posting holds no record of whether its caller gave a value date, so a request with none and a request with the booking date of the posting are one content. A request under the reference of a posting is answered before its value date is held against anything.
- **2026-12-25, points 28 to 30 and 47** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R2 and R3). A GL posting, a credit, a debit and a transfer are each given a value date or none, and a reversal none. The ledger's two reasons about a value date are `valueDateAfterBusinessDate`, with the business date, and `valueDateBeforeFirstBusinessDate`, with the first business date. They are looked for after `tooFewLines` and `unbalanced`, and before the lines are held against the chart. The engine has the first business date from taking the business date, which gives it with the business date.
- **2026-12-25, points 30 and 48** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R9). The reason of `Core.Accounts` is `valueDateBeforeOpening`, with the account number and the opening date of that account. It is looked for after `wrongCurrency` and before `insufficientFunds`. A posting to an account never gets the ledger's reason about the first business date: no account was opened before that date, so `Core.Accounts` answers first.
- **2026-12-25, point 33, as built** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R10). A back-dated debit is checked once, against the available balance as it is now, under the lock on the account. Nothing looks at what the account held on the value date.
- **2026-12-25, points 34 and 35** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R7 and R12). The ledger gives the sums of one account up to a value date, of its debit lines and of its credit lines, in the two forms, and says which business dates it answers for: one that the core has had and that has closed. `Core.Accounts` gives the balance, which is the credits less the debits, for a value date from the opening date of the account to the business date, or to the closed business date that is named. Nothing is kept for a past date: each answer is added up from the posting lines. The balance of a GL account is still read by booking date alone.
- **2026-12-25, point 50** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R16). The check of the ledger also fails for a posting whose value date is before the first business date, and the check of the subledger for a line that names an account whose opening date is after the value date of the line's posting.
- **2026-12-25, point 52** ([CL4](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) R1 and "The reads that PE2 will need"). CL4 opens the past with no schema script: a posting has had its two dates as columns since CL3. The reads over many accounts at once that PE2 will need are named in the spec, and PE2 builds them.
