---
title: "LG4: Advancing the business date"
status: accepted
language: en
created: 2026-12-20
updated: 2027-01-01
related:
  - docs/README.md
  - docs/glossary.md
  - docs/overview.md
  - docs/roadmaps/lg-legacy-bank.md
  - docs/adr/0001-modules-and-hosts.md
  - docs/adr/0003-clock-and-business-date.md
  - docs/features/lg1-fineract-running-locally.md
  - docs/features/lg2-reference-data.md
  - docs/features/lg3-the-generator.md
  - docs/features/lg5-control-reports.md
  - docs/features/lg6-verifying-fineracts-behaviour.md
  - docs/features/mg6-the-bank-that-is-migrated-and-its-dirty-data.md
  - docs/features/mg4-the-extract.md
---

# LG4: Advancing the business date

The fourth item of the [LG roadmap](../roadmaps/lg-legacy-bank.md). It stands on [LG1](lg1-fineract-running-locally.md), for the client, the command and `start`; on [LG2](lg2-reference-data.md), for the products and the setting `enable-business-date`; and on [LG3](lg3-the-generator.md), for the default bank and `book`. It relies on [ADR 0001](../adr/0001-modules-and-hosts.md) points 47 and 48, and on [ADR 0003](../adr/0003-clock-and-business-date.md) points 15 and 18. It decides what ADR 0003 left to it under "What is left open", and it amends point 18: the legacy tooling moves Fineract's business date through Fineract's API, and no job of Fineract does.

## Summary

LG4 gives the legacy bank its days. Until now a hand set Fineract's business date and moved it. LG4 sets the first business date, ends one business date after the other, posts the interest of a month that has ended, and puts LG1 to LG4 together in the one command that builds the baseline.

It adds:

- every job of Fineract switched off, so that none runs by the system time. Fineract's scheduler is not what is stopped: a stop of it was seen to be lost when Fineract starts again (R1);
- the first business date, set once, on a Fineract that holds no customer;
- **the advance**: what ends one business date in Fineract. It posts interest when interest is due, runs the one job of Fineract that the bank uses, and then moves Fineract's business date on by one day;
- what posts interest: the command `postInterest` on each active account, on the first day of a month;
- what it means that Fineract has closed a business date;
- three more verbs of the command: `open`, `advance <business date>` and `rebuild`;
- the stretch of business dates that the baseline covers;
- live checks of the jobs, the business date and the interest;
- a section of `legacy/README.md`.

It makes the choices the roadmap left to it (LG roadmap, section 7), and one the roadmap did not expect:

| Row | Choice | Rule |
|---|---|---|
| 12 | The stretch: 35 business dates, from 2026-11-01 to 2026-12-05. A rebuild is expected to take about a quarter of an hour, not the ten minutes of the suggestion. | R17, R21 |
| 13 | The first business date stays 2026-11-01 (LG3 R2). | R5 |
| Item LG4 | The roadmap says "Fineract's own scheduler stopped". The jobs are switched off instead, each one. | R1 |
| Item LG4 | The roadmap calls the unit of this item a step. Here it is an advance: a step is the generator's (LG3). | R7 |

LG4 leaves these to later items:

- the control report: LG5. It needs no other job of Fineract than the one of R2 ([LG5](lg5-control-reports.md) R14 and R15);
- verifying what this spec takes from Fineract as seen: LG6;
- what advances Fineract once a real consumer is connected, when the business date follows the real calendar ([../README.md](../README.md), "Working with outside systems", rule 6): the item that connects one. Nothing here advances a business date by itself;
- a backup of the baseline: `backup`, by hand, after `rebuild` (LG1 R32);
- another stretch, and another bank than the default one: the item that first needs it (LG3 R2).

## Rules

The words of LG1, LG2 and LG3 hold here: the tooling, an answer, a refusal, a failure, an error code, the default bank, a step, the plan, `<CUR>`. Words added below.

- A **job** is one of the scheduled jobs Fineract's image brings. The tooling names a job by its `shortName`. A job is **on** or **off**: Fineract's `active`.
- **The scheduler** is the part of Fineract that starts each job that is on, at the time of day the job names, by the system time.
- `D` stands for the business date that is advanced.
- **An advance** of `D` is what the tooling does to end `D` in Fineract (R7).
- **The end-of-day work** of `D` is what an advance does before it moves the date: the interest of R10 and the job of R11.
- **Interest is due** on `D` when `D` is the first day of a calendar month (R10).
- Fineract **has closed** a business date as R15 says.
- **The stretch** is the run of business dates that `rebuild` books and advances (R17).

### Fineract's jobs

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R1 | **No job runs by itself.** Every job of Fineract is off. The roadmap asked for the scheduler to be stopped. That does not last: a stop was seen to be lost when Fineract starts again, and Docker starts Fineract without the tooling after a reboot (LG1 R10). Whether a job is on was seen to stay as it was set through a restart, and a scheduler with no job that is on starts nothing. So the tooling switches off every job that is on, whatever its name, and leaves the scheduler as it is. A job that a later image adds is covered in the same way. `open` does the switching (R5), and an advance refuses a Fineract in which a job is on (R8). | LG roadmap, item LG4 and principle 5; LG1 R10 | Tests; live checks |
| R2 | **The one job the bank uses** is `ACC_RBAL`, "Update Accounting Running Balances". An advance starts it by a request (R11): Fineract runs a job that is off when it is asked to. The job gives each journal entry the balance of its GL account after it, so that Fineract's own GL says what each GL account holds. That is the figure a control report reads (LG5). The tooling starts no other job. The table below says why not, for each job that has to do with savings accounts or with the books. | LG roadmap, item LG4: "Which jobs belong to the step" | Tests |

Fineract 1.16.1 brings 41 jobs, 31 of them on. What the legacy bank does with them (R2):

