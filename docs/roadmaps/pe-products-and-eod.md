---
title: "PE: Products and EOD"
status: note
language: en
created: 2026-12-25
updated: 2026-12-25
related:
  - docs/README.md
  - docs/glossary.md
  - docs/roadmaps/README.md
  - docs/overview.md
  - docs/operator-routes.md
  - docs/adr/README.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0002-database-and-schema-management.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0007-operator-routes.md
  - docs/adr/0008-postings-value-dates-and-balances.md
  - docs/consumers/mywealth.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/roadmaps/cl-core-ledger.md
  - docs/features/cl1-business-date-and-clock.md
  - docs/features/cl3-the-gl-and-the-posting-engine.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/cl7-postings-to-an-account.md
  - docs/features/cl4-back-dated-postings-and-the-balance-on-any-date.md
  - docs/features/cl5-holds-account-freezes-and-account-states.md
  - docs/features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/ch2-the-channel-store-the-backend-port-and-intake.md
  - docs/features/ch3-the-statement-feed.md
---

# PE: Products and EOD

**Not open yet.** This roadmap was written on 2026-12-25, when every item of CL had landed and the closing demo of CL had not been shown. It opens when CL has closed (section 7, row 1).

The fourth roadmap after bootstrap, and the second that builds the new core. CL built books that record what a caller asks for. PE builds what the bank does by itself: products with their rates, the accrual of interest for every business date, interest payment, the tax withheld from it, the rule that makes an account dormant, and an EOD that has steps, can be taken up again where it stopped, and catches up after an outage. At its end the new core can run a deposit book for a year with nobody asking. It is still not behind the channel layer (MG1).

In section 7, a row marked "Proposed" is a choice of this roadmap, which holds once the user has read it and PE opens. A row marked "Open" is a choice made in the spec the row names, or by the user, and the suggestion in such a row is only a suggestion.

## 1. Assessment

**Is this one piece of work?** Yes. Everything here is what the new core does at the end of a business date, and the parameters it does it by. It ends in one demonstration (section 3). It is large: seven items, one of them optional. It is the first roadmap in which the bank books with no caller, the first with work over every account at once, the first with a calculation whose result is not money, and the first with a rule that comes from outside the bank: tax law.

**Does it need a new ADR first?** Not before PE1. Two things stand before the items.

- The projects for products, interest, tax and EOD, and the direction of the references between them and `Core.Accounts`. ADR 0001 point 22 leaves them to the moment this roadmap is written, and says that they are added by amendment. Section 7, row 2, proposes them. The amendment lands with the item that creates each project, in the same change as the architecture test (ADR 0001 point 6).
- How interest is worked out, recorded and paid. PE2 builds it, MG5 loads the starting point that interest needs, and MG8 compares it with Fineract's account by account. Whether that is an ADR before the PE2 spec is section 7, row 3.

| Settled | Where |
|---|---|
| The new core is one module of several core projects, with one module schema. Only `Core.Ledger` writes a posting, a posting to an account goes through `Core.Accounts`, and the owner of a table offers reads over many accounts at once, so that a batch does not go account by account. | ADR 0001 points 16 to 21 |
| A transaction may span core projects. Work that must not run twice at once is made safe in the database by its own spec. | ADR 0001 points 21 and 26 |
| Work over many accounts is not one transaction. It works in pages, each in its own transaction, and what a page writes has a unique key, so that a run that stops and starts again does nothing twice. | ADR 0002 point 43 |
| No business rule is moved into SQL. | ADR 0002 point 23 |
| Every calendar day is a business date, and EOD runs once for each. A rule about the bank's business counts in business dates. | ADR 0003 points 3 and 15 |
| Only EOD moves the business date. On the real calendar `bank-worker` starts it when a date is due. Catch-up is that same rule. While a date is closing the core takes no business from outside EOD, and EOD's own changes are booked on the date it is closing. A run that stops leaves the date closing. | ADR 0003 points 21, 26, 27 and 31 to 36 |
| `UnroundedAmount`, its eight decimal places, and that a calculation multiplies before it divides. Rounding, half away from zero, once and as late as possible, for each account. A tax amount is worked out from money. No GL account for rounding differences. | ADR 0004 points 19 to 33 |
| A spec may name another rounding mode for one amount when a rule from outside the bank requires it. | ADR 0004 point 24 |
| A posting has a kind from a closed list in the ledger's code, says who asked for it, and carries a posting reference in a form that each kind of caller makes for itself. | ADR 0008 points 10, 11 and 15 |
| A value date is never after the business date. The ledger answers a balance on a value date as the books stand and as they stood at the close of a business date, and the difference between the two is what back-dated postings have changed. | ADR 0008 points 28 to 35 |
| A close is two transactions, a start and a finish, and EOD's steps go between them. A close that stopped after its start is ended by the next close of the same date. | CL1 R15 to R17 and R20 |
| What a dormant account takes and refuses. What a proof run is and what it reports. | CL5 R16; CL6 R9 to R15 |
| What an operator route is, how a request reaches `bank-worker`, and what makes a repeat harmless. | ADR 0007 |

| Left to | What | By |
|---|---|---|
| This roadmap | The projects for products, accrual, interest payment, tax and EOD, and the direction of the references between them and `Core.Accounts`. | ADR 0001 point 22 and "What is left open" |
| PE1 | Rates, tiers and day count. | ADR 0004, Context |
| PE1 | Which days are working days, for the activities that need to know. | ADR 0003, "What is left open" |
| PE1 | How an account gets a product, and what the accounts of CL get. Whether an account may change its product. | CL roadmap, section 7, row 18; ADR 0008, "What is left open" |
| PE2 | `UnroundedAmount` and rounding, as code. | ADR 0004 point 42 |
| PE2 | The interest formula, and how accrual is recorded. Whether accrued interest is posted to the GL before it is paid. | ADR 0004, Context and point 28 |
| PE2 | Whether an interest payment that rounds to zero is posted. What happens to accrued interest when an account closes between payments. Interest the bank charges. | ADR 0004, "What is left open" |
| PE2 | What interest does about a back-dated posting, a limit on how far back a value date may lie, and what a balance below zero on a past date means for interest. | ADR 0008 points 31, 33 and 35; CL4 R10 |
| PE2 | The two reads of the ledger over many accounts at once, with the index that each needs: the sums of many accounts up to one value date, and the back-dated lines of a business date. | CL4, "The reads that PE2 will need"; ADR 0001, amendment of 2026-12-25 |
| PE2, PE4 | The posting kinds of interest and of tax. A posting to an account of another kind than a movement, made in its caller's own transaction and for many accounts at once. | CL3 R12; CL7, Summary |
| PE2 | Interest on a dormant account, and what a hold or an account freeze means for interest. | CL5, Summary |
| PE3 | The steps of EOD, a run that is taken up again partway, what keeps two runs from working at once, and what a read may rely on while a date is closing. | ADR 0003 points 36 and 38, and "What is left open"; CL1 R17 |
| PE3 | The interval of the look for a date that is due. Closing many business dates by one request. | ADR 0003, "What is left open"; CL1, "What these rules do not see" |
| PE3 | Whether EOD proves the books as a step, and whether a close stops on a difference. | CL roadmap, section 7, row 25; CL6 R15 |
| PE4 | The rules of RWT, and its rounding mode. A customer's tax data. The first rule that decides by the customer kind. | ADR 0004 point 30 and "What is left open"; CL2, "What these rules do not see" |
| PE | Whether a product whose accounts a first consumer uses pays interest net of tax in one entry, in two entries, or not at all. | [README.md](README.md), section 7, question 5; [../consumers/mywealth.md](../consumers/mywealth.md), section 8 |
| PE5 | The rule that makes an account dormant by itself, what makes it open again, and what becomes of money that nobody claims. | CL5 R16 and "What these rules do not see" |
| PE | How much memory a run of the tests needs at its peak, measured once the tests of PE exist. | ADR 0002, Consequences |

