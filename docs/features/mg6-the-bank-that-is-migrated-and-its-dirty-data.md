---
title: "MG6: The bank that is migrated, and its dirty data"
status: accepted
language: en
created: 2026-12-30
updated: 2027-01-03
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/mg-migration.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0004-money-currency-and-rounding.md
  - docs/adr/0010-what-a-migration-brings-into-the-new-core.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg4-advancing-the-business-date.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/cl2-customers-and-accounts.md
  - docs/features/pe4-rwt-and-what-is-reported-to-inland-revenue.md
  - docs/features/pe5-dormancy-and-other-end-of-day-rules.md
  - docs/features/ch10-what-a-backend-refuses-and-what-an-operator-can-see-and-put-right.md
  - docs/features/mg4-the-extract.md
  - docs/features/mg2-data-profiling-and-the-mapping-spec.md
  - docs/features/mg9-transform-and-package.md
---

# MG6: The bank that is migrated, and its dirty data

The second item of the [MG roadmap](../roadmaps/mg-migration.md). All of it is legacy tooling, under `legacy/`. It stands on [LG1](lg1-fineract-running-locally.md) for the command, on [LG2](lg2-reference-data.md) for the reference data, on [LG3](lg3-the-generator.md) for the input, the draw, the plan and `book`, on [LG4](lg4-advancing-the-business-date.md) for the advance and `rebuild`, on [LG5](lg5-control-reports.md) for the control report, and on [LG6](lg6-verifying-fineracts-behaviour.md) for what Fineract does and for the rules of whoever writes to it. It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 47 and 48, and it makes what [ADR 0010](../adr/0010-what-a-migration-brings-into-the-new-core.md) and [ADR 0004](../adr/0004-money-currency-and-rounding.md) point 17 expect a migration to meet.

## Summary

Until now the legacy tooling builds one bank, the default bank, and that bank is clean: the generator's rules are this repository's own, and a data profile of it would find nothing that LG3 does not say. MG6 lets the tooling build a bank from an input that is named on the command line, gives every customer the one thing a migration needs and the legacy bank lacks, and builds a second bank, the migration bank, which is larger and holds dirty data of fifteen kinds. Every later item of MG reads that bank.

It adds:

- a fourth value of the input, whether the bank has dirty data, and **input words**, by which a command is told which bank it plans, books or rebuilds;
- **the migration bank**, written once in `Tooling` beside the default bank: the seed 1, the first business date 2026-11-01, 300 customers, and dirty data;
- a **tax number** for a customer, which Fineract holds as a client identifier of a type that `load` adds. Every customer of every bank has one, unless dirty data says otherwise;
- dirty data that the plan books through Fineract's API, by the rules of LG6: a product whose rate changed midway, back-dated and undone transactions, one person with two customer numbers, tax numbers that are missing, wrong or free text, accounts that were closed with interest that was never posted, closed accounts that hold a balance, accounts that nobody has used for longer than a year, accounts that were applied for and never approved, and blocked accounts;
- two **impossible states**, a balance below zero on a product with no overdraft and a balance with a fraction of a minor unit, which the verb `corrupt` writes into Fineract's database. This is the one place in the repository that writes there;
- the **dirty data list**: what was made, by customer number and account number, with the verb `dirt`. The legacy tooling's tests and a hand read it. The migration tool is never given it;
- `rebuild` for any bank, which ends with `corrupt` when the bank has dirty data;
- form `2` of the control report: the count of tax numbers and of blocked accounts, an amount with as many decimal places as Fineract holds, both figures of a check that differs, and running balances that are read by date, so that a bank with back-dated entries can be reported;
- eleven rules of LG6, R73 to R83, for what Fineract was seen to do while this spec was written, nine of them with a behaviour check;
- live checks of the migration bank;
- a section of `legacy/README.md`.

It changes nothing under `src/`, `tests/` or `database/`, and no route.

It makes the choices the roadmap left to it (MG roadmap, section 7).

| Row | Choice | Rule |
|---|---|---|
| 11 | The migration bank has 300 ordinary customers on its first business date and the three corporate ones, and the stretch of the default bank, 35 business dates from 2026-11-01 to 2026-12-05. A rebuild is expected to take about 35 minutes. The default bank keeps its size. | R2, R4, R42 |
| 12 | Fifteen kinds, by draws from the seed: most on a few records and up to a few dozen, and the changed rate on every account that was opened before the change, 335 of them in the migration bank. The two that need time are made by dates in the past, which Fineract takes, and not by a longer stretch. | R9 to R19, R25 |
| 12 | Fineract can be advanced after the impossible states are written, and a control report can be made. Any command that makes Fineract book money on an account, or work out its interest, puts a written balance right without a word. So `corrupt` is the last write to a bank, and there is one bank for the mock run and for the parallel run. The parallel run has them put right before it books, and leaves none out ([MG8](mg8-the-parallel-run.md) R11). | R28, R29, R38 |
| Item MG6 | No transfer between accounts is made. It would need a GL account that takes entries in two currencies, or transfers in one currency only (LG2 R4; LG6 R45 and R50), and a migration that brings balances reads a transfer as a withdrawal and a deposit (ADR 0010 point 2). | R9 |
| Item MG6 | A closed account that holds a balance needs no write to the database. Fineract posts interest to a closed account when it is asked to (LG6 R79). | R13 |
| Item MG6 | The control report of a bank whose checks differ is still made, says both figures, and exits with a status of its own. Whether a batch may take control totals from it is MG9's to say. | R34, R36 |

One choice was the user's, who decided it with this spec, on 2026-12-30, as the roadmap suggested:

| Row | Decided | Rule |
|---|---|---|
| 20 | The legacy bank gets tax numbers, as a real bank has them: an IRD number for each customer, kept as a client identifier. | R6 to R8, R19 |

Row 29, what the corporate products do in a migration, stays the user's. This spec gives each corporate customer a tax number that passes, in every bank, and decides nothing else of that row.

MG6 leaves these to later items:

- reading the migration bank: the extract, and each account's interest as at one date (MG4). R29 says what MG4 has to know: a write to an account after `corrupt` undoes what `corrupt` wrote there;
- finding the dirty data in what Fineract holds, and saying what becomes of each kind: the data profile, the mapping spec and the cleansing rules, which [MG2](mg2-data-profiling-and-the-mapping-spec.md) brought, and the transform (MG9). This spec names no cleansing rule. The data profile finds every record of every kind. Beside the accounts that keep an old rate it lists the two that were never activated, which have it too, and of the seven second numbers of R18 it proves only two;
- which figures of the control report a batch takes, and whether it takes them from a report whose checks differ. [MG9](mg9-transform-and-package.md) decided both: it takes them when it is `deposits` or `movements` that differs (its R21 and R22; MG roadmap, section 7, row 24);
- the business of the dates after the stretch, for the parallel run, and what the parallel run does with dirty data: [MG8](mg8-the-parallel-run.md) R11, R13 and R18. The plan of a date after the stretch follows from R9 to R19 as the plan of any date does;
- one command over the legacy tooling and the migration tool (MG7);
- a second set of legacy data (CX4). Another seed is another bank, by R3;
- payments in flight. They are in the channel store and in the payments module's store, which MG does not move (CO2);
- a free-text address. The new core keeps no address of a customer (CL2 R5), so a mapping would have nothing to do with one.

## Rules

The words of LG1 to LG6 hold here: the tooling, an answer, a refusal, a failure, an error code, an entry, `<CUR>`, the input, the default bank, a draw, a step, the plan, a generator reference, a look, an advance, closed, the stretch, the control report, quiet, a check, a behaviour check, to undo. Words added below.

- An **input word** is one argument of the command that names a value of the input (R3).
- **The migration bank** is the input of R2.
- A **tax number** is the text that the legacy bank holds as a customer's IRD number (R6). It **passes** when PE4 R9's steps read it as an IRD number.
- **Dirty data** is what R9 to R19 and R25 make. It has fifteen **kinds**, each with a word (R30). Where this spec means what Fineract calls a transaction, it says "kind of transaction".
- A step is **dated** when it carries a date of its own, earlier than the business date on which it is booked (R9).
- The **fate** of an ordinary account is the one kind of dirty data that a draw gives it, or none (R11).
- An **impossible state** is a state that Fineract's API refuses to make and that `corrupt` writes into Fineract's database (R25).
- **The dirty data list** is the text of R30.
- `D` stands for the business date that is planned or booked. For `corrupt` and for the dirty data list it is the business date that Fineract closed last.

### The input, and the banks

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **The input has four values.** `BankInput` gets a fourth: **dirty data**, yes or no. The other three are LG3 R1's, with their limits. An input with dirty data has a first business date not earlier than 2011-01-01: R12 dates accounts up to 600 days before it, and Fineract takes no customer before 2009-01-01 (LG6 R75). The plan of a business date still follows from the input and that date alone (LG3 R1). Without dirty data the plan has only the steps of LG3 and the step of R8. This changes LG3 R1. | MG roadmap, item MG6; LG3 R1 and R2 | Tests |
| R2 | **Two banks are written in code.** **The default bank**: the seed `1`, the first business date `2026-11-01`, `100` customers, no dirty data. It is CH's baseline and the clean baseline on which each later item of MG is shown first (MG roadmap, section 7, row 4). **The migration bank**: the seed `1`, the first business date `2026-11-01`, `300` customers, dirty data. It is the bank that a mock run migrates. Both are written once, in `Tooling`. The migration bank opens about 400 customers in its stretch, far below the 45,454 above which the new core issues its own account numbers (CL2 R10), and all of its customer numbers are below `C100001` (CL2 R6). MG2 confirms both from what Fineract holds. This changes LG3 R2. | MG roadmap, section 7, rows 4 and 11; CL2 R6 and R10 | Tests |
| R3 | **Input words.** A command is told its bank by words after the verb and, for `plan` and `dirt`, after the business date. `seed=<n>`, `first=<yyyy-MM-dd>`, `customers=<n>` and `dirty=yes` or `dirty=no` each name one value. A word that is left out has the default bank's value, so a command with no input word names the default bank, as before. The word `migration` stands for the four words of the migration bank, and no other of the four stands beside it. `plan`, `book`, `open`, `rebuild` and the two new verbs `dirt` and `corrupt` take input words, and so does `extend`, which [MG8](mg8-the-parallel-run.md) R10 added. `rebuild` takes one more, `last=<yyyy-MM-dd>` (R4), also beside `migration`. `extend` needs that word. `start`, `stop`, `remove`, `load`, `advance`, `report`, `backup` and `restore` take none. `advance` takes a word of another sort, `calculate-interest`, which names no bank ([MG4](mg4-the-extract.md) R12). A word that the verb does not take, a word given twice, a word in another form, and values that give no input (R1) are wrong arguments: the command exits with `2`, as LG1 R19 says. The command still reads no configuration file and no environment variable (LG1 R20). This changes LG1 R19, LG3 R2, R20 and R21, and LG4 R3 and R18. | LG3 R2; MG roadmap, "Left to", the row of LG3 R2; LG1 R19 and R20 | Tests |
| R4 | **The stretch of a bank.** `rebuild` books and advances every business date from the input's first business date to its **last business date**. That is the date `last=` names, and without the word the 34th day after the first: 35 business dates, which for both banks of R2 are 2026-11-01 to 2026-12-05. `last=` is not before the first business date and not more than 399 days after it. The stretch is no value of the input: the plan does not depend on it (LG4 R17), and neither does anything of R9 to R19. `advance <business date>` takes no input word, and the earliest date it takes is 2009-01-01: an advance knows no plan (LG4 R9). `open` sets the first business date of the input it is told, and refuses a Fineract whose business date is before it (LG4 R4 and R5). This changes LG4 R4, R5, R16 and R17. | MG roadmap, section 7, row 11; LG4 R9 and R17 | Tests |
| R5 | **Fineract does not say which bank it holds.** Nothing of the input is written into Fineract, and the tooling keeps nothing between two runs (LG3 R1). Each command is told its bank again. On any business date after the first, a command that is told another bank than Fineract holds writes nothing: `book` first looks for the last step of the plan before (LG3 R23), and `corrupt` for the last step of the plan of the date that was closed (R27), and the plans of two inputs differ. | LG3 R1 and R23; LG roadmap, principle 3 | Tests |