| `shortName` | Fineract's name | What the bank does with it |
|---|---|---|
| `ACC_RBAL` | Update Accounting Running Balances | Each advance starts it (R11). |
| `SA_PINT` | Post Interest For Savings | Never started by the tooling. Under cash accounting it posts nothing and still ends as a success (LG2). R10 posts interest. One behaviour check of LG6 starts it, outside the baseline ([LG6](lg6-verifying-fineracts-behaviour.md) R22). |
| `BDT_INC1` | Increase Business Date by 1 day | Never started. The tooling moves the date to a date it names (R12): a request that names the date can be sent twice and moves the date once, and the job cannot. |
| `BDT_COB1` | Increase COB Date by 1 day | Never started. Fineract moves its close-of-business date with its business date (R12). |
| `SA_AANF`, `SA_PDCH` | Apply Annual Fee For Savings, Pay Due Savings Charges | Never started. No product has a charge (LG2 R8). |
| `SA_UDOR` | Update Savings Dormant Accounts | Never started. No product tracks dormancy (LG2 R8). |
| `STI_EXEC` | Execute Standing Instruction | Never started. The bank has no standing instruction. |
| `ADD_ATFS` | Add Accrual Transactions For Savings | Never started. The products have cash accounting (LG2 R9). |
| `TBL_UDET` | Update Trial Balance Details | Never started. The control report reads the trial balance from Fineract's report `Trial Balance Table`, which needs no job ([LG5](lg5-control-reports.md) R14). |
| The other 31 | Loans, fixed and recurring deposits, shares, messages by SMS and e-mail, events sent to other systems, purges | Never started. The bank has none of these ([../overview.md](../overview.md), section 3). |

### `open`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R3 | **The verb `open`** makes Fineract ready for the first business date of the default bank, or of the bank that its input words name ([MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R3): `dotnet run --project legacy/src/Tooling -- open`. It switches the jobs off (R1) and sets the first business date (R5). Its exit codes and its two outputs are those of LG1 R19, and it uses the client as LG1 R15 says. It does not start Fineract, makes no password and loads no reference data. When Fineract cannot be reached, or the password store has no `api` password, it fails and says that `start` comes first. Opening is one operation of the tooling, which the verb calls, so that `rebuild` can call it too. | LG roadmap, item LG4 | Tests |
| R4 | **What `open` reads first.** `GET /configurations/name/enable-business-date`, `GET /businessdate`, `GET /jobs` and, when Fineract has no business date, `GET /clients?limit=1`. It is refused, and writes nothing, in three cases. The setting is off: `load` comes first. Fineract has a business date before the first business date of the bank that `open` is told: that bank never has one. Fineract has no business date and holds a customer: something was booked before the bank had a date, and a first business date is set on an empty core (ADR 0003 point 24, which binds the new core and is followed here as a habit). | LG2 R10; LG3 R22 | Tests |
| R5 | **What `open` writes**, in this order, one request at a time (LG3 R24). For each job that is on, in the order of Fineract's list: `PUT /jobs/short-name/{shortName}` with `{"active":false}`. Then, when Fineract has no business date: `POST /businessdate` with the first business date of the bank that `open` is told, which is 2026-11-01 for the default bank (LG3 R2). `open` sends no other date and never changes a business date that Fineract has. A business date later than the first is a bank that is under way: `open` leaves it. The jobs come first, so that a Fineract with a business date has had its jobs switched off. `open` writes one line for each job it switched off, which names the job, and one for the date it set. | LG roadmap, item LG4; LG3 R2 | Tests |
| R6 | **A second `open` changes nothing.** On a Fineract in which every job is off and which has a business date not before the first, `open` sends no request but the reads of R4, and writes that nothing was changed. A refusal or a failure of a request of R5 stops `open`: it exits with `1`, names the job or the date it was writing and, for a refusal, Fineract's error codes, and does not try again (LG1 R18). What it switched off stays. The next `open` goes on with the rest. | LG roadmap, principle 2 | Tests; by hand |