**What CL taught, and what LG saw.** The map of roadmaps listed PE's items before the ledger was built. CL changed what several of them have to say, and two things that LG saw of Fineract weigh more now that the new core pays interest too.

| Learned | Where | What it changes |
|---|---|---|
| A close is two transactions with nothing between them, and EOD, with its tick, is code of `Core.Ledger`. | CL1 R17 and R20 | The steps of PE are code of projects that stand on the ledger, and the ledger references none of them. So what runs the steps cannot stay in `Core.Ledger`: it moves to a project at the top, and the ledger keeps the start and the finish (section 7, row 2). |
| Taking the business date answers "not taking business" while a date is closing, and the posting engine then refuses. | CL1 R12 and R13; ADR 0001 point 18 | EOD's own postings are booked on the date it is closing (ADR 0003 point 34), so the ledger needs a way that gives that date to EOD and to nobody else (section 7, row 13). |
| One close request closes one business date, and each waits for a tick of EOD. | CL1 R19 and R20 | A year by hand is some hundreds of requests. PE3 gives a local run in fast-forward a request for many dates (section 7, row 16). |
| A balance on a value date is added up from an account's lines each time, and no index serves that sum over many accounts. | CL4 R7, "What was found while this spec was written" and "What these rules do not see" | PE2 builds the reads that CL4 named, with their indexes, and may keep what it worked interest out from. |
| A figure that is kept beside the lines, the kept balance, has a second path to it, and a check that every test runs. | CL7 R8 to R10 and R24; CL6 R7 | An account's accrued interest is such a figure too. It is kept, and it is proved against the accruals that made it (principle 7). |
| An account names its GL account and holds no product. Its row is written once. | CL2 R11 and R12 | PE1 says how an account gets a product without a row that changes (section 7, row 7). |
| Nothing of a customer ever changes, its name included. | CL2 R5 | A customer's tax data does change: a rate is chosen again, an exemption ends. It is the first record of a customer that does, and it is kept beside the customer, as an account's state is kept beside the account (section 7, row 26). |
| An account posting is one module transaction of one request, and its kind is always `movement`. | CL7 R11 and R13 | EOD pays interest to many accounts in one page, with kinds of its own. `Core.Accounts` gets a way in for that, with its own answer to what a state, a hold and an account freeze do to it (section 7, row 21). |
| A dormant account is one that an operator called dormant. No posting changes a state. | CL5 R16 | PE5's rule is one more caller of the change of state that exists. It needs a read that says when a customer last used an account (section 7, row 29). |
| Nothing proves the books unless an operator asks. | CL6 R10 and R15 | EOD is the natural one to ask, once for each business date (section 7, row 15). |
| The local bank's chart is made by hand, by eight requests. | CL3 R29 | PE adds GL accounts, products and tax data to what a local bank needs before it can run. The guides say what the requests are, and the closing demo starts with them. |
| A test that closes a business date asks for a fresh database, and a full run was past three minutes before CL7. The template database brought it back. | CL roadmap, section 7, row 26; CL1 R30 | PE's tests close many dates, and some close a year of them. What that costs is measured with the first item that has steps (section 7, row 31). |
| Fineract works out an account's interest when the account is written to, not at the end of a day, so its figure of interest earned and not yet posted is as at a different date for each account. | LG5 R13 | The new core accrues for every account at every close. Accrued interest is then one figure as at one business date, which a migration reconciliation and a parallel run can compare. |
| Fineract remakes an interest posting when history changes before it, rounds interest and tax half to even, and works out interest on a balance from which the tax withheld was never taken off. | LG6 R15, R16, R18 and R35 | The new core differs in each, on purpose (ADR 0004 point 23; ADR 0008 point 35). Each difference is one that MG8 writes down as allowed, and PE says exactly what the new core does so that MG8 can. |

**Are the prerequisites in place?** All but one.

- Every item of CL has landed. What is left of CL is its closing demo. PE does not open, and no spec of PE is accepted, before CL has closed (section 7, row 1).
- The eight ADRs are `accepted`. What PE finds wrong or unfinished in one is added under its "Amendments" (principle 15).
- `Core.Ledger` and `Core.Accounts` have what PE builds on: the business date and its close, the posting engine, accounts with their balance rows, the balance on any value date in both forms, account states, and the proof run.
- `Platform` carries one transaction over two core projects and runs a use case again when it lost a lock. `Testing` gives a test a first business date, ledger currencies, customers and accounts, and moves the business date of a fresh database on.
- A machine that builds and tests PE needs the .NET SDK and Docker. It needs no Fineract and no legacy bank, for any test or for the closing demo.

## 2. Starting point

- The new core is two projects, `Core.Ledger` and `Core.Accounts`. Products, accrual, interest payment, tax and EOD's steps have no project (ADR 0001 point 22).
- EOD runs in `bank-worker` and is code of `Core.Ledger`. A close has no step between its start and its finish. One close request closes one business date. The interval of the look is `Core:Eod:Interval`, 10 seconds by default.
- An account names its currency and the GL account it stands under, and has no product. Nothing in the core says whether it is a current or a savings account.
- No account earns interest. The ledger has one posting kind, `movement`.
- `Primitives` has `Currency`, `Money`, `BusinessDate` and `BankTimeZone`. `UnroundedAmount` and rounding do not exist, and nothing rounds.
- A customer has a customer number, a customer kind and a name. Nothing of it changes, and it holds no tax data.
- An account is dormant when an operator has said so. The core does not count the days since a customer last used an account.
- A proof run is made when an operator asks, and no close waits for one.
- The chart of a local bank has, for each of NZD and USD, a settlement account, customer deposits and capital (CL3 R29). It has no GL account for interest expense, for interest that is owed, or for tax that was withheld.
- The schema has nineteen scripts. The last seven, `0013` to `0019`, are the new core's.
- The only backend is Fineract. Nothing of `Channels` or `Payments` knows that a new core is being built. The outward contract already has the entry kinds `interest` and `tax` (CH3 R5), and the backend port carries a movement's kind (CH2 R20). Nothing of the new core fills them before MG1.
- The legacy bank has four products: two savings products, at 3.65% a year in NZD and 1.825% in USD, which pay interest monthly and withhold tax at 17.5% for every customer, and two corporate products, which pay none (LG2 R6 to R8). Its accounting is cash based: interest earned and not yet posted is not in its GL (LG2 R9).
- The glossary has the terms of interest and tax: "Accrual", "Interest payment", "Day count", "RWT", "DCS", and "Product" and "Dormant account". They were fixed before the design that fills them in, and the specs of PE sharpen them.

## 3. Goal

At the end the new core runs a deposit book by itself. An account runs under a product. Each close of a business date accrues that day's interest for every account, pays the interest that is due, withholds tax at each customer's rate, and makes dormant the accounts that the rule names. EOD is a run of named steps that can stop anywhere and go on, and after an outage it runs once for each business date that was missed, in order. A year of it agrees with a hand calculation to the last minor unit. Nothing above the new core has changed.

**The closing demo.** On a machine with the .NET SDK and Docker, with no Fineract running. The bank is started locally on an empty database, with no backend, in fast-forward unless a step says otherwise. Every step is taken by an operator, through operator routes, by hand (section 7, row 6).