### The tax number

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R6 | **Where Fineract holds a tax number.** As a client identifier (LG6 R73): its type is the code value `IRD number` of Fineract's code `Customer Identifier`, its key is the tax number as text, and its status is active. A customer has one at most. The code value is one more piece of reference data. `load` reads `GET /codes/name/Customer%20Identifier` and the code's values, creates the value when no value has the name, as the last thing that it creates (LG2 R14), and finds it as ruled when one has the name and is active. Its key is its name (LG2). A value of that name that is not active is different, and the load is refused (LG2 R13). The tooling writes Fineract's id of the value nowhere (LG2 R1). This changes LG2 R10, R12, R14 and R18. | MG roadmap, section 7, row 20; ADR 0010 point 34; LG2 R1 and R10 | Tests; live checks |
| R7 | **A tax number of the plan.** `TaxNumber`, in `Tooling`, is the tooling's own code for an IRD number, and shares none with `Core.Interest` (ADR 0001 point 48). It makes a number from a **base**, a whole number from 1,000,000 to 19,999,999: the base, followed by the check digit that PE4 R9's steps give it. A base to which the steps give no check digit has no number. Its text is the digits, with no zero before them: eight or nine. The plan gives a customer the number of a base that it draws for that customer. When the base has no number, or an earlier customer of the bank has that base, it draws again, under the next name, until it has one. So no two customers of a bank have the same number, which Fineract would refuse (LG6 R73). The three corporate customers have a tax number that passes in every bank, whatever R19 says of other customers. | PE4 R9; ADR 0001 point 48; LG3 R3 and R4; MG roadmap, section 7, row 29 | Tests |
| R8 | **The step `tax-number`.** It gives one customer its tax number, by one request (R22). The plan of the business date on which a customer is opened has the step, unless R18 or R19 gives the customer none. These steps are the last of a plan, in the order of the customer numbers (R20). So no step of LG3 changes its place or its generator reference. A step of this kind has a generator reference, and carries it nowhere: an identifier has no external id. This changes LG3 R16 to R19: the plan of the default bank's first business date has 431 steps, the 328 of before and the 103 tax numbers after them, and the figure of LG3 R19 changes on purpose. A baseline then holds one code value and 137 identifiers more, and its control report has one line more (R34). | MG roadmap, section 7, row 20; LG3 R16 to R19 | Tests |

Values of R7, for the tests. `49091850`, `35901981`, `49098576` and `136410132` pass, and the third needs the second weights. `136410133` does not pass, and `9125568` is below the range. The base `4909185` gives `49091850`.

### Dirty data in the plan

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R9 | **What a plan with dirty data may hold.** For an input with dirty data, LG3 R15 gives way in four things. A step may be **dated**: a customer, an account, a deposit or a withdrawal that carries a date before `D` (R12, R17). A transaction may be undone (R16). A product's rate may change (R10). And an account may be applied for and left, blocked, or closed with money on it (R13 to R15). The rules of LG6 for whoever writes to Fineract still hold, with one exception. Nothing is reversed (LG6 R54). No interest posting, no tax and no hold is undone (LG6 R55). An external id is used once (LG6 R56), no key is sent (LG3 R30), no amount is sent that Fineract would round (LG6 R58), and one request is under way at a time (LG3 R24). The exception is LG6 R60: R13 closes accounts that have earned interest without posting it, because that is the dirty data. The plan has no transfer between accounts, no fee, and no step that Fineract refuses. For an input without dirty data LG3 R15 holds as it is. | LG roadmap, principle 6; LG6 R54 to R60; MG roadmap, item MG6 and principle 10 | Tests; review |
| R10 | **The rate of `SNZD` changes once.** The plan of the fifteenth day after the first business date, which is 2026-11-16 for the migration bank, begins with the step `change-rate`: the nominal annual interest rate of `SNZD` becomes `4.38`, which is 0.012% a day. Fineract gives the new rate to accounts that are opened from then on, and an account that was opened before keeps 3.65% for all its days (LG6 R74). So from that date the product says one rate and most of its accounts earn at another. The step is the first of its plan, so that the accounts of that date are opened under the new rate. After it `load` finds `SNZD` different and refuses the bank (LG2 R13). That is true, and `rebuild` loads before it opens. | [../overview.md](../overview.md), section 4.6; MG roadmap, item MG6 and section 7, row 16; LG6 R74 | Tests; live checks |
| R11 | **The fate of an ordinary account.** For each ordinary account that is in use (LG3 R8), a draw from 1 to 100 decides its fate, by the table below. An unused account and a corporate account have none. An account has one fate at most, so no two kinds of R12 to R17 meet on one account. The fate is drawn when the account is planned, and names the account number (LG3 R4). | MG roadmap, section 7, row 12 | Tests |
| R12 | **Long unused.** The fate holds only for an account with the suffix `000` whose customer is opened on the first business date. For any other account the draw gives no fate. A draw `n` from 300 to 600 gives a day `n` days before the first business date. The steps that open the customer and the account, and the account's first deposit (LG3 R12), are in the plan of the first business date as for any account, and each is dated that day. The account has no other step, ever. Fineract takes all three, and the advance of the next first day of a month posts the interest of every month since (LG6 R75). The account's last deposit or withdrawal is then that day, by Fineract's own figure too (LG6 R76). In the new core such an account is unused since that day (ADR 0010 point 35). Under a dormancy period of 365 days (PE5 R23), and loaded on 2026-12-06, it is made dormant by the first close when `n` is 330 or more (ADR 0010 point 38), and up to a month later when `n` is lower. | MG roadmap, item MG6 and section 7, rows 12 and 21; ADR 0010 points 35 and 38; PE5 R23 | Tests; live checks |
| R13 | **Closed with interest, and closed with a balance.** The account has the business of LG3 R12 up to its closing date, a draw from 5 to 20 business dates after its opening, but for holds: a hold that is drawn becomes a deposit, because Fineract closes no account with a hold in place (LG6 R77). On the closing date, after its other steps, the plan has the step `close-paid`: Fineract pays the balance out as a withdrawal and closes the account, and posts no interest (LG6 R23). The interest that the account earned since its last posting is never posted, and Fineract goes on showing it. With one chance in 2, the plan of the first day of the calendar month after the closing date has the step `post-interest` for the account: Fineract then posts the interest of the month in which it was closed, with its tax, and the closed account holds a balance that nobody can take out (LG6 R79). Otherwise the account has no step after its closing. This goes against LG6 R60 on purpose (R9). | MG roadmap, item MG6 and section 7, row 18; [../overview.md](../overview.md), section 4.6; LG6 R23, R60 and R79 | Tests; live checks |
| R14 | **Blocked.** On a draw from 3 to 20 business dates after its opening, after its other steps of that date, the account has the step `block`, with a draw among three words: `all`, `debits` and `credits`, which are Fineract's `block`, `blockDebit` and `blockCredit` (LG6 R72). After it the account has no step. A hold that is in place stays in place, and its release is not planned. Fineract goes on posting interest to a blocked account (LG6 R77). The new core has an account freeze that blocks debits and one that blocks all activity, and none that blocks credits alone (glossary, "Account freeze"). | [../overview.md](../overview.md), section 4.6; MG roadmap, section 7, row 18; LG6 R72 and R77 | Tests; live checks |
| R15 | **Never activated.** In place of the step that opens it, the account has the step `apply-account`, in the plan of the date on which it would be opened: the account is created and left "submitted and pending approval" (LG6 R80). It has no other step, ever, and holds no money. The new core has no such state of an account. A customer whose only account has this fate has no account in use. | MG roadmap, item MG2: "an account in a state that the new core does not have"; LG6 R80 | Tests; live checks |
| R16 | **Undone.** On a draw from 8 to 25 business dates after its opening, after its other steps of that date, the plan undoes one earlier transaction of the account: the latest deposit or withdrawal of the plan, of a business date at least two days before `D`, that can be undone. A withdrawal can always be undone. A deposit can when the planned available, worked out again without it, is below zero at no step from the deposit to now (LG6 R36). The step `undo` names the transaction by its generator reference. The planned balance is worked out again from there. When no transaction can be undone, the account has no such step, and the dirty data list does not name it. A transaction of the business date before `D` is never undone, so the look of LG3 R23 finds the last step of that plan as it was booked. | MG roadmap, item MG6; LG6 R33 to R36 and R54 | Tests |
| R17 | **Back-dated.** On a draw from 8 to 25 business dates after its opening, after its other steps of that date, the account has one more deposit or withdrawal, dated a draw from 1 to that same number of days before `D`: not before its opening. A draw decides between the two. A deposit is from 1.00 to 5,000.00. A withdrawal is from 0.01 to the lesser of 2,000.00 and the lowest planned available at any step from its date to now, and becomes a deposit when that is zero. When its date is before an interest posting, Fineract makes that posting anew (LG6 R35). | MG roadmap, item MG6; LG6 R11, R35 and R36 | Tests |
| R18 | **One person, two customer numbers.** Each ordinary customer that is opened after the first business date is, with one chance in 8, a **second number** of a person the bank has: a draw names one among the ordinary customers with a lower number that are no second number themselves. It takes that customer's given name and family name. A draw then decides between two forms. In the first it has the same tax number in the other spelling: the digits when the first customer's is spelled with hyphens (R19), and with hyphens otherwise. Fineract takes it, because the two keys differ as text (LG6 R73). In the second its two names are written in capital letters and it has no tax number. When the first customer holds neither the number of R7 nor that number spelled with hyphens, the form is the second. So it is when an earlier second number of the same person already holds the other spelling, because Fineract takes no key twice (LG6 R73). A second number has accounts of its own, as LG3 R8 gives them. The new core holds no two customers to be one (CL2 R5). | MG roadmap, item MG6 and section 7, row 17; [../overview.md](../overview.md), section 4.6; CL2 R5 | Tests; live checks |
| R19 | **Tax numbers that are missing, wrong, or text.** For each ordinary customer of an input with dirty data that is no second number, a draw from 1 to 100 decides what the legacy bank holds of its tax number, by the table below. A number that fails is the customer's number of R7 with its last digit raised by one, and 9 made 0. A number spelled with hyphens is that number with a hyphen before each group of three digits, counted from the right: `49-091-850`, `136-410-132`. A text is `applied for` and the customer number, such as `applied for C000123`: Fineract takes no key twice. Without dirty data every customer has the number of R7. | MG roadmap, item MG6 and section 7, row 20; ADR 0010 point 34; PE4 R9 and R10 | Tests; live checks |
| R20 | **The order and the text of a plan** add to LG3 R16 and R18. First `change-rate`, when the plan has it. Then the steps that open customers. Then each account's steps, in the order of the account numbers: its opening or its `apply-account`; its release; its transactions; then its `undo`, or its dated deposit or withdrawal of R17; then its `block`, its `close-paid` or its `close`. A `post-interest` is its account's only step of its date. Last the `tax-number` steps, in the order of the customer numbers. A dated step ends with the word `dated` and its date. The lines are in the table below. A plan has no other kind of line. | LG3 R16 to R18 | Tests |
| R21 | **The same bank.** The tooling's tests hold the SHA-256 of the texts of the migration bank's first 60 plans, as they hold the default bank's (LG3 R19). The default bank's figure changes once, with R8. A plan of the migration bank is not a plan of the default bank with steps added: its customers, its names and its amounts are those of 300 customers. As at its last business date the migration bank has at least two records of each kind (R30). If it comes out with fewer of one, a chance of R11, R18, R19 or R26 changes, by a change to this spec. | LG3 R19; LG roadmap, principle 3 | Tests |