### The advance

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R7 | **An advance** ends one business date `D` in Fineract. It is given `D`. It reads (R8), does the end-of-day work of `D`, which is the interest that is due (R10), the interest of every account when it is asked for, and then the job (R11), and last it moves Fineract's business date to the day after `D` (R12). It sends one request at a time and waits for its end before it sends the next (LG3 R24). The advance is one operation of the tooling, which the verb `advance` (R16) and `rebuild` (R18) both call. When it is asked for the interest of every account, it sends `POST /savingsaccounts/{id}?command=calculateInterest`, with no body, for each account that is active (`status.id` 300), in the order of the list of R10, which an advance reads once. Fineract then holds each such account's interest earned and not yet posted as at `D` ([MG4](mg4-the-extract.md) R12; [LG6](lg6-verifying-fineracts-behaviour.md) R21, R48 and R84). That adds no transaction and no journal entry. | LG roadmap, item LG4: "One step" | Tests |
| R8 | **What an advance reads first.** `GET /businessdate` and `GET /jobs`. When Fineract's business date is the day after `D`, `D` was advanced already: the advance sends nothing more and says that nothing was changed. Otherwise it is refused, and writes nothing, in these cases. Fineract has no business date: `open` comes first. Fineract's business date is not `D`: the refusal names both dates. A job is on: the refusal names each such job and says that `open` comes first. The list has no job `ACC_RBAL`: the image is another one. `ACC_RBAL` is running (`currentlyRunning`): something else started it. | LG roadmap, item LG4: "refuses to move the date back, or on by more than one day" | Tests |
| R9 | **An advance knows no plan.** It reads what Fineract holds, and nothing of the generator: not the input, not a plan, not a generator reference. It does not look whether `D` was booked. After the baseline Fineract is written to by more than the generator (LG roadmap, section 7 row 4), and its business dates still have to end. What puts the booking of `D` before the advance of `D` is `rebuild` (R18), and a hand that follows `legacy/README.md`. | LG roadmap, principle 4, followed here for the advance; section 7 row 4 | Tests; review |
| R10 | **Interest.** Every product posts interest monthly (LG2 R8), and Fineract dates the interest of a month the first day of the next month (LG2 R10). So interest is due on the first day of a calendar month, and on no other date. When interest is due on `D`, the advance reads every savings account Fineract holds: `GET /savingsaccounts?offset=<n>&limit=200&orderBy=id&sortOrder=ASC`, page after page, until it has as many as `totalFilteredRecords` says. For each account that is active (`status.id` 300) and was activated before `D` (`timeline.activatedOnDate`), in the order of the list, it sends `POST /savingsaccounts/{id}?command=postInterest`, with no body. Fineract works out the interest, dates it `D`, withholds the tax and books both (LG2). The tooling works out no interest (LG3 R11), and it does not choose accounts by their product: Fineract posts nothing to an account on a product with the rate zero, and to an account on a savings product that has earned nothing it posts an amount of zero, with no tax and no journal entry ([LG5](lg5-control-reports.md), "What this spec takes from Fineract as seen"). An account activated on `D` has no month behind it, and a closed account is posted nothing. Fineract's id of an account is taken from the list in the same run and is written nowhere (LG2 R1). On a date on which no interest is due the advance sends no request of this rule. | LG roadmap, item LG4: "What posts interest"; LG2 R8 to R10 | Tests; live checks |
| R11 | **The job.** After the interest the advance starts `ACC_RBAL`: `POST /jobs/short-name/ACC_RBAL?command=executeJob`, which Fineract answers at once, before the job has run. Then it asks `GET /jobs/short-name/ACC_RBAL` every 500 milliseconds, for at most 120 seconds, until `currentlyRunning` is false and `lastRunHistory.version` is greater than the one R8 read, or is there when R8 read none. The run it then sees must have the `status` `success`. Any other status is a failure of the advance: it names the job, the status and, when the answer has one, Fineract's `jobRunErrorMessage`. So is a run that has not ended within the limit. The job comes after the interest, so that the entries of the interest have their balances too. | LG roadmap, item LG4: "wait for each and check how it ended" | Tests |
| R12 | **The move** is the last request of an advance: `POST /businessdate` with the type `BUSINESS_DATE` and the day after `D`. `D` is the date that R8 read in the same run, so the one date an advance can ask for is the day after Fineract's business date: never an earlier date, and never a date more than one day on. The answer must carry that date. Fineract moves its close-of-business date itself, to `D`. The tooling never sends a `COB_DATE`. | ADR 0003 point 18; LG roadmap, principle 5 | Tests |
| R13 | **Nothing else moves the date.** In the whole tooling, `POST /businessdate` is sent in two places: by `open`, once, on a Fineract that has no business date (R5), and by the move of an advance (R12). Fineract itself would take any date, an earlier one too. The tooling is what makes Fineract's business date move one day at a time and never back. | LG roadmap, principle 5; ADR 0003, "What is left open" | Tests; review |
| R14 | **An advance that stops.** A refusal or a failure of a request of R10 to R12 stops the advance. It exits with `1`, says what it was doing (the interest of which account, whether it was to be posted or worked out, the job, the move) and, for a refusal, Fineract's error codes, and does not try again (LG1 R18). The date has not moved, unless the request whose answer did not come was the move. Every part is safe to send again, so the way on is the same advance again. A second `postInterest` changes nothing, and neither does a second `calculateInterest` on one business date (LG6 R84). A second run of the job finds nothing to work out. And when the move did take effect, R8 finds the day after `D` and changes nothing. A date on which interest is due is never left with part of its interest: the date moves only after every account was answered. | LG roadmap, item LG4: "what a failed job leaves behind" | Tests |
| R15 | **What "closed" means.** Fineract has closed the business date `D` when an advance of `D` has ended, which shows in Fineract as a business date later than `D`. `GET /businessdate` gives the latest closed date as the `COB_DATE`. For a closed date three things hold: the interest that was due on it is posted; every journal entry made up to its advance has its running balance; and the tooling books nothing more on it. A control report (LG5) and an extract (MG4) read Fineract as at a closed date, between two advances. Fineract itself has no closing. It keeps no such state, it takes writes while an advance runs, and it takes a transaction dated on a closed date, as a back-dated one. "Closed" is a promise of the tooling, kept by R13, and not a lock of Fineract. | LG roadmap, item LG4; glossary, "Extract" | Tests; live checks |
| R16 | **The verb `advance <business date>`** advances that date: `dotnet run --project legacy/src/Tooling -- advance 2026-11-01`. The date is written `yyyy-MM-dd`. With no date, with a date in another form, with a date before 2009-01-01, and with one argument too many, it exits with `2`, as LG1 R19 says. After the date it takes one word, `calculate-interest`, with which it has Fineract work out every active account's interest (R7; MG4 R12). It takes no input word: an advance knows no plan (R9), and 2009-01-01 is the earliest business date of any bank (MG6 R4). Otherwise it reaches Fineract as `open` does (R3). The verb names the date, where `book` names none, because an advance cannot be taken back: run again after an answer that was lost, `advance` with no date would end a second business date, one that was never booked. It writes one line for the interest, with the number of accounts it asked Fineract to post, when interest was due; one with the number of accounts whose interest it asked Fineract to work out, when it was told to; one for the job; and one for the move, with both dates. When it was told to work out the interest and the date was advanced already, its one line says that this run worked none out. | LG roadmap, item LG4 | Tests |