1. **Reference data.** The first business date is set, on a date chosen so that the year of step 8 holds a 29 February. The chart gets the GL accounts that interest and tax are booked to, in NZD and in USD. The products are made: the four of the legacy bank, by its codes and its rates, and one with tiers. A product whose GL accounts are not all of its own currency is refused.
2. **Customers, tax data and accounts.** A person with an IRD number and a rate of RWT. A person who gave no IRD number. An organisation that is exempt from RWT. An organisation on a corporate product. Each is given accounts under products, in NZD and in USD. An account is opened under a product and cannot be opened without one. A rate that RWT does not have is refused.
3. **One business date.** Money is paid into the accounts, and the business date is closed. The run of EOD is read: its steps in order, when each began and ended, and how many accounts each worked on. Each account's accrual of the day is read as an unrounded amount, and is the figure of the hand calculation. No balance has moved.
4. **The first interest payment.** Dates are closed until interest is due. Each account on a product that pays interest gets a posting of the kind interest, of its accrued interest, rounded, and its accrued interest starts again from zero. Each customer's tax is withheld at that customer's rate: the person with a rate at that rate, the person with no IRD number at the rate for one who gave none, the exempt organisation not at all. The accounts on the corporate products get nothing. The amounts are those of the hand calculation.
5. **A rate that changes, and a tier.** A product's rate is changed from a business date that has not come. The accruals before that date are at the old rate and those from it on at the new one. A change dated in the past is refused. A balance crosses the edge of a tier, and the accruals of the days after it are those of the hand calculation.
6. **A back-dated posting.** An account is credited with a value date before an interest payment that has been made. No posting is changed and none is made anew. The interest that the account would have earned is added to its accrued interest at the next close, and paid with the next interest payment. A back-dated debit, and a reversal of an old posting, each lower the accrued interest in the same way.
7. **An account that closes.** An account with accrued interest is paid its interest off the cycle, with its tax, emptied and closed. It accrues nothing afterwards, and its history is still read.
8. **A year.** One request closes the business dates of a whole year. For the accounts of steps 2 to 7, every interest payment and every tax amount of the year is the figure of the hand calculation. For one calendar month and for the year, what the bank would report to Inland Revenue is read: for each customer the interest paid and the tax withheld. Its totals are what the GL holds as tax withheld.
9. **A run that stops.** `bank-worker` is stopped while EOD is partway through a business date. The date stays closing and the core takes no business. `bank-worker` is started again, EOD goes on from where it stopped, and the date closes. No account has two accruals for the day, and none has none.
10. **Catch-up.** A local bank on the real calendar takes business for a day. `bank-worker` is stopped across at least two midnights and started again. EOD runs once for each business date that is due, in order: each has its own accruals, and none is merged with another or skipped. While it runs, a change to the core is answered "try again later". By hand this step takes real nights, because on the real calendar nothing but the calendar makes a date due (ADR 0003 point 26). The tests show the same with a clock that they control.
11. **Dormancy.** An account that no customer has used for the period its product sets is made dormant by EOD, on the business date the rule names. It then does what CL5 says of a dormant account. Interest that the bank paid into it did not count as use.
12. **The books.** After the year a proof run says that the books agree: the trial balance balances for each currency, and the subledger agrees with the GL. For each account, the accrued interest that is kept is the sum of its accruals since its last interest payment. Every proof that EOD made as a step during the year is read, and each agreed.
13. **Random business.** One test runs some hundreds of business dates over many accounts from a seed: postings, reversals, back-dated postings, rate changes, accounts that open and close, a run of EOD that is stopped and taken up again. After it the books agree, and every interest payment and every tax amount is the one that the test worked out by a calculation of its own, which shares no code with the bank's.
14. **The rest of the bank.** Every test passes in CI, and none needed a Fineract. The architecture test holds the references of ADR 0001 point 5, as amended, with the new core projects in use. Nothing under `docs/contracts/` changed, and the contract tests of CH pass as they did.

If PE7 is built, a fifteenth step reads the DCS single customer view for the customers of step 2 (section 7, row 30). PE does not wait for it.

What steps 9 and 10 cannot show by hand, the tests show: a stop at every place where a step can stop, and that two runs of EOD at once do the work of one.

## 4. Principles

1. **EOD is one more caller of the books.** It posts through the posting engine and through `Core.Accounts`, like every caller. It writes no posting, no posting line and no balance row by a path of its own (CL roadmap, principles 2 and 3). What it books has the business date that it is closing as its booking date, and says that EOD asked for it (ADR 0003 point 34; ADR 0008 point 11).
2. **Every step can stop anywhere and be run again.** A step works in pages, each in its own transaction, and what a page writes has a unique key (ADR 0002 point 43). A run that stops loses nothing and does nothing twice. Every item that adds a step has the tests that stop it at each place and run it again.
3. **Catch-up is the normal run.** No step knows whether it is late, and none reads the system time to decide anything. A step is given a business date and works from the books and from the records of the dates before it. Nothing ever covers two business dates in one run (ADR 0003 point 32).
4. **Nothing is made anew.** An accrual, an interest payment and a tax amount are recorded once. When history changes under one of them, the difference is a new record or a new posting, on the business date on which the change was booked (ADR 0008 point 35). No step remakes what an earlier run made.
5. **Round once, as late as possible, for each account.** A day's interest and an account's accrued interest are unrounded amounts. Interest becomes money at an interest payment and nowhere before. Tax is worked out from that money. No difference reaches the ledger, and the bank has no GL account for one (ADR 0004 points 26 to 33).
6. **A figure of the bank can be worked out by hand.** A spec writes each formula in the order in which it is computed, and gives examples that were worked by hand from the formula, never taken from the code. The tests hold the code to those examples. The closing demo compares with a hand calculation, so every rule has to be simple enough to repeat on a spreadsheet (ADR 0004, Context).
7. **A figure that is kept has a second path.** An account's accrued interest is kept as one figure, and is proved against the accruals that made it. What the GL holds as tax withheld is proved against the tax amounts of the interest payments. Each was written by different code in different tables (CL roadmap, principle 9).
8. **A parameter has a date, and its past does not change.** A rate, a tier and a customer's tax data each hold from a business date. A change is a new record with a date that has not passed, and the record before it stays. So the interest of any past day can be worked out again from what the core holds, and gives what it gave.
9. **The kernel is generic, and New Zealand is at the edge.** A day count and a tax rule can each be replaced, as the account number rule can (CL2 R9), and the tests have a second of each to show that nothing but the rule knows it. No rate of RWT and no rule of Inland Revenue is in the code that accrues or pays interest ([../overview.md](../overview.md), section 4.2).
10. **Work over many accounts asks the owner, in pages.** A step asks the project that owns a table for a read over many accounts at once, and that project builds the read and its index (ADR 0001 point 20). No step reads another project's tables, and none goes through the accounts one read at a time.
11. **The core takes no business while a date closes, so a close is short.** The length of EOD is time in which the bank answers "try again later" (ADR 0003, Consequences). An item that adds a step says what the step costs for the accounts of the closing demo, and the cost is measured (section 7, row 31).
12. **Every test that posts asserts the invariants.** The checks of CL run after every test of PE that posts: each posting balances for each currency, the trial balance balances, and the subledger agrees with the GL (CL roadmap, principle 8). PE adds the checks of principle 7 to them.
13. **An operator route is one more caller.** The demo is driven through operator routes, and each can do only what the rules allow any caller (ADR 0007 point 3). No route starts EOD on a date that is not due, makes an accrual by hand, or names the amount of an interest payment or of a tax.
14. **Nothing is built before it is needed.** No fee, no overdraft, no interest that the bank charges, no term deposit, no calendar of working days, no outbox. A parameter of a product arrives with the item that reads it.
15. **A spec cites and does not repeat, and a mistake found in an ADR is put right by an amendment**, in the same change as the spec that found it.
16. **Nothing above the new core changes.** PE changes no route, no wire shape and no table of `Channels` or `Payments`, and the outward contract gets no version. Interest and tax reach a statement entry only when MG1 puts the new core behind the backend port.