The fate of an ordinary account in use (R11):

| Draw | Fate | Rule |
|---|---|---|
| 1 to 2 | Long unused | R12 |
| 3 to 5 | Closed with interest, and with one chance in 2 closed with a balance | R13 |
| 6 to 8 | Blocked | R14 |
| 9 | Never activated | R15 |
| 10 to 13 | Undone | R16 |
| 14 to 17 | Back-dated | R17 |
| 18 to 100 | None | |

What the legacy bank holds of an ordinary customer's tax number (R19):

| Draw | What it holds | Kind |
|---|---|---|
| 1 to 5 | Nothing: the plan has no step `tax-number` for the customer. | `no-tax-number` |
| 6 to 8 | A number that fails the check. | `tax-number-fails` |
| 9 to 16 | The number, spelled with hyphens. | `tax-number-spelled` |
| 17 to 18 | A text that is no number. | `tax-number-text` |
| 19 to 100 | The number of R7. | |

The lines of a plan that MG6 adds (R20). The first shows a line of the default bank. The others show the form only.

| Step | Line |
|---|---|
| Gives a tax number | `GEN-20261101-00329 tax-number C000001 <the tax number, as text, to the end of the line>` |
| Changes a rate | `GEN-20261116-00001 change-rate SNZD 4.38` |
| Opens a customer, dated | `GEN-20261101-00057 open-customer C000057 person <given name> <family name> dated 2025-06-17` |
| Opens an account, dated | `GEN-20261101-00371 open-account 99-0001-0000614-000 C000057 SNZD dated 2025-06-17` |
| Deposit or withdrawal, dated | `GEN-20261119-00042 withdrawal 99-0001-0000614-000 120.00 NZD dated 2026-11-12` |
| Applies for an account | `GEN-20261103-00012 apply-account 99-0001-0003206-001 C000310 SUSD` |
| Undoes a transaction | `GEN-20261119-00043 undo 99-0001-0000614-000 GEN-20261105-00017` |
| Blocks an account | `GEN-20261109-00031 block 99-0001-0000614-000 debits` |
| Pays out and closes | `GEN-20261112-00027 close-paid 99-0001-0000614-000` |
| Posts interest to a closed account | `GEN-20261201-00015 post-interest 99-0001-0000614-000` |

### Booking the new steps

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **Looks and requests.** `book` carries out the new kinds of step as it carries out LG3's: it looks, sends nothing for a step that is as planned, carries out a step that is missing, and stops at one that is different (LG3 R25 to R28). The looks and the requests are in the two tables below. Beside the reads of LG3 R22, `book` reads `GET /codes/name/Customer%20Identifier/codevalues`, for Fineract's id of the value `IRD number`. It is refused when the value is missing, and says that `load` comes first. | LG3 R22 and R25 to R28 | Tests |
| R23 | **A dated step is booked on `D` with its own date.** For a customer it is the activation date and the date on which it was submitted. For an account it is the three dates of LG3 R26. For a transaction it is the transaction date, and the search of the look asks for that date and not for `D`. Fineract records `D` as the date on which each was booked (LG6 R11 and R12). The look at a customer compares the activation date with the step's date. | LG3 R25 and R26; LG6 R11, R12 and R75 | Tests |
| R24 | **The business date before** (LG3 R23). When the last step of the plan before is a `tax-number`, a `block`, a `close-paid`, an `undo`, a `post-interest`, an `apply-account` or a `change-rate`, the look is that step's own, of the tables below. | LG3 R23 | Tests |

The look of each new kind of step (R22). A field of Fineract's answer is named as Fineract names it. Any other answer than "missing" or "as planned" is different.

| Step | The look | Missing when | As planned when |
|---|---|---|---|
| `tax-number` | `GET /clients/{id}/identifiers`, with Fineract's id of the customer, from the look at the customer or from `GET /clients/external-id/{customer number}`. | No entry has the `documentType.name` `IRD number`. | One has it, and its `documentKey` is the step's text. |
| `change-rate` | `GET /savingsproducts/{id}`, with the id that the reads of LG3 R22 gave. | `nominalAnnualInterestRate` is the rate of LG2 R7. | It is the step's rate. |
| `apply-account` | `GET /savingsaccounts/external-id/{account number}` | The refusal `error.msg.resource.not.found`. | `clientId` and `savingsProductId` are the plan's, and `status.id` is 100. |
| `undo` | `GET /savingsaccounts/external-id/{account number}/transactions/external-id/{reference}` | `reversed` is false. | `reversed` is true. |
| `block` | `GET /savingsaccounts/external-id/{account number}` | `subStatus.none` is true. | Of `subStatus.block`, `blockDebit` and `blockCredit`, the one of the step's word is true. |
| `close-paid` | The same read. | `status.id` is 300. | `status.id` is 600, and `timeline.closedOnDate` is `D`. |
| `post-interest` | The search of the account's transactions of `D` (LG3 R25). | No entry has the kind of transaction `interestPosting` with `reversed` false. | One has. The plan knows no amount of it (LG3 R11). |

The requests of each new kind of step (R22). The bodies are under "Routes and wire shapes".

| Step | Requests |
|---|---|
| `tax-number` | `POST /clients/{id}/identifiers` |
| `change-rate` | `PUT /savingsproducts/{id}` |
| `apply-account` | `POST /savingsaccounts`, and no more. |
| `undo` | `POST /savingsaccounts/external-id/{account number}/transactions/external-id/{reference}?command=undo` |
| `block` | `POST /savingsaccounts/external-id/{account number}?command=block`, `blockDebit` or `blockCredit`, with the step's generator reference as `reasonForBlock`. |
| `close-paid` | `POST /savingsaccounts/external-id/{account number}?command=close`, with `withdrawBalance` true and the payment type of LG3 R22. |
| `post-interest` | `POST /savingsaccounts/external-id/{account number}?command=postInterest`, with no body. |

### Impossible states

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R25 | **Two impossible states**, each a balance that Fineract's API never makes. **Below zero**: the balance of an account on a product with no overdraft is an amount below zero. **A fraction**: a balance has a digit in the first decimal place beyond its currency's. Each is written into the one column in which Fineract keeps an account's balance, and into nothing else: no transaction and no journal entry is written. So Fineract's own books then differ: the account's transactions do not add up to its balance, and the accounts do not add up to the GL account for customer deposits (LG6 R82). The roadmap's third state, a closed account with a balance, needs no such write (R13). | MG roadmap, item MG6 and principle 10; [../overview.md](../overview.md), section 4.6; ADR 0004 point 17; ADR 0010 points 21 and 23 | Tests; live checks |
| R26 | **Which accounts.** For each ordinary account that is in use, has no fate, and was opened on or before `D`, a draw from 1 to 100 that names the account number decides. With 1 or 2 the account is below zero, by an amount drawn from 0.01 to 500.00. With 3 or 4 it has a fraction, of a draw from 1 to 9 in the first decimal place beyond its currency's. With any other it has neither. So what `corrupt` writes follows from the input and `D` alone, and an account that is chosen as at one date is chosen as at every later one. An input without dirty data has no impossible state. | LG3 R3 and R4; MG roadmap, section 7, row 12 | Tests |
| R27 | **The verb `corrupt`** writes the impossible states of the bank it is told, as at the business date that Fineract closed last: `dotnet run --project legacy/src/Tooling -- corrupt migration`. It reaches Fineract as `book` does (LG3 R21), and it needs Docker, as `backup` does. It is refused, and writes nothing, when the input has no dirty data, when Fineract has no closed business date or one before the input's first business date, and when the last step of the plan of `D` is not as planned (R5). Then, for each account of R26 in the order of the account numbers, one at a time: it reads the account by its account number, and sends nothing when the balance is as planned: the amount of R26 below zero, or a balance that has the fraction of R26. Otherwise it writes, by one statement, and writes one line that names the account and its kind. A second `corrupt` changes nothing and says so. A statement that changes no row or more than one row, and a failure of Docker, stop it with the exit code `1`: what it wrote stays, and the next `corrupt` goes on. | MG roadmap, item MG6; LG3 R25 and R29 | Tests |
| R28 | **The one place that writes to Fineract's database.** A statement of `corrupt` is run by `psql` inside the database server's container, through Compose, as the tooling already runs `createdb` and `pg_dump` (LG1 R23 and R29). It is one of the two statements under "Routes and wire shapes": an `UPDATE` of the column `account_balance_derived` of `m_savings_account`, for the one row whose `external_id` is the account number. Below zero sets the amount. A fraction sets the balance, cut to the currency's decimal places, plus the fraction, so that a second run gives the same. The text of a statement holds an account number, which has digits and hyphens only (LG2 R20), and an amount written from a decimal. Nowhere else does the tooling, or anything in the repository, write a row of Fineract's database by a statement, and nothing reads one but `backup`. Two other verbs work on the databases whole: `start` creates them when they are not there (LG1 R23), and `restore` drops them, creates them again and loads a backup into them (LG1 R29). Fineract's own check of the row's version is not touched: the column `version` stays. | MG roadmap, principle 10; LG roadmap, principle 1; LG1 R23 | Tests; review |
| R29 | **After `corrupt`.** Fineract serves a written balance as it is, with six decimal places, in the read of the account and in the list (LG6 R82). An advance with no interest due leaves it. But Fineract works an account's balance out again from its transactions whenever it books money on the account or works out its interest: a deposit, a withdrawal, `postInterest` and `calculateInterest` each put a written balance right, and say nothing of it (LG6 R83). So `corrupt` is the last write to a bank. `rebuild` calls it last (R32). The advance of a first day of a month after it would undo it for every active account. What an extract needs written to Fineract, which is each account's interest as at one date (MG roadmap, section 7, row 13), is written before `corrupt`: the last advance of `rebuild` is made with `calculate-interest` ([MG4](mg4-the-extract.md) R13). The extract itself writes nothing, and so leaves what `corrupt` wrote (MG4 R8). Business that goes on after it puts right each account that it touches, but Fineract refuses a hold on a balance below zero (LG6 R82), and a booking stops there. So `extend`, which carries a bank on for a parallel run, asks for `calculateInterest` of each account of R26 before it books anything: every impossible state is then gone, and the baseline is ended ([MG8](mg8-the-parallel-run.md) R11). The parallel run compares those accounts like any other. | MG roadmap, section 7, rows 12 and 13; LG6 R82 and R83 | By hand; live checks |

### The dirty data list

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R30 | **The dirty data list** says what was made, as at the close of a business date `D`: what the plans from the first business date to `D` booked, and what `corrupt` writes as at `D`. It is a calculation of the generator, from the input and `D` alone, and asks nothing of Fineract. It has one line for each record of each kind, in the order of the table below, and within a kind in the ordinal order of the text. A line is the word of the kind, the customer number or the account number, and what the table names besides, separated by one space, and ends with a line feed. A record is in every kind that is true of it. The list of an input without dirty data is empty. | MG roadmap, item MG6: "A list of what was made" | Tests |
| R31 | **The verb `dirt <business date>`** writes the dirty data list of the bank it is told, as at that date, to standard output, and exits with `0`: `dirt 2026-12-05 migration`. Like `plan` it asks nothing of Docker and of Fineract and reads no password store (LG3 R20), and its arguments are checked as `plan`'s are. The list is for the tooling's own tests, for its live checks, and for a hand that looks for an account of one kind. **The migration tool is never given it.** Nothing under `src/` or `tests/` reads it, no command of the bank takes it, and no later item passes it on: the data profile has to find the dirty data in what Fineract holds (MG2). | MG roadmap, item MG6 and closing demo, steps 3 and 9; MG roadmap, principle 1 | Tests; review |