### `rebuild`

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R17 | **The stretch** of a bank runs from its first business date to its last. [MG6](mg6-the-bank-that-is-migrated-and-its-dirty-data.md) R4 gives it for every input: 35 business dates, unless `rebuild` is told another last one. The stretch of the default bank is 35 business dates: from its first business date, 2026-11-01, to its **last business date**, 2026-12-05. The number of days is written once, in the code of `Tooling`, beside the input (LG3 R2). The stretch crosses one month end, so the advance of 2026-12-01 posts the interest of November, and four business dates of business follow that posting. It is five weeks, the shorter end of the roadmap's suggestion, because of R21. The plan does not depend on the stretch: a longer one adds business dates and changes none (LG3 R1). | LG roadmap, section 7 row 12 and closing demo, step 1 | Tests |
| R18 | **The verb `rebuild`** builds the baseline of the bank it is told from nothing: `dotnet run --project legacy/src/Tooling -- rebuild`. With no word that is the default bank, and `rebuild migration` builds the migration bank (MG6 R3 and R32). It calls the operations of the tooling in this order: `remove` (LG1 R28); `start` (LG1 R22); the load (LG2 R11); opening (R3); and then, for each business date of the stretch in order, the booking of Fineract's business date (LG3 R21) and the advance of that date (R7). The advance of the last business date of the stretch is made with `calculate-interest` (R7), and those before it without. For a bank with dirty data it calls `corrupt` after the last advance (MG6 R27). The date `rebuild` hands the advance is its own count of the stretch, so an advance that finds another date in Fineract is refused (R8). It asks no question before it removes the bank that is there: the bank is rebuilt, not kept (LG1 R28). It takes no argument but the input words, no file and no environment variable (LG1 R20). Its output is the lines of each operation, as they come, and a last line that names the bank by its four values, the first and the last business date of the stretch and the business date Fineract then has: 2026-12-06 for the default bank. For a bank with dirty data a line follows for each kind of dirty data, with the number of its records. The verb `extend` is `rebuild` without its beginning, for a bank that exists: it books and advances each business date from the one that Fineract has to a last one, and asks for the interest in its last advance ([MG8](mg8-the-parallel-run.md) R10 to R12). | LG roadmap, item LG4 and closing demo, step 1 | Tests; by hand |
| R19 | **A rebuild that stops.** When an operation fails or is refused, `rebuild` calls none after it. It exits with `1`, and says which operation it was and, for a booking or an advance, of which business date. What it built stays, and is not the baseline. The way on is `rebuild` again, which starts from nothing: it does not go on from where an earlier one stopped. | LG roadmap, principle 2 | Tests |
| R20 | **The baseline, and the same bank.** The baseline of an input is the legacy bank as `rebuild` leaves it for that input when it exits with `0`. "The baseline", with no other word, is that of the default bank. In each the business dates of the stretch are closed, Fineract's business date is the day after the last, and nothing is booked on it. The figure of interest that Fineract holds for each active account is as at the last business date of the stretch, because the last advance asked for it: so a baseline can be extracted ([MG4](mg4-the-extract.md) R13 and R14). A bank that goes on after its baseline is extracted only when its last advance was made with `calculate-interest` too. `extend` carries a bank on, makes its last advance so, and ends the baseline: the way back is `rebuild`, or `restore` from a backup of the baseline ([MG8](mg8-the-parallel-run.md) R6 and R10). After two rebuilds Fineract holds what LG3 R19 says, and besides the same interest postings and the same tax for each account number, with the same amounts and dates. Fineract works them out from the amounts and value dates of the plan, and from the business date on which it is asked, and none of these differs. What is not the same: Fineract's own ids, and the times of the system time that Fineract keeps, such as the start and end of a job's run. | LG roadmap, section 7 row 3 and principle 3 | By hand; the closing demo, with the control report (LG5) |
| R21 | **How long a rebuild takes.** About a quarter of an hour is expected, from what was seen while this spec was written, on the machine LG3 was built on. A first `start`: about 2 minutes (LG1 R24). The load and opening: a few seconds each. Booking the first business date: 2 minutes 15 seconds. Booking a later one: from 8 to 20 seconds for 23 to 59 steps, 14.5 seconds on average over thirty dates, which is 0.35 seconds for a step. The interest of 2026-12-01: 32 seconds for 152 accounts. The interest of every active account in the last advance: about as much (MG4 R32). An advance with no interest due: about a second. That is more than the ten minutes the roadmap suggested, and a shorter stretch would not bring it there: the first `start` and the first business date alone take more than four minutes. These figures are expected, not tested. They are measured by hand (see the test list) and written into `legacy/README.md`. | LG roadmap, section 7 row 12; LG3 R32 | By hand |

### Time and chance

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R22 | **Time and chance.** The tooling waits for a job (R11) through the `TimeProvider` it is handed, and reads no clock for any other purpose (LG1 R21). Every date it sends is the first business date of the default bank or the day after the business date Fineract has. It draws no random number, and writes no password (LG1 R14). The times that Fineract keeps of a job's run come from the system time: they are not part of the bank (R20). | LG roadmap, principle 3; LG1 R21 | Tests; review |

### Live checks and documents

| Id | Rule | Comes from | Kept by |
|---|---|---|---|
| R23 | **Live checks.** The live checks of LG4 are run as LG1 R4 says, against a Fineract that `rebuild` built, or that `open` opened and in which every business date before the one Fineract has was booked and advanced. They write nothing. They show that the real Fineract is in the state these rules leave it in, and that it answers in the shapes the canned responses have. | LG roadmap, principle 7; LG1 R4 | Live checks |
| R24 | **Documents.** `legacy/README.md` says: what `open`, `advance` and `rebuild` do, and their order with `load` and `book`; that `rebuild` removes the bank that is there and asks no question; the stretch, and the business date the baseline ends on; that every job of Fineract is off and why the scheduler is left running; what an advance does, when interest is posted, and that an advance that stopped is run again with the same date; what "closed" means; and how long a rebuild was seen to take. It no longer says that the business date is set by hand. LG1 R19 and LG1 R33 name `open`, `advance` and `rebuild` among the verbs. | LG roadmap, item LG4 | Review |

What this spec takes from Fineract as seen. Everything below was seen on 2026-12-20, on the pinned image, through its API, on a Fineract that `start` had built and `load` had loaded and that was thrown away afterwards. Its jobs were switched off and its business date was set and moved by hand, by the requests of R5 and R12. `book` booked every business date from 2026-11-01 to 2026-12-02. Each observation that a rule relies on is named here for LG6 to verify (LG roadmap, section 8).