## 5. Items

PE1 to PE5 keep the numbers and the subjects that the ADRs and the specs of CL name them by. Two are new, each cut from one of those (section 7, row 4): PE6 from PE2, and PE7 from PE5. The order is in section 8.

### PE1 Products

- The first core project of this roadmap, with its test project, the amendment of ADR 0001 that adds it, and the architecture test (section 7, row 2).
- A product: what names it, its currency, the GL account that its accounts stand under, and whether it pays interest. It is reference data, which an operator adds through operator routes, as the chart is added (CL3 R8). A product is never deleted, and its currency and its GL account never change.
- Rates: an annual rate that holds from a business date, and tiers by balance. Whether a tier's rate applies to the whole balance or to the part of it inside the tier. A change is a new record, never an update, and which dates it may name (section 7, row 8).
- Day count: the convention that turns an annual rate into a day's rate. It is replaceable, with one convention first (section 7, row 9).
- How an account gets a product: at its opening, and for good. What the request to open an account then names, and what the accounts of CL get (section 7, row 7).
- The local bank's products (section 7, row 11).
- The reads that later items need: a product with the rate and the tiers that held on a business date, and the products of many accounts at once (principle 10).
- No calendar of working days (section 7, row 10).
- No interest. After this item an account runs under a product and earns nothing.

### PE3 The EOD batch: steps, a run that is taken up again, catch-up

- What a step is: a named piece of the work of one close, which is given the business date and can be run again (principle 2). The list of the steps and their order is code of one project at the top of the new core (section 7, row 2). The ledger keeps the start and the finish of a close, and what runs EOD in `bank-worker` moves out of `Core.Ledger`.
- The record of a run: for each business date and each step, when it began, when it ended and what it counted. It is written once for each event and read by an operator (section 7, row 12).
- A run that is taken up again: the date stays closing, the next tick goes on at the first step that has not ended, and a step that has ended is not begun again (ADR 0003 point 36).
- How a step books on a date that is closing (section 7, row 13).
- What keeps two runs of EOD from working at once (ADR 0001 point 26; section 7, row 14).
- A step that fails: what is logged, what the hosts report, and that nothing skips it. The core takes no business until the run has gone on.
- The first step: proving the books, and what a difference does to the close (section 7, row 15).
- Closing many business dates by one request, in fast-forward, and the interval of the look (section 7, row 16).
- What a read may rely on while a date is closing (section 7, row 17).
- Catch-up with steps, on the real calendar: one run for each date that is due, in order, shown by tests with a clock that they control.
- What `Testing` gives a test that closes a business date, now that a close has steps.
- No interest. After this item EOD has a frame and one step.

### PE2 Accrual and interest payment

- `UnroundedAmount` and rounding in `Primitives`, their mapping to columns in `Platform`, and the checks that keep rounding there (ADR 0004 points 19 to 25, 40 and 42).
- The second core project of this roadmap, for interest (section 7, row 2).
- A day's interest for one account, as domain code: the balance that earns it, the rate and the tier that held on that date, and the day count, in the order in which they are computed (section 7, row 18).
- The step that accrues: for each account under a product that pays interest, one accrual for the business date, kept so by a key, and the account's accrued interest moved by it. The ledger's read of the sums of many accounts up to one value date, with its index (CL4, "The reads that PE2 will need").
- Whether accrued interest is posted to the GL before it is paid, and the GL accounts that interest is booked to (section 7, row 19).
- The interest payment: when it is due, the dates it carries, and the posting of the kind interest, made through `Core.Accounts`, for many accounts in a page. The accrued interest starts again from zero, and the rounding difference is dropped (section 7, rows 20 and 21).
- Interest that rounds to zero, a day on which the balance is below zero, an account that is opened or closed between two payments, and an interest payment off the cycle (section 7, row 22).
- The reads of an operator: an account's accrued interest and its accruals, and its interest payments.
- The check for every later test: an account's accrued interest is the sum of its accruals since its last interest payment, and each interest payment is the accrued interest of its moment, rounded (principle 7).
- No tax. After this item interest is paid in full, and a back-dated posting changes no interest: that is PE6.

### PE6 Interest after a back-dated posting

- A posting that is booked on a business date with an earlier value date, and a reversal of an old posting, change the balance of days whose interest has been accrued, and perhaps paid.
- The step that puts it right: from the ledger's read of the back-dated lines of the business date (CL4, "The reads that PE2 will need"), it works out for each account and each past day the interest by the balance as it is now less the interest by the balance as it was, at the rate and the tier of that day. The difference is recorded once, for the business date that is closing, and moves the account's accrued interest. No accrual and no interest payment of the past changes (principle 4).
- A difference that falls before an interest payment already made is paid, or taken, with the next one.
- Accrued interest below zero, and what an interest payment then does (section 7, row 23).
- How far back a value date may lie once interest has been paid (section 7, row 24).
- What is proved: after the step, an account has accrued and been paid what it would have if the posting had been made on its value date, to within what the rounding of each interest payment allows. The spec says how much that is.

### PE4 RWT, and what is reported to Inland Revenue

- A customer's tax data: what it holds for a person and for an organisation, from which business date it holds, and how a change is recorded (section 7, row 26).
- The tax rule, which is replaceable, with New Zealand's RWT first: which rate a customer's interest is taxed at, and when none is withheld (section 7, row 25).
- The tax of one interest payment: worked out from the money of that payment, rounded once, by the mode that the rule names (ADR 0004 points 24 and 30). A posting of the kind tax, made in the transaction of the interest payment it belongs to. What the customer keeps is the interest less the tax, by subtraction.
- The GL account that holds tax withheld, for each currency, and tax on interest in USD (section 7, row 28).
- Whether interest and its tax are one entry on the account or two, and what the corporate products do: question 5 of the map (section 7, row 27).
- What the bank would report to Inland Revenue: for a calendar month, each customer's interest and tax with the tax data they were worked out by, and its totals. It is a read, through an operator route. Its totals are proved against what the GL holds as tax withheld (principle 7).
- Tax data that was wrong when an interest payment was made: nothing is made anew, and the spec says what an operator can do.
- After this item an interest payment has its tax, and step 8 of the closing demo can be shown.

### PE5 Dormancy, and other end-of-day rules

- The rule: an account that no customer has used for the period its product sets becomes dormant. The period is a parameter of the product, counted in business dates (ADR 0003 point 3), and a product may set none.
- What counts as use by a customer, and the read that says when an account was last used (section 7, row 29).
- The step: for each account that the rule names, the change of state that CL5 built, asked for by EOD. It changes no balance.
- What makes a dormant account open again without an operator, if anything does.
- Money that nobody claims (section 6).
- Any other end-of-day rule that the earlier items of PE turned up and left. None is known when this roadmap is written.

### PE7 The DCS single customer view (optional)

- For each customer, the deposits that the Depositor Compensation Scheme would protect, added up, and the part of them within the scheme's limit (section 7, row 30).
- One picture of the books (ADR 0002 point 40), read through an operator route.
- A New Zealand edge feature, kept out of the kernel (principle 9).
- PE does not wait for it. It may come at any time after PE2, or never.

## 6. Not doing