The kinds of dirty data (R30), in the order of the list:

| Word | A record is | Beside its number, the line names | Made by |
|---|---|---|---|
| `rate-changed` | An account on `SNZD` that was opened before the rate changed, once it has changed. | Its rate, `3.65`. | R10 |
| `long-unused` | An account with that fate. | The day it is dated. | R12 |
| `closed-with-interest` | An account that was paid out and closed, and was not posted interest afterwards. | Its closing date. | R13 |
| `closed-with-balance` | An account that was paid out and closed, and was posted interest afterwards. | Its closing date. | R13 |
| `blocked` | An account that was blocked. | `all`, `debits` or `credits`. | R14 |
| `never-activated` | An account that was applied for and left. | | R15 |
| `undone` | An account with a transaction that was undone. | The generator reference of the transaction. | R16 |
| `back-dated` | An account with a transaction that was booked on a later business date than its date. The one deposit of a long unused account is such a transaction too. | The generator reference of the transaction. | R12, R17 |
| `same-person` | A customer that is a second number. | The customer number of the first. | R18 |
| `no-tax-number` | A customer with no tax number. | | R18, R19 |
| `tax-number-fails` | A customer whose tax number fails the check. | | R19 |
| `tax-number-spelled` | A customer whose tax number is spelled with hyphens. | | R18, R19 |
| `tax-number-text` | A customer whose tax number is a text. | | R19 |
| `below-zero` | An account whose balance was written below zero. | The amount, with `-` before it. | R25 to R27 |
| `fraction` | An account whose balance was given a fraction. | The fraction, such as `0.004`. | R25 to R27 |

Interest earned and not yet posted, and holds in place, are in every bank since LG3 and LG4, and are no kind here.

### `rebuild`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R32 | **`rebuild` builds the bank it is told.** With no input word it builds the default bank, as LG4 R18 says. With input words it builds that bank over its stretch (R4): `rebuild migration`. For every input the last advance is made with `calculate-interest` (MG4 R13). For an input with dirty data it calls `corrupt` after the last advance, as its last operation. Its last lines name the bank by its four values, the first and the last business date of the stretch and the business date Fineract then has, and, for an input with dirty data, each kind of the dirty data list as at the last business date with the number of its records. The baseline of an input is what `rebuild` leaves for it when it exits with `0`. A rebuild that stops is as LG4 R19 says. This changes LG4 R18 and R20. | MG roadmap, closing demo, step 3; LG4 R18 to R20 | Tests; by hand |

### The control report

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R33 | **A report of whatever Fineract holds.** The control report still knows nothing of the generator (LG5 R2): it reads no input, no plan and no dirty data list. What changes is that it no longer refuses or misreads a bank that is not clean. Its form gets the number `2`. This changes LG5 R7, R15, R17, R18 and R20, and the report of every bank: the figure that the live check of LG5 R24 holds for the baseline changes on purpose. | MG roadmap, item MG6: "The control report of a bank with dirty data"; LG5 R2 and R19 | Tests; live checks |
| R34 | **Form 2.** Four things differ from form `1` (LG5 R18). (1) The first line is `control-report 2`. (2) After `customer-numbers`, one line `tax-numbers`, always: the number of customers that have an identifier of the type `IRD number`, whatever its text. The report reads `GET /clients/{id}/identifiers` for each customer, after the list of customers. It takes the name of the type from the reference data, as it takes the chart (LG5 R2). (3) After the lines `accounts`, one line `blocked` for each of Fineract's sub-statuses that occurs and is not `none`: the sub-status, which is `subStatus.code` without the beginning `SavingsAccountSubStatusEnum.`, and the number of accounts that have it. The list of accounts gives it. (4) A line `check` of a check that differs ends with what it compared: for `trial-balance`, `deposits` and `movements` the two figures, in the order in which LG5 R16's table names them, and for `running-balances` the `glCode` of each GL account whose two figures differ. A report with no customer has 37 lines. | LG5 R16 to R18; LG6 R72 and R73 | Tests |
| R35 | **An amount with more decimal places than its currency** is written as Fineract holds it: with the decimal places of its currency, and with more, up to six, as far as they are not zeros: `4919.204`. The report still rounds nothing, and it is no longer refused for such an amount. A currency that the currency table does not have is still a refusal. This changes LG5 R7. | ADR 0004 point 17; LG5 R7; LG6 R13 and R82 | Tests |
| R36 | **A report whose checks differ.** The whole text is written, as before, and standard error names each check that differs (LG5 R17). The verb then exits with `3`, which no other verb uses: `0` says that the report was made and every check agrees, `3` that it was made and a check differs, and `1` that it was not made. A report in which a check differs says by how much. A bank in which one differs is still looked into before anything is taken from it: for the migration bank the looking is the data profile, and the difference of `deposits` and of `movements` in a currency is, added up over the accounts that `corrupt` wrote in it, what each account's transactions give less the balance that was written. A batch takes control totals from a report in which `deposits` or `movements` differs, and refuses one in which `trial-balance` or `running-balances` does ([MG9](mg9-transform-and-package.md) R21; MG roadmap, section 7, row 24). This changes LG1 R19 and LG5 R17 and R20. | LG5 R17 and R20; MG roadmap, principle 7 and section 7, row 24 | Tests |
| R37 | **Running balances are read by date.** For each GL account of the chart the report first reads the one journal entry that is latest by date among those dated up to `D`, and then, among the entries of that date, the one with the highest id, with its running balance. That entry carries the balance of its GL account also in a bank that holds back-dated entries, where the entry with the highest id of all does not (LG6 R43 and R81). The check `running-balances` compares it as before. This changes LG5 R5 and R15, as LG5 said the first bank with back-dated entries would. | LG5, "What these rules do not see"; LG6 R43 and R81 | Tests; live checks |

### What LG6 gains, and what stays by hand

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R38 | **What LG6 gains.** Eleven rules are added to LG6 for this spec, in the form of LG6 R1 to R8. Their texts are in the table below. R73 to R81 each get a behaviour check on check customers and check accounts. R82 and R83 are seen by hand, in the form of LG6 R46 to R53: a check does not write to Fineract's database (LG6 R4). All were seen on 2026-12-30 ("What this spec takes from Fineract as seen"). The rules are added, and their checks are run against a baseline, in the first step of the build, before any code of this spec relies on them. If a check sees anything else than its rule says, the rule and the rules of this spec that cite it are corrected in the same change, and the user is told (LG6 R8). | MG roadmap, item MG6 and principle 10; LG roadmap, principle 8; LG6 R1 to R8; CH10 R8, as the pattern | Behaviour checks |
| R39 | **One more check product.** The check of R74 needs a product whose rate it may change. It is `KRNZ`, "Check product, rate changed (NZD)", made as `SNZD` is (LG6 R5). Its check changes its rate at each run, between `3.65` and `4.38`, and no other check uses it. The check of R73 uses the type `IRD number`, with keys that begin with `CHK-I-`. These add to LG6 R4 and R5. | LG6 R4 and R5 | Behaviour checks |

The rules that LG6 gains (R38). Within these texts a rule id with no spec before it is LG6's own, as it will stand there.

| Id | Rule |
|---|---|
| R73 | **A client identifier.** Fineract's code `Customer Identifier` has four values, and `POST /codes/{id}/codevalues` adds one. A second value of one name is refused, with the status `403` and `error.msg.code.value.duplicate.label`. `POST /clients/{id}/identifiers` with a `documentTypeId`, a `documentKey` and the `status` `Active` gives a customer an identifier. The key is any text of 1 to 50 characters, spaces and hyphens among them. A blank key is refused, with the status `400` and the entry `validation.msg.clientIdentifier.documentKey.cannot.be.blank`. A key of 51 characters is refused, with `403` and `error.msg.clientIdentifier.unknown.data.integrity.issue`. A second identifier of one type for one customer is refused, with `403`, `validation.msg.domain.rule.violation` and the entry `error.msg.clientIdentifier.type.duplicate`. The same key of the same type for a second customer is refused, with `403`, the same error code and the entry `error.msg.clientIdentifier.identityKey.duplicate`: `49091850` twice is refused, and `49-091-850` beside it is taken. A request without `status` is a failure, with the status `500` and no error code. `GET /clients/{id}/identifiers` lists a customer's identifiers, each with `documentType.name`, `documentKey` and `status`, and an empty array for a customer with none. It names the customer by Fineract's id: the same path with `external-id/{customer number}` is a failure with the status `404`. The read of a customer does not show its identifiers. A refused request uses up an id. |
| R74 | **A product's rate and its accounts.** `PUT /savingsproducts/{id}` with `nominalAnnualInterestRate` changes the rate of the product. An account keeps the rate with which it was opened, as its own `nominalAnnualInterestRate`, and earns at it for all its days. An account that is opened afterwards has the new rate. Two accounts on one product that each held 10,000.00 from 2026-11-01, one opened before a change from 3.65 to 4.38 and one after, were posted 30.00 and 36.00 for November. The rate of an account that is approved cannot be changed: `PUT /savingsaccounts/external-id/{account}` is refused, with the status `400` and the entry `validation.msg.savingsaccount.modify.not.in.submittedandpendingapproval.state`. |
| R75 | **A customer and an account dated long before.** Fineract takes a customer whose dates are before every business date the bank has had, back to the opening date of its office, and an account of that customer with such dates, and a deposit on it. A customer dated before the office was opened is refused, with the status `400` and the entry `error.msg.clients.activationDate.cannot.be.before.office.activation.date`. An account that is submitted before its customer's activation date is refused, with `400` and the entry `validation.msg.savingsaccount.summital.cannot.be.before.client.activation.date`. One `postInterest` posts every month since: an account on `SUSD` that held 1,000.00 from 2025-03-11 was posted 21 months of interest, each with its tax, by one request on 2026-12-06, in 0.7 seconds, with ids in no order (R20). |
| R76 | **The last active transaction date.** An account's `lastActiveTransactionDate`, in its read and in the list of accounts, is the `date` of its latest deposit or withdrawal that is not undone. An interest posting, a tax, a hold and a release do not move it. An account that has none of the two, because nothing was booked on it or because all of it was undone, shows the date on which it was activated. An account that was never activated has no such date. |
| R77 | **A blocked account, a hold, and what goes on.** On an account that is blocked, for all, for debits or for credits (R72), `postInterest` posts the interest and the tax, `calculateInterest` is answered, a hold is taken, and a hold is released. `close` of a blocked account is refused, with the status `400` and the entry `validation.msg.savingsaccount.account.is.in.blocked.state`. `close` of an account with a hold in place is refused, with `400` and the entry `validation.msg.savingsaccount.amount.is.on.hold.release.the.amount.to.continue`. `close` with `withdrawBalance` true of an account that holds nothing closes it and adds no transaction. |
| R78 | **A hold stops neither a back-dated transaction nor an undo.** On an account with a hold in place that was made on the business date, a deposit and a withdrawal dated earlier are booked, and an earlier deposit and an earlier withdrawal are undone, as long as the balance stays at zero or above at every transaction (R36). |
| R79 | **Interest posted to a closed account.** `postInterest` on an account that was paid out and closed (R23), when a month in which it held money has ended without a posting, posts that month's interest and withholds its tax, dated the first day of the next month. The account stays closed, and its balance is then the interest less the tax: 5.44 for an account that held 5,000.00 from 2026-11-20 at 4.38%. It takes no withdrawal (R71). A second `postInterest` changes nothing. Before the month has ended, `postInterest` on a closed account posts nothing (LG3). An advance sends `postInterest` to active accounts only (LG4 R10), so this happens when something asks for it. |
| R80 | **An account that was never approved.** An account that was created and not approved has the `status.id` 100 and the state `submitted.and.pending.approval`. It is in the list of accounts, with a balance of zero and no date in its `summary`. A deposit to it is refused as R71 says. `postInterest` on it is answered and posts nothing. |
| R81 | **The journal by date.** `GET /journalentries` with `orderBy=entry_date` and `sortOrder=DESC` gives the entries of the latest date first. Within one date they are in no order of their ids. `orderBy=entryDate` is a failure, with the status `500`. After the job `ACC_RBAL` has run, the entry of a GL account that is latest by date, and has the highest id among those of that date, carries the figure of Fineract's report `Trial Balance Table` as its running balance: this held for each of the eight GL accounts with an entry, in a bank where on four of them the entry with the highest id was not the latest by date. It makes R43 a rule for every GL account. |
| R82 | **A balance written into Fineract's database is served.** Seen by hand. After `account_balance_derived` of an account was set to -37.50, the read of the account and the list of accounts gave `accountBalance` and `availableBalance` as `-37.500000`, at once and without a restart. A balance set to 4,919.204 was given as `4919.204000`. Nothing else of the account changed: its transactions and its `interestNotPosted` were as before. A hold on the account was refused, with the status `400` and the entry `validation.msg.savingsaccount.insufficient.balance`, and a block was taken. An advance with no interest due left both balances. *Why no check: a check does not write to Fineract's database (R4). The live checks of MG6 hold it on a migration bank.* |
| R83 | **Fineract works a written balance out again.** Seen by hand. On four accounts whose balance had been set to -37.50: `calculateInterest` on one, `postInterest` on one and a deposit of 1.00 on one each left the balance that the account's transactions give, 7,970.95, 12,250.61 and 2,795.46, with no word of the change. The fourth, which got a hold that was refused and a block, kept -37.50. *Why no check: as R82, and after it the bank is not what `rebuild` built.* |