- **The scheduler** (R1). `GET /scheduler` answered `{"active":true}` on a new Fineract. `POST /scheduler?command=stop` was answered with the status `202`, and the scheduler was then not active. After a restart of Fineract's container it was active again.
- **Switching a job off** (R1, R5). `PUT /jobs/short-name/{shortName}` and `PUT /jobs/{id}`, each with `{"active":false}`, switched a job off. A job that is on has a `nextRunTime`, and one that is off has none. The `nextRunTime` of `SA_PINT` was `2026-12-20T11:00:00Z`: the next midnight in the tenant's time zone. After a restart of Fineract's container all 41 jobs were still off, with the scheduler active. In that state the job `ASE_SEND`, which runs every minute while it is on, had not run again a quarter of an hour later. A real midnight with every job off was not waited for.
- **Starting a job that is off** (R2, R11). `POST /jobs/short-name/ACC_RBAL?command=executeJob` was answered with the status `202` and no body. A read at once gave `currentlyRunning` true with the earlier run as `lastRunHistory`. The next read gave `currentlyRunning` false and a run with a `version` one higher, the `status` `success` and the `triggerType` `application`. It worked with the scheduler stopped and with the scheduler active. A run took from 0.2 to 0.8 seconds. A job that failed was not seen: the fields of a failed run in R11 are from Fineract's description of its API.
- **What `ACC_RBAL` does** (R2). Before it ran, a journal entry read with `runningBalance=true` had `runningBalanceComputed` false and a balance of zero. After it, the latest entry of `2010-NZD` carried 1,909,292.58 as its `organizationRunningBalance`, which was the sum of the balances of all accounts in NZD at the end of 2026-11-30; and the same held for USD. After the interest of 2026-12-01 and a further run, `5010-NZD` carried the sum of the interest posted in NZD, `2030-NZD` the sum of the tax, and `1010-NZD` the balance of `2010-NZD` less the interest and plus the tax: the books balanced. The job works out only entries that have no balance yet. `GET /glaccounts?fetchRunningBalance=true` was answered with the status `500`: the SQL behind it is not PostgreSQL's. LG5 reads the balances from the journal entries, or says what else it reads.
- **The business date** (R5, R12). `POST /businessdate` answered with the date it had set, and under `changes` with both dates: the `COB_DATE` was the day before, without being sent. The same date sent a second time was answered with the status `200` and no `changes`. With `enable-business-date` on and no date set, `GET /businessdate` answered `[]` (LG2).
- **`postInterest` before a month has ended** (R10). On 2026-11-01 and on 2026-11-30, `postInterest` on an account on `SNZD` was answered with the status `200` and posted nothing. `summary.interestNotPosted` counted the interest of the business date itself: 0.19 on 2026-11-01 for a balance of 1,940.71.
- **`postInterest` on the first day of the month** (R10). On 2026-12-01 the same request posted the interest of November, 5.29, as a transaction "Interest posting" dated 2026-12-01, and withheld 0.93 as a transaction "Withhold Tax" of the same date. Neither has an external id. Both have 2026-12-01 as their `submittedOnDate`. The tax got the lower id. A second `postInterest` changed nothing. On an account activated on 2026-12-01, on an account of a corporate product and on a closed account it was answered with the status `200` and posted nothing. The request has no body, and a route that names the account by its external id answers the same.
- **A posting that is missed** (R14). One account was left out on 2026-12-01. `postInterest` on 2026-12-02 posted its interest and tax dated 2026-12-01, with 2026-12-02 as their `submittedOnDate`: a posting that is missed is made up later, as a back-dated one. Under these rules none is missed.
- **The list of accounts** (R10). `GET /savingsaccounts` without an order did not list the accounts in the order of their ids. With `orderBy=id&sortOrder=ASC` it did. An `offset` past the end was answered with no entry and the same `totalFilteredRecords`. Each entry carries `status` and `timeline`.
- **Booking after interest** (LG3 R25). `book` booked 2026-12-02 as on any other date: a look does not see the interest and the tax of 2026-12-01.
- **Times** (R21). As R21 gives them. Booking a step did not grow slower over the 31 business dates.

The interest of one account, by hand. `99-0001-0000037-000` is the first account of an ordinary customer in the default bank. Its plan has four movements of money in November: a deposit of 1,940.71 on the 1st, a withdrawal of 808.55 on the 10th, a deposit of 1,504.60 on the 22nd and a withdrawal of 305.84 on the 25th. So it held 1,940.71 for 9 days, 1,132.16 for 12, 2,636.76 for 3 and 2,330.92 for 6: 52,948.11 in all. At 0.01% a day (LG2 R7) that is 5.294811, posted as 5.29. The tax at 17.5% is 0.92575, withheld as 0.93. Fineract posted these two amounts. A live check holds them (R23).

What these rules do not see:

- **The time before `open`.** Between `start` and `open` the jobs are on, and a midnight in that time runs them, on a Fineract that holds no account. `rebuild` leaves a few seconds between the two.
- **A hand on a job or on the date.** A job switched on again is refused by the next advance (R8), not before. A business date that a hand moved cannot be told from one that an advance moved: Fineract keeps no history of it. Once anything but the tooling has written to Fineract it is not the baseline (principle 2).
- **A date advanced before it was booked** (R9). `advance` by hand on a date that `book` has not booked ends that date with nothing on it. The next `book` refuses the bank (LG3 R23), and the date cannot be taken back. The way on is `rebuild`.
- **Writes during an advance.** The tooling is the only writer while the baseline is built. Later the Fineract adapter writes too, and Fineract does not keep it out while an advance runs. A booking that read the business date before the move and arrives after it is a transaction back-dated by one day. What the channel layer makes of that is CH2's (ADR 0003, "What is left open").
- **The real calendar.** Nothing advances Fineract by itself: a Fineract that is left alone stays on its business date. While a real consumer is connected something has to advance it once a day. That is for the item that connects one.
- **Whether the interest is right.** The advance asks Fineract to post, and Fineract decides the amounts. One account is checked by hand above. Fineract rounds interest and tax half to even ([LG6](lg6-verifying-fineracts-behaviour.md) R15 and R16), and works out interest on a balance from which the tax withheld was not taken off (LG6 R18). In a year of 366 days it counts every day as one of 365 (LG6 R87).
- **Interest of an account closed during the month.** Fineract posts none (LG3). The plan closes only accounts that never held money.
- **A job that fails.** None was seen. What a failed run of `ACC_RBAL` leaves in the journal entries is not known. The advance stops and the date does not move (R11, R14).
- **Two advances at once**, and an advance beside a `book`. Neither is guarded against (LG3 R30).
- **A larger bank.** Interest is one request for each account: at the speed seen, an hour for 17,000 accounts. The item that builds a larger bank (LG3 R2) looks at this again.
- **The speed on another machine** (R21).

## Domain types

All in `Tooling`, and all the tooling's own.

| Type | What it is | What it keeps |
|---|---|---|
| The stretch | The first and the last business date of the default bank (R17). | The last is not before the first. Its business dates are every calendar day from the first to the last, in order, each once. |
| A job, as read | Its `shortName`, its name, whether it is on, whether it is running, and the `version` and `status` of its latest run, when it has one (R8, R11). | A job with no run has no version. A run is a later one exactly when its version is greater. |
| What an advance found | To be advanced, advanced already, or refused with its reason (R8). | Exactly one of the three. "To be advanced" only when Fineract's business date is `D`, every job is off, and `ACC_RBAL` is there and not running. |
| Interest due | Whether interest is due on a date (R10). | It is due on the first day of a calendar month and on no other date. |
| An account, as listed | Fineract's id, whether it is active, and the date it was activated, when it was (R10). | It is posted interest only when it is active and was activated before `D`. |

## Routes and wire shapes

These are Fineract's routes and shapes, not the bank's. They are what Fineract 1.16.1 sent on 2026-12-20, and the canned responses of `Tooling.Tests` are made from them. Paths are below the base address of LG1 R9. An error body has the shape LG1 gives.

What `open` and an advance read:

| Request | Body of the answer, as far as the tooling reads it |
|---|---|
| `GET /configurations/name/enable-business-date` | `{"name":"enable-business-date","enabled":true,"id":44,"trapDoor":false, …}` |
| `GET /businessdate` | `[{"description":"Business Date","type":"BUSINESS_DATE","date":[2026,11,1]},{"description":"Close of Business Date","type":"COB_DATE","date":[2026,10,31]}]`. With no business date set, `[]`. |
| `GET /jobs` | An array of 41 jobs. An entry is shown below. |
| `GET /jobs/short-name/ACC_RBAL` | One job, in the same shape. |
| `GET /clients?limit=1` | `{"totalFilteredRecords":0,"pageItems":[]}` on a Fineract that holds no customer. |
| `GET /savingsaccounts?offset=0&limit=200&orderBy=id&sortOrder=ASC` | `{"totalFilteredRecords":108,"pageItems":[ … ]}`. An entry is an account in the shape LG3 gives, with `id`, `status` and `timeline`. |

A job, as `GET /jobs` lists it. A job that is off has no `nextRunTime`, and a job that has never run has no `lastRunHistory`:

```json
{
  "jobId": 9, "displayName": "Update Accounting Running Balances", "shortName": "ACC_RBAL",
  "cronExpression": "0 1 0 1/1 * ? *", "active": false, "currentlyRunning": false,
  "lastRunHistory": {
    "version": 3, "jobRunStartTime": "2026-12-20T01:45:27.991Z", "jobRunEndTime": "2026-12-20T01:45:28.215Z",
    "status": "success", "triggerType": "application"
  }
}
```

What `open` and an advance write:

| Request | Body sent | Status and body of the answer |
|---|---|---|
| `PUT /jobs/short-name/SA_PINT` | `{"active":false}` | `200`, `{"resourceId":6,"changes":{"active":false}}`. For a job that is off already, `{"resourceId":6}`. |
| `POST /businessdate` | `{"type":"BUSINESS_DATE","date":"2026-11-02","dateFormat":"yyyy-MM-dd","locale":"en"}` | `200`, `{"description":"Business Date","type":"BUSINESS_DATE","date":[2026,11,2],"changes":{"COB_DATE":[2026,11,1],"BUSINESS_DATE":[2026,11,2]}}`. For the date Fineract has already, the same without `changes`. |
| `POST /savingsaccounts/7?command=postInterest` | None | `200`, `{"officeId":1,"clientId":4,"savingsId":7,"resourceId":7}`, whether or not anything was posted. |
| `POST /jobs/short-name/ACC_RBAL?command=executeJob` | None | `202`, no body. |

The two transactions that `postInterest` made on 2026-12-01, as the search of LG3 R25 gives them. The live checks read them:

```json
[
  { "id": 1276, "transactionType": { "id": 18, "code": "savingsAccountTransactionType.withholdTax", "value": "Withhold Tax" },
    "entryType": "DEBIT", "externalId": null, "date": [2026, 12, 1], "submittedOnDate": [2026, 12, 1],
    "amount": 0.930000, "runningBalance": 2335.280000, "reversed": false },
  { "id": 1277, "transactionType": { "id": 3, "code": "savingsAccountTransactionType.interestPosting", "value": "Interest posting" },
    "entryType": "CREDIT", "externalId": null, "date": [2026, 12, 1], "submittedOnDate": [2026, 12, 1],
    "amount": 5.290000, "runningBalance": 2336.210000, "reversed": false }
]
```

A journal entry, as `GET /journalentries?toDate=2026-11-30&dateFormat=yyyy-MM-dd&locale=en&limit=1&orderBy=id&sortOrder=DESC&runningBalance=true` gives it after the job: the answer is `{"totalFilteredRecords":2142,"pageItems":[ … ]}`, and this is its one entry. The live checks read it. Without `runningBalance=true` the last three fields are `null`:

```json
{
  "id": 2142, "glAccountCode": "2010-NZD", "transactionDate": [2026, 11, 30],
  "entryType": { "id": 1, "code": "journalEntryType.credit", "value": "CREDIT" }, "amount": 1767.720000,
  "officeRunningBalance": 1909292.580000, "organizationRunningBalance": 1909292.580000, "runningBalanceComputed": true
}
```

Refusals the tests use:

| Request | Status | Error code |
|---|---|---|
| `GET /jobs/short-name/{shortName}`, and `executeJob`, for a short name no job has | `404` | `error.msg.resource.not.found` |
| A conflict of two writes to one account, as LG3 gives it, for `postInterest` | `409` | `error.msg.platform.service.query.conflict` |

## Test list

All tests are in `Tooling.Tests`, and are written as LG3's are: a handler in place of the network that records every request, a stand-in for Docker, and a `TimeProvider` of the test's own. No test sleeps.

The **stand-in for Fineract that holds a bank** (LG3) learns what this spec needs. It holds the setting `enable-business-date`, and the 41 jobs of the image by short name, 31 of them on. It takes the switch of R5 and the move of R12, and then holds what they made. It answers `executeJob` with `202`, shows the job as running for as many reads as the test chose, and then holds a run with the next version and the status the test chose. It lists its accounts in pages, in the order of their ids. It counts each `postInterest` by account, and a test may make one end in a refusal or in no response. A test may switch a job on, make a job run already, or set any business date.

### R1, R3 to R6 `open`

- **A new Fineract.** The stand-in holds the reference data, no business date, no customer and the jobs of the image. The handler saw, in this order: the four reads of R4; 31 `PUT`s, one for each job that was on, in the order of the list, each with `{"active":false}`; and one `POST /businessdate` with `2026-11-01`. It saw no `PUT` for a job that was off, no request to `/scheduler`, and no other request that is not a `GET`. The command exits with `0` and wrote 32 lines, each naming its job or the date.
- Afterwards the stand-in holds no job that is on, and the business date 2026-11-01.
- **A job the tooling has no name for.** The stand-in holds a 42nd job, on, with a short name of the test's own: it is switched off like the others.
- **A second `open`.** From a stand-in in which every job is off and the business date is 2026-11-01: the handler was sent no request that is not a `GET`, and none to `/clients`; the command wrote that nothing was changed, and exits with `0`. The same with the business date 2026-11-20.
- **A bank under way with a job on.** The business date is 2026-11-20 and one job is on: one `PUT`, and no `POST /businessdate`.
- **Refused.** Each exits with `1`, says why, and the handler was sent no request that is not a `GET`: the setting `enable-business-date` is off, and the report names `load`; the business date is 2026-10-31; there is no business date and the stand-in holds one customer.
- **A switch is refused.** The `PUT` of the fifth job that was on is a refusal: the command exits with `1`, names that job and the error code, sent no request after it, and set no business date. A second run sends the 27 `PUT`s that are left and then the date.
- **The date gets no response.** A second run finds the date as the stand-in holds it: set, or not set and then sent once.
- With `open extra` the command exits with `2`, and the usage it writes names `open`, `advance` and `rebuild`.
- When the handler fails to connect, `open` exits with `1` and names `start`. When the password store has no `api` password, the same, and no store was made or changed.