| Left out | Where it goes |
|---|---|
| Fees and charges, an overdraft, a minimum balance, interest that the bank charges | Not planned. The bank is deposit side only, and the legacy bank's products have none of them (LG2 R8). An account that is below zero by a reversal earns nothing and is charged nothing (section 7, row 22). |
| Term deposits and notice accounts | Not planned. Every product of PE is a current or a savings account. |
| An account that changes its product | Not planned. It would move the account from one GL account to another, which ADR 0008 point 3 does not allow. A customer who wants another product opens another account. |
| A rate for one account that is not its product's | Not planned. |
| A rate or a tier that changes with effect in the past | Never (principle 8). What a wrong rate paid is put right by an operator, as money. |
| A calendar of working days | The first activity that needs one (ADR 0003 point 15). Interest is earned on every calendar day, so nothing in PE does (section 7, row 10). |
| The file that Inland Revenue takes, and sending it | Not planned. PE4 builds the figures, as a read. |
| Paying the tax withheld over to Inland Revenue | Not built. It is a posting between two GL accounts, which an operator can make since CL3. |
| Non-resident withholding tax, the approved issuer levy, tax on a joint account, a tax certificate for a customer | Not planned. Every customer is treated as resident in New Zealand, and an account has one customer. |
| An amount in NZD for tax withheld in USD | Not planned. Nothing converts (ADR 0004 point 5). |
| Handing unclaimed money over to Inland Revenue | Not planned. A dormant account stays dormant, and its money stays in it. |
| The new-core adapter, and interest and tax as statement entries | MG1, which gives the posting kinds of PE to the backend port as the kinds of CH2 R20. |
| Accrued interest in a migration: the starting point that interest needs, and its level of the migration reconciliation | MG4 and MG5. PE2 gives the figure and the way to load it is theirs. |
| The comparison of the new core's interest and tax with Fineract's, and the list of allowed differences | MG8. PE says what the new core does (section 1, "What CL taught"). |
| Closing the books of a month or a year, and moving income and expense to equity | Not planned (CL roadmap, section 6). Interest expense only grows. |
| Internal events and the outbox | The first item that needs one (ADR 0001 point 41). None in PE is expected to: every step calls downward. |
| The EOD start time on the VPS | CO1 (ADR 0003, "What is left open"). |
| A settlement window at a time of day | The first item that puts a backend on the real calendar behind the bank (CH5 R20). |
| A change to the outward contract, to `Channels`, to `Payments` or to the backend port | None (principle 16). |
| A change under `legacy/` | None. |
| An operator console | A later candidate ([../overview.md](../overview.md), section 7). |

## 7. Decisions and questions