### Live checks, time and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R40 | **Which bank a live check meets.** The live checks of LG2 to LG5 hold figures of the default bank, and the behaviour checks need a baseline of it (LG6 R3). A second variable, `MYBANK_LEGACY_TEST_BANK`, says which bank Fineract holds: it is not set, or holds `default`, for the default bank, and holds `migration` for the migration bank. With `migration`, the live checks of LG2 to LG5 and the behaviour checks are skipped, with a reason that names the variable, and the live checks of MG6 run. Without it the live checks of MG6 are skipped in the same way. The live checks of LG1 run for both. Any other value fails every live check. This changes LG1 R4. | LG1 R4; LG6 R2 and R3 | Live checks |
| R41 | **Live checks of the migration bank.** They are run against a Fineract that `rebuild migration` built, and write nothing. They show that the real Fineract holds each record of the dirty data list as its kind says, that it answers in the shapes the canned responses have, and that the control report is what R34 to R37 say of such a bank. One holds the SHA-256 of that report's text (LG5 R19), of a bank that was built since the last advance of `rebuild` asks for the interest of every account (MG4 R13). | LG roadmap, principle 7; MG roadmap, principle 5 and closing demo, step 11 | Live checks |
| R42 | **How long.** A rebuild of the migration bank is expected to take about 35 minutes, from what LG3 R32 and LG4 R21 saw of a step: about 8 minutes for the first business date, half a minute for a later one, a minute and a half for the interest of 2026-12-01, as much again for the interest of every account in the last advance (MG4 R32), and 2 minutes for a first `start`. Its control report is expected to take about 3 minutes: one search for each of some 480 accounts, and one read of identifiers for each of some 400 customers, which was seen to take 0.15 seconds. A rebuild of the default bank grows by the 137 tax numbers, about half a minute. These figures are expected, not tested. They are measured by hand and written into `legacy/README.md`. If a rebuild of the migration bank takes more than an hour, its size changes, by a change to R2. | MG roadmap, section 7, row 11; LG3 R32; LG4 R21; LG5 R23 | By hand |
| R43 | **Documents.** `legacy/README.md` says: what an input word is, and the words of the migration bank; that every customer has a tax number and where Fineract holds it; the kinds of dirty data, in one table; what `dirt` and `corrupt` do, that `corrupt` writes to Fineract's database and is the last write to a bank, and what puts its work right; that `rebuild migration` removes the bank that is there; form `2` of the control report and the exit code `3`; the variable of R40; and how long a rebuild and a report of the migration bank were seen to take. LG1 R19 and R33 name fourteen verbs, and since MG8, which added `extend`, fifteen. The other documents change as the table at the end of this spec says. | MG roadmap, section 9 | Review |

What this spec takes from Fineract as seen. Everything below was seen on 2026-12-30, on the two pinned images, on a Fineract started for the purpose from a backup of a baseline and thrown away afterwards. The baseline itself was only read: its control report had the SHA-256 that the live check of LG5 holds, and `backup` took its dumps. The copy listened at another port and had a volume of its own. Requests were sent by hand, by scripts that are not in the repository, on customers and accounts opened for the purpose, with four exceptions, each of which a behaviour check cannot make: the rate of `SNZD` was changed; five accounts of the generator had their balance written in the database; four of those were then sent commands through the API; and the copy was advanced twice, from 2026-12-06 to 2026-12-08. Each observation that a rule relies on is one of R73 to R83.

- **Identifiers** (R6, R8, R18, R19): as R73 says. The value `IRD number` got the id 23. The three identifiers that were created got the ids 1, 4 and 5, with two refusals between them.
- **The rate** (R10): as R74 says. An account can also be given a rate of its own when it is created, by `nominalAnnualInterestRate` in the request: 7.3 was taken on a product with 4.38. The plan does not do that.
- **Dated long before** (R12): as R75 and R76 say. What an account with no deposit shows, and one whose deposit was undone, was seen when the check of R76 was written: this spec had said that such an account has no date. Before its interest was posted, the account showed 32.28 of interest earned and not posted, as at the business date.
- **Blocks** (R14): as R77 says, on one account for each of the three commands, each with 10,000.00 from 2026-11-01: each was posted 36.00 and 6.30.
- **Closing** (R13): as R79 says. An account with 5,000.00 from 2026-11-01 that had its interest posted was closed with a `closedOnDate` three days before the business date, and its withdrawal was dated that day. The withdrawal that `close` adds has no external id. An account that was closed on the day of its one deposit, and one whose interest rounded to zero, were each posted an interest of zero when they were asked for it: so the look of `post-interest` finds a posting whatever the interest was.
- **Never approved** (R15): as R80 says. `reject` of such an account gave it the `status.id` 500 and the state `rejected`. The plan does not reject.
- **No balance below zero through the API** (R25). An account on `SUSD` with 10,000.00 from 2026-11-01 and 5,000.00 from 2026-11-11 was posted 20.00 and 3.50, and paid out all but 5,000.00. An undo of the second deposit, which the balance covered and the posting made anew would not have, was refused as LG6 R36 says. Fineract checks after it has worked the interest out again.
- **Written balances** (R25 to R29): as R82 and R83 say. With four accounts in NZD written to -37.50, the control report gave `deposits` and `movements` as differing for NZD, by 32,198.87, which is the four balances and four times 37.50, and every check of USD but `running-balances` as agreeing. With one balance given a fraction of 0.004, form `1` of the report was refused, and named the account.
- **The control report of a bank with dirty data** (R33 to R37). On the copy, after the writes through the API above and an advance, form `1` was made in 36 seconds. `trial-balance`, `deposits` and `movements` agreed for both currencies. `running-balances` differed for both: the entry with the highest id of `2010-NZD` was dated 2026-11-01 and carried 864,369.74, where the figure was 2,473,076.73. Read as R37 says, every GL account with an entry gave the figure of Fineract's report. An undone hold left the sum of the amounts on hold 100.00 above the holds less the releases (LG6 R38): the report has no check of that, and the plan undoes no hold.
- **Under a hold** (R16, R17): as R78 says.

What these rules do not see:

- **Whether a tax number is a real person's.** A number of R7 has the form of an IRD number and passes its check. Inland Revenue may have given it to someone. It stands beside a name that a draw made, and nothing leaves the machine. The examples under the rules are those of Inland Revenue's own specification (PE4 R9).
- **A bank the tooling was told wrongly.** R5 finds another input at the first look. It does not find a bank that was built with the right words and then written to by something else: once anything but `rebuild` has written to Fineract it is not the baseline (LG roadmap, principle 2).
- **What a cleansing rule makes of each kind.** The list does not say. [MG2](mg2-data-profiling-and-the-mapping-spec.md) does. An account that keeps an old rate goes under a product of that rate (`CR5`). Closed accounts are left out: those with interest that was never posted by `CR2`, and those with a balance by `CR3`, which brings the balance as a liability of the bank. A blocked account gets an account freeze, one on credits alone a freeze on all activity (`CR6`). An account that was never activated is left out (`CR4`). A balance below zero, and one with a fraction, are taken from the transactions (`CR7`). A tax number that is spelled with hyphens is read without them (`CR9`), and one that is missing, fails or is a text gives no tax data (`CR10`). One person who is a customer twice stays two customers (`CR11`). Accounts that are long unused, and undone and back-dated transactions, need no rule.
- **A second person who is found by nothing.** Two customers of R18's second form share two names and nothing else, and two unrelated customers may share both names too (LG3 R7). The dirty data list says which pairs are one person, and a data profile can only suspect: in the migration bank all seven pairs are among 50 customers who share a name, and two of them share a tax number too ([MG2](mg2-data-profiling-and-the-mapping-spec.md) R14).
- **A last active transaction date that is the date of activation** (LG6 R76). Fineract does not say which of the two an account shows. An account that nothing was ever booked on and one that got a deposit on its first day look the same.
- **The amount on hold of a blocked account.** R14 leaves a hold in place for good. Whether the new core takes a hold on an account that is frozen for all activity is MG3's.
- **Other columns.** `corrupt` writes one column. A status, a currency or a hold written into the database was not tried and is not made.
- **Fineract's cache.** A written balance was served at once (R82). Whether every figure of Fineract is read from the database at each request was not looked into.
- **Interest on a written balance.** Fineract worked the balance out again before it worked out interest (R83), so no interest was seen on an amount below zero.
- **An account that becomes dormant in the month of a parallel run.** R12 draws from 300 to 600 days, and a draw of less than 330 gives an account that the new core makes dormant up to a month after the first close. In the migration bank no long unused account has such a draw: each was unused for more than a year when it was loaded.
- **A year of 366 days.** The dated accounts of R12 cross no 29 February: the earliest day is in March 2025. Fineract counts every day as one of 365, a 29 February too (LG6 R87).
- **A larger bank, and the speed on another machine** (R42). The control report still asks one request for each account and now one for each customer.
- **`load` after the rate has changed** (R10). It refuses the bank and cannot say that the difference is the plan's.
- **Two `corrupt`s at once**, and a `corrupt` beside a `book`. Neither is guarded against (LG3 R30).

## Domain types

All in `Tooling`, and all the tooling's own.