### R7 to R9, R11 to R13, R15, R16 An advance with no interest due

Unless a test says otherwise, the stand-in holds the plans of the default bank up to its business date, every job off, and a job that ends as a success at the first read after it was started.

- **An advance of 2026-11-02.** The handler saw, in this order: `GET /businessdate`; `GET /jobs`; the `POST` that starts `ACC_RBAL`; one `GET /jobs/short-name/ACC_RBAL`; and `POST /businessdate` with `2026-11-03`. It saw no request to `/savingsaccounts`. The command exits with `0` and wrote two lines: one names the job, and one names 2026-11-02 and 2026-11-03.
- Afterwards the stand-in holds the business date 2026-11-03 and the close-of-business date 2026-11-02 (R15).
- **Waiting for the job.** The job is shown as running for three reads: the move was sent after the fourth read, and 1.5 seconds of the test's time had passed.
- **A run that was there before.** `ACC_RBAL` has an earlier run with the version 7 and the status `success`, and is shown as running once: the advance did not take the earlier run for its own.
- **The job fails.** The run ends with the status `failed` and an error message: the command exits with `1`, names `ACC_RBAL`, the status and the message, and sent no `POST /businessdate`.
- **The job does not end.** It is shown as running for ever: after 120 seconds of the test's time the command exits with `1`, and sent no `POST /businessdate`.
- **Advanced already.** The business date is 2026-11-03 and the advance is of 2026-11-02: the handler was sent `GET /businessdate` and no request that is not a `GET`, the command wrote that nothing was changed, and exits with `0`.
- **Refused.** Each exits with `1`, says why, and the handler was sent no request that is not a `GET`: Fineract has no business date, and the report names `open`; the business date is 2026-11-05 and the advance is of 2026-11-02, and the report names both; the business date is 2026-11-01 and the advance is of 2026-11-02; two jobs are on, and the report names both and `open`; the list has no `ACC_RBAL`; `ACC_RBAL` is running.
- **The date in the request.** For the business dates 2026-11-30, 2026-12-31 and 2027-02-28, the move asks for 2026-12-01, 2027-01-01 and 2027-03-01.
- **The move's answer carries another date:** the command exits with `1`.
- No test of this spec's whole list saw a `POST /businessdate` that names the type `COB_DATE`, or one that was not sent by `open` on a Fineract with no business date or as the last request of an advance (R13). No request carries an `Idempotency-Key` (LG3 R30).
- `advance`, `advance 2008-12-31`, `advance 2/11/2026` and `advance 2026-11-02 extra` each exit with `2`, and the handler was sent no request.
- When the handler fails to connect, `advance 2026-11-02` exits with `1` and names `start`.
- An advance does not read the plan: on a stand-in that holds accounts and transactions of the test's own making and no step of any plan, the advance of its business date ends as above (R9).

### R10 Interest

- Interest is due on 2026-11-01, 2026-12-01 and 2027-01-01, and not on 2026-11-02, 2026-11-30 or 2026-12-31.
- **An advance of 2026-12-01.** The stand-in holds the plans up to that date. After the two reads the handler saw the pages of the list of accounts, each with `orderBy=id`, `sortOrder=ASC` and a `limit` of 200; then one `postInterest` for each account that is active and was activated before 2026-12-01, in the order of their ids, each with no body; then the job; then the move. It saw none for an account activated on 2026-12-01, and none for a closed account.
- The corporate accounts are posted like the others: the advance does not choose by product.
- **More than one page.** With 450 accounts the handler saw three pages, with the offsets 0, 200 and 400, and 450 requests of `postInterest`, each account once.
- **An advance of 2026-11-01**, on a stand-in that holds the first plan: the list was read, and no `postInterest` was sent. Every account was activated on that date.
- The command wrote one line for the interest, with the number of accounts.
- No two requests were under way at once, in any test of an advance.

### R14 An advance that stops, and a second advance

- **A refusal.** The `postInterest` of the tenth account is refused with `error.msg.platform.service.query.conflict`: the command exits with `1`, names the account's id and the error code, sent no request after it, and the business date is as it was.
- **A second advance after it** sends `postInterest` for every account again, the first nine too, then the job and the move, and exits with `0`.
- **A lost answer of `postInterest`**, which took effect: the command exits with `1`. A second advance ends with `0`, and the stand-in holds one interest posting for each account, whatever the number of requests.
- **A lost answer of the move**, which took effect: the command exits with `1`. A second advance with the same date sends no request that is not a `GET` and writes that nothing was changed.
- **A move that never arrived:** a second advance does the end-of-day work again and moves the date, once.
- **`executeJob` is refused:** the command exits with `1`, names the job, and sent no `POST /businessdate`.

### R17 to R19, R22 `rebuild`

- The stretch has 35 business dates, the first 2026-11-01 and the last 2026-12-05, each calendar day between them once.
- **A rebuild.** With a stand-in for Docker that succeeds at everything, and a stand-in for Fineract that is empty after `remove`: Docker was asked to remove the containers with the volume before anything else. Then came what `start` asks, the writes of the load, the writes of `open`, and for each business date of the stretch, in order, the writes of its plan and then one `POST /businessdate` with the day after. The handler saw 35 moves, the last with `2026-12-06`. The list of accounts was read in the advances of 2026-11-01 and 2026-12-01 and in no other, and `postInterest` was sent in the second alone. The command exits with `0`, and its last line names 2026-11-01, 2026-12-05 and 2026-12-06.
- Afterwards the stand-in holds every step of the 35 plans once, no job that is on, and the business date 2026-12-06 with nothing booked on it.
- **It stops at the first operation that fails.** Each exits with `1`, names the operation, and nothing of a later operation was asked: Compose fails to remove; Fineract does not become ready; one piece of the reference data is refused; a deposit of 2026-11-03 is refused, and the report names that date; the job of 2026-11-04 fails, and the report names that date, and no step of 2026-11-05 was booked.
- **A rebuild after one that stopped** asks Docker to remove first, and books 2026-11-01 from its first step.
- `rebuild extra` exits with `2`, and nothing was asked of Docker.
- Nothing the command wrote, in any test of this spec, holds the password the client was given.
- In every test of this spec the time moved only when the test moved it: the tooling waits through the `TimeProvider` it is handed (R22).