| # | Topic | State |
|---|---|---|
| 1 | **When PE opens.** The map says that a roadmap file is written when its roadmap opens, after the one before it has closed, because its items depend on what the earlier work taught. This file was written one step sooner, as CL's was: every item of CL had landed, so what CL taught was known, and only CL's closing demo was left. PE does not open, and no spec of PE is accepted, before CL has closed. Opening is a change of its own to [../README.md](../README.md), "Current work", and to [README.md](README.md). | Proposed 2026-12-25. |
| 2 | **The projects, and the direction of their references** (ADR 0001 point 22). Three new core projects. `Core.Products`, below accounts: products, rates, tiers and the day count. It references `Core.Ledger`, for the GL accounts that a product names, and `Core.Accounts` references it, because an account names its product (row 7). `Core.Interest`, above accounts: accrual, interest payment, what a back-dated posting changes, and the tax withheld, with a customer's tax data. It references `Core.Accounts`, `Core.Products` and `Core.Ledger`. `Core.Eod`, at the top: the steps, their order, the record of a run, and what runs EOD in `bank-worker`. It references every other core project, and nothing but the hosts references it. `Core.Ledger` keeps the business date and the start and the finish of a close. Each project owns its tables in `core`. Tax is not a project of its own: it is worked out from an interest payment in that payment's transaction, and is kept apart inside `Core.Interest` by namespace and by the tax rule's interface. If it grows a wall of its own it is split by amendment. The rule of dormancy is `Core.Accounts`', which owns the states and can read a product's period. The other way for products is above accounts: `Core.Products` would keep which account has which product and open accounts through `Core.Accounts`, which would not change at all; an account could then exist with no product, and nothing in `Core.Accounts` could say otherwise. | Proposed 2026-12-25. ADR 0001 is amended by the item that creates each project: PE1, PE3 and PE2. |
| 3 | **An ADR on interest.** Several things are left to PE2 by name and are relied on by more than this roadmap: which balance earns a day's interest, whether accrued interest is in the GL, when interest is paid and with which dates, what a back-dated posting does to interest, and how tax follows an interest payment. MG5 loads the accrued interest of every migrated account by them, MG8 compares every account with Fineract by them, and ADR 0004 and ADR 0008 each leave a part of them open. Suggestion: one ADR, 0009, on accrual, interest payment and withholding tax, written while PE1 and PE3 are built and accepted before the PE2 spec. It would settle rows 18 to 20, 22 and 23 as directions, and the specs would fix the tables and the formulas. The other way is the specs of PE2, PE6 and PE4 alone, with amendments of ADR 0004 and ADR 0008, and later specs cite them. The steps of EOD need no ADR either way: ADR 0003 is their home, and PE3 amends it. | Open. The user decides, before the PE2 spec is written. |
| 4 | **The items.** PE1 to PE5 are the items of the map, with the numbers the ADRs name them by. Two are cut out. PE6, interest after a back-dated posting, is cut from PE2: it is the hardest rule of this roadmap, it stands on a different read of the ledger, and accrual and interest payment can be built, shown and proved without it. PE7, the DCS single customer view, is cut from PE5: it is optional, it is a read and not an end-of-day rule, and an item of which half may never be built has no state that the table of section 8 could show. Where a document written before this roadmap leaves what interest does about a back-dated posting to PE2, it is PE6's. | Proposed 2026-12-25. |
| 5 | **The order: the frame of EOD before interest.** PE1, PE3, PE2, PE6, PE4, PE5, PE7. Accrual is a step, and a step needs something that runs it between the start and the finish of a close, records it and takes it up again. Built the other way round, PE2 would need a hook of its own in the close, which PE3 would then take out. PE3 is not built on guesses: a step pages for itself (principle 2), so the frame needs only the list, the record and the going on, and it has a first step that exists already, the proof run. | Proposed 2026-12-25. |
| 6 | **How the closing demo is driven, and the hand calculation.** By operator routes under `/operator/core/`, by hand, as CL's was (CL roadmap, section 7, row 5). Each item adds the routes that its use cases need for the demo and for an operator, and adds them to [../operator-routes.md](../operator-routes.md). The hand calculation is written down before the code: each of the specs of PE2, PE6 and PE4 holds worked examples, in the manner of LG4's "The interest of one account, by hand", and the tests hold the code to them. The year of step 8 is a table of this kind for the accounts of the demo, kept with the guide that says how the demo is run. | Proposed 2026-12-25. Each spec lists its routes and its examples. |
| 7 | **How an account gets a product, and what the accounts of CL get.** Suggestion: an account is opened under a product and names it for good. The request to open an account names the product in place of the GL account and the currency, which the product gives (CL2 R12). The row of an account is still written once. An account that was opened before PE1 has no product: it earns nothing, and no rule of a product applies to it. Such accounts exist only in a local database, which can be reset (ADR 0002 point 37). After PE1 no account is opened without a product. The other way is a product that a schema script gives every account that is there, which would make a script carry reference data that the bank chose and not the code (ADR 0002 point 17). | Open. The PE1 spec decides. |
| 8 | **Rates and tiers, and when a change holds.** Suggestion: a rate is an annual rate as a decimal with a fixed number of places, which holds from a business date until the next record. A product has one rate, or tiers by balance, each with a rate. Whether a tier's rate applies to the whole balance or only to the part of the balance inside the tier is the spec's: the first is simpler to work out by hand, and the second is what makes a tier worth having. A change names a business date after the current one, so no accrual that has been made was made by a rate that later changed (principle 8). A rate of zero is a rate: the corporate products have it. | Open. The PE1 spec decides. |
| 9 | **Day count, and a year of 366 days.** Suggestion: actual/365 first, as the legacy bank has (LG2 R8): a day's interest is the balance times the annual rate, divided by 365, for every calendar day, 29 February included, so a leap year pays 366 days. The convention is domain code behind one interface, chosen by the product, and the tests have a second one (principle 9). The closing demo's year holds a 29 February so that the choice is seen. What Fineract does with such a year is MG8's (LG4, "What these rules do not see"). | Open. The PE1 spec decides. |
| 10 | **A calendar of working days.** ADR 0003 leaves it to PE1 and CH5, and CH5 built none (glossary, "Working day"). Suggestion: PE builds none either. Interest is earned on every calendar day, an interest payment is due on a day of the calendar whatever the day of the week, and EOD runs for every date. The first activity that does not happen on some days builds the calendar, with New Zealand's national and regional holidays. | Open. The PE1 spec decides. |
| 11 | **The local bank's products and its chart.** Suggestion: the four products of the legacy bank, with its codes, its currencies and its rates (LG2 R7), so that the two banks map product for product and a figure can be checked in the head: 3.65% a year is 0.01% a day. One product more, with tiers, for the closing demo. The GL accounts that PE books to have the numbers of the legacy bank's chart where it has them: `5010-<CUR>` for interest expense and `2030-<CUR>` for tax withheld (LG2 R3). Each arrives with the item that books to it, by a request of an operator, and no schema script inserts one (CL3 R29). | Open. The PE1 spec decides the products, and the specs of PE2 and PE4 the GL accounts. |
| 12 | **What a step is, and a run that is taken up again.** Suggestion: a step has a name and a place in a list that is code, and is given a business date. It answers that it is done, and may be asked again after it has: a second run finds its work done by the keys of what it wrote. The record of a run is rows that are written once: a step of a business date began, and it ended, with what it counted. EOD goes on at the first step of the list that has no row saying that it ended. A step that is added to the list by a later deployment runs from the next business date that closes, and never for one that has closed. A step that throws is logged at level `Error`, the tick ends, and the next tick tries it again. | Open. The PE3 spec decides. |
| 13 | **How EOD books on a date that is closing.** While a date is closing, taking the business date answers "not taking business" (CL1 R12 and R13), and it must go on doing so for every caller but one. Suggestion: the ledger has a second way of taking the business date, for EOD alone, which is given the date that the step is working on and answers taken only while that date is closing. It takes the business date lock in shared mode like the first, so a finish still waits for a step's transaction in flight. Nothing outside `Core.Eod` and the steps it calls may use it. The architecture test cannot see that rule, so review keeps it, as it keeps ADR 0001 point 19. | Open. The PE3 spec decides. |
| 14 | **Two runs of EOD at once.** Each host is one instance, and nothing may rely on that (ADR 0001 point 26). A step's keys make a second run harmless, but two runs would work through the same pages and one would lose every write. Suggestion: an application lock of the run's own, held for the length of one step's page and named by the business date, so that a second run waits or leaves. It is not the business date lock, which is never held for the length of EOD (ADR 0003 point 22). | Open. The PE3 spec decides. |
| 15 | **Proving the books as a step, and a close that finds a difference.** CL6 left both to PE3. Suggestion: the proof run is the last step before the finish, so every business date that closes has one, made over the books as that date leaves them. A difference does what CL6 says and no more: an entry of level `Error`, the counter, and `core:books` degraded. The close goes on. A difference is a defect of the core, the bank has no route that mends one, and a close that stopped on it would leave the core taking no business until someone changed rows by hand. The other way stops the close and gives an operator a route that lets it go on, which is closer to what a bank does and is more to build. | Open. The PE3 spec decides. |
| 16 | **Many business dates by one request, and the interval.** One close request closes one date (CL1 R19), and a year by hand is 365 of them, each waiting for a tick. Suggestion: in fast-forward a close request may name a business date after the current one, and EOD closes every date up to it, one run for each, in one tick. On the real calendar such a request is refused, as a request for a date that is not due is (CL1 R21). The interval of the look stays `Core:Eod:Interval` with its default, unless what PE3 measures says otherwise (ADR 0003, "What is left open"). | Open. The PE3 spec decides. |
| 17 | **What a read may rely on while a date is closing.** A read is answered whatever the state of the business date (ADR 0003 point 34), and may see some of EOD's postings and not others. Suggestion: three things hold. A read that names the close of an earlier business date is not touched by a run. A read of one account is one picture, in which an interest payment and its tax are both there or both not, because they are one transaction. And a read as the books stand says under which business date and which state it was made, so a reader can tell a half-closed day. Nothing is hidden from a read, and no read waits for EOD. | Open. The PE3 spec decides. |
| 18 | **Which balance earns a day's interest.** Suggestion: the interest of business date `D` is worked out from the account's balance on the value date `D`, as the books stand when the step runs, which is the balance of ADR 0008 point 34 after the last posting that is booked on `D`. A hold and an account freeze change no balance and so change no interest (CL5, Summary). A dormant account earns like an open one. An account earns from its opening date, and on the day a credit arrives, and not on the day the money leaves. The accrual is made while `D` is closing, after anything that EOD itself books on `D`, so that asking the ledger again for the balance on `D` at the close of `D` gives the balance that the accrual used. | Open. Row 3 or the PE2 spec decides. |
| 19 | **Whether accrued interest is posted to the GL** (ADR 0004 point 28). Suggestion: it is. At each close the step books one posting for each product, between interest expense and a GL account for interest that is owed and not yet paid: the sum, over the product's accounts, of each account's accrued interest, rounded, after the day, less the same figure for the day before. An interest payment then moves money from that GL account to the customer's account, and interest expense shows what the bank owes for each day and not what it happened to pay. The GL account can be proved against the accounts' accrued interest, which is one more comparison with two paths (principle 7). The cost: a posting a day for each product, an amount that can be on either side once PE6 lowers an accrual, and a trial balance that differs from the legacy bank's by what has been earned and not posted, since Fineract's accounting is cash based (LG2 R9). The other way is the legacy bank's: accrued interest is a figure outside the ledger, as ADR 0004's Consequences describe it, and interest expense is booked when interest is paid. | Open. Row 3 or the PE2 spec decides. |
| 20 | **When interest is paid, and its dates.** Suggestion: a product pays monthly, as the legacy bank's do. The interest of a calendar month is paid in the close of the first day of the next month, with that day as booking date and as value date, before that day's accrual. This is what the legacy tooling makes Fineract do (LG4 R10), so two banks that started alike pay on the same dates. Interest then earns interest from the day it is paid, and by row 18 the accrual of that day sees it. The posting reference names the account and the date, so a page that is run again finds the posting made (ADR 0008 points 15 and 16). Another cycle than monthly is a parameter that is not built until a product has one. | Open. Row 3 or the PE2 spec decides. |
| 21 | **What `Core.Accounts` decides of an interest posting and a tax posting.** They are the bank's own bookings on an account, in the kinds that PE2 and PE4 add to the ledger's list (CL3 R12). Suggestion: `Core.Accounts` has a way in for them that is not the route of a credit or a debit. It takes the lock on each account, gives line numbers and moves the kept balance, as for every account posting (ADR 0008 point 37). It is not checked against the available balance, and no hold, account freeze or dormant state refuses it: the tax is taken from the interest that came with it, in one transaction. A closed account takes neither. A reversal of a posting of these kinds is not asked for through the operator's route of a reversal: what was paid wrongly is put right by the project that paid it, so that the accrued interest and the record of the tax are put right with it. | Open. The specs of PE2 and PE4 decide. |
| 22 | **Interest of zero, a balance below zero, and an account that closes** (ADR 0004, "What is left open"). Suggestion: accrued interest that rounds to zero makes no posting, and stays accrued, so small balances are paid when their interest has grown to a minor unit and nothing is dropped but a rounding difference. A day on which the balance is zero or below earns nothing, and the bank charges no interest. An account cannot be closed while it has accrued interest: an operator first asks for an interest payment off the cycle, which pays what has accrued up to the last close, with its tax, and the account is then emptied and closed on the same business date. The use case that closes an account is then one that knows of interest, so its route moves up from `Core.Accounts`, as the route of a reversal moved from the ledger (CL7 R16). Fineract closes an account and posts no interest (LG6 R23). | Open. Row 3 or the PE2 spec decides. |
| 23 | **Interest after a back-dated posting** (ADR 0008 points 33 and 35). Suggestion: as PE6 is described in section 5. The difference is worked out day by day from two balances, as the books stood at the close of the business date before and as they stand now, so that a tier is counted rightly on each. It moves the accrued interest on the business date on which the posting was booked. Accrued interest may then be below zero, when a back-dated debit takes away interest that was already paid. It is carried: no interest payment is made while it is below zero, and nothing is debited from the account for it. The accruals of the days that follow bring it back above zero, or it stays, and an account cannot be closed with accrued interest that is not zero until an operator has dealt with it (row 22). | Open. Row 3 or the PE6 spec decides. |
| 24 | **How far back a value date may lie** (ADR 0008 point 31). Suggestion: PE sets no limit. By row 23 the cost of a posting dated far back is a longer calculation, once, at one close, and nothing that was paid is touched. If PE6 measures that a posting dated a year back makes a close too long, the limit is a number of business dates, a setting of the core, and `Core.Accounts` refuses a value date before it for a reason of the bank's business. | Open. The PE6 spec decides. |
| 25 | **The rules of RWT.** The PE4 spec reads Inland Revenue's own rule and says which document it read and when (ADR 0004, "What is left open"). What follows was read on 2026-12-25 from summaries of Inland Revenue's pages and of its guide for payers of interest, not from the documents themselves, and is here only to show the size of the item. A person who has given an IRD number chooses one of 10.5%, 17.5%, 30%, 33% and 39%, and is taxed at 33% when none was chosen. A company chooses one of 28%, 33% and 39%, and is taxed at 28% when none was chosen. Whoever has given no IRD number is taxed at 45%. A customer with RWT-exempt status has nothing withheld. Suggestion: the tax rule is an interface with two questions, which rates a customer of a kind may have, and what is withheld from an amount of interest for given tax data. The rates are the rule's, in its code, with the date from which each holds. The rounding mode is half away from zero unless the rule that PE4 reads names another (ADR 0004 point 24). A tax that rounds to zero makes no posting. | Open. The PE4 spec decides. |
| 26 | **A customer's tax data.** Suggestion: for each customer, records that are written once, each holding from a business date: whether an IRD number was given, and the number; the rate chosen, or that none was; and whether the customer is exempt. The tax of an interest payment is worked out by the record that holds on the business date of the payment. A customer with no record is one who gave no IRD number. The check digit of an IRD number is the rule's, as the check of an account number is the account number rule's. An IRD number is personal data: no log entry and no trace holds it. Whether these records are `Core.Interest`'s, beside the tax, or `Core.Accounts`', beside the customer, follows from row 2: the suggestion is `Core.Interest`'s, so that `Core.Accounts` learns nothing of tax. | Open. The PE4 spec decides. |
| 27 | **One entry or two, and the corporate products** ([README.md](README.md), section 7, question 5). A first consumer knows an entry of interest and does not know one of tax ([../consumers/mywealth.md](../consumers/mywealth.md), section 8), and the map says that until this is decided such a product pays interest net of tax in one entry, or pays none. Suggestion: none. The corporate products of the new core pay no interest, as the legacy bank's do (LG2 R7), so a corporate account behaves after a migration as it did before, and no consumer meets an entry it does not know. Every product that does pay interest has two postings on the account, the interest and the tax, each of its own kind, as ADR 0008 point 10 and CH2 R20 expect and as a customer in New Zealand is used to. A net form, one posting with a line for the expense, a line for the tax and one line on the account, is not built until a consumer asks for interest on such an account. | Open. The user decides, before the PE4 spec is accepted. |
| 28 | **What is reported to Inland Revenue, and tax in USD.** As summarised on 2026-12-25, a payer of interest reports investment income for each month by the 20th of the next, and the PE4 spec reads the rule. Suggestion: PE4 builds the figures and no file. For a calendar month, by the booking dates of the interest payments: each customer and account with the interest paid, the tax withheld, and the tax data by which it was worked out, and the totals. The month is of the calendar, and business dates are what it counts (ADR 0003 point 3). Tax on interest in USD is withheld in USD, to a GL account in USD, and the figures are given once for each currency (ADR 0004 point 5). A real report would give them in NZD, and that is left out (section 6). The totals of a month are set against the lines of the GL account for tax withheld that were booked in it. | Open. The PE4 spec decides. |
| 29 | **The rule of dormancy.** Suggestion: use by a customer is a posting of the kind `movement` that names the account, by its booking date. Interest and tax are not use, and neither is a hold or an account freeze, which an operator places. An account is made dormant in the close of the business date on which the period since its last use, or since its opening when it was never used, is over. `Core.Accounts` keeps what the rule reads, and offers the read over many accounts. Only an operator makes a dormant account open again, as in CL5: money that arrives does not, because a dormant account takes a credit and the core cannot tell who sent it. What the period of the local bank's products is, and whether the corporate products have one, is the spec's: the legacy bank tracks no dormancy (LG2 R8). As summarised on 2026-12-25, New Zealand treats money in an account as unclaimed after five years without use; PE hands nothing over (section 6). | Open. The PE5 spec decides. |
| 30 | **The DCS single customer view.** As summarised on 2026-12-25 from the Reserve Bank's pages: the scheme protects up to NZD 100,000 for each depositor at each deposit taker, since 2025-07-01, and an account in a foreign currency is not protected. Suggestion: one read, for each customer, of the balances of its accounts in NZD, their sum, and the part of the sum within the limit. Whether accrued interest counts is the spec's to read from the rule. One customer is one depositor: the new core has no customer twice before a migration brings one (MG6). The limit and the currency are the edge's, not the kernel's. | Open. The PE7 spec decides, if PE7 is built. |
| 31 | **The cost of the tests, and of a year of EODs.** A test that closes a business date asks for a fresh database (ADR 0003 point 40), and PE has tests that close hundreds. Suggestion: measure with PE3, for a close with no accounts, and again with PE2, for a close and for a year with the accounts of the closing demo. A year in a test is run with few accounts, and many accounts with few dates. If one close of the local bank takes longer than a second or two, the reads of principle 10 are looked at before anything else. The memory that a run of the tests needs at its peak is measured once, when PE2 has landed (ADR 0002, Consequences). | Open. Measured with PE3 and with PE2. |