| Type | What it is | What it keeps |
|---|---|---|
| `BankInput` | The seed, the first business date, the customers, and whether the bank has dirty data (R1). | It exists only with values inside the limits of R1. The default bank and the migration bank are two values of it, each written once (R2). |
| The input words | The arguments of a command that name an input, and for `rebuild` a last business date (R3, R4). | They give one input or none. A word is read once, and `migration` stands alone. |
| `TaxNumber` | An IRD number that passes, made from a base (R7). | Its text has eight or nine digits and no zero before them. Reading its text by PE4 R9's steps gives the same number. A base with no check digit gives none. |
| What the bank holds of a tax number | Nothing, the number, the number with a wrong last digit, the number spelled with hyphens, or a text (R18, R19). | Its text, when it has one, is 1 to 50 characters. No two customers of a bank have the same text. |
| A fate | None, or one of the six of R11's table, with what its rule draws: a day, a closing date, a word of a block, the date of its step. | An account has one at most. Only an ordinary account in use has one. |
| A step | LG3's, with the new kinds of R20 and, for a dated step, its date. | Its line of text is the form of R20 for its kind. A dated step's date is before the date of its plan and not before the opening of its account. |
| The plan of a business date | LG3's. | The order of R20. No withdrawal, no hold, no undo and no dated withdrawal takes the planned available below zero at any step (R16, R17). |
| An impossible state | An account, and the amount below zero or the fraction (R26). | The amount is below zero by 0.01 to 500.00. The fraction is one digit, not zero, in the first decimal place beyond the currency's. |
| The dirty data list | The records of each kind as at a business date (R30). | The kinds in the order of R30's table, the lines of a kind in ordinal order. The same input and date give the same text. |
| The control report | LG5's, in form `2` (R34 to R37). | A check that differs holds what it compared. |

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-30, and the canned responses of `Tooling.Tests` are made from them. Paths are below the base address of LG1 R9. An error body has the shape LG1 gives. The requests of LG3's steps, of an undo, of a block and of `postInterest` are in LG3, LG4 and LG6.

What `load`, `book` and the control report read beyond LG2, LG3 and LG5:

| Request | Body of the answer, as far as it is read |
|---|---|
| `GET /codes/name/Customer%20Identifier` | `{"id":1,"name":"Customer Identifier","systemDefined":true}` |
| `GET /codes/name/Customer%20Identifier/codevalues` | `[{"id":1,"name":"Passport","position":1,"active":true,"mandatory":false}, … ,{"id":23,"name":"IRD number","position":5,"active":true,"mandatory":false}]` |
| `GET /clients/138/identifiers` | `[{"id":1,"clientId":138,"documentType":{"id":23,"name":"IRD number"},"documentKey":"49091850","status":"clientIdentifierStatusType.active"}]`. For a customer with none, `[]`. |
| `GET /savingsproducts/1` | The product as LG2 gives it. The look of `change-rate` reads `nominalAnnualInterestRate`, a number with six decimal places. |
| `GET /savingsaccounts/external-id/{account number}` | The account as LG3 gives it, with `subStatus`, shown below, and `nominalAnnualInterestRate` and `lastActiveTransactionDate`. |
| `GET /journalentries?glAccountId=3&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=entry_date&sortOrder=DESC` | `{"totalFilteredRecords":1196,"pageItems":[ … ]}`, with one entry in the shape LG4 gives. The report reads its `transactionDate` (R37). |
| `GET /journalentries?glAccountId=3&fromDate=2026-12-05&toDate=2026-12-05&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true` | The same shape: the entry with the highest id of that date, with `organizationRunningBalance` and `runningBalanceComputed` (R37). |

What `load` and `book` write beyond LG2 and LG3:

| Request | Body sent | Body of the answer |
|---|---|---|
| `POST /codes/1/codevalues` | `{"name":"IRD number","position":5,"isActive":true}` | `{"resourceId":1,"subResourceId":23}` |
| `POST /clients/138/identifiers` | `{"documentTypeId":23,"documentKey":"49091850","status":"Active"}` | `{"officeId":1,"clientId":138,"resourceId":1}` |
| `PUT /savingsproducts/1` | `{"nominalAnnualInterestRate":4.38,"locale":"en"}` | `{"resourceId":1,"changes":{"nominalAnnualInterestRate":"4.38","locale":"en"}}` |
| `POST /clients`, dated | As LG3 gives it, with the step's date as `activationDate` and `submittedOnDate`. | As LG3 gives it. |
| `POST /savingsaccounts`, `approve` and `activate`, dated | As LG3 gives them, with the step's date in each. | As LG3 gives them. |
| `POST …/transactions?command=deposit`, and `withdrawal`, dated | As LG3 gives it, with the step's date as `transactionDate`. | As LG3 gives it. |
| `POST /savingsaccounts/external-id/{account number}?command=blockDebit`, and `block` and `blockCredit` | `{"reasonForBlock":"GEN-20261109-00031"}` | An object with `savingsId` and `changes.subStatus`. |
| `POST /savingsaccounts/external-id/{account number}?command=close` | `{"closedOnDate":"2026-11-12","withdrawBalance":true,"paymentTypeId":1,"dateFormat":"yyyy-MM-dd","locale":"en"}` | An object with `savingsId` and `changes`, as LG6 gives it. |
| `POST /savingsaccounts/external-id/{account number}?command=postInterest` | None. | `{"officeId":1,"clientId":144,"savingsId":178,"resourceId":178}` |
| `POST /savingsaccounts/external-id/{account number}/transactions/external-id/{reference}?command=undo` | `{}` | As LG6 gives it. |

The `subStatus` of an account that is blocked for debits. One that is not blocked has `"id": 0`, the code `SavingsAccountSubStatusEnum.none` and `"none": true`:

```json
{ "id": 600, "code": "SavingsAccountSubStatusEnum.blockDebit", "value": "BlockDebit",
  "none": false, "inactive": false, "dormant": false, "escheat": false,
  "block": false, "blockCredit": false, "blockDebit": true }
```

The two statements of `corrupt` (R28), as Compose is handed them: `exec -T db psql -U fineract -d fineract_default -v ON_ERROR_STOP=1 -c <statement>`. Each is answered `UPDATE 1`.

```sql
UPDATE m_savings_account SET account_balance_derived = -37.50 WHERE external_id = '99-0001-0000045-000';
UPDATE m_savings_account SET account_balance_derived = trunc(account_balance_derived, 2) + 0.004 WHERE external_id = '99-0001-0000053-000';
```

Refusals the tests use, beyond LG3's and LG6's:

| Request | Status | Error code or entry |
|---|---|---|
| A second code value of one name | `403` | `error.msg.code.value.duplicate.label` |
| A second identifier of one type for one customer | `403` | `validation.msg.domain.rule.violation`, with the entry `error.msg.clientIdentifier.type.duplicate` |
| The same key of the same type for a second customer | `403` | `validation.msg.domain.rule.violation`, with the entry `error.msg.clientIdentifier.identityKey.duplicate` |
| An identifier with a blank key | `400` | The entry `validation.msg.clientIdentifier.documentKey.cannot.be.blank` |
| An identifier with a key of 51 characters | `403` | `error.msg.clientIdentifier.unknown.data.integrity.issue` |
| A customer dated before the office was opened | `400` | The entry `error.msg.clients.activationDate.cannot.be.before.office.activation.date` |
| An account submitted before its customer's activation date | `400` | The entry `validation.msg.savingsaccount.summital.cannot.be.before.client.activation.date` |
| `close` of a blocked account, and of one with a hold in place | `400` | The entries `validation.msg.savingsaccount.account.is.in.blocked.state` and `validation.msg.savingsaccount.amount.is.on.hold.release.the.amount.to.continue` |
| A hold on an account whose balance is below zero | `400` | The entry `validation.msg.savingsaccount.insufficient.balance` |
| A change to an approved account | `400` | The entry `validation.msg.savingsaccount.modify.not.in.submittedandpendingapproval.state` |

## Test list

All tests are in `Tooling.Tests`, written as LG3's, LG4's and LG5's are: a handler in place of the network that records every request, a stand-in for Docker, and a `TimeProvider` of the test's own.

The **stand-in for Fineract that holds a bank** (LG3, LG4, LG5) learns what this spec needs. It holds the code `Customer Identifier` with its values, and the identifiers of each customer, and refuses a second key and a second type as R73 says. It takes a change of a product's rate, gives an account the rate of its product at its opening, and keeps it. It takes customers, accounts and transactions with dates of their own. It undoes a transaction in place. It blocks an account, closes one with a payout as a withdrawal with no external id, and posts interest of the test's own making to an account that is asked for it, a closed one too. It holds an account that was created and not approved. It gives `subStatus` and `lastActiveTransactionDate`, and the journal by `entry_date`. The **stand-in for Docker** answers the statements of `corrupt`, and the stand-in for Fineract then serves the balance that a statement wrote.

Tests of the plan and of the list need no handler. "The banks with dirty data" are the migration bank and the input that differs from it in the seed `2` alone, each over its first 60 business dates.

### R1 to R5 The input, and the banks

- The default bank has the seed 1, the first business date 2026-11-01, 100 customers and no dirty data. The migration bank differs in 300 customers and in dirty data.
- An input with dirty data and a first business date of 2010-12-31 is none. One of 2011-01-01 is one.
- For each verb that takes input words: with no word it is told the default bank; with `migration`, the migration bank; with `seed=2 customers=50`, that input, with the other values the default bank's.
- Each of these exits with `2`, asks nothing of Docker and sends no request: `book seed=1 seed=2`; `book size=5`; `book migration dirty=no`; `book customers=0`; `book dirty=maybe`; `book first=1/11/2026`; `book last=2026-12-05`; `advance 2026-11-01 migration`; `report migration`; `rebuild last=2026-10-31`; `rebuild last=2027-12-06`.
- `rebuild migration last=2026-11-10` is taken.
- `plan 2026-11-01 migration` writes the plan of the migration bank, and `plan 2026-11-01` that of the default bank.
- `advance 2009-01-01` passes the check of its arguments, and `advance 2008-12-31` exits with `2`.
- `open first=2026-10-01` sets 2026-10-01. On a Fineract whose business date is 2026-09-30 it is refused.
- The stand-in holds the plans of the migration bank up to 2026-11-05, and the business date 2026-11-06. `book` with no word exits with `1`, names 2026-11-05, and sent no request that is not a `GET` (R5).

### R6 to R8 The tax number

- The values under the rules: the four that pass, the two that do not, and the base that gives `49091850`.
- A base whose two passes both give ten has no number. The test finds one by going through the bases.
- For the default bank and for the banks with dirty data: every tax number of R7 passes when it is read by the test's own copy of PE4 R9's steps; no two customers have the same; each of the three corporate customers has one that passes.
- The default bank's plan of 2026-11-01 has 431 steps. Its first 328 lines are those of before. Its 329th line begins `GEN-20261101-00329 tax-number C000001 `, and its last `GEN-20261101-00431 tax-number C000103 `.
- The SHA-256 of the texts of the default bank's first 60 plans is the figure the test holds (LG3 R19), which this step changes.
- **`load`.** On a stand-in whose code has the four values of the image: the handler saw the two reads of the code and one `POST` that names `IRD number`, after the products, and the command wrote one line that names the value. A second `load` sends no request that is not a `GET`. A value `IRD number` that is not active: the load is refused, names the value, and wrote nothing.
- **`book`.** On a stand-in that holds the reference data and no customer, with the business date 2026-11-01: after the steps of LG3 the handler saw, for each customer in order, the read of its identifiers and one `POST` with the id of the value, the customer's number as `documentKey` and the status `Active`. The stand-in answers with an id of its own for the value, not 23.
- A second `book` sends no request that is not a `GET`. A customer that holds another key is different: `book` exits with `1` and names the step and both texts.
- `book` on a stand-in with no value `IRD number` exits with `1`, names `load`, and sent no request that is not a `GET`.
- With the business date 2026-11-02 and a stand-in that holds the plan of 2026-11-01 without its last step, `book` is refused and names 2026-11-01 (R24).