### R23 Live checks

They run when `MYBANK_LEGACY_TEST_FINERACT` is set, against a Fineract as R23 says. Each uses the real client. None writes.

- `GET /jobs` lists no job that is on, and lists `ACC_RBAL`.
- `GET /businessdate` gives a business date not before 2026-11-01, and a close-of-business date that is the day before it.
- When the close-of-business date is not before 2026-11-01: the latest run of `ACC_RBAL` has the status `success`, and the journal entry with the highest id among those dated up to the close-of-business date has `runningBalanceComputed` true.
- When the close-of-business date is not before 2026-12-01: the search of the transactions of `99-0001-0000037-000` for 2026-12-01 gives one interest posting of 5.29 and one withheld tax of 0.93, neither reversed, and no other of these two kinds.
- Each of the six corporate accounts has a `summary.totalInterestPosted` of zero, or none.
- `GET /jobs/short-name/NOSUCH` is a refusal with the status `404` and the error code `error.msg.resource.not.found`.
- Without the variable each is reported as skipped, with a reason that names the variable.

### R20, R21, R24

No automated test. R24 is for review.

R20 and R21, and what the tests above cannot show of the three verbs, are shown by hand, once, and again by the closing demo of the roadmap:

1. `rebuild`, on a machine that has a legacy bank or none, exits with `0`. Its last line names 2026-12-06. The time of the whole and of its parts is noted (R21).
2. With `MYBANK_LEGACY_TEST_FINERACT` set, the live checks of LG1, LG2 and LG4 run and pass. Those of LG3 expect the business date Fineract has to be booked (LG3 R33), and the baseline leaves it unbooked (R20): they fail on its plan and on the balances of the corporate accounts, and pass after the `book` of step 6.
3. `open` writes that nothing was changed. So does `advance 2026-12-05`. `advance 2026-12-07` exits with `1` and names both dates.
4. Through Fineract's API, by hand: the sum of `summary.totalInterestPosted` and the sum of `summary.totalWithholdTax`, over all accounts of each currency, are noted.
5. Fineract's container is restarted (`docker restart mybank-fineract`), and `start` waits until it is ready. `GET /scheduler` answers that the scheduler is active, and the live checks of step 2 pass again: no job is on.
6. `book`, and the live checks of LG3 pass. Then `advance 2026-12-06`, stopped by hand before it ends. A second `advance 2026-12-06` exits with `0`, and Fineract's business date is 2026-12-07.
7. `rebuild` again. The four sums of step 4 are the same, and so is the search of the transactions of `99-0001-0000037-000` for 2026-12-01, but for Fineract's ids.
8. The times of step 1 are written into `legacy/README.md`.
9. `backup` to a folder outside the repository, `remove`, `restore` from that folder. The live checks of step 2 pass again: in a bank that was restored no job is on. This backup is one of the baseline (LG1 R32).

## Behaviour commits

Steps marked "wiring" have no logic and are exempt from test-first. After every commit but a red one, `dotnet test` passes at the root and in `legacy/`.

1. **`open`** (R1, R3 to R6): the jobs switched off and the first business date set, with what `open` refuses and an `open` that stops. The stand-in learns jobs and the write of a business date here, and LG1 R19 names the verb in the green commit. Red, then green.
2. **An advance with no interest due** (R7 to R9, R11 to R13, R15, R16): the reads and the refusals, the job and the wait for it, the move, and the verb `advance`. LG1 R19 names the verb in the green commit. Red, then green.
3. **Interest** (R10): when it is due, which accounts are posted, and the pages of the list. Red, then green.
4. **An advance that stops, and a second advance** (R14). Red, then green.
5. **`rebuild`** (R17 to R19, R22): the stretch, the order of the operations, and a rebuild that stops. LG1 R19 names the verb in the green commit. Red, then green.
6. **The live checks** (R23). Tests and no production code: written, shown to be skipped without the variable, and passed once against a Fineract that `rebuild` built.
7. **Wiring: how to work** (R20, R21, R24). `legacy/README.md`, LG1 R33, and the nine steps shown by hand, with the times seen in step 1.

`Tooling` still declares no package.

LG4 changes these documents. An `accepted` ADR is changed by an amendment (LG roadmap, principle 9), and an `accepted` spec in the same commit as the code that makes its new text true.

| When | Document | Change |
|---|---|---|
| With this spec | [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | Principle 5 and item LG4: the jobs are switched off, where they said that the scheduler is stopped. Section 7, rows 12 and 13, which this spec decides. The tracking table, and section 9. |
| With this spec | [../glossary.md](../glossary.md) | The term "advance". The row of "Extract" says what "closed" means for Fineract. |
| With this spec | [../README.md](../README.md) | "Current work": the open spec. |
| When this spec is accepted | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | Point 18: Fineract's business date is moved by the legacy tooling, through Fineract's API, one day at a time, as the last request of an advance (R12, R13). No job of Fineract moves it, and no job of Fineract runs by itself (R1). |
| When this spec is accepted | [lg3-the-generator.md](lg3-the-generator.md) | R32, which is `accepted`, said that the size or the rates of the bank change when a later business date takes more than 16 seconds to book. At the speed R32 itself gives, a date of 46 steps or more does, and ten of the thirty later dates booked for this spec did. Decided with the acceptance: the size and the rates stay, and the limit of R32 counts by the step, at 0.7 seconds, twice what was seen. No code changes with it: R32 is kept by hand. |
| Step 1 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `open`. "LG1 leaves these to later items" and "What these rules do not see": the jobs run until `open` switches them off, and the scheduler is not stopped. |
| Step 2 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `advance <business date>`. |
| Step 5 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R19: the verb `rebuild`. |
| Step 7 | [lg1-fineract-running-locally.md](lg1-fineract-running-locally.md) | R33: `legacy/README.md` describes eleven verbs. |
| When LG4 lands | [../adr/0003-clock-and-business-date.md](../adr/0003-clock-and-business-date.md), Amendments | "What is left open": how Fineract keeps and moves its business date, as R1, R12 and R15 use it and as this spec saw it. LG6 verifies. |
| When LG4 lands | [../README.md](../README.md), [../roadmaps/lg-legacy-bank.md](../roadmaps/lg-legacy-bank.md) | "Current work", and the tracking table. |