## 8. Order and tracking

PE1, PE3, PE2, PE6, PE4, PE5, PE7.

- PE1 needs nothing but CL. It is the first item because every later one reads a product.
- PE3 needs nothing but CL either, and nothing of PE1. It is placed second so that the first item that accrues has a frame to run in (section 7, row 5).
- PE2 needs PE1 and PE3.
- PE6 and PE4 need PE2 and not each other. PE6 is placed first, while the rules of accrual are fresh. By row 23 of section 7, tax needs nothing from it: tax follows the money of an interest payment, whatever that payment made up for.
- PE5 needs PE1, for the period, and PE3, for the step. It is placed after the items of interest because nothing waits for it.
- PE7 needs PE2 at most, and is optional. PE closes without it.

One thing is not an item and has a place in the order: if row 3 gives an ADR, it is accepted before the PE2 spec.

A spec is written when the item before it is close to landed. The PE1 spec is written first, once PE has opened.

| Item | Spec | State |
|---|---|---|
| PE1 Products | None yet | Not started |
| PE3 The EOD batch: steps, a run that is taken up again, catch-up | None yet | Not started |
| PE2 Accrual and interest payment | None yet | Not started |
| PE6 Interest after a back-dated posting | None yet | Not started |
| PE4 RWT, and what is reported to Inland Revenue | None yet | Not started |
| PE5 Dormancy, and other end-of-day rules | None yet | Not started |
| PE7 The DCS single customer view (optional) | None yet | Not started |