### R9 to R21 The plan of a bank with dirty data

For the banks with dirty data, by going through the plans in order and keeping each account's planned balance, its hold and its history:

- A plan of the default bank has no dated step and no step of the kinds `change-rate`, `apply-account`, `undo`, `block`, `close-paid` and `post-interest`, on any of its first 60 dates.
- The plan of 2026-11-16 begins with `change-rate SNZD 4.38`, and no other plan has such a step.
- In a bank of 2,000 customers with dirty data over 60 business dates, of the ordinary accounts in use: between 2 and 5 in a hundred are closed, and as many are blocked; between 0.5 and 2 are never activated; between 3 and 6 have the fate undone, and as many the fate back-dated. Of those with the suffix `000` whose customer is of the first business date, between 1 and 3 in a hundred are long unused, and no other account is.
- **Long unused.** Each such account has the suffix `000` and a customer of the first business date. Its customer, its opening and its one deposit are steps of the first business date, each dated the same day, from 300 to 600 days before. It has no other step in 60 dates. Days of 330 or more and days below both occur.
- **Closed.** Each such account has no hold. Its `close-paid` is its last step of a date from 5 to 20 dates after its opening. After it the account has no step, or one `post-interest` on the first day of the next calendar month. Both occur.
- **Blocked.** Each such account has one `block`, from 3 to 20 dates after its opening, as its last step of that date, and none after. The three words occur. An account with a hold in place at its block occurs, and that hold is never released.
- **Never activated.** Each such account has one step in all, an `apply-account` on the date its opening would have.
- **Undone.** Each `undo` names a deposit or a withdrawal of its own account, of a business date at least two days before, that no other step undid. Worked out again without an undone deposit, the planned available is below zero at no step. An account with the fate and no `undo` occurs in neither plan nor list. Undone deposits and undone withdrawals both occur.
- **Back-dated.** Each dated deposit or withdrawal of this fate is dated from 1 day before `D` to the account's opening date. A dated withdrawal is not above 2,000.00, nor above the planned available at any step from its date on. Both kinds occur, and so does one that is dated before the first day of a month and booked after it.
- No planned balance and no planned available is below zero at any step, with every undo and every dated step counted from its date.
- **Second numbers.** Between 8 and 17 in a hundred of the ordinary customers opened after the first business date are second numbers. Each has the two names of a customer with a lower number that is no second number. Each has either a tax number that is the first's in the other spelling, or names in capital letters and no `tax-number` step. Both forms occur.
- **Tax numbers.** Of the ordinary customers that are no second number, between 3 and 7 in a hundred have no step, between 1.5 and 5 a number that fails, between 5 and 11 one spelled with hyphens, and between 1 and 3.5 a text. A number that fails does not pass, and differs from the number of R7 in its last digit alone. A spelled number, with its hyphens taken out, passes. No two customers of a bank have the same text.
- **The order.** In every plan: a `change-rate` is the first step; the `tax-number` steps are the last, in the order of their customer numbers; an `undo`, a dated transaction, a `block` and a `close-paid` stand after their account's other steps.
- The lines of the new kinds are in the forms of R20's table. A text of a tax number with a space in it is written to the end of its line.
- The SHA-256 of the texts of the migration bank's first 60 plans is the figure the test holds (R21). The plan of the 30th business date, made alone, has the text of the 30th of the plans made one after the other.

### R22 to R24 Booking the new steps

Each from a stand-in that holds every plan of the migration bank before a business date on which the step in hand occurs.

- **Each kind, missing.** The handler saw the look of the kind and then its request, with the body under "Routes and wire shapes" and the plan's values. For a dated customer, account and transaction, every date sent is the step's, and the search of the look asks for the step's date.
- **Each kind, as planned.** A second `book` sends no request that is not a `GET`.
- **Each kind, different.** A customer with another key. A product with a third rate. An account that the plan applies for and Fineract holds as active. A transaction that the plan undoes and that is read with another amount. An account blocked for credits where the plan blocks debits. An account closed on another date. Each exits with `1`, names the step and the field, and sent no write after the look.
- **The rate comes first.** On 2026-11-16 the `PUT` of the product is the first write, and each account on `SNZD` that a plan opens from that date on is then held by the stand-in with the rate 4.38. The migration bank opens none on the date itself, so the dates up to the next opening are booked too. An account opened before it is held with 3.65.
- **A run that stops.** `book` is stopped after the `undo` of an account and before its next step. A second run sends no undo and carries out the rest.
- **A lost answer.** The `POST` of an identifier gets no response and took effect: a second run sends none for that customer.
- **The business date before.** For each new kind as the last step of the plan before, but `change-rate`, which the business of the corporate customers follows in every plan in reach: when the stand-in holds it, `book` goes on; when it does not, `book` is refused and names that date.
- No two requests were under way at once, and none carries an `Idempotency-Key`.

### R25 to R29 Impossible states, and `corrupt`

- In a bank of 2,000 customers with dirty data, as at its 35th business date: between 1 and 3.5 in a hundred of the ordinary accounts in use with no fate are below zero, and as many have a fraction. No account has both. None has a fate, is unused or is corporate. Each amount is from 0.01 to 500.00, and each fraction is one digit from 1 to 9 in the third decimal place.
- The accounts chosen as at the 20th business date are among those chosen as at the 35th, with the same amounts.
- **`corrupt migration`**, on a stand-in that holds the migration bank up to 2026-12-05 and the business date 2026-12-06: the stand-in for Docker was handed one statement for each account of R26, in the order of the account numbers, each in the text under "Routes and wire shapes" with the account's number and its amount, after one read of that account. The command wrote one line for each, and exits with `0`. The stand-in then serves each balance as written.
- A second `corrupt` hands Docker nothing and writes that nothing was changed.
- After a deposit of the test's own to one of the accounts, which makes the stand-in work that balance out again, `corrupt` writes that one account.
- **Refused**, each with the exit code `1` and nothing handed to Docker: `corrupt` with no word; `corrupt migration` on a Fineract with no business date; on one whose closed date is 2026-10-31; on a stand-in that holds the default bank.
- **A statement that changes no row.** Docker answers `UPDATE 0` to the second statement: the command exits with `1`, names the account, and handed Docker no third. The next run writes the second and the rest.
- No statement of any test names another table or another column than R28's, and none holds a character that is not a letter, a digit or one of the signs of the two texts.
- `corrupt extra` exits with `2`.

### R30, R31 The dirty data list

- The list of the default bank is empty, as at any date.
- For the banks with dirty data, as at the 35th business date, each kind's records are those that the test finds by going through the plans itself: the accounts on `SNZD` opened before 2026-11-16; the accounts with each step; the second numbers with their first; the customers by what their `tax-number` step holds or that it is missing; and the accounts of R26.
- As at 2026-12-05 the list of the migration bank has at least two records of each of the fifteen kinds (R21).
- As at 2026-11-15 the list has no line `rate-changed`. As at 2026-11-16 it has one for each account on `SNZD` opened before that date.
- An account with a `close-paid` is under `closed-with-interest` until the date of its `post-interest`, and under `closed-with-balance` from then on.
- A second number with a spelled tax number is in `same-person` and in `tax-number-spelled`.
- The kinds come in the order of R30's table, and the lines of a kind in ordinal order. Every line ends with a line feed, and none has two spaces together.
- `dirt 2026-12-05 migration` exits with `0`, wrote that list and nothing else, asked nothing of Docker and sent no request. `dirt`, `dirt 2026-10-31 migration` and `dirt 2026-12-05 migration extra` exit with `2`.

### R32 `rebuild`

- `rebuild migration last=2026-11-03`, with the stand-ins: the operations are `remove`, `start`, the load, opening, three bookings and three advances in turn, and `corrupt` last. The last lines name the four values, the three dates, and each of the fifteen kinds with a number.
- `rebuild` with no word calls no `corrupt`, and its last lines name no kind.
- A `corrupt` that fails stops the rebuild with the exit code `1`, and the report names the operation.

### R33 to R37 The control report

- A report with no customer has 37 lines, of which the first is `control-report 2` and one is `tax-numbers 0`.
- **Tax numbers.** With three customers of whom two have an identifier of the type `IRD number`, one of them a text, and one has an identifier of the type `Passport`: `tax-numbers 2`. The handler saw one read of identifiers for each customer, after the pages of customers and before the accounts.
- **Blocked.** With two accounts blocked for debits and one for all: `blocked block 1` and `blocked blockDebit 2`, after the lines `accounts`. With none, no such line.
- **Amounts.** A balance read as `4919.204000` is written `4919.204` in a sum of one, and `balances` then has three decimal places. Two balances with fractions of 0.004 and 0.006 give a sum with two. `0.000001` is written with six. No report is refused for an amount.
- **A check that differs.** With one balance in NZD 0.01 higher: `check NZD deposits differs` and `check NZD movements differs`, each followed by its two figures in the order of LG5 R16's table, and the verb exits with `3`. With every check agreeing it exits with `0`. Refused, it exits with `1` and wrote nothing to standard output.
- `check USD running-balances differs 2010-USD`, when the job has not run since the last entry of that GL account.
- **Running balances by date.** The stand-in holds a deposit dated 2026-11-05 that was booked after every other entry, and the job has run since. For each GL account the handler saw the read by `entry_date` and then the read of that one date by id. `running-balances` agrees. For a GL account with no entry the second read is not sent.
- A stand-in that holds the migration bank as `rebuild` leaves it, with the stand-in's own interest: `trial-balance` and `running-balances` agree for both currencies, and `deposits` and `movements` differ for each currency in which R26 chose an account, by what those accounts' transactions give less what was written, added up.
- In every test of the report the handler was sent no request that is not a `GET`.

### R38, R39 What LG6 gains

Behaviour checks, written as LG6's are, each on check customers and check accounts dated in the past (LG6 R6).

- **R73.** A check customer gets an identifier of the type `IRD number` with a key `CHK-I-<h>`. A second of that type is refused. A second check customer is refused the same key and is given it with a hyphen added. A blank key and one of 51 characters are refused, and one of 50 is taken with another type. The list of each customer shows what it holds, and that of a third customer is empty. The same list by the customer's external id is a failure with the status `404`. Each refusal has the status and the error codes of the rule.
- **R74.** `KRNZ` is found or created. The check reads its rate, opens an account dated 2026-11-01 with 10,000.00, changes the rate to the other of 3.65 and 4.38, and opens a second such account. Each account shows the rate it was opened with. After `postInterest` each has the interest of 30 days at its own rate, 30.00 or 36.00. A change of the first account's rate is refused as the rule says.
- **R75 and R76.** A check customer and an account on `SUSD`, both dated 2025-03-11, with 1,000.00 on that day. A customer dated 2008-12-31 and an account dated 2025-03-01 for the check customer are refused as the rule says. After `postInterest` the account has 21 interest postings, dated the first day of each month from 2025-04-01 to 2026-12-01, and 21 of tax. Its `lastActiveTransactionDate` is 2025-03-11 before and after, and after a hold and its release. On an account on `CNZD` that was activated on 2026-11-01, it is that date, then 2026-11-10 after a deposit of that date, then 2026-11-12 after a withdrawal of that date. After an undo of the withdrawal it is 2026-11-10 again, and after an undo of the deposit 2026-11-01.
- **R77.** Three accounts with 10,000.00 from 2026-11-01, each with a hold of 100.00, are blocked, one by each command. On each: `postInterest` posts 30.00 and 5.25, `calculateInterest` is answered, the hold is released, a second hold is taken, and `close` is refused with both entries. An account that holds nothing is closed with `withdrawBalance` true and has no transaction more.
- **R78.** An account with 1,000.00 from 2026-11-01, 500.00 from 2026-11-10 and a withdrawal of 200.00 on 2026-11-12, and a hold of 300.00 dated the business date. A deposit dated 2026-11-20 and a withdrawal dated 2026-11-21 are booked, and the withdrawal and the second deposit are undone. The amount on hold is 300.00 throughout.
- **R79.** An account on `SNZD` with 5,000.00 from 2026-11-20 is closed with `withdrawBalance` true on the business date. It has no interest posting. `postInterest` is answered: the account is closed, has an interest posting of 5.50 and a tax of 0.96, both dated 2026-12-01, and a balance of 4.54: eleven days at 0.01% a day, and 17.5% of that. A withdrawal is refused as LG6 R71 says, and a second `postInterest` adds nothing.
- **R80.** An account is created and not approved: its `status.id` is 100, it has no `lastActiveTransactionDate`, it is in the list of accounts, a deposit is refused, and `postInterest` is answered and adds nothing.
- **R81.** On an account on `CNZD`, a deposit dated the business date and then one dated 2026-11-05. The check starts `ACC_RBAL` and waits for it (LG6 R43). For `2010-NZD` and for `1010-NZD`: the entry that the two reads of R37 give has `runningBalanceComputed` true and the figure of Fineract's report `Trial Balance Table` as its running balance. `orderBy=entryDate` is a failure with the status `500`.
- Without `MYBANK_LEGACY_TEST_FINERACT_WRITES` each is skipped, as LG6 R2 says.