States: not started, spec draft, spec accepted, landed.

## 9. Documents each item will change

A change to an `accepted` ADR is an amendment (principle 15). No item changes anything under `docs/contracts/` (principle 16).

| Item | Document | Change |
|---|---|---|
| Opening | [../README.md](../README.md), [README.md](README.md), this file, the root `README.md` | PE is open. In this file, the first line of the text says since when. |
| Before PE2 | A new ADR, and [../adr/README.md](../adr/README.md) | Only if section 7, row 3, gives one. |
| PE1 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/README.md](../adr/README.md) | Points 5, 17 and 22, and "What is left open": `Core.Products`, what it may reference and what references it, and the direction that this roadmap drew. The change that `adr/README.md` expects. |
| PE1 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0003, "What is left open": that PE1 builds no calendar of working days. ADR 0004, Context: where rates, tiers and day count are fixed. ADR 0008 point 3 and "What is left open": that an account does not change its product. |
| PE1 | [../features/cl2-customers-and-accounts.md](../features/cl2-customers-and-accounts.md) | R11 and R12: what an account holds of a product, and what the request to open one names. |
| PE1 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | "Product", "Day count", "Account" and "Reference data", as built, and the terms of a rate and a tier. The routes of a product and of its rates. How a local bank gets its products. |
| PE3 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md) | ADR 0001 points 5, 22 and 26: `Core.Eod`, and what keeps two runs apart. ADR 0002 points 13 and 43: the record of a run, and the steps as built. |
| PE3 | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md) | Points 22, 23 and 34: how EOD takes a date that is closing. Points 31, 36 and 38, and "What is left open": the steps, a run that is taken up again, the interval, a request for many dates, and what a read may rely on. |
| PE3 | [../features/cl1-business-date-and-clock.md](../features/cl1-business-date-and-clock.md), [../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md](../features/cl6-the-subledger-against-the-gl-and-the-trial-balance.md) | CL1 R17 to R21 and R27: where EOD's code is, what a close request may name, and what the hosts compose. CL6 R10 and R15: that EOD asks for a proof run. |
| PE3 | [../adr/0007-operator-routes.md](../adr/0007-operator-routes.md), [../operator-routes.md](../operator-routes.md), [../glossary.md](../glossary.md) | ADR 0007 points 34 to 36, as used by a request for many dates. The routes that read a run. "EOD", "Close request", "Catch-up" and "Proof run", as built, and the term for a step. |
| PE3 | [../guides/local-run.md](../guides/local-run.md), [../guides/host-configuration.md](../guides/host-configuration.md), [../guides/using-the-bank.md](../guides/using-the-bank.md) | How many dates are closed at once, how a run is read, and what the health checks say of EOD. Any setting PE3 adds or changes. |
| PE2 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md) | Points 19 to 29, 40 and 42, as built. Point 28 and "What is left open": whether accrued interest is in the GL, interest that rounds to zero, an account that closes, and interest the bank charges. |
| PE2 | [../adr/0001-modules-and-hosts.md](../adr/0001-modules-and-hosts.md), [../adr/0002-database-and-schema-management.md](../adr/0002-database-and-schema-management.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0001 points 5, 14, 19, 20 and 22: `Core.Interest`, a day's interest as domain code, the way in for the bank's own postings to an account, and the ledger's read over many accounts. ADR 0002 points 13 and 43: the accruals, and the key of a page. ADR 0008 points 10, 15, 33, 37 and 46: the posting kind of interest, the form of EOD's posting references, a day below zero, and the GL accounts of interest. |
| PE2 | [../features/cl3-the-gl-and-the-posting-engine.md](../features/cl3-the-gl-and-the-posting-engine.md), [../features/cl4-back-dated-postings-and-the-balance-on-any-date.md](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md), [../features/cl5-holds-account-freezes-and-account-states.md](../features/cl5-holds-account-freezes-and-account-states.md), [../features/cl7-postings-to-an-account.md](../features/cl7-postings-to-an-account.md) | CL3 R12: one more posting kind. CL4, "The reads that PE2 will need": the first read, as built. CL5 R16 and R17, if closing an account moves (section 7, row 22). CL7 R11 and R13: an account posting of another kind, in its caller's transaction. |
| PE2 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md), [../guides/using-the-bank.md](../guides/using-the-bank.md), [../overview.md](../overview.md) | "Accrual", "Interest payment", "Unrounded amount", "Rounding", "Rounding difference" and "Posting kind", as built. The routes that read interest. The hand calculation. Section 4.4: the row that is fixed by "PE roadmap". |
| PE6 | [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md), [../features/cl4-back-dated-postings-and-the-balance-on-any-date.md](../features/cl4-back-dated-postings-and-the-balance-on-any-date.md) | Points 31, 33 and 35, as built: what interest does about a back-dated posting, and the limit, if there is one. CL4, "The reads that PE2 will need": the second read, as built. |
| PE6 | [../glossary.md](../glossary.md), [../features/lg6-verifying-fineracts-behaviour.md](../features/lg6-verifying-fineracts-behaviour.md) | "Back-dated posting" and "Accrual", as built. LG6 R35: what the new core does where Fineract makes a posting anew, for MG8 to cite. |
| PE4 | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), [../adr/0008-postings-value-dates-and-balances.md](../adr/0008-postings-value-dates-and-balances.md) | ADR 0004 points 24 and 30, and "What is left open": the rule of RWT that was read, and its rounding mode. ADR 0008 points 10 and 46: the posting kind of tax, and its GL account. |
| PE4 | [README.md](README.md), [../consumers/mywealth.md](../consumers/mywealth.md), [../features/lg2-reference-data.md](../features/lg2-reference-data.md) | Section 7, question 5, as decided. Section 8 of the consumer document: what the bank does until MyWealth decides. LG2 R6: the rates of RWT, read and no longer from memory. |
| PE4 | [../features/cl2-customers-and-accounts.md](../features/cl2-customers-and-accounts.md), [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | CL2 R5: what is kept beside a customer. "RWT" and "Customer kind", as built, and the terms of a customer's tax data. The routes of tax data and of what is reported. |
| PE5 | [../features/cl5-holds-account-freezes-and-account-states.md](../features/cl5-holds-account-freezes-and-account-states.md), [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | CL5 R16: who makes an account dormant. "Dormant account" and "Account state", as built. Any route PE5 adds. |
| PE7 | [../glossary.md](../glossary.md), [../operator-routes.md](../operator-routes.md) | "DCS", as built. The route of the view. |
| Each item | [../README.md](../README.md), this file | "Current work", and the table of section 8, when a spec is accepted and when it lands. |
| Each item | [../glossary.md](../glossary.md) | Any term a spec needs and the glossary lacks. |
| Closing | [../README.md](../README.md), [README.md](README.md), this file, the root `README.md` | PE is closed, and MG is next. In this file, the first line of the text says when PE closed. |