### R40, R41 Live checks

They run when `MYBANK_LEGACY_TEST_FINERACT` is set and `MYBANK_LEGACY_TEST_BANK` holds `migration`, against a Fineract that `rebuild migration` built. Each uses the real client. None writes.

- With the variable not set, each is reported as skipped, with a reason that names it. With `migration`, each live check of LG2 to LG5 and each behaviour check is reported as skipped, with a reason that names it. With `other`, each fails.
- The looks of R22, made by the code of `book` for every step of the new kinds in the plans from 2026-11-01 to 2026-12-05, find every step as planned.
- For the dirty data list as at 2026-12-05, kind by kind: each `rate-changed` account shows the rate 3.65, and the product 4.38; each `long-unused` account has its day as `lastActiveTransactionDate` and an interest posting dated 2026-12-01; each `closed-with-interest` account is closed with a balance of zero and an `interestNotPosted` above zero; each `closed-with-balance` account is closed with a balance above zero; each `blocked` account shows its word in `subStatus`; each `never-activated` account has the `status.id` 100; each `undone` transaction is read with `reversed` true; each `back-dated` transaction has a `submittedOnDate` after its `date`; each `same-person` customer has the names of its first; each customer of the four kinds of tax number holds what its kind says; each `below-zero` account shows its amount as `accountBalance`; and each `fraction` account shows a balance with that fraction.
- The control report, made by the code of `report`: it is not refused; `trial-balance` and `running-balances` agree for both currencies; `deposits` and `movements` differ for each currency in which the list names an account under `below-zero` or `fraction`, and their two figures differ by what those accounts' transactions give, as the check adds them up, less the balances they show; the line `tax-numbers` is the number of customers that the list does not name under `no-tax-number`.
- The SHA-256 of the report's text is the figure the check holds (R41). The figure is written into the check in the commit that adds it, from the report of a migration bank that `rebuild migration` built.

### R42, R43

No automated test. R43 is for review.

R29, R42, and what the tests above cannot show of the verbs, are shown by hand, once, and again by the closing demo of the roadmap:

1. `rebuild`, and `report` into a file outside the repository. It exits with `0`. Its first line is `control-report 2`, and its line `tax-numbers` says 137. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks of LG1 to LG5 pass, the one that holds the report's SHA-256 with its new figure. With both variables of LG6 set, the behaviour checks pass, the nine of R38 among them. `restore` or `rebuild` afterwards (LG6 R7).
2. `rebuild migration`. The time is noted, and the time of its first business date and of the interest of 2026-12-01 (R42). Its last lines give fifteen kinds, none with the number 0.
3. `dirt 2026-12-05 migration` into a file. The numbers of its kinds are those of step 2.
4. `report` into a second file. It exits with `3`, and standard error names `deposits` and `movements`. The time is noted.
5. With `MYBANK_LEGACY_TEST_BANK` set to `migration`, the live checks of MG6 pass.
6. `backup` to a folder outside the repository. `rebuild migration` again, and `report` into a third file: it is the second, byte for byte. Done on 2027-01-02, against the bank that was built on 2026-12-30: the rebuild took 33 minutes, the report was the same, with the SHA-256 that the live check holds (`63b201f3…`), the extracts of the two banks (MG4) were the same file by file, and the live checks passed.
7. One account under `below-zero` is read through Fineract's API, by hand: its balance is the amount of the list. `corrupt migration` writes that nothing was changed.
8. `advance 2026-12-06`. `report` exits with `3`, and its line `as-at` says 2026-12-06: the written balances are still there (R29).
9. Through Fineract's API, by hand, `calculateInterest` on that account. Its balance is then above zero. `corrupt migration` exits with `1` and names 2026-12-06: the plan of that date was not booked (R27).
10. `restore` from the folder of step 6. `report` gives the second file again.
11. The times of steps 2 and 4 are written into `legacy/README.md`.

## Behaviour commits

A step of a plan is booked in the behaviour that plans it: `book` carries out every plan, so a plan with a step that `book` does not know would leave its tests failing between two commits. (The spec as it was accepted had the plan in steps 3 and 5 to 8, and the booking in 4 and 9.) Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root and in `legacy/`.

1. **What LG6 gains** (R38, R39). Behaviour checks and no production code, so no red: each check is shown to assert, by one run with an expected figure or error code changed, and is then shown to be skipped without each variable and to pass against a baseline (LG6, "Behaviour commits"). LG6 gets R73 to R83 in this commit, and a rule that a check shows to be wrong is corrected in it.
2. **The input, and the input words** (R1 to R5). Red, then green.
3. **The type of a tax number** (R6): the code value in `load`. The stand-ins learn the code. Red, then green.
4. **The tax number, planned and booked** (R7, R8, R22, R24): `TaxNumber`, the draw, the step in the plan and in its text, and the step in `book`. The figure of LG3 R19 changes in the green commit. The stand-in learns the identifiers. Red, then green.
5. **Dated steps and the long unused**, planned and booked (R9, R11, R12, R23). Red, then green.
6. **Closed, blocked and never activated**, planned and booked (R13 to R15, R22). Red, then green.
7. **Undone and back-dated**, planned and booked (R16, R17, R22). Red, then green.
8. **Second numbers, tax numbers of dirty data, and the rate**, planned and booked (R10, R18 to R22). The figure of R21 is written into its test in the green commit. Red, then green.
9. **Booking a bank with every kind** (R22 to R24): each kind different, a run that stops, a lost answer, and the business date before. Red, then green where a rule is not kept yet.
10. **The dirty data list and `dirt`** (R30, R31), without the two kinds of R25. LG1 R19 names the verb in the green commit. Red, then green.
11. **Impossible states and `corrupt`** (R25 to R29), with their two kinds in the list. LG1 R19 names the verb in the green commit. Red, then green.
12. **`rebuild` by input** (R4, R32). Red, then green.
13. **Form 2 of the control report** (R33 to R37): the two lines, the amounts, the figures of a check, the exit code, and running balances by date. LG5 changes in the green commit. Red, then green.
14. **The live checks** (R40, R41). Tests and no production code: written, shown to be skipped without each variable, and passed once against a Fineract that `rebuild migration` built. The figure of LG5 R24 changes in this commit, from the report of a baseline.
15. **Wiring: how to work** (R42, R43). `legacy/README.md`, LG1 R33, and the eleven steps shown by hand, with the times seen.

`Tooling` still declares no package.

MG6 changes these documents. An `accepted` spec is changed in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | Section 7, rows 11 and 12, which this spec decides; row 13, what MG4 has to know of `corrupt`; row 20, what the user decided and what it comes to; row 24, that the report of the migration bank has checks that differ. The tracking table. |
| With this spec | [../glossary.md](../glossary.md) | The term "Migration bank". |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| With this spec | [../adr/0010-what-a-migration-brings-into-the-new-core.md](../adr/0010-what-a-migration-brings-into-the-new-core.md), Amendments | Point 34: the user decided that the legacy bank holds tax numbers. |
| Step 1 | [lg6-verifying-fineracts-behaviour.md](lg6-verifying-fineracts-behaviour.md) | R73 to R83, with their checks in its test list. R4 and R5: the keys `CHK-I-`, and `KRNZ`. R43: that R81 makes it a rule for every GL account. R60: that MG6 goes against it, on purpose. "LG6 leaves these to later items": what MG6 took up. |
| Step 2 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md), [lg3-the-generator.md](lg3-the-generator.md), [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md) | LG1 R19 and R20: input words. LG3 R1, R2, R20 and R21: the fourth value, the two banks, and the bank a verb is told. LG4 R3 to R5 and R16: `open` and `advance` with a bank that is told. |
| Steps 3 and 4 | [lg2-reference-data.md](lg2-reference-data.md), [lg3-the-generator.md](lg3-the-generator.md) | LG2 R10, R12, R14 and R18: the code value. LG3 R7: a customer has a tax number. LG3 R16 to R19, R22, R23 and R25: the step, its place, its look, and the new figure. LG3 R32: 431 steps. |
| Steps 5 to 9 | [lg3-the-generator.md](lg3-the-generator.md), [lg2-reference-data.md](lg2-reference-data.md) | LG3 R8 and R12 to R15: what an input with dirty data adds, by this spec's rules. LG3 R25 and R26: dated steps. LG3, "LG3 leaves these to later items": what MG6 took up, and that no transfer is made. LG2 R7 and R13: the rate of `SNZD` in a bank whose plan changed it. LG2, "What these rules do not see". |
| Steps 10 and 11 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verbs `dirt` and `corrupt`. |
| Step 12 | [lg4-advancing-the-business-date.md](lg4-advancing-the-business-date.md) | R17 to R20: the stretch of a bank, `rebuild` with input words, and the baseline of an input. |
| Step 13 | [lg5-control-reports.md](lg5-control-reports.md), [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | LG5 R5, R7, R15, R17, R18 and R20, the table of lines, and the report of the baseline under the rules. "What these rules do not see": a back-dated transaction, and a hand on the file. LG1 R19: the exit code `3` of `report`. |
| Step 14 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md), [lg5-control-reports.md](lg5-control-reports.md) | LG1 R4: the variable `MYBANK_LEGACY_TEST_BANK`. LG5 R24: the new figure. |
| Step 15 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R33: `legacy/README.md` describes fourteen verbs. |
| When MG6 lands | [../glossary.md](../glossary.md), [../overview.md](../overview.md) | "Dirty data" and "Legacy bank", as built, and the row of "Baseline": one for each input. Section 4.6: the kinds that were made, that a closed account with a balance needed no write to the database, and that the business date can be advanced after the impossible states, and what then undoes them. |
| When MG6 lands | [../adr/0004-money-currency-and-rounding.md](../adr/0004-money-currency-and-rounding.md), Amendments | Point 17: MG6 makes the amount, and the cleansing rule for it is MG2's (MG roadmap, section 7, row 2). |
| When MG6 lands | [../README.md](../README.md), [../roadmaps/mg-migration.md](../roadmaps/mg-migration.md) | "Current work", the tracking table, and rows 11 and 12 with what was measured. |
